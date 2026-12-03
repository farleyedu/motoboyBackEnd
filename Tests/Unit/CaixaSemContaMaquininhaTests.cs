using System.Text.Json;
using APIBack.Acontecimentos;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>
/// Pix/débito/crédito presencial sem conta de maquininha: o pagamento do cliente vale, o pedido não volta a "A receber" e a conciliação
/// fica pendente. Cliente pagou, recebível da adquirente e conciliação bancária são estados diferentes: só o primeiro decide a cobrança.
/// </summary>
public class CaixaSemContaMaquininhaTests
{
    private static readonly Guid Maq = Guid.NewGuid(), AConciliar = Guid.NewGuid();

    // ---- antecipado / recebimento / acerto: onde cai o pagamento digital ------------------------------------------------------------

    [Theory]
    [InlineData(VendaRegras.Pix)]
    [InlineData(VendaRegras.Deb)]
    [InlineData(VendaRegras.Cre)]
    public void Sem_conta_de_maquininha_o_pagamento_vai_para_a_conta_a_conciliar_e_marca_a_pendencia(string forma)
    {
        var (conta, recebido, pendencia) = VendaRegras.ContaDigital(forma, null, AConciliar, comMotoboy: false);
        Assert.Equal(AConciliar, conta);
        Assert.True(recebido); // o cliente pagou: nunca fica "a receber" dele
        Assert.Equal(VendaDoPedido.PendenciaSemContaMaquininha, pendencia);
    }

    [Theory]
    [InlineData(VendaRegras.Pix)]
    [InlineData(VendaRegras.Deb)]
    [InlineData(VendaRegras.Cre)]
    public void Sem_nenhuma_conta_a_venda_nao_tem_conta_mas_tem_a_pendencia_que_tira_do_a_receber(string forma)
    {
        var (conta, _, pendencia) = VendaRegras.ContaDigital(forma, null, null, comMotoboy: false);
        Assert.Null(conta);
        Assert.Equal("sem_conta_maquininha", pendencia);
    }

    [Fact]
    public void Com_conta_de_maquininha_nao_ha_pendencia_e_o_cartao_continua_a_receber_da_operadora()
    {
        Assert.Equal((Maq, true, (string?)null), VendaRegras.ContaDigital(VendaRegras.Pix, Maq, AConciliar, false));
        // Débito/crédito: recebível da maquininha como sempre (a operadora deve, não o cliente).
        Assert.Equal((Maq, false, (string?)null), VendaRegras.ContaDigital(VendaRegras.Deb, Maq, AConciliar, false));
        Assert.Equal((Maq, false, (string?)null), VendaRegras.ContaDigital(VendaRegras.Cre, Maq, null, false));
    }

    [Fact]
    public void Cartao_com_motoboy_sem_conta_fica_a_conferir_no_acerto_e_Pix_entra_recebido()
    {
        Assert.Equal((AConciliar, false, (string?)"sem_conta_maquininha"), VendaRegras.ContaDigital(VendaRegras.Cre, null, AConciliar, comMotoboy: true));
        Assert.Equal((AConciliar, true, (string?)"sem_conta_maquininha"), VendaRegras.ContaDigital(VendaRegras.Pix, null, AConciliar, comMotoboy: true));
    }

    [Theory]
    [InlineData("Pix", "Pago", true)]
    [InlineData("Débito", "Pago", true)]
    [InlineData("Crédito", "Pendente", false)]
    public void Pedido_pago_na_maquininha_e_recebido_na_venda_e_o_so_combinado_continua_a_receber(string tipo, string status, bool recebida)
    {
        var parte = Assert.Single(VendaRegras.Composicao(64m, tipo, null, null, DeliveryCompletionRulesPago(status)));
        Assert.Equal(recebida, parte.Recebida);
    }

    private static bool DeliveryCompletionRulesPago(string status) => APIBack.Service.DeliveryCompletionRules.IsPaid(status);

    [Fact]
    public void Acerto_trata_a_conta_a_conciliar_como_a_maquininha()
    {
        Assert.Equal(ParteAcerto.CartaoManual, AcertoRegras.Classificar(TipoConta.Recebivel, VendaDoPedido.SubtipoAConciliar, StatusLancamento.AReceber));
        Assert.Equal(ParteAcerto.Integracao, AcertoRegras.Classificar(TipoConta.Recebivel, VendaDoPedido.SubtipoAConciliar, StatusLancamento.Recebido));
    }

    // ---- pedido em aberto: cliente deve x cliente pagou, conciliação pendente -------------------------------------------------------

    [Theory]
    // pago em Pix/cartão e sem conta de maquininha: pago + conciliação pendente
    [InlineData("Pago", "Pix", false, false, "pago", "pendente")]
    [InlineData("Pago", "Débito", false, false, "pago", "pendente")]
    [InlineData("Pago", "Crédito", false, false, "pago", "pendente")]
    // com conta de maquininha, nada a conciliar
    [InlineData("Pago", "Pix", false, true, "pago", null)]
    // dinheiro e pago online não têm o que conciliar com a maquininha
    [InlineData("Pago", "Dinheiro", false, false, "pago", null)]
    [InlineData("Pendente", "Pago online - Pix", false, false, "pago", null)]
    // só previsto no pedido (sem confirmação): continua a receber e sem conciliação
    [InlineData("Pendente", "Pix", false, false, "a_receber", null)]
    [InlineData("Pendente", "Crédito", false, false, "a_receber", null)]
    // iFood tem recebível e repasse próprios
    [InlineData("Pago", "Pix", true, false, "recebivel_externo", null)]
    public void Conciliacao_pendente_so_quando_o_cliente_pagou_em_Pix_ou_cartao_sem_conta(string status, string tipo, bool ifood, bool contaMaquininha,
        string pagamento, string? conciliacao)
    {
        var (pag, forma, _) = CaixaRegras.SituacaoDoPagamento(status, tipo, ifood, ifood ? 0m : null, false);
        Assert.Equal(pagamento, pag);
        Assert.Equal(conciliacao, CaixaRegras.Conciliacao(pag, forma, ifood, tipo, contaMaquininha));
    }

    // ---- contrato JSON -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Contrato_expoe_contaMaquininha_no_dia_e_conciliacao_em_cada_pedido()
    {
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var pedido = new PedidoEmAberto("#24", "Balcão", 64m, "pendente", PedidoId: 24, Pagamento: "pago", FormaPrevista: "pix", Conciliacao: "pendente");
        var dia = new CaixaDoDia(new DateOnly(2026, 12, 2), true, null, null, 0, Array.Empty<LinhaFita>(), new[] { pedido }, null, ContaMaquininha: false);
        var json = JsonSerializer.SerializeToElement(dia, opcoes);
        Assert.False(json.GetProperty("contaMaquininha").GetBoolean());
        var item = json.GetProperty("pedidosEmAberto")[0];
        Assert.Equal("pendente", item.GetProperty("conciliacao").GetString());
        Assert.Equal("pago", item.GetProperty("pagamento").GetString());
    }
}
