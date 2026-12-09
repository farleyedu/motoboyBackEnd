using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Repository.Interface;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace APIBack.Service
{
    /// <summary>
    /// Encerra os pedidos que sobraram em aberto: do expediente anterior, algumas horas depois do
    /// fechamento do estabelecimento, ou todos de uma vez quando o atendente encerra o expediente.
    /// Cada pedido e encerrado na sua propria transacao: um que falhe nao trava os demais, e a
    /// proxima passada tenta de novo.
    /// </summary>
    public sealed class EncerramentoService
    {
        private readonly IPedidoQueueRepository _queue;
        private readonly IHorarioOperacaoRepository _horarios;
        private readonly ITrackingRepository _tracking;
        private readonly ILogger<EncerramentoService> _logger;
        private readonly ISituacaoComercialService? _situacoes;

        public EncerramentoService(
            IPedidoQueueRepository queue,
            IHorarioOperacaoRepository horarios,
            ITrackingRepository tracking,
            ILogger<EncerramentoService> logger,
            ISituacaoComercialService? situacoes = null)
        {
            _queue = queue;
            _horarios = horarios;
            _tracking = tracking;
            _logger = logger;
            _situacoes = situacoes;
        }

        /// <summary>Uma passada do worker: todos os estabelecimentos com pedido em aberto.</summary>
        public async Task<EncerramentoResultDto> RunOnceAsync(DateTimeOffset agoraUtc)
        {
            var total = new EncerramentoResultDto();
            foreach (var estabelecimentoId in await _queue.ListEstablishmentsWithOpenOrdersAsync())
            {
                try
                {
                    var situacao = _situacoes == null ? null : await _situacoes.ObterAsync(estabelecimentoId);
                    if (situacao?.Situacao is SituacoesComerciais.Bloqueado or SituacoesComerciais.Implantacao) continue;
                    var result = await EncerrarExpedienteAnteriorAsync(estabelecimentoId, agoraUtc);
                    total.Encerrados += result.Encerrados;
                    total.Falhas += result.Falhas;
                }
                catch (Exception ex)
                {
                    total.Falhas++;
                    _logger.LogWarning(ex, "Encerramento automatico falhou para o estabelecimento {EstabelecimentoId}.", estabelecimentoId);
                }
            }
            return total;
        }

        /// <summary>Encerra o que sobrou do expediente que fechou ha mais de N horas (N configuravel por estabelecimento).</summary>
        public async Task<EncerramentoResultDto> EncerrarExpedienteAnteriorAsync(Guid estabelecimentoId, DateTimeOffset agoraUtc)
        {
            var result = new EncerramentoResultDto();
            var settings = await _queue.GetEncerramentoSettingsAsync(estabelecimentoId);
            if (!settings.Ativo) return result;

            var tz = EncerramentoRules.ResolveTimeZone(await _tracking.GetEstablishmentTimezoneAsync(estabelecimentoId));
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agoraUtc, tz).DateTime);
            // O fim REAL de cada expediente (o que vira a meia-noite fecha no dia seguinte) e a excecao de cada data valem,
            // nao so a hora de fechamento colada na data consultada.
            var semana = await _horarios.ObterSemanaAsync(estabelecimentoId, hoje.AddDays(-4), hoje);

            var corte = ExpedienteRegras.UltimoFechamentoElegivel(dia => HorarioRegras.DiaEfetivo(semana, dia), agoraUtc, tz, settings.Horas);
            if (corte is null) return result;

            // So encerra o que sobrou de expediente que ja acabou: com a loja dentro de um expediente em andamento nenhum pedido dele
            // e tocado, mesmo que tenha sido feito antes do ultimo fechamento (ex.: abertura antecipada ou prorrogacao).
            var agoraLocal = TimeZoneInfo.ConvertTime(agoraUtc, tz).DateTime;
            var emAndamento = ExpedienteRegras.Atual(semana, agoraLocal);
            var candidatos = (await _queue.ListOpenOrdersForEncerramentoAsync(estabelecimentoId))
                .Where(c => EncerramentoRules.PertenceAoExpedienteEncerrado(c.FeitoEmUtc, corte.Value))
                .Where(c => emAndamento is null || c.FeitoEmUtc is not { } feito || feito < ParaUtc(emAndamento.InicioLocal, tz))
                .ToList();
            await EncerrarAsync(estabelecimentoId, candidatos.Select(c => c.Id), EncerramentoRules.MotivoExpediente, null, result);
            return result;
        }

        private static DateTimeOffset ParaUtc(DateTime local, TimeZoneInfo tz) =>
            new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz), TimeSpan.Zero);

        /// <summary>O atendente encerrou o expediente: todo pedido ainda em aberto e encerrado agora.</summary>
        public Task<EncerramentoResumoDto> ObterResumoAgoraAsync(Guid estabelecimentoId) =>
            _queue.ObterResumoEncerramentoAsync(estabelecimentoId);

        /// <summary>O atendente encerrou o expediente: todo pedido ainda em aberto e encerrado agora.</summary>
        public async Task<EncerramentoResultDto> EncerrarExpedienteAgoraAsync(Guid estabelecimentoId, int actorUserId)
        {
            var resumo = await _queue.ObterResumoEncerramentoAsync(estabelecimentoId);
            var result = new EncerramentoResultDto
            {
                PedidosAbertos = resumo.PedidosAbertos,
                MotoboysEmRota = resumo.MotoboysEmRota
            };
            var abertos = await _queue.ListOpenOrdersForEncerramentoAsync(estabelecimentoId);
            await EncerrarAsync(estabelecimentoId, abertos.Select(c => c.Id), EncerramentoRules.MotivoManual, actorUserId, result);
            return result;
        }

        private async Task EncerrarAsync(Guid estabelecimentoId, IEnumerable<int> pedidoIds, string motivo, int? actorUserId, EncerramentoResultDto result)
        {
            foreach (var pedidoId in pedidoIds)
            {
                try
                {
                    if (await _queue.EncerrarPedidoAsync(estabelecimentoId, pedidoId, motivo, actorUserId)) result.Encerrados++;
                }
                catch (Exception ex)
                {
                    result.Falhas++;
                    _logger.LogWarning(ex, "Nao foi possivel encerrar o pedido {PedidoId} do estabelecimento {EstabelecimentoId}.", pedidoId, estabelecimentoId);
                }
            }
        }
    }

    /// <summary>Roda o encerramento a cada poucos minutos. Desligavel por configuracao (Encerramento:WorkerEnabled).</summary>
    public sealed class PedidoEncerramentoWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
        private readonly IServiceScopeFactory _scopes;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PedidoEncerramentoWorker> _logger;

        public PedidoEncerramentoWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<PedidoEncerramentoWorker> logger)
        {
            _scopes = scopes;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_configuration.GetValue("Encerramento:WorkerEnabled", true))
            {
                _logger.LogInformation("Encerramento automatico de pedidos desligado por configuracao (Encerramento:WorkerEnabled).");
                return;
            }

            // Espera a subida (migrations) antes da primeira passada.
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var scope = _scopes.CreateAsyncScope();
                    var result = await scope.ServiceProvider.GetRequiredService<EncerramentoService>().RunOnceAsync(DateTimeOffset.UtcNow);
                    if (result.Encerrados > 0 || result.Falhas > 0)
                    {
                        _logger.LogInformation("Encerramento automatico: {Encerrados} encerrado(s), {Falhas} falha(s).", result.Encerrados, result.Falhas);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Passada do encerramento automatico falhou.");
                }

                try
                {
                    await Task.Delay(Interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
