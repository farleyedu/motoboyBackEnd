using System.Net;
using System.Reflection;
using System.Text.Json;
using APIBack.DTOs.Atendimento;
using APIBack.Repository;
using APIBack.Service;
using APIBack.Services;
using APIBack.Tests.Unit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Integration;

public sealed partial class CommunicationDatabaseTests
{
    private sealed class WebChatHandler : HttpMessageHandler
    {
        public int Sends { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("web.push.apple.com", request.RequestUri!.Host);
            Assert.Equal("aes128gcm", Assert.Single(request.Content!.Headers.ContentEncoding));
            Assert.Equal("300", Assert.Single(request.Headers.GetValues("TTL")));
            // O corpo vai cifrado: o texto da mensagem nunca aparece no tráfego para o provedor.
            Assert.DoesNotContain("Privada", System.Text.Encoding.UTF8.GetString(await request.Content.ReadAsByteArrayAsync(ct)));
            Sends++;
            return new HttpResponseMessage(HttpStatusCode.Created);
        }
    }

    [DeliveryDatabaseFact]
    public async Task WebChatPushGoesOnlyToWebWorkerOnceWithoutTextAndNeverToReadOrOtherTurn()
    {
        await using var db = await Fixture.Create(); var repo = new CommunicationRepository(db.Source);
        var alice = new ChatActor(db.Est, 7, 1);
        var bobSession = await db.Scalar<Guid>("SELECT session_id FROM motoboy_active_sessions WHERE motoboy_id=2");
        var keys = WebOfferPushTests.Keys(); var device = WebOfferPushTests.Keys();
        await db.Execute("""
CREATE TABLE delivery_web_push_subscription(token text PRIMARY KEY,endpoint text NOT NULL,p256dh text NOT NULL,auth text NOT NULL);
INSERT INTO delivery_web_push_subscription VALUES('web:bob','https://web.push.apple.com/test',@P256dh,@Auth);
INSERT INTO delivery_chat_push_subscription(token,estabelecimento_id,motoboy_id,session_id,sound,vibration,muted,mention_alerts)
 VALUES('web:bob',@Est,2,@Session,TRUE,TRUE,FALSE,TRUE);
""", new { P256dh = device.PublicKey, Auth = Convert.ToBase64String(new byte[16]), db.Est, Session = bobSession });
        await repo.SendAsync(alice, new("private", "private:1:2", 2), new() { ClientId = Guid.NewGuid(), Body = "Privada" }, "Alice", "web-private");

        // O worker Expo não pega tokens web.
        var expo = new ChatPushWorker(db.Source, Mock.Of<IHttpClientFactory>(), new ConfigurationBuilder().Build(), NullLogger<ChatPushWorker>.Instance);
        Assert.Empty(await expo.ClaimAsync(default));

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Delivery:WebPush:Subject"] = "https://qa.exemplo.invalid", ["Delivery:WebPush:PublicKey"] = keys.PublicKey, ["Delivery:WebPush:PrivateKey"] = keys.PrivateKey }).Build();
        using var handler = new WebChatHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient("web-offer-push")).Returns(() => new HttpClient(handler, false));
        using var worker = new WebChatPushWorker(db.Source, factory.Object, config, NullLogger<WebChatPushWorker>.Instance);
        async Task Publish() => await (Task)typeof(WebChatPushWorker).GetMethod("PublishAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(worker, new object[] { CancellationToken.None })!;
        await Publish();
        Assert.Equal(1, handler.Sends);
        Assert.Equal("sent", await db.Scalar<string>("SELECT state FROM delivery_chat_push_outbox WHERE token='web:bob'"));
        await Publish(); Assert.Equal(1, handler.Sends);

        // Mensagem já lida não gera aviso.
        var read = await repo.SendAsync(alice, new("private", "private:1:2", 2), new() { ClientId = Guid.NewGuid(), Body = "Lida" }, "Alice", "web-read");
        await db.Execute("INSERT INTO delivery_chat_read(message_id,actor_key) VALUES(@Id,'m:2')", new { read.Id });
        Assert.Empty(await ChatPushWorker.ClaimAsync(db.Source, web: true, default));

        // A inscrição passou para outro turno: o aviso que estava na fila não sai.
        await repo.SendAsync(alice, new("private", "private:1:2", 2), new() { ClientId = Guid.NewGuid(), Body = "Outro turno" }, "Alice", "web-other");
        await db.Execute("UPDATE delivery_chat_push_subscription SET session_id=gen_random_uuid() WHERE token='web:bob'");
        await Publish(); Assert.Equal(1, handler.Sends);
    }
}
