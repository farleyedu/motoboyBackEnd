using APIBack.Automation.Infra;
using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

public sealed class AgentesDatabaseTests
{
    private static readonly Guid LojaA = Guid.NewGuid(), LojaB = Guid.NewGuid(), Empresa1 = Guid.NewGuid(), Empresa2 = Guid.NewGuid();
    private const int GerenteA = 1, GerenteB = 2, Dono1 = 3, Desligado = 4, Zippy = 5, Excluido = 6;

    [DeliveryDatabaseFact]
    public Task MigracaoPermiteAgenteSemTelegramEPreservaAgenteExistente() => Com(async (repo, cx) =>
    {
        // Reproduz a restricao de Telegram observada em producao e cobre tambem
        // bancos legados que exigem uma funcao especializada.
        await cx.ExecuteAsync(@"ALTER TABLE agentes ALTER COLUMN telegramchatid SET NOT NULL,
            ALTER COLUMN funcao SET NOT NULL;
            INSERT INTO agentes (usuarioid, funcao, telegramchatid) VALUES (3, 'Suporte', '123456');");
        var suporte = await repo.ObterAgenteSuporteAsync();
        Assert.NotNull(suporte);
        var erro = await Assert.ThrowsAsync<PostgresException>(() => repo.GarantirAgenteAsync(GerenteA));
        Assert.Equal("23502", erro.SqlState);

        var subir = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery",
            "20261221_01_agentes_integracoes_opcionais.sql"));
        await cx.ExecuteAsync(subir);
        await cx.ExecuteAsync(subir);
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>(
            "SELECT COUNT(*)::int FROM delivery_tracking_schema_versions WHERE version = '20261221_01_agentes_integracoes_opcionais'"));
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>(@"SELECT COUNT(*)::int FROM pg_attribute
            WHERE attrelid = 'agentes'::regclass AND attname IN ('telegramchatid', 'funcao') AND attnotnull"));

        var agentes = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => repo.GarantirAgenteAsync(GerenteA)));
        Assert.All(agentes, a => { Assert.NotNull(a); Assert.Null(a!.TelegramChatId); });
        var agente = agentes[0]!;
        Assert.Single(agentes.Select(a => a!.Id).Distinct());
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM agentes WHERE usuarioid = 1"));
        Assert.Null(await repo.ObterTelegramChatIdPorAgenteIdAsync(agente.Id));
        Assert.NotNull(await repo.ObterAgenteDaLojaAsync(agente.Id, LojaA));
        Assert.Null(await repo.ObterAgenteDaLojaAsync(agente.Id, LojaB));
        Assert.Contains(await repo.ListarAgentesDaLojaAsync(LojaA, GerenteA), a => a.Id == agente.Id);
        Assert.DoesNotContain(await repo.ListarAgentesDaLojaAsync(LojaB, GerenteB), a => a.Id == agente.Id);

        Assert.Equal(suporte!.Id, (await repo.GarantirAgenteAsync(Dono1))!.Id);
        Assert.Equal<long?>(123456L, await repo.ObterTelegramChatIdPorAgenteIdAsync(suporte.Id));
        Assert.Equal(suporte.Id, (await repo.ObterAgenteSuporteAsync())!.Id);
    });

    [DeliveryDatabaseFact]
    public Task DezCliquesJuntosCriamUmSoAgente() => Com(async (repo, cx) =>
    {
        var agentes = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => repo.GarantirAgenteAsync(GerenteA)));
        Assert.Single(agentes.Select(a => a!.Id).Distinct());
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM agentes WHERE usuarioid = 1"));
        Assert.Null(await repo.GarantirAgenteAsync(999));
    });

    [DeliveryDatabaseFact]
    public Task ListaEConsultaFicamPresasALoja() => Com(async (repo, cx) =>
    {
        var ids = new Dictionary<int, int>();
        foreach (var u in new[] { GerenteA, GerenteB, Dono1, Desligado, Zippy, Excluido })
        {
            await cx.ExecuteAsync("INSERT INTO agentes (usuarioid) VALUES (@u)", new { u });
            ids[u] = (await repo.GarantirAgenteAsync(u))!.Id;
        }

        Assert.Equal(new int?[] { GerenteA, Dono1 }, (await repo.ListarAgentesDaLojaAsync(LojaA, null)).Select(a => a.UsuarioId).OrderBy(x => x));
        Assert.Equal(new int?[] { GerenteB }, (await repo.ListarAgentesDaLojaAsync(LojaB, null)).Select(a => a.UsuarioId));
        Assert.Equal(new int?[] { GerenteB, Zippy }, (await repo.ListarAgentesDaLojaAsync(LojaB, Zippy)).Select(a => a.UsuarioId).OrderBy(x => x));

        Assert.NotNull(await repo.ObterAgenteDaLojaAsync(ids[Dono1], LojaA));
        Assert.Null(await repo.ObterAgenteDaLojaAsync(ids[GerenteA], LojaB));
        Assert.Null(await repo.ObterAgenteDaLojaAsync(ids[Desligado], LojaA));
        Assert.Null(await repo.ObterAgenteDaLojaAsync(ids[Excluido], LojaA));
    });

    [DeliveryDatabaseFact]
    public Task MigracaoEsperaALimpezaQuandoHaRepetidos() => Com(async (repo, cx) =>
    {
        var pasta = Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery");
        var subir = await File.ReadAllTextAsync(Path.Combine(pasta, "20261220_01_agentes_um_por_usuario.sql"));
        await cx.ExecuteAsync("INSERT INTO agentes (usuarioid) VALUES (1), (1), (NULL), (NULL)");
        await cx.ExecuteAsync(subir);
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM delivery_tracking_schema_versions"));

        await cx.ExecuteAsync("DELETE FROM agentes WHERE id = 2");
        await cx.ExecuteAsync(subir);
        await cx.ExecuteAsync(subir);
        var verificacao = await cx.QueryAsync<(string Item, bool Ok)>(await File.ReadAllTextAsync(Path.Combine(pasta, "20261220_02_agentes_um_por_usuario_verify.sql")));
        Assert.All(verificacao, v => Assert.True(v.Ok, v.Item));
        await Assert.ThrowsAsync<PostgresException>(() => cx.ExecuteAsync("INSERT INTO agentes (usuarioid) VALUES (1)"));
        Assert.Equal(1, (await repo.GarantirAgenteAsync(GerenteA))!.Id);

        await cx.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(pasta, "rollback", "20261220_01_agentes_um_por_usuario.down.sql")));
        Assert.Null(await cx.ExecuteScalarAsync<string?>("SELECT to_regclass('ux_agentes_usuarioid')::text"));
        await cx.ExecuteAsync("DROP TABLE agentes");
        await cx.ExecuteAsync(subir); // banco sem a tabela: nao falha
    });

    private static async Task Com(Func<SqlAgenteRepository, NpgsqlConnection, Task> teste)
    {
        var baseOptions = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")!);
        if (baseOptions.Host != "127.0.0.1" && baseOptions.Host != "localhost") throw new InvalidOperationException("Use apenas PostgreSQL local para estes testes.");
        var schema = "agentes_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(baseOptions.ConnectionString);
        await admin.OpenAsync();
        await admin.ExecuteAsync($"CREATE SCHEMA {schema}");
        var conexao = new NpgsqlConnectionStringBuilder(baseOptions.ConnectionString) { SearchPath = schema }.ConnectionString;
        try
        {
            await using var cx = new NpgsqlConnection(conexao);
            await cx.OpenAsync();
            await cx.ExecuteAsync(@"
CREATE TYPE agente_funcao_enum AS ENUM ('Suporte');
CREATE TABLE usuario (id int PRIMARY KEY, nome text, deleted_at timestamptz);
CREATE TABLE agentes (id serial PRIMARY KEY, usuarioid int, funcao agente_funcao_enum, telegramchatid text);
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, id_empresa uuid);
CREATE TABLE usuario_estabelecimentos (id_usuario int, id_estabelecimento uuid, tipo_acesso text, status text, ativo boolean);
CREATE TABLE usuario_empresas (id_usuario int, id_empresa uuid, tipo_acesso text, status text, ativo boolean);
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
INSERT INTO usuario (id, nome) VALUES (1,'GerenteA'),(2,'GerenteB'),(3,'Dono1'),(4,'Desligado'),(5,'Zippy'),(6,'Excluido');
UPDATE usuario SET deleted_at = NOW() WHERE id = 6;
INSERT INTO estabelecimentos VALUES (@LojaA, @Empresa1), (@LojaB, @Empresa2);
INSERT INTO usuario_estabelecimentos VALUES (1, @LojaA, 'gerente_estabelecimento', 'ativo', TRUE), (2, @LojaB, 'gerente_estabelecimento', 'ativo', TRUE),
  (4, @LojaA, 'atendente', 'ativo', FALSE), (6, @LojaA, 'atendente', 'ativo', TRUE);
INSERT INTO usuario_empresas VALUES (3, @Empresa1, 'dono', 'ativo', TRUE), (2, @Empresa1, 'colaborador', 'ativo', TRUE);",
                new { LojaA, LojaB, Empresa1, Empresa2 });
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = conexao }).Build();
            await teste(new SqlAgenteRepository(config), cx);
        }
        finally
        {
            await admin.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }
}
