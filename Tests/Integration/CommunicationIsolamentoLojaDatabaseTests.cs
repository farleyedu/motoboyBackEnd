using APIBack.DTOs.Atendimento;
using APIBack.Repository;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// P4.5 · Isolamento da caixa Motoboys entre lojas. Pior caso: o MESMO motoboy trabalha para a loja A e a loja B
/// (mesma chave de conversa `store:1`, mesmo grupo). Nada que a loja A escreveu aparece, é lido, reagido, citado,
/// aberto como anexo ou usado como âncora pela loja B, trocando ids à vontade.
/// </summary>
public sealed partial class CommunicationDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task LojaBNaoVeNemMexeNaConversaDaLojaAComOMesmoMotoboy()
    {
        await using var db = await Fixture.Create();
        var repo = new CommunicationRepository(db.Source);
        var lojaB = Guid.NewGuid();
        await db.Execute(@"INSERT INTO estabelecimentos VALUES(@lojaB);INSERT INTO motoboy_estabelecimento VALUES(1,@lojaB,TRUE);
INSERT INTO motoboy_active_sessions VALUES(gen_random_uuid(),1,@lojaB,NULL,NOW()+interval '1 hour');", new { lojaB });

        var operadorA = new ChatActor(db.Est, 9, null);
        var operadorB = new ChatActor(lojaB, 50, null);
        var conversa = new ChatThread("store", "store:1", 1);
        var grupo = new ChatThread("group", "group", null);

        var segredo = await repo.SendAsync(operadorA, conversa, new SendCommunicationRequest { ClientId = Guid.NewGuid(), Body = "Codigo do cofre 4321" }, "Loja A", "a1");
        var aviso = await repo.SendAsync(operadorA, grupo, new SendCommunicationRequest { ClientId = Guid.NewGuid(), Body = "Aviso interno da A" }, "Loja A", "a2");
        var foto = await repo.SaveFileAsync(operadorA, conversa, "comprovante.png", "image/png", new byte[] { 1, 2, 3 });

        // Lista, busca e grupo: nada da A.
        Assert.DoesNotContain((await repo.ListAsync(operadorB, conversa, null, null, 50, null)).Messages, m => m.Id == segredo.Id);
        Assert.Empty((await repo.ListAsync(operadorB, conversa, null, "cofre", 50, null)).Messages);
        Assert.DoesNotContain((await repo.ListAsync(operadorB, grupo, null, null, 50, null)).Messages, m => m.Id == aviso.Id);

        // Id da mensagem da A trocado na chamada: contexto, reação e citação recusados.
        Assert.Equal("CHAT_MESSAGE_NOT_FOUND", (await Assert.ThrowsAsync<DeliveryDomainException>(() => repo.ContextAsync(operadorB, conversa, segredo.Id, null))).Code);
        Assert.Equal("CHAT_MESSAGE_NOT_FOUND", (await Assert.ThrowsAsync<DeliveryDomainException>(() => repo.ReactAsync(operadorB, conversa, segredo.Id, "thanks"))).Code);
        Assert.Equal("CHAT_REPLY_INVALID", (await Assert.ThrowsAsync<DeliveryDomainException>(() => repo.SendAsync(operadorB, conversa,
            new SendCommunicationRequest { ClientId = Guid.NewGuid(), Body = "cita", ReplyTo = segredo.Id }, "Loja B", "b1"))).Code);

        // Anexo da A: nem abre pela B, nem vai anexado numa mensagem da B.
        Assert.Null(await repo.FileAsync(lojaB, foto.Id));
        Assert.Equal("CHAT_ATTACHMENT_INVALID", (await Assert.ThrowsAsync<DeliveryDomainException>(() => repo.SendAsync(operadorB, conversa,
            new SendCommunicationRequest { ClientId = Guid.NewGuid(), AttachmentId = foto.Id }, "Loja B", "b2"))).Code);

        // Marcar como lida até muito à frente na B não marca nada da A.
        await repo.ReadAsync(operadorB, conversa, long.MaxValue);
        Assert.Equal(0, await db.Scalar<int>($"SELECT COUNT(*)::int FROM delivery_chat_read WHERE message_id='{segredo.Id}'"));

        // Tempo real: nenhum evento da B vai para o grupo da A, e nenhum da A para o da B.
        Assert.Equal(0, await db.Scalar<int>($"SELECT COUNT(*)::int FROM delivery_realtime_outbox WHERE estabelecimento_id='{lojaB}' AND target_group LIKE '%{db.Est}%'"));
        Assert.Equal(0, await db.Scalar<int>($"SELECT COUNT(*)::int FROM delivery_realtime_outbox WHERE estabelecimento_id='{db.Est}' AND target_group LIKE '%{lojaB}%'"));

        // A loja A continua vendo tudo.
        Assert.Contains((await repo.ListAsync(operadorA, conversa, null, null, 50, null)).Messages, m => m.Id == segredo.Id);
    }
}
