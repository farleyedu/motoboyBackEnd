using System.Net;
using System.Text.Json;
using APIBack.Service;
using Dapper;
using Npgsql;
using Lib.Net.Http.WebPush;

namespace APIBack.Services;

/// <summary>
/// Entrega por Web Push os avisos de chat das inscrições web ("web:"), que o <see cref="ChatPushWorker"/> (Expo) ignora.
/// Usa a mesma outbox, as mesmas regras (sessão ativa, vínculo, não lida, 5 minutos, silenciar) e a mesma chave VAPID das ofertas.
/// O aviso não leva o texto da mensagem: pode conter endereço ou telefone de cliente. Sem nova tentativa automática
/// depois de um envio sem confirmação, como no Expo, para não duplicar o alerta.
/// </summary>
public sealed class WebChatPushWorker(NpgsqlDataSource source, IHttpClientFactory factory, IConfiguration config, ILogger<WebChatPushWorker> logger) : BackgroundService
{
    private sealed class Subscription
    {
        public string Endpoint { get; set; } = "";
        public string P256dh { get; set; } = "";
        public string Auth { get; set; } = "";
    }

    /// <summary>Conteúdo do aviso. Som e vibração já saem com as preferências e o "silenciar" aplicados.</summary>
    internal static object Payload(ChatPushWorker.Pending row) => new
    {
        modo = "chat", chatMessageId = row.MessageId, channel = row.Channel, threadKey = row.ThreadKey,
        recipientSessionId = row.SessionId, estabelecimentoId = row.EstablishmentId, mentioned = row.Mentioned,
        sound = row.Sound && row.Audible, vibration = row.Vibration && row.Audible,
    };

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (new WebOfferPushService(source, config).Configured) await PublishAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn) { }
            catch (Exception ex) { logger.LogWarning("Avisos de chat web aguardam nova tentativa: {Type}", ex.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(5), ct); } catch (OperationCanceledException) { break; }
        }
    }

    private async Task PublishAsync(CancellationToken ct)
    {
        var rows = await ChatPushWorker.ClaimAsync(source, web: true, ct);
        if (rows.Count == 0) return;
        using var http = factory.CreateClient("web-offer-push");
        using var credentials = new WebOfferPushService(source, config).Credentials;
        var client = new PushServiceClient(http) { AutoRetryAfter = false };
        foreach (var row in rows)
        {
            var state = "sent"; var remove = false;
            try
            {
                if (!await ChatPushWorker.CanPublishAsync(source, row.Id)) { state = "dismissed"; }
                else
                {
                    await using var db = await source.OpenConnectionAsync(ct);
                    var sub = await db.QuerySingleOrDefaultAsync<Subscription>(new CommandDefinition(
                        "SELECT endpoint AS Endpoint,p256dh AS P256dh,auth AS Auth FROM delivery_web_push_subscription WHERE token=@Token", new { row.Token }, cancellationToken: ct));
                    if (sub == null || !WebOfferPushService.ValidSubscription(new(sub.Endpoint, new(sub.P256dh, sub.Auth)))) throw new InvalidOperationException("PUSH_SUBSCRIPTION_INVALID");
                    await client.RequestPushMessageDeliveryAsync(new PushSubscription { Endpoint = sub.Endpoint, Keys = new Dictionary<string, string> { ["p256dh"] = sub.P256dh, ["auth"] = sub.Auth } },
                        new PushMessage(JsonSerializer.Serialize(Payload(row))) { TimeToLive = 300, Urgency = PushMessageUrgency.High }, credentials, ct);
                }
            }
            catch (PushServiceClientException ex)
            {
                state = "failed"; remove = ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound;
                logger.LogWarning("Aviso de chat web {Id} recusado pelo provedor: {Status}", row.Id, (int)ex.StatusCode);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { state = "failed"; logger.LogWarning("Aviso de chat web {Id} sem confirmação: {Type}", row.Id, ex.GetType().Name); }
            await using var done = await source.OpenConnectionAsync(ct);
            await done.ExecuteAsync(new CommandDefinition("UPDATE delivery_chat_push_outbox SET state=@State WHERE id=@Id AND state='sending'", new { row.Id, State = state }, cancellationToken: ct));
            if (remove) await done.ExecuteAsync(new CommandDefinition("DELETE FROM delivery_chat_push_subscription WHERE token=@Token AND session_id=@SessionId", new { row.Token, row.SessionId }, cancellationToken: ct));
        }
    }
}
