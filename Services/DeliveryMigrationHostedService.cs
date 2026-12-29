using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Options;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.Services
{
    public sealed class DeliveryMigrationHostedService : IHostedService
    {
        private const long MigrationAdvisoryLock = 75442200;
        private static readonly Regex SelfRegistration = new(
            @"INSERT\s+INTO\s+(public\.)?delivery_tracking_schema_versions\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly NpgsqlDataSource _dataSource;
        private readonly IHostEnvironment _environment;
        private readonly DeliveryTrackingOptions _options;
        private readonly ILogger<DeliveryMigrationHostedService> _logger;

        public DeliveryMigrationHostedService(
            NpgsqlDataSource dataSource,
            IHostEnvironment environment,
            IOptions<DeliveryTrackingOptions> options,
            ILogger<DeliveryMigrationHostedService> logger)
        {
            _dataSource = dataSource;
            _environment = environment;
            _options = options.Value;
            _logger = logger;
        }

        /// <summary>
        /// Falha de migration do delivery NAO derruba a API: antes, uma migration com erro
        /// (ex.: min(uuid) no PG &lt; 17) impedia o boot e tirava do ar WhatsApp, reservas e
        /// todos os outros modulos. Agora o erro e registrado como critico, a transacao do
        /// arquivo e desfeita explicitamente (ROLLBACK) e o restante dos arquivos pendentes
        /// continua sendo aplicado no mesmo boot -- um arquivo com bug nao trava os que vem
        /// depois dele. O arquivo que falhou fica pendente e e retentado no proximo boot.
        /// </summary>
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                await ApplyMigrationsAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex,
                    "Migrations do delivery falharam. A API continua no ar, mas o modulo de delivery pode " +
                    "falhar ate o SQL ser corrigido e o servico reiniciado.");
            }
        }

        private async Task ApplyMigrationsAsync(CancellationToken cancellationToken)
        {
            if (!_options.ApplyMigrationsOnStartup)
            {
                _logger.LogInformation(
                    "Delivery migrations automaticas desabilitadas. Execute-as no deploy ou habilite DeliveryTracking:ApplyMigrationsOnStartup conscientemente.");
                return;
            }

            var migrationsPath = Path.GetFullPath(Path.Combine(
                _environment.ContentRootPath,
                _options.MigrationsPath.Replace('/', Path.DirectorySeparatorChar)));
            if (!Directory.Exists(migrationsPath))
            {
                throw new InvalidOperationException($"Diretorio de migrations do delivery nao encontrado: {migrationsPath}");
            }

            var scannedPaths = new[] { migrationsPath }
                .Concat(_options.AdditionalMigrationsPaths.Select(relative => Path.GetFullPath(Path.Combine(
                    _environment.ContentRootPath,
                    relative.Replace('/', Path.DirectorySeparatorChar)))))
                .Where(Directory.Exists);

            var files = scannedPaths
                .SelectMany(path => Directory.GetFiles(path, "*.sql"))
                .Where(path =>
                {
                    var name = Path.GetFileName(path);
                    return !name.EndsWith("_preflight.sql", StringComparison.OrdinalIgnoreCase) &&
                           !name.EndsWith("_verify.sql", StringComparison.OrdinalIgnoreCase);
                })
                .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToArray();

            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            await connection.ExecuteAsync(
                "SELECT pg_advisory_lock(@LockId);",
                new { LockId = MigrationAdvisoryLock });
            try
            {
                // Uma leitura so para todos os arquivos (antes eram duas idas ao banco por arquivo, em todo boot). So e
                // refeita depois de executar um SQL, porque ele pode registrar outras versoes.
                HashSet<string>? applied = null;
                foreach (var path in files)
                {
                    var version = Path.GetFileNameWithoutExtension(path);
                    applied ??= await LoadAppliedAsync(connection);
                    if (applied.Contains(version))
                    {
                        continue;
                    }

                    _logger.LogInformation("Aplicando migration do delivery {Version}.", version);
                    applied = null;
                    try
                    {
                        var sql = await File.ReadAllTextAsync(path, cancellationToken);
                        await connection.ExecuteAsync(new CommandDefinition(sql, cancellationToken: cancellationToken));

                        // Quem se registra sozinho fica por conta propria: alguns so gravam a versao se uma condicao
                        // foi atendida e precisam rodar de novo ate la. Os demais sao registrados aqui.
                        if (!SelfRegistration.IsMatch(sql))
                        {
                            await RegisterAsync(connection, version, cancellationToken);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Um arquivo com erro nao pode travar todos os que vem depois dele pra sempre
                        // (ja aconteceu: 20260926_01 falhou e bloqueou a fase 1/2 inteira por boots
                        // seguidos). Loga como critico, desfaz a transacao abortada pra liberar a
                        // conexao pros proximos arquivos, e segue -- este arquivo fica pendente e e'
                        // retentado no proximo boot.
                        _logger.LogCritical(ex,
                            "Migration do delivery {Version} falhou; ela fica pendente e as demais continuam sendo aplicadas.",
                            version);
                        try
                        {
                            await connection.ExecuteAsync(new CommandDefinition("ROLLBACK;", cancellationToken: cancellationToken));
                        }
                        catch
                        {
                            // Sem transacao aberta pra desfazer; nada a fazer.
                        }
                    }
                }
            }
            finally
            {
                await connection.ExecuteAsync(
                    "SELECT pg_advisory_unlock(@LockId);",
                    new { LockId = MigrationAdvisoryLock });
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        private static async Task RegisterAsync(NpgsqlConnection connection, string version, CancellationToken cancellationToken)
        {
            // Sem a tabela de versoes ainda (arquivo anterior a ela), o registro fica para o proximo inicio.
            var tableExists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT to_regclass('public.delivery_tracking_schema_versions') IS NOT NULL;", cancellationToken: cancellationToken));
            if (tableExists)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO delivery_tracking_schema_versions (version) VALUES (@version) ON CONFLICT (version) DO NOTHING;",
                    new { version }, cancellationToken: cancellationToken));
            }
        }

        private static async Task<HashSet<string>> LoadAppliedAsync(NpgsqlConnection connection)
        {
            var tableExists = await connection.ExecuteScalarAsync<bool>(
                "SELECT to_regclass('public.delivery_tracking_schema_versions') IS NOT NULL;");
            return tableExists
                ? new HashSet<string>(
                    await connection.QueryAsync<string>("SELECT version FROM delivery_tracking_schema_versions;"),
                    StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
        }
    }
}

