using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using APIBack.ConsoleSql;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

public class ConsoleSqlUnitTests
{
    [Fact]
    public void SeparaRespeitandoTextoBlocoEComentario()
    {
        var c = SeparadorSql.Separar("-- a; b\nSELECT 'x;y', E'\\';', \";\" FROM t; /* ; /* ; */ ; */\nDO $$ BEGIN PERFORM 1; END $$;\n" +
            "CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT CASE WHEN true THEN 1 END; SELECT 2; END;\nROLLBACK;");
        Assert.Equal(new[] { "SELECT", "DO", "CREATE", "ROLLBACK" }, c.Select(x => x.Palavras[0]).ToArray());
        Assert.Equal(new[] { 2, 3, 4, 5 }, c.Select(x => x.Linha).ToArray());
    }

    [Theory]
    [InlineData("senha_hash", true)]
    [InlineData("access_token_cifrado", true)]
    [InlineData("token_hash", true)]
    [InlineData("refresh_token", true)]
    [InlineData("app_secret_cifrado", true)]
    [InlineData("p256dh", true)]
    [InlineData("token_expira_em", false)]
    [InlineData("tokens_entrada", false)]
    [InlineData("nome", false)]
    public void ReconheceColunaSensivel(string coluna, bool sensivel) => Assert.Equal(sensivel, ConsoleSqlRegras.ColunaSensivel(coluna));

    [Fact]
    public void TelefoneComESemONonoDigitoEOMesmo()
    {
        Assert.Equal(ConsoleSqlRegras.NormalizarTelefone("34 99999-0000"), ConsoleSqlRegras.NormalizarTelefone("553499990000"));
        Assert.Equal("123456", ConsoleSqlRegras.CodigoDaMensagem("ZIPPY-SQL 123456"));
        Assert.Null(ConsoleSqlRegras.CodigoDaMensagem("meu pedido 123456 chegou"));
    }
}

/// <summary>Contra um PostgreSQL de verdade: um banco novo por teste, apagado no fim.</summary>
public class ConsoleSqlDatabaseTests : IAsyncLifetime
{
    private const string Chave = "chave-de-teste-0123456789-0123456789";
    private const string Segredo = "segredo-do-app-da-meta-de-teste";
    private const string Zippy = "100200300";
    private const string Dono = "+5534999990000";

    private readonly string? _admin = Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE");
    private string _nome = "";
    private IConfiguration _config = null!;
    private NpgsqlDataSource _banco = null!;
    private ServiceProvider _servicos = null!;
    private readonly WhatsappFalso _whatsapp = new();

