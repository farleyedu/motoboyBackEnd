using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace APIBack.TestesNavegador;

/// <summary>Tabela teste_resultado (Migrations/Delivery/20261228_01_testes_resultados.sql).</summary>
public sealed class TesteResultadoStore(NpgsqlDataSource source)
{
    private const string Colunas = """
modulo AS Modulo, caminho AS Caminho, situacao AS Situacao, quando AS Quando, versao AS Versao, loja AS Loja, passos::text AS PassosJson,
defeito AS Defeito, observacao AS Observacao, ok_do_dono_em AS OkDoDonoEm, ok_do_dono_por AS OkDoDonoPor, origem AS Origem,
atualizado_em AS AtualizadoEm, atualizado_por AS AtualizadoPor
""";

    private sealed class Linha
    {
        public string Modulo { get; set; } = "";
        public string Caminho { get; set; } = "";
        public string Situacao { get; set; } = "";
        public DateTime? Quando { get; set; }
        public string? Versao { get; set; }
        public string? Loja { get; set; }
        public string PassosJson { get; set; } = "[]";
        public string? Defeito { get; set; }
        public string? Observacao { get; set; }
        public DateTime? OkDoDonoEm { get; set; }
        public int? OkDoDonoPor { get; set; }
        public string Origem { get; set; } = "dono";
        public DateTime AtualizadoEm { get; set; }
        public int? AtualizadoPor { get; set; }

        public TesteResultadoDto Dto()
        {
            using var doc = JsonDocument.Parse(string.IsNullOrEmpty(PassosJson) ? "[]" : PassosJson);
            return new()
            {
                Modulo = Modulo, Caminho = Caminho, Situacao = Situacao, Quando = Utc(Quando), Versao = Versao, Loja = Loja,
                Passos = doc.RootElement.Clone(), Defeito = Defeito, Observacao = Observacao, OkDoDonoEm = Utc(OkDoDonoEm),
                OkDoDonoPor = OkDoDonoPor, Origem = Origem, AtualizadoEm = Utc(AtualizadoEm)!.Value, AtualizadoPor = AtualizadoPor,
            };
        }
    }

