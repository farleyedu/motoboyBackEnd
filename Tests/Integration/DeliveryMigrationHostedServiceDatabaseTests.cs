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
    [DeliveryDatabaseFact]
    public async Task PulaAsAplicadasEAsRegistradasPorOutroArquivoNoMesmoBoot()
    {
        var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
        if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
        var admin = options.ConnectionString;
        var database = "migracoes_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("migracoes").FullName;
        await using (var cx = new NpgsqlConnection(admin)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE DATABASE {database}"); }
        try
        {
            void Arquivo(string nome, string sql) => File.WriteAllText(Path.Combine(folder, nome + ".sql"), sql);
            // 01 cria a tabela de versoes e ja marca a 02; a 03 se marca sozinha; a 04 falha e fica pendente.
            Arquivo("01", "CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY); CREATE TABLE rodou (nome text);" +
                          "INSERT INTO delivery_tracking_schema_versions VALUES ('01'), ('02');");
            Arquivo("02", "INSERT INTO rodou VALUES ('02');");
            Arquivo("03", "INSERT INTO rodou VALUES ('03'); INSERT INTO delivery_tracking_schema_versions VALUES ('03');");
            Arquivo("04", "INSERT INTO rodou VALUES ('04'); SELECT 1/0;");
            Arquivo("05", "INSERT INTO rodou VALUES ('05'); INSERT INTO delivery_tracking_schema_versions VALUES ('05');");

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

            await service.StartAsync(CancellationToken.None);
            await service.StartAsync(CancellationToken.None);

            await using var cx = await source.OpenConnectionAsync();
            Assert.Equal(new[] { "03", "05" }, (await cx.QueryAsync<string>("SELECT nome FROM rodou ORDER BY nome")).ToArray());
        }
        finally
        {
            await using var cx = new NpgsqlConnection(admin); await cx.OpenAsync();
            await cx.ExecuteAsync($"DROP DATABASE {database} WITH (FORCE)");
            Directory.Delete(folder, true);
        }
    }
}
