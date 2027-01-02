using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.ComprasZippy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.AtendimentoZippy
{
    /// <summary>A cada 10 minutos: encerra a conversa de venda parada há 24 h e avisa a que ainda espera uma pessoa. Não manda mensagem a ninguém.</summary>
    public sealed class EncerramentoZippyWorker(IServiceScopeFactory escopos, TimeProvider relogio, IChaveDasVendas vendas, ILogger<EncerramentoZippyWorker> log) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(90), ct);
                while (true)
                {
                    try
                    {
                        // Lida a cada volta: ligar ou desligar no painel vale sem reiniciar.
                        if (!await vendas.LigadaAsync(ct)) { await Task.Delay(TimeSpan.FromMinutes(10), ct); continue; }
                        using var escopo = escopos.CreateScope();
                        var agora = relogio.GetUtcNow().UtcDateTime;
                        var (encerradas, avisadas) = await escopo.ServiceProvider.GetRequiredService<IAtendimentoZippyRepositorio>()
                            .EncerrarParadasAsync(agora, agora - RegrasZippy.FimDaConversa, ct);
                        if (encerradas + avisadas > 0) log.LogInformation("[zippy] ev=24h encerradas={Encerradas} avisadas={Avisadas}", encerradas, avisadas);
                    }
                    catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn) { /* a migracao ainda nao rodou */ }
                    catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogWarning(ex, "[zippy] ev=24h_falhou"); }
                    await Task.Delay(TimeSpan.FromMinutes(10), ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        }
    }
}