    private static DateTimeOffset? Utc(DateTime? valor) => valor is { } v ? new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)) : null;

    public async Task<IReadOnlyList<TesteResultadoDto>> ListarAsync(string? modulo, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        var linhas = await connection.QueryAsync<Linha>(new CommandDefinition(
            $"SELECT {Colunas} FROM teste_resultado WHERE (@Modulo::text IS NULL OR modulo = @Modulo) ORDER BY modulo, caminho",
            new { Modulo = modulo }, cancellationToken: ct));
        return linhas.Select(l => l.Dto()).ToList();
    }

    public async Task<IReadOnlyList<TesteResultadoDto>> SalvarAsync(string modulo, IReadOnlyDictionary<string, SalvarTesteResultadoRequest> caminhos, int? usuario, CancellationToken ct)
    {
        // Valida tudo antes de gravar qualquer coisa: o lote entra inteiro ou não entra.
        var validos = caminhos.Select(par =>
        {
            TesteResultadoRegras.ValidarIds(modulo, par.Key);
            return (Caminho: par.Key, Req: par.Value, Passos: TesteResultadoRegras.Validar(par.Value));
        }).ToList();

        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        var salvos = new List<TesteResultadoDto>();
        foreach (var (caminho, req, passos) in validos)
        {
            var antes = await TravarAsync(connection, tx, modulo, caminho, ct);
            salvos.Add((await GravarAsync(connection, tx, modulo, caminho, req, passos, antes, usuario, ct)).Dto());
        }
        await tx.CommitAsync(ct);
        return salvos;
    }

    /// <summary>
    /// Recado sem login (POST api/testes/recado): grava o que <see cref="TesteRecadoRegras.Decidir"/> deixa. Caminho com
    /// o ok do dono fica como está e volta como recusado; os outros entram juntos, numa transação.
    /// </summary>
    public async Task<(List<string> Gravados, List<TesteRecadoRecusa> Recusados)> GravarRecadoAsync(IReadOnlyList<TesteRecadoItem> itens, CancellationToken ct)
    {
        var gravados = new List<string>();
        var recusados = new List<TesteRecadoRecusa>();
        if (itens.Count == 0) return (gravados, recusados);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        foreach (var item in itens)
        {
            var antes = await TravarAsync(connection, tx, item.Modulo, item.Caminho, ct);
            var (req, recusa) = TesteRecadoRegras.Decidir(item, Utc(antes?.OkDoDonoEm), antes?.Observacao, DateTimeOffset.UtcNow);
            if (recusa is not null) { recusados.Add(recusa); continue; }
            await GravarAsync(connection, tx, item.Modulo, item.Caminho, req!, item.Passos, antes, null, ct);
            gravados.Add($"{item.Modulo}/{item.Caminho}");
        }
        await tx.CommitAsync(ct);
        return (gravados, recusados);
    }

    private static Task<Linha?> TravarAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string modulo, string caminho, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition(
            $"SELECT {Colunas} FROM teste_resultado WHERE modulo = @Modulo AND caminho = @Caminho FOR UPDATE",
            new { Modulo = modulo, Caminho = caminho }, tx, cancellationToken: ct));

    /// <summary>Campo nulo mantém o que já estava (<paramref name="antes"/>); o ok só fica se o teste visto continua o mesmo.</summary>
    private static Task<Linha> GravarAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string modulo, string caminho,
        SalvarTesteResultadoRequest req, string? passos, Linha? antes, int? usuario, CancellationToken ct)
    {
        var (manterVersao, versao) = TesteResultadoRegras.Texto(req.Versao);
        var (manterLoja, loja) = TesteResultadoRegras.Texto(req.Loja);
        var (manterDefeito, defeito) = TesteResultadoRegras.Texto(req.Defeito);
        var (manterObs, observacao) = TesteResultadoRegras.Texto(req.Observacao);
        var versaoNova = manterVersao ? antes?.Versao : versao;
        var manterOk = antes is not null && antes.OkDoDonoEm is not null && TesteResultadoRegras.MantemOk(antes.Situacao, antes.Versao, req.Situacao!, versaoNova);

        return connection.QuerySingleAsync<Linha>(new CommandDefinition($"""
INSERT INTO teste_resultado AS t (modulo, caminho, situacao, quando, versao, loja, passos, defeito, observacao, ok_do_dono_em, ok_do_dono_por, origem, atualizado_em, atualizado_por)
VALUES (@Modulo, @Caminho, @Situacao, @Quando, @Versao, @Loja, CAST(@Passos AS jsonb), @Defeito, @Observacao, @OkEm, @OkPor, @Origem, NOW(), @Usuario)
ON CONFLICT (modulo, caminho) DO UPDATE SET
    situacao = EXCLUDED.situacao, quando = EXCLUDED.quando, versao = EXCLUDED.versao, loja = EXCLUDED.loja, passos = EXCLUDED.passos,
    defeito = EXCLUDED.defeito, observacao = EXCLUDED.observacao, ok_do_dono_em = EXCLUDED.ok_do_dono_em, ok_do_dono_por = EXCLUDED.ok_do_dono_por,
    origem = EXCLUDED.origem, atualizado_em = NOW(), atualizado_por = EXCLUDED.atualizado_por
RETURNING {Colunas}
""", new
        {
            Modulo = modulo,
            Caminho = caminho,
            req.Situacao,
            Quando = (req.Quando ?? Utc(antes?.Quando))?.UtcDateTime,
            Versao = versaoNova,
            Loja = manterLoja ? antes?.Loja : loja,
            Passos = passos ?? antes?.PassosJson ?? "[]",
            Defeito = manterDefeito ? antes?.Defeito : defeito,
            Observacao = manterObs ? antes?.Observacao : observacao,
            OkEm = manterOk ? antes!.OkDoDonoEm : null,
            OkPor = manterOk ? antes!.OkDoDonoPor : null,
            Origem = req.Origem ?? "dono",
            Usuario = usuario,
        }, tx, cancellationToken: ct));
    }

    public async Task<TesteResultadoDto> DarOkAsync(string modulo, string caminho, bool ok, int? usuario, CancellationToken ct)
    {
        TesteResultadoRegras.ValidarIds(modulo, caminho);
        await using var connection = await source.OpenConnectionAsync(ct);
        var linha = await connection.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition($"""
UPDATE teste_resultado SET ok_do_dono_em = CASE WHEN @Ok THEN NOW() END, ok_do_dono_por = CASE WHEN @Ok THEN @Usuario END,
       atualizado_em = NOW(), atualizado_por = @Usuario
 WHERE modulo = @Modulo AND caminho = @Caminho AND (NOT @Ok OR situacao = 'passou')
RETURNING {Colunas}
""", new { Modulo = modulo, Caminho = caminho, Ok = ok, Usuario = usuario }, cancellationToken: ct));
        return linha?.Dto() ?? throw new TesteResultadoException(ok ? "Só dá para dar ok num caminho que passou." : "Caminho sem resultado.", 409);
    }

    /// <summary>Volta o caminho para "falta testar".</summary>
    public async Task<bool> ApagarAsync(string modulo, string caminho, CancellationToken ct)
    {
        TesteResultadoRegras.ValidarIds(modulo, caminho);
        await using var connection = await source.OpenConnectionAsync(ct);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM teste_resultado WHERE modulo = @Modulo AND caminho = @Caminho",
            new { Modulo = modulo, Caminho = caminho }, cancellationToken: ct)) > 0;
    }

    /// <summary>Baterias que já acabaram, da mais antiga para a mais nova (sem a cópia dos resultados).</summary>
    public async Task<IReadOnlyList<TesteBateriaDto>> ListarBateriasAsync(string? modulo, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        var linhas = await connection.QueryAsync<BateriaLinha>(new CommandDefinition(
            $"SELECT {ColunasBateria} FROM teste_bateria WHERE (@Modulo::text IS NULL OR modulo = @Modulo) ORDER BY modulo, numero",
            new { Modulo = modulo }, cancellationToken: ct));
        return linhas.Select(l => l.Dto()).ToList();
    }

    /// <summary>
    /// Encerra a bateria atual do módulo (só se todos os caminhos passaram), guarda uma cópia dos resultados dela e volta o
    /// módulo para "falta testar". O histórico fica; o ok do dono vai junto na cópia.
    /// </summary>
    public async Task<TesteBateriaDto> NovaBateriaAsync(string modulo, int totalDoPlano, int? usuario, CancellationToken ct)
    {
        if (!TesteResultadoRegras.IdValido(modulo)) throw new TesteResultadoException("Módulo inválido.");
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        // Dois cliques ao mesmo tempo: o segundo espera o primeiro e então vê o módulo vazio (e é recusado).
        await connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(hashtextextended(@Chave, 0))", new { Chave = $"teste_bateria:{modulo}" }, tx, cancellationToken: ct));
        var vivos = (await connection.QueryAsync<Linha>(new CommandDefinition(
            $"SELECT {Colunas} FROM teste_resultado WHERE modulo = @Modulo ORDER BY caminho FOR UPDATE",
            new { Modulo = modulo }, tx, cancellationToken: ct))).ToList();
        var motivo = TesteBateriaRegras.MotivoDeRecusa(totalDoPlano, vivos.Select(v => v.Situacao).ToList());
        if (motivo is not null) throw new TesteResultadoException(motivo, 409);

        var copia = JsonSerializer.Serialize(vivos.Select(v => v.Dto()).ToList(), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        var salva = await connection.QuerySingleAsync<BateriaLinha>(new CommandDefinition($"""
INSERT INTO teste_bateria (modulo, numero, iniciada_em, encerrada_em, encerrada_por, total, com_ok, resultados)
SELECT CAST(@Modulo AS text), COALESCE(MAX(numero), 0) + 1, MAX(encerrada_em), NOW(), CAST(@Usuario AS integer), CAST(@Total AS integer), CAST(@ComOk AS integer), CAST(@Resultados AS jsonb)
  FROM teste_bateria WHERE modulo = @Modulo
RETURNING {ColunasBateria}
""", new { Modulo = modulo, Usuario = usuario, Total = vivos.Count, ComOk = vivos.Count(v => v.OkDoDonoEm is not null), Resultados = copia }, tx, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM teste_resultado WHERE modulo = @Modulo", new { Modulo = modulo }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return salva.Dto();
    }

    private const string ColunasBateria = "modulo AS Modulo, numero AS Numero, iniciada_em AS IniciadaEm, encerrada_em AS EncerradaEm, total AS Total, com_ok AS ComOk";

    private sealed class BateriaLinha
    {
        public string Modulo { get; set; } = "";
        public int Numero { get; set; }
        public DateTime? IniciadaEm { get; set; }
        public DateTime EncerradaEm { get; set; }
        public int Total { get; set; }
        public int ComOk { get; set; }
        public TesteBateriaDto Dto() => new() { Modulo = Modulo, Numero = Numero, IniciadaEm = Utc(IniciadaEm), EncerradaEm = Utc(EncerradaEm)!.Value, Total = Total, ComOk = ComOk };
    }
}