    private sealed class WhatsappFalso : IConsoleSqlWhatsapp
    {
        public List<(string Para, string Texto)> Enviadas { get; } = new();
        public Task<NumeroCentral?> CentralAsync() => Task.FromResult<NumeroCentral?>(new NumeroCentral(Zippy, "+553430000000"));
        public Task EnviarAsync(NumeroCentral central, string destino, string texto) { Enviadas.Add((destino, texto)); return Task.CompletedTask; }
    }

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_admin)) return;
        _nome = "csql_" + Guid.NewGuid().ToString("N")[..12];
        await Executar(_admin, $"CREATE DATABASE {_nome}");
        var conexao = new NpgsqlConnectionStringBuilder(_admin) { Database = _nome, Pooling = false }.ConnectionString;
        await Executar(conexao, @"
CREATE TABLE delivery_tracking_schema_versions(version text primary key);
CREATE TABLE usuario(id serial primary key, nome text, email text, senha_hash text, is_super_admin boolean, deleted_at timestamptz, ultimo_estabelecimento_acessado uuid);
CREATE TABLE empresas(id uuid primary key, nome_fantasia text);
CREATE TABLE estabelecimentos(id uuid primary key, nome_fantasia text, id_empresa uuid references empresas(id));
CREATE TABLE integracao(id serial primary key, id_estabelecimento uuid references estabelecimentos(id), access_token_cifrado text);
CREATE VIEW v_segredo AS SELECT id, senha_hash AS apelido FROM usuario;
CREATE VIEW v_nomes AS SELECT id, nome FROM usuario;
INSERT INTO usuario(nome,email,senha_hash,is_super_admin) VALUES ('Dono','d@x','HASH-SECRETO',true);
INSERT INTO empresas VALUES ('11111111-1111-1111-1111-111111111111','Grupo');
INSERT INTO estabelecimentos VALUES ('22222222-2222-2222-2222-222222222222','Loja','11111111-1111-1111-1111-111111111111');");
        var migration = await File.ReadAllTextAsync(Path.Combine(Raiz(), "Migrations", "Delivery", "20261231_01_console_sql.sql"));
        await Executar(conexao, migration);

        _config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = conexao,
            ["Automation:Meta:AppSecret"] = Segredo,
        }).Build();
        _banco = NpgsqlDataSource.Create(conexao);
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton(_config);
        s.AddSingleton(_banco);
        s.AddSingleton<IOptions<ConsoleSqlOptions>>(Microsoft.Extensions.Options.Options.Create(new ConsoleSqlOptions { Habilitado = true, ChaveSeguranca = Chave }));
        s.AddSingleton<IConsoleSqlWhatsapp>(_whatsapp);
        s.AddSingleton<PapelDeLeitura>();
        s.AddScoped<ExecutorSql>();
        s.AddScoped<EsquemaSql>();
        s.AddScoped<ConsoleSqlHistorico>();
        s.AddScoped<ConsoleSqlSeguranca>();
        s.AddScoped<ConsoleSqlConfirmacao>();
        _servicos = s.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_admin)) return;
        await _servicos.DisposeAsync();
        await _banco.DisposeAsync();
        var papel = "zippy_console_" + _nome.Replace("_", "");
        await Executar(_admin, $"DROP DATABASE IF EXISTS {_nome} WITH (FORCE)");
        await Executar(_admin, $"DROP ROLE IF EXISTS {papel}");
    }

    private static string Raiz()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "APIBack.csproj"))) d = d.Parent;
        return d!.FullName;
    }

    private static async Task Executar(string conexao, string sql)
    {
        await using var cx = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(conexao) { Pooling = false }.ConnectionString);
        await cx.OpenAsync();
        await cx.ExecuteAsync(sql);
    }

    private async Task<T> Valor<T>(string sql)
    {
        await using var cx = await _banco.OpenConnectionAsync();
        return (await cx.ExecuteScalarAsync<T>(sql))!;
    }

    private Task<RespostaExecucao> Rodar(string script, bool completo = false, int segundos = 20, int linhas = 1000)
    {
        var scope = _servicos.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ExecutorSql>()
            .ExecutarAsync(Guid.NewGuid(), script, completo, linhas, segundos, 1, CancellationToken.None);
    }

    [DeliveryDatabaseFact]
    public async Task LeituraRodaSelectELimitaLinhas()
    {
        var r = await Rodar("SELECT g, NULL AS vazio FROM generate_series(1,50) g;", linhas: 10);
        Assert.Null(r.Erro);
        Assert.Equal(10, r.Resultados[0].Celulas!.Count);
        Assert.Equal(50, r.Resultados[0].Linhas);
        Assert.True(r.Resultados[0].Cortado);
        Assert.Null(r.Resultados[0].Celulas![0][1]);
        Assert.Null((await Rodar("ROLLBACK; BEGIN; SELECT nome FROM v_nomes; EXPLAIN SELECT id FROM usuario; SHOW timezone; ROLLBACK;")).Erro);
    }

    [DeliveryDatabaseFact]
    public async Task LeituraNaoGravaNemDesfazendoATransacao()
    {
        string[] ataques =
        {
            "UPDATE usuario SET nome='x';",
            "COMMIT; UPDATE usuario SET nome='x';",
            "END; UPDATE usuario SET nome='x';",
            "SET TRANSACTION READ WRITE; UPDATE usuario SET nome='x';",
            "SET transaction_read_only = off; UPDATE usuario SET nome='x';",
            "ROLLBACK; SET default_transaction_read_only = off; ROLLBACK; UPDATE usuario SET nome='x';",
            "SELECT set_config('transaction_read_only','off',true); UPDATE usuario SET nome='x';",
            "RESET ROLE; RESET SESSION AUTHORIZATION; UPDATE usuario SET nome='x';",
            "SET ROLE postgres; UPDATE usuario SET nome='x';",
            "DO $$ BEGIN COMMIT; UPDATE usuario SET nome='x'; END $$;",
            "DO $$ BEGIN UPDATE usuario SET nome='x'; END $$;",
            "SELECT 1 AS a$x$; COMMIT; UPDATE usuario SET nome='x'; -- $x$",
            "SELECT lo_from_bytea(0, 'x');",
            "CREATE TABLE nova(id int);",
            "CREATE TEMP TABLE nova(id int);",
            "DELETE FROM console_sql_execucao;",
            "ALTER ROLE CURRENT_USER PASSWORD 'x';",
        };
        foreach (var ataque in ataques)
        {
            var r = await Rodar(ataque);
            Assert.True(r.Erro != null, "passou: " + ataque);
        }
        Assert.Equal("Dono", await Valor<string>("SELECT nome FROM usuario WHERE id=1"));
        Assert.Equal(0, await Valor<long>("SELECT COUNT(*) FROM pg_largeobject_metadata"));
        var bloqueio = (await Rodar("UPDATE usuario SET nome='x';")).Erro!;
        Assert.True(bloqueio.Bloqueado);
        Assert.NotNull(bloqueio.ComoLiberar);
    }

    [DeliveryDatabaseFact]
    public async Task LeituraNaoVeSegredo()
    {
        string[] ataques =
        {
            "SELECT senha_hash FROM usuario;",
            "SELECT senha_hash AS qualquer FROM usuario;",
            "SELECT * FROM usuario;",
            "SELECT to_jsonb(u) FROM usuario u;",
            "SELECT u::text FROM usuario u;",
            "SELECT apelido FROM v_segredo;",
            "SELECT access_token_cifrado FROM integracao;",
            "SELECT * FROM pg_authid;",
        };
        foreach (var ataque in ataques)
        {
            var r = await Rodar(ataque);
            Assert.True(r.Erro?.Codigo == "42501", $"passou: {ataque} ({r.Erro?.Codigo})");
        }
        Assert.Null((await Rodar("SELECT id, nome FROM usuario; SELECT id FROM integracao;")).Erro);
    }

    [DeliveryDatabaseFact]
    public async Task TabelaNovaEntraNaLeituraSemSegredo()
    {
        Assert.Null((await Rodar("SELECT 1;")).Erro);
        await Rodar("CREATE TABLE depois(id int, api_key text); INSERT INTO depois VALUES (1,'k');", completo: true);
        Assert.Null((await Rodar("SELECT id FROM depois;")).Erro);
        Assert.Equal("42501", (await Rodar("SELECT api_key FROM depois;")).Erro!.Codigo);
    }

    [DeliveryDatabaseFact]
    public async Task CompletoRodaScriptComoODbeaver()
    {
        var r = await Rodar(@"ROLLBACK;
BEGIN;
SET LOCAL statement_timeout = '30s';
CREATE TEMP TABLE sai ON COMMIT DROP AS SELECT id FROM estabelecimentos;
CREATE FUNCTION pg_temp.conta() RETURNS bigint LANGUAGE sql AS $f$ SELECT COUNT(*) FROM sai $f$;
DO $$ BEGIN RAISE NOTICE 'vao sair %', pg_temp.conta(); UPDATE usuario SET nome = 'mudou'; END $$;
SELECT pg_temp.conta() AS total;
ROLLBACK;", completo: true);
        Assert.Null(r.Erro);
        Assert.Contains(r.Mensagens, m => m.Contains("vao sair 1"));
        Assert.Equal("1", r.Resultados.Last(x => x.Colunas != null).Celulas![0][0]);
        Assert.Equal("Dono", await Valor<string>("SELECT nome FROM usuario WHERE id=1"));

        var g = await Rodar("UPDATE usuario SET nome='gravou' WHERE id=1;\nSELECT senha_hash FROM usuario;\n\nSELECT\n  nao_existe\nFROM usuario;", completo: true);
        Assert.Equal(1, g.LinhasAfetadas);
        Assert.Equal("HASH-SECRETO", g.Resultados[1].Celulas![0][0]);
        Assert.Equal(5, g.Erro!.Linha);
        Assert.Equal("gravou", await Valor<string>("SELECT nome FROM usuario WHERE id=1"));
    }

    [DeliveryDatabaseFact]
    public async Task LimiteDeTempoCancela()
    {
        var r = await Rodar("SELECT pg_sleep(10);", segundos: 1);
        Assert.Equal("TEMPO_ESGOTADO", r.Erro!.Codigo);
    }

    private static (JsonElement Raiz, string Assinatura, string Corpo) Mensagem(string de, string texto, string segredo = Segredo, string numero = Zippy)
    {
        var corpo = JsonSerializer.Serialize(new { entry = new[] { new { changes = new[] { new { value = new {
            metadata = new { phone_number_id = numero },
            messages = new[] { new { from = de, id = "wamid." + Guid.NewGuid().ToString("N"), type = "text", text = new { body = texto } } } } } } } } });
        var assinatura = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), Encoding.UTF8.GetBytes(corpo))).ToLowerInvariant();
        return (JsonDocument.Parse(corpo).RootElement.Clone(), assinatura, corpo);
    }

    private async Task Receber(string de, string texto, string segredo = Segredo, string numero = Zippy)
    {
        using var scope = _servicos.CreateScope();
        var m = Mensagem(de, texto, segredo, numero);
        await scope.ServiceProvider.GetRequiredService<ConsoleSqlConfirmacao>().ProcessarAsync(m.Raiz, m.Assinatura, m.Corpo, CancellationToken.None);
    }

    [DeliveryDatabaseFact]
    public async Task NumeroAutorizacaoETroca()
    {
        using var scope = _servicos.CreateScope();
        var s = scope.ServiceProvider.GetRequiredService<ConsoleSqlSeguranca>();
        var ct = CancellationToken.None;

        await Assert.ThrowsAsync<ConsoleSqlException>(() => s.AutorizarAsync(1, ct));
        await Assert.ThrowsAsync<ConsoleSqlException>(() => s.CadastrarAsync(1, "errada", Dono, ct));
        var cadastro = await s.CadastrarAsync(1, Chave, "34 99999-0000", ct);
        Assert.NotNull(cadastro.CodigoRecuperacao);
        Assert.Contains("wa.me/553430000000", cadastro.Link);

        // outro número, assinatura errada ou outro canal não confirmam
        await Receber("5511988887777", cadastro.Mensagem);
        await Receber("553499990000", cadastro.Mensagem, segredo: "outro-segredo");
        await Receber("553499990000", cadastro.Mensagem, numero: "999");
        Assert.Equal("pendente", await s.SituacaoDoDesafioAsync(1, cadastro.Id, cadastro.Token, ct));
        await Receber("553499990000", cadastro.Mensagem);
        Assert.Equal("confirmado", await s.SituacaoDoDesafioAsync(1, cadastro.Id, cadastro.Token, ct));
        Assert.True((await s.NumeroAsync(ct))!.Integro);

        // autorização: como ele acabou de mandar mensagem, a Zippy escreve para ele
        var pedido = await s.AutorizarAsync(1, ct);
        Assert.True(pedido.EnviadoAoSeuNumero);
        Assert.Null(await s.AutorizadoAteAsync(1, pedido.Token, ct));
        await Receber("553499990000", pedido.Codigo);
        var ate = await s.AutorizadoAteAsync(1, pedido.Token, ct);
        Assert.InRange((ate!.Value - DateTime.UtcNow).TotalMinutes, 118, 120.1);
        Assert.Null(await s.AutorizadoAteAsync(1, "outro-navegador", ct));
        s.Agora = () => DateTime.UtcNow.AddHours(2.01);
        Assert.Null(await s.AutorizadoAteAsync(1, pedido.Token, ct));
        s.Agora = () => DateTime.UtcNow;

        // mexer direto no banco não libera nada
        await Assert.ThrowsAsync<PostgresException>(() => Valor<int>("UPDATE console_sql_telefone SET telefone = '+5511900000000' RETURNING 1"));
        await Assert.ThrowsAsync<PostgresException>(() => Valor<int>("DELETE FROM console_sql_telefone RETURNING 1"));
        await Assert.ThrowsAsync<PostgresException>(() => Valor<int>("TRUNCATE console_sql_telefone"));
        await Valor<object>("INSERT INTO console_sql_autorizacao VALUES (gen_random_uuid(), 1, 'x', 1, now(), now() + interval '1 hour', NULL, 'falsa')");
        Assert.Null(await s.AutorizadoAteAsync(1, "x", ct));

        // trocar: sem código nem autorização não; com o código de recuperação sim, e o antigo morre
        await Assert.ThrowsAsync<ConsoleSqlException>(() => s.TrocarAsync(1, null, null, "11 98888-7777", ct));
        var troca = await s.TrocarAsync(1, cadastro.CodigoRecuperacao!.ToLowerInvariant(), null, "11 98888-7777", ct);
        await Receber("5511988887777", troca.Mensagem);
        Assert.Equal("+5511988887777", (await s.NumeroAsync(ct))!.Telefone);
        Assert.Null(await s.AutorizadoAteAsync(1, pedido.Token, ct));
        await Assert.ThrowsAsync<ConsoleSqlException>(() => s.TrocarAsync(1, cadastro.CodigoRecuperacao, null, Dono, ct));

        // com os gatilhos desligados por fora, a assinatura ainda denuncia
        await Valor<object>("ALTER TABLE console_sql_telefone DISABLE TRIGGER ALL; UPDATE console_sql_telefone SET telefone = '+5534999990000'");
        Assert.False((await s.NumeroAsync(ct))!.Integro);
        var erro = await Assert.ThrowsAsync<ConsoleSqlException>(() => s.AutorizarAsync(1, ct));
        Assert.Equal("NUMERO_ADULTERADO", erro.Codigo);
    }

    [DeliveryDatabaseFact]
    public async Task HistoricoNaoSeApagaEEsquemaDescreve()
    {
        using var scope = _servicos.CreateScope();
        var h = scope.ServiceProvider.GetRequiredService<ConsoleSqlHistorico>();
        var id = Guid.NewGuid();
        await h.IniciarAsync(id, 1, "Dono", "leitura", "SELECT 1", CancellationToken.None);
        await h.ConcluirAsync(id, "ok", 3, 1, null);
        Assert.Equal("ok", (await h.ListarAsync(CancellationToken.None))[0].Estado);
        await Assert.ThrowsAsync<PostgresException>(() => Valor<int>("DELETE FROM console_sql_execucao RETURNING 1"));
        await Assert.ThrowsAsync<PostgresException>(() => Valor<int>("UPDATE console_sql_execucao SET script='' RETURNING 1"));

        var e = scope.ServiceProvider.GetRequiredService<EsquemaSql>();
        Assert.Contains(await e.TabelasAsync(CancellationToken.None), t => t.Nome == "estabelecimentos" && t.Colunas == 3);
        var d = (await e.TabelaAsync("public", "estabelecimentos", CancellationToken.None))!;
        Assert.Equal("empresas", d.Referencia.Single().TabelaDestino);
        Assert.Equal("integracao", d.ReferenciadaPor.Single().Tabela);
        Assert.True(d.Colunas.Single(c => c.Nome == "id").Pk);
        Assert.NotEmpty(d.Indices);
        var u = (await e.TabelaAsync("public", "console_sql_execucao", CancellationToken.None))!;
        Assert.Equal(2, u.Gatilhos.Count);
    }
}
