using Dapper;
using Npgsql;

namespace APIBack.ConsoleSql;

/// <summary>
/// O usuário do PostgreSQL do modo de leitura. Só tem SELECT, e só nas colunas que não são segredo: é o banco que garante o
/// "somente leitura", mesmo que o script desfaça a transação. A API cria e mantém o usuário sozinha; a senha é derivada da senha
/// principal (não existe variável nova nem nada para guardar). Se algo não puder ser garantido, o modo de leitura não roda.
/// </summary>
public sealed class PapelDeLeitura(IConfiguration configuration, ILogger<PapelDeLeitura> logger)
{
    private const long Trava = 75442299;
    private static readonly SemaphoreSlim Um = new(1, 1);
    private string? _impressao;

    private string Principal => configuration.GetConnectionString("DefaultConnection")
        ?? throw new ConsoleSqlException("SEM_BANCO", "Conexão com o banco não configurada.", 503);

    /// <summary>Conexão de leitura, já com o usuário conferido. Sem pool: nada de uma execução sobra para a outra.</summary>
    public async Task<string> ConexaoAsync(CancellationToken ct)
    {
        var principal = new NpgsqlConnectionStringBuilder(Principal);
        // Um nome por banco: dois bancos no mesmo servidor não dividem o usuário.
        await using var dono = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Principal) { Pooling = false }.ConnectionString);
        await dono.OpenAsync(ct);
        var papel = "zippy_console_" + new string(dono.Database.ToLowerInvariant().Where(char.IsLetterOrDigit).Take(30).ToArray());
        var senha = ConsoleSqlRegras.Hmac(principal.Password ?? "", "zippy-console-leitura", papel);

        await Um.WaitAsync(ct);
        try
        {
            // Sem o token do pedido: se quem pediu desistir, o preparo termina e o próximo já encontra pronto.
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            await GarantirAsync(dono, papel, senha, CancellationToken.None);
            if (relogio.ElapsedMilliseconds > 2000)
                logger.LogWarning("[console-sql] ev=papel_leitura_preparado ms={Ms}", relogio.ElapsedMilliseconds);
        }
        finally { Um.Release(); }

        return new NpgsqlConnectionStringBuilder(Principal)
        {
            Username = papel, Password = senha, Pooling = false, ApplicationName = "zippy-console-leitura",
            Options = "-c default_transaction_read_only=on"
        }.ConnectionString;
    }

    private async Task GarantirAsync(NpgsqlConnection dono, string papel, string senha, CancellationToken ct)
    {
        // Muda quando nasce tabela, coluna ou permissão: aí as concessões são refeitas.
        var impressao = papel + ":" + await dono.ExecuteScalarAsync<string>(new CommandDefinition(@"
SELECT md5(COALESCE(string_agg(c.oid::text || ':' || a.attnum || a.attname || COALESCE(c.relacl::text,'') || COALESCE(a.attacl::text,''), ',' ORDER BY c.oid, a.attnum), ''))
       || (SELECT COUNT(*) FROM pg_proc WHERE prosecdef)::text
  FROM pg_class c
  JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
  JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
 WHERE c.relkind IN ('r','p','v','m','f');", cancellationToken: ct));
        if (impressao == _impressao) return;

        try
        {
            await using var tx = await dono.BeginTransactionAsync(ct);
            Task Rodar(string sql, object? p = null) => dono.ExecuteAsync(new CommandDefinition(sql, p, tx, cancellationToken: ct));
            async Task<List<T>> Ler<T>(string sql, object? p = null) =>
                (await dono.QueryAsync<T>(new CommandDefinition(sql, p, tx, cancellationToken: ct))).AsList();

            await Rodar("SELECT pg_advisory_xact_lock(@Trava);", new { Trava });

            var perigosas = await Ler<string>(@"
SELECT p.oid::regprocedure::text
  FROM pg_proc p
  JOIN pg_namespace n ON n.oid = p.pronamespace
 WHERE p.prosecdef AND n.nspname NOT IN ('pg_catalog','information_schema')
   AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = p.oid AND d.deptype = 'e')
   AND EXISTS (SELECT 1 FROM aclexplode(COALESCE(p.proacl, acldefault('f', p.proowner))) x WHERE x.grantee = 0 AND x.privilege_type = 'EXECUTE')
   AND p.prorettype <> 'trigger'::regtype;");
            if (perigosas.Count > 0)
                throw new ConsoleSqlException("LEITURA_INDISPONIVEL",
                    "O modo de leitura está bloqueado: há função SECURITY DEFINER que qualquer usuário executa e que poderia gravar (" +
                    string.Join(", ", perigosas) + "). Rode REVOKE EXECUTE ... FROM PUBLIC nela (com autorização).", 503);

            var existe = (await Ler<int>("SELECT 1 FROM pg_roles WHERE rolname = @papel;", new { papel })).Count > 0;
            var id = "\"" + papel + "\"";
            // Papel e senha saem de letras, dígitos e hexadecimal: seguro concatenar (DDL não aceita parâmetro).
            await Rodar($"{(existe ? "ALTER" : "CREATE")} ROLE {id} WITH LOGIN PASSWORD '{senha}' NOCREATEDB NOCREATEROLE NOINHERIT CONNECTION LIMIT 5;");
            await Rodar($"ALTER ROLE {id} SET default_transaction_read_only = on;");

            var poderes = await Ler<int>(@"
SELECT 1 FROM pg_roles r WHERE r.rolname = @papel AND (r.rolsuper OR r.rolbypassrls OR r.rolreplication)
UNION ALL SELECT 1 FROM pg_auth_members m JOIN pg_roles r ON r.oid = m.member WHERE r.rolname = @papel;", new { papel });
            if (poderes.Count > 0)
                throw new ConsoleSqlException("LEITURA_INDISPONIVEL",
                    $"O modo de leitura está bloqueado: o usuário {papel} do banco ganhou poderes extras (superusuário ou membro de outro grupo).", 503);

            // Tudo num comando só: com o banco longe da API, uma ida e volta por tabela passa de um minuto.
            var concessoes = new System.Text.StringBuilder()
                .AppendLine($"REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {id};")
                .AppendLine($"REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM {id};")
                .AppendLine($"GRANT USAGE ON SCHEMA public TO {id};");

            var colunas = await Ler<(string Tabela, bool Visao, string Coluna, bool Concedida)>(@"
SELECT format('%I.%I', n.nspname, c.relname), c.relkind IN ('v','m'), a.attname::text, false
  FROM pg_class c
  JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
  JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
 WHERE c.relkind IN ('r','p','v','m','f')
 ORDER BY 1, a.attnum;");

            // Visão que lê coluna secreta (mesmo com outro nome) fica de fora inteira.
            var visoesSecretas = (await Ler<(string Visao, string Coluna)>(@"
SELECT format('%I.%I', n.nspname, v.relname), a.attname::text
  FROM pg_rewrite r
  JOIN pg_class v ON v.oid = r.ev_class AND v.relkind IN ('v','m')
  JOIN pg_namespace n ON n.oid = v.relnamespace
  JOIN pg_depend d ON d.classid = 'pg_rewrite'::regclass AND d.objid = r.oid AND d.refclassid = 'pg_class'::regclass AND d.refobjsubid > 0
  JOIN pg_attribute a ON a.attrelid = d.refobjid AND a.attnum = d.refobjsubid;"))
                .Where(x => ConsoleSqlRegras.ColunaSensivel(x.Coluna)).Select(x => x.Visao).ToHashSet();

            foreach (var tabela in colunas.GroupBy(c => c.Tabela))
            {
                if (tabela.First().Visao && visoesSecretas.Contains(tabela.Key)) continue;
                var livres = tabela.Where(c => !ConsoleSqlRegras.ColunaSensivel(c.Coluna)).Select(c => "\"" + c.Coluna.Replace("\"", "\"\"") + "\"").ToList();
                if (livres.Count == tabela.Count()) concessoes.AppendLine($"GRANT SELECT ON {tabela.Key} TO {id};");
                else if (livres.Count > 0) concessoes.AppendLine($"GRANT SELECT ({string.Join(',', livres)}) ON {tabela.Key} TO {id};");
            }
            await Rodar(concessoes.ToString());

            // Permissão dada a PUBLIC valeria para este usuário: se alcançar uma coluna secreta, não roda.
            var vazando = (await Ler<(string Tabela, string Coluna)>(@"
SELECT format('%I.%I', n.nspname, c.relname), a.attname::text
  FROM pg_class c
  JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
  JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
 WHERE c.relkind IN ('r','p','v','m','f')
   AND has_column_privilege(@papel, c.oid, a.attnum, 'SELECT,INSERT,UPDATE');", new { papel }))
                .Where(x => ConsoleSqlRegras.ColunaSensivel(x.Coluna)).Select(x => $"{x.Tabela}.{x.Coluna}").ToList();
            var gravaveis = await Ler<string>(@"
SELECT format('%I.%I', n.nspname, c.relname) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
 WHERE c.relkind IN ('r','p','v','m','f') AND has_table_privilege(@papel, c.oid, 'INSERT,UPDATE,DELETE,TRUNCATE');", new { papel });
            if (vazando.Count + gravaveis.Count > 0)
                throw new ConsoleSqlException("LEITURA_INDISPONIVEL",
                    "O modo de leitura está bloqueado: há permissão dada a todos (PUBLIC) que deixaria ler segredo ou gravar em: " +
                    string.Join(", ", vazando.Concat(gravaveis).Take(10)) + ".", 503);

            await tx.CommitAsync(ct);
        }
        catch (PostgresException ex)
        {
            logger.LogError(ex, "[console-sql] não foi possível preparar o usuário de leitura");
            throw new ConsoleSqlException("LEITURA_INDISPONIVEL",
                $"O modo de leitura está bloqueado: a API não conseguiu preparar o usuário somente leitura no banco ({ex.MessageText}).", 503);
        }

        // As concessões mudam relacl/attacl: guarda a impressão de depois delas.
        _impressao = papel + ":" + await dono.ExecuteScalarAsync<string>(new CommandDefinition(@"
SELECT md5(COALESCE(string_agg(c.oid::text || ':' || a.attnum || a.attname || COALESCE(c.relacl::text,'') || COALESCE(a.attacl::text,''), ',' ORDER BY c.oid, a.attnum), ''))
       || (SELECT COUNT(*) FROM pg_proc WHERE prosecdef)::text
  FROM pg_class c
  JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
  JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
 WHERE c.relkind IN ('r','p','v','m','f');", cancellationToken: ct));
    }
}
