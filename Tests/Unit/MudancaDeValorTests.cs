using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using Xunit;

namespace APIBack.Tests.Unit;

public sealed class MudancaDeValorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.005")]
    [InlineData("1000000.01")]
    public void Valor_invalido_e_recusado(string? valor) =>
        Assert.Throws<PagamentoException>(() => MudancaDeValor.Validar(valor == null ? null : decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Valor_com_centavos_passa() => Assert.Equal(149.90m, MudancaDeValor.Validar(149.90m));

    [Fact]
    public void Cobranca_em_aberto_pode_mudar() =>
        Assert.Null(MudancaDeValor.Impedimento(StatusCobrancaComercial.Aberta, "pix", false, false, false));

    [Theory]
    [InlineData("paga", null, false, false, false)]
    [InlineData("cancelada", null, false, false, false)]
    [InlineData("processando", "cartao", false, false, false)]
    [InlineData("processando", "cartao_recorrente", false, false, false)]
    [InlineData("aberta", null, true, false, false)]   // cartao automatico ligado
    [InlineData("aberta", "link", false, true, false)] // link que nao da para cancelar
    [InlineData("aberta", "cartao", false, false, true)]
    public void Cobranca_travada_nao_muda(string status, string? meio, bool cartao, bool link, bool analise) =>
        Assert.NotNull(MudancaDeValor.Impedimento(status, meio, cartao, link, analise));
}
