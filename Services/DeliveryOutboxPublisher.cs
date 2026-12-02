using System.Diagnostics;
using System.Text.Json;
using APIBack.Atendimento;
using APIBack.Atendimento.Chat;
using APIBack.Hubs;
using APIBack.Model.Tracking;
using APIBack.Options;
using APIBack.Repository.Interface;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace APIBack.Services;

public sealed class DeliveryOutboxPublisher(
    IDeliveryOutboxRepository repository, IHubContext<DeliveryHub> hubContext,
    IOptions<DeliveryTrackingOptions> options, ILogger<DeliveryOutboxPublisher> logger,
    DeliverySyncMetrics? metrics = null, IFilaDoChat? filaDoChat = null) : BackgroundService
{
    private const string PrefixoDaLoja = "establishment:";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromMilliseconds(Math.Max(250, options.Value.OutboxPollIntervalMilliseconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            if (options.Value.Enabled)
            {
                try { await PublishBatchAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { logger.LogError(ex, "Falha ao publicar outbox do delivery."); }
            }
            try { await Task.Delay(delay, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    internal async Task PublishBatchAsync(CancellationToken cancellationToken)
    {
        var leaseId = Guid.NewGuid();
        var seconds = Math.Clamp(options.Value.OutboxLeaseSeconds, 30, 300);
        var renewedAt = Stopwatch.GetTimestamp();
        var records = await repository.ClaimAsync(leaseId, seconds, Math.Clamp(options.Value.OutboxBatchSize, 1, 500), cancellationToken);
        if (records == null) return;
        var blocked = new HashSet<(string Group, int? Motoboy)>();
        var pedidosDoChat = new HashSet<(Guid Loja, int Pedido)>();
        try
        {
            foreach (var record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (blocked.Contains((record.TargetGroup, record.MotoboyId))) continue;
                if (Stopwatch.GetElapsedTime(renewedAt).TotalSeconds >= seconds / 3.0)
                {
                    if (!await repository.RenewAsync(leaseId, seconds, cancellationToken)) break;
                    renewedAt = Stopwatch.GetTimestamp();
                }
                string? error = null;
                try
                {
                    using var document = JsonDocument.Parse(record.Payload);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.OutboxSendTimeoutSeconds, 1, 10)));
                    // A reserva ja devolveu sua conexao ao pool: aqui so existe trabalho de rede.
                    await hubContext.Clients.Group(record.TargetGroup)
                        .SendAsync(record.EventName, document.RootElement.Clone(), timeout.Token);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    error = ex is OperationCanceledException ? "Timeout ao enviar evento." : ex.Message;
                    blocked.Add((record.TargetGroup, record.MotoboyId));
                    metrics?.RecordPublishFailure();
                    logger.LogWarning("Falha temporaria ao publicar evento {EventId}: {ErrorType}.", record.EventId, ex.GetType().Name);
                }
                if (!await repository.CompleteAsync(leaseId, record.EventId, error, cancellationToken)) break;
                if (error == null)
                {
                    metrics?.RecordPublished(record.OccurredAtUtc);
                    if (PedidoParaOChat(record) is { } pedido) pedidosDoChat.Add(pedido);
                }
            }
            if (pedidosDoChat.Count > 0) await AvisarChatAsync(pedidosDoChat, cancellationToken);
        }
        finally
        {
            // Em shutdown liberar a reserva; se o banco falhar ela expira sozinha.
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await repository.ReleaseAsync(leaseId, cleanup.Token); }
            catch (Exception ex) { logger.LogWarning("Reserva da outbox aguardara expiracao ({ErrorType}).", ex.GetType().Name); }
        }
    }

    /// <summary>
    /// Pedido mudou (delivery.order.updated ou delivery.queue.updated com pedidoId, só no grupo da loja para não repetir por sessão):
    /// a conversa do cliente ganha um chat.conversation.updated com o pedido ativo novo, para a fila reordenar sem recarregar.
    /// </summary>
    internal static (Guid Loja, int Pedido)? PedidoParaOChat(DeliveryOutboxRecord record)
    {
        if (record.EventName is not (DeliveryRealtimeEvents.DeliveryOrderUpdated or DeliveryRealtimeEvents.DeliveryQueueUpdated)) return null;
        if (!record.TargetGroup.StartsWith(PrefixoDaLoja, StringComparison.Ordinal)
            || !Guid.TryParseExact(record.TargetGroup[PrefixoDaLoja.Length..], "N", out var loja)) return null;
        try
        {
            using var document = JsonDocument.Parse(record.Payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("pedidoId", out var id)) return null;
            if (id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var numero) && numero > 0) return (loja, numero);
            return id.ValueKind == JsonValueKind.String && int.TryParse(id.GetString(), out numero) && numero > 0 ? (loja, numero) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Melhor esforço: falha aqui nunca segura a outbox (a fila do chat tem consulta de reserva).</summary>
    private async Task AvisarChatAsync(IEnumerable<(Guid Loja, int Pedido)> pedidos, CancellationToken cancellationToken)
    {
        if (filaDoChat == null) return;
        foreach (var (loja, pedido) in pedidos)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.OutboxSendTimeoutSeconds, 1, 10)));
                foreach (var conversa in await filaDoChat.ConversasDoPedidoAsync(loja, pedido))
                {
                    var resumo = await filaDoChat.ResumoAsync(conversa, loja);
                    await hubContext.Clients.Group(ChatRealtimeEvents.Group(loja)).SendAsync(ChatRealtimeEvents.ConversationUpdated,
                        ChatRealtimePublisher.ConversaAtualizadaPayload(conversa, loja, "pedido", resumo), timeout.Token);
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("[chat.rt] ev=pedido_sem_aviso pedido={Pedido} erro={ErrorType}", pedido, ex.GetType().Name);
            }
        }
    }
}
