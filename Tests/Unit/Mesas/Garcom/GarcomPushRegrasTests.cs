using APIBack.Hubs;
using APIBack.Mesas.Garcom;
using Xunit;

namespace APIBack.Tests.Unit.Mesas.Garcom;

public sealed class GarcomPushRegrasTests
{
    [Fact]
    public void Prato_pronto_diz_a_mesa_e_o_prato_e_vibra_duas_curtas()
    {
        Assert.Equal("Mesa 7: picanha pronto", GarcomPushRegras.Mensagem("pronto", "7", "picanha").Titulo);
        Assert.Equal(new[] { 110, 90, 110 }, GarcomPushRegras.Vibracao("pronto"));
        Assert.Equal(new[] { 650 }, GarcomPushRegras.Vibracao("chamado"));
        Assert.Equal(5, GarcomPushRegras.Vibracao("pedido").Length);
    }

    [Theory]
    [InlineData("pronto", true, "garcom-pronto-vibra-v1")]
    [InlineData("chamado", false, "garcom-chamado-quieto-v1")]
    [InlineData("conta", true, "garcom-geral-vibra-v1")]
    public void Um_canal_por_tipo(string tipo, bool vibra, string canal) => Assert.Equal(canal, GarcomPushRegras.Canal(tipo, vibra));

    [Theory]
    [InlineData("chamado", true)]
    [InlineData("conta", true)]
    [InlineData("pronto", false)]
    public void Em_pausa_so_o_urgente(string tipo, bool chega) => Assert.Equal(chega, GarcomPushRegras.ChegaEmPausa(tipo));

    [Fact]
    public void So_aceita_aparelho_de_verdade()
    {
        Assert.Equal("ExponentPushToken[abcdefghijkl]", GarcomPushRegras.Token(new("ExponentPushToken[abcdefghijkl]", null, null, null)));
        Assert.Null(GarcomPushRegras.Token(new("qualquer coisa", null, null, null)));
        Assert.Null(GarcomPushRegras.Token(new(null, "https://malicioso.example/push", new("x", "y"), null)));
        Assert.Null(GarcomPushRegras.Token(new(null, null, null, null)));
    }

    [Fact]
    public async Task Fila_so_guarda_o_que_vira_push()
    {
        var fila = new GarcomPushFila();
        var loja = Guid.NewGuid();
        fila.Pedir(new(loja, "reserva", Guid.NewGuid(), null, null));
        fila.Pedir(new(loja, "pronto", Guid.NewGuid(), null, Guid.NewGuid()));
        await foreach (var a in fila.Ler(default)) { Assert.Equal("pronto", a.Tipo); break; }
    }

    [Fact]
    public void Eventos_do_mesas_vao_para_o_painel_e_para_a_equipe_do_salao()
    {
        var loja = Guid.NewGuid();
        Assert.Equal(new[] { DeliveryRealtimeEvents.EstablishmentGroup(loja), DeliveryRealtimeEvents.MesasGroup(loja) }, DeliveryRealtimeEvents.MesasGroups(loja));
        Assert.NotEqual(DeliveryRealtimeEvents.EstablishmentGroup(loja), DeliveryRealtimeEvents.MesasGroup(loja));
    }
}
