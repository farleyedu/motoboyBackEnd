using APIBack.Repository;
using APIBack.Service;
using APIBack.DTOs.Atendimento;
using Xunit;

namespace APIBack.Tests.Integration;

public sealed partial class CommunicationDatabaseTests
{
    /// <summary>O app do motoboy so escuta 'delivery.chat.updated': mensagem da loja pela rota do atendimento tambem precisa chegar por ele.</summary>
    [DeliveryDatabaseFact]
    public async Task MensagemDaLojaPelaRotaDoAtendimentoChegaNaSessaoDoMotoboy()
    {
        await using var db = await Fixture.Create();
        await db.Execute("ALTER TABLE delivery_realtime_outbox ADD COLUMN session_id uuid, ADD COLUMN session_epoch bigint;");
        var sessao = await db.Scalar<Guid>("SELECT session_id FROM motoboy_active_sessions WHERE motoboy_id=1");
        await new ChatPushService(db.Source).RegisterAsync(new ChatActor(db.Est, 7, 1), sessao, new() { Token = "ExpoPushToken[rota-antiga]", Sound = true, Vibration = true });
        var repo = new AtendimentoRepository(db.Source);

        await repo.SendMotoboyMessageAsync(db.Est, 1, null, "operator", "Volte para a loja", null, 9);

        Assert.Equal(1, await db.Scalar<int>($"SELECT COUNT(*)::int FROM delivery_realtime_outbox WHERE event_name='delivery.chat.updated' AND target_group='delivery-session:{sessao:N}' AND payload->>'threadKey'='store:1' AND payload->>'channel'='store' AND payload->>'action'='message'"));
        Assert.Equal(1, await db.Scalar<int>($"SELECT COUNT(*)::int FROM delivery_realtime_outbox WHERE event_name='delivery.chat.updated' AND target_group='establishment:{db.Est:N}'"));
        Assert.Equal(1, await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_chat_push_outbox WHERE recipient_motoboy_id=1"));
        Assert.Equal(0, await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_realtime_outbox o JOIN motoboy_active_sessions s ON o.target_group='delivery-session:'||replace(s.session_id::text,'-','') WHERE s.motoboy_id=2"));
    }

    [DeliveryDatabaseFact]
    public async Task MensagemDaLojaNoGrupoChegaEmTodasAsSessoes()
    {
        await using var db = await Fixture.Create();
        var repo = new AtendimentoRepository(db.Source);

        await repo.SendGroupMessageAsync(db.Est, "operator", null, 9, "Chuva forte, cuidado");

        Assert.Equal(2, await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_realtime_outbox WHERE event_name='delivery.chat.updated' AND target_group LIKE 'delivery-session:%' AND payload->>'threadKey'='group'"));
    }
}
