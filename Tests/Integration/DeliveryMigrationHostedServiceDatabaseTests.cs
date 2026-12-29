using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Options;
using APIBack.Services;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Boot: o que ja foi aplicado nao roda de novo, inclusive versao registrada por outro arquivo no mesmo boot.</summary>
public sealed class DeliveryMigrationHostedServiceDatabaseTests
{
    private const string Versoes = "CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY, applied_at_utc timestamptz NOT NULL DEFAULT now());";

    [DeliveryDatabaseFact]
    public Task PulaAsAplicadasEAsRegistradasPorOutroArquivoNoMesmoBoot() => ComBancoNovo(async (folder, source, boot) =>
    {
        // 01 cria a tabela de versoes e ja marca a 02; a 03 se marca sozinha; a 04 falha e fica pendente.
        Arquivo(folder, "01", Versoes + "CREATE TABLE rodou (nome text);" +
                              "INSERT INTO delivery_tracking_schema_versions VALUES ('01'), ('02');");
        Arquivo(folder, "02", "INSERT INTO rodou VALUES ('02');");
        Arquivo(folder, "03", "INSERT INTO rodou VALUES ('03'); INSERT INTO delivery_tracking_schema_versions VALUES ('03');");
        Arquivo(folder, "04", "INSERT INTO rodou VALUES ('04'); SELECT 1/0;");
        Arquivo(folder, "05", "INSERT INTO rodou VALUES ('05'); INSERT INTO delivery_tracking_schema_versions VALUES ('05');");

        await boot();
        await boot();

        await using var cx = await source.OpenConnectionAsync();
        Assert.Equal(new[] { "03", "05" }, (await cx.QueryAsync<string>("SELECT nome FROM rodou ORDER BY nome")).ToArray());
    });

    [DeliveryDatabaseFact]
    public Task RegistraQuemNaoSeRegistraERespeitaCondicionalEFalha() => ComBancoNovo(async (folder, source, boot) =>
    {
        Arquivo(folder, "01", Versoes + "CREATE TABLE rodou (nome text); CREATE TABLE liberado (sim int);");
        Arquivo(folder, "02", "INSERT INTO rodou VALUES ('02');");
        // Condicional: so se registra quando a condicao e atendida (o servico nao pode registrar por ela).
        Arquivo(folder, "03", "INSERT INTO rodou VALUES ('03'); insert into public.delivery_tracking_schema_versions (version) " +
                              "SELECT '03' WHERE EXISTS (SELECT 1 FROM liberado);");
        Arquivo(folder, "04", "SELECT 1/0;");

        await boot();
        await boot();

        await using var cx = await source.OpenConnectionAsync();
        Assert.Equal(new[] { "02", "03", "03" }, (await cx.QueryAsync<string>("SELECT nome FROM rodou ORDER BY nome")).ToArray());
        Assert.Equal(new[] { "01", "02" }, await Registradas(cx));

        await cx.ExecuteAsync("INSERT INTO liberado VALUES (1)");
        await boot();
        Assert.Equal(new[] { "01", "02", "03" }, await Registradas(cx));
    });

    [DeliveryDatabaseFact]
    public Task AtualizacoesDoCaixaSobemDuasVezesSemRejeitarContaExistente() => ComBancoNovo(async (folder, source, boot) =>
    {
        var reais = CopiarAtualizacoesDoCaixa(folder);
        Arquivo(folder, "00_apoio", Versoes + Apoio +
                                    "INSERT INTO gestao_contas VALUES ('maquininha_pendente');");

        await boot();
        await boot();

        await using var cx = await source.OpenConnectionAsync();
        Assert.Equal(new[] { "00_apoio" }.Concat(reais).ToArray(), await Registradas(cx));
    });

    [DeliveryDatabaseFact]
    public Task ExpedienteFicaPendenteEnquantoHouverDoisCaixasAbertos() => ComBancoNovo(async (folder, source, boot) =>
    {
        var reais = CopiarAtualizacoesDoCaixa(folder);
        Arquivo(folder, "00_apoio", Versoes + Apoio +
                                    "INSERT INTO gestao_caixa_dias VALUES ('11111111-1111-1111-1111-111111111111', '2026-01-01', NULL)," +
                                    " ('11111111-1111-1111-1111-111111111111', '2026-01-02', NULL);");

        await boot();

        await using var cx = await source.OpenConnectionAsync();
        Assert.DoesNotContain(reais[2], await Registradas(cx));

        await cx.ExecuteAsync("UPDATE gestao_caixa_dias SET fechado_em = now() WHERE dia = '2026-01-01'");
        await boot();
        Assert.Contains(reais[2], await Registradas(cx));
    });

    private const string Apoio =
        "CREATE TABLE usuario (id int PRIMARY KEY);" +
        "CREATE TABLE pedido (id int PRIMARY KEY, id_estabelecimento uuid);" +
        "CREATE TABLE gestao_contas (subtipo text);" +
        "CREATE TABLE gestao_caixa_dias (estabelecimento_id uuid NOT NULL, dia date NOT NULL, fechado_em timestamptz, PRIMARY KEY (estabelecimento_id, dia));";

    private static string[] CopiarAtualizacoesDoCaixa(string folder)
    {
        var nomes = new[] { "20261121_01_gestao_caixa_acertos", "20261130_01_gestao_adiantamentos", "20261224_01_expediente_caixa_atrasado" };
        foreach (var nome in nomes)
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", nome + ".sql"), Path.Combine(folder, nome + ".sql"));
        return nomes;
    }

    private static void Arquivo(string folder, string nome, string sql) => File.WriteAllText(Path.Combine(folder, nome + ".sql"), sql);

    private static async Task<string[]> Registradas(NpgsqlConnection cx) =>
        (await cx.QueryAsync<string>("SELECT version FROM delivery_tracking_schema_versions ORDER BY version COLLATE \"C\"")).ToArray();

    private static async Task ComBancoNovo(Func<string, NpgsqlDataSource, Func<Task>, Task> teste)
    {
        var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
        if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
        var admin = options.ConnectionString;
        var database = "migracoes_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("migracoes").FullName;
        await using (var cx = new NpgsqlConnection(admin)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE DATABASE {database}"); }
        try
        {
            options.Database = database;
            options.Pooling = false;
            await using var source = NpgsqlDataSource.Create(options.ConnectionString);
            var environment = Mock.Of<IHostEnvironment>(e => e.ContentRootPath == folder);
            var service = new DeliveryMigrationHostedService(source, environment,
                Microsoft.Extensions.Options.Options.Create(new DeliveryTrackingOptions
                {
                    ApplyMigrationsOnStartup = true, MigrationsPath = ".", AdditionalMigrationsPaths = Array.Empty<string>()
                }),
                NullLogger<DeliveryMigrationHostedService>.Instance);

            await teste(folder, source, () => service.StartAsync(CancellationToken.None));
        }
        finally
        {
            await using var cx = new NpgsqlConnection(admin); await cx.OpenAsync();
            await cx.ExecuteAsync($"DROP DATABASE {database} WITH (FORCE)");
            Directory.Delete(folder, true);
        }
    }
}
