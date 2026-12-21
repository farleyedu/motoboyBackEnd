using APIBack.Service;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using Xunit;

namespace APIBack.Tests.Unit;

public sealed class WebOfferPushTests
{
    internal static (string PublicKey, string PrivateKey) Keys()
    {
        using var curve = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = curve.ExportParameters(true);
        var publicKey = new byte[65]; publicKey[0] = 4;
        Buffer.BlockCopy(parameters.Q.X!, 0, publicKey, 1, 32); Buffer.BlockCopy(parameters.Q.Y!, 0, publicKey, 33, 32);
        static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (Encode(publicKey), Encode(parameters.D!));
    }
    private static WebPushRegistration Subscription(string endpoint) => new(endpoint, new(Keys().PublicKey, Convert.ToBase64String(new byte[16])));
    [Theory]
    [InlineData("https://web.push.apple.com/test", true)]
    [InlineData("https://fcm.googleapis.com/wp/test", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/test", true)]
    [InlineData("https://fcm.googleapis.com.evil.invalid/wp/test", false)]
    [InlineData("https://127.0.0.1/push", false)]
    [InlineData("http://fcm.googleapis.com/push", false)]
    [InlineData("https://web.push.apple.com:8443/push", false)]
    [InlineData("https://user@web.push.apple.com/push", false)]
    public void SubscriptionAllowsOnlyProviderEndpoints(string endpoint, bool valid) => Assert.Equal(valid, WebOfferPushService.ValidSubscription(Subscription(endpoint)));
    [Fact]
    public void MalformedEncryptionKeysCannotBeRegistered()
    {
        var valid = Subscription("https://web.push.apple.com/test");
        Assert.False(WebOfferPushService.ValidSubscription(valid with { Keys = new("not-a-key", "!") }));
        Assert.False(WebOfferPushService.ValidSubscription(valid with { Keys = new(valid.Keys.P256dh, Convert.ToBase64String(new byte[8])) }));
    }
    [Fact]
    public void WebRegistrationKeepsOldChatDefaultsWhenAppDoesNotSendThem()
    {
        var registration = System.Text.Json.JsonSerializer.Deserialize<WebPushRegistration>("{\"endpoint\":\"https://web.push.apple.com/t\",\"keys\":{\"p256dh\":\"a\",\"auth\":\"b\"}}",
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.False(registration.Muted); Assert.True(registration.MentionAlerts); Assert.True(registration.Sound);
    }
    [Theory]
    [InlineData(true, true, true, true, true)]
    [InlineData(true, true, false, false, false)] // grupo silenciado ou menção desligada: sem som nem vibração
    [InlineData(false, true, true, false, true)]
    public void WebChatPayloadCarriesNoTextAndAppliesPreferences(bool sound, bool vibration, bool audible, bool expectSound, bool expectVibration)
    {
        var row = new ChatPushWorker.Pending { MessageId = Guid.NewGuid(), Channel = "store", ThreadKey = "store:5", Mentioned = false,
            Sound = sound, Vibration = vibration, Audible = audible, SessionId = Guid.NewGuid(), EstablishmentId = Guid.NewGuid() };
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(APIBack.Services.WebChatPushWorker.Payload(row)));
        var root = json.RootElement;
        Assert.Equal("chat", root.GetProperty("modo").GetString());
        Assert.Equal(row.SessionId, root.GetProperty("recipientSessionId").GetGuid());
        Assert.Equal(row.EstablishmentId, root.GetProperty("estabelecimentoId").GetGuid());
        Assert.Equal(expectSound, root.GetProperty("sound").GetBoolean());
        Assert.Equal(expectVibration, root.GetProperty("vibration").GetBoolean());
        foreach (var forbidden in new[] { "body", "text", "senderName", "title" }) Assert.False(root.TryGetProperty(forbidden, out _), forbidden);
    }
}
