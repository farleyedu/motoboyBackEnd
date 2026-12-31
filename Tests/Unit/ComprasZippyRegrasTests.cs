using System;
using System.Linq;
using APIBack.ComprasZippy;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit;

public sealed class ComprasZippyRegrasTests
{
    // 1º de março de 2027, 23h30 em São Paulo (já é dia 2 em UTC).
    private static readonly DateTimeOffset Noite = new(2027, 3, 2, 2, 30, 0, TimeSpan.Zero);

    [Fact]
    public void OTesteContaDiasDeSaoPaulo()
    {
        var fim = CompraRegras.FimDoTeste(Noite, 15);
        Assert.Equal(new DateOnly(2027, 3, 16), FusoComercial.Data(fim));
        Assert.Equal(FusoComercial.InicioDoDia(new DateOnly(2027, 3, 16)), fim);
        Assert.Null(CompraRegras.DiasParaAvisar(fim, fim.AddDays(-6)));
        Assert.Equal(new int?[] { 5, 4, 3, 2, 1 }, Enumerable.Range(1, 5).Select(i => CompraRegras.DiasParaAvisar(fim, fim.AddDays(-6 + i))));
        Assert.Null(CompraRegras.DiasParaAvisar(fim, fim));
    }

    [Fact]
    public void ATolerancia3DiasSoAcabaNoQuarto()
    {
        var vence = FusoComercial.InicioDoDia(new DateOnly(2027, 3, 16));
        Assert.False(CompraRegras.PassouDaTolerancia(vence, vence.AddDays(4).AddMinutes(-1)));
        Assert.True(CompraRegras.PassouDaTolerancia(vence, vence.AddDays(4)));
    }

    [Theory]
    [InlineData("(34) 99999-0001", "34999990001")]
    [InlineData("+55 34 99999-0001", "34999990001")]
    [InlineData("34 9999-0001", "34999990001")]
    public void OMesmoWhatsappNaoViraDuasPessoas(string digitado, string certo) => Assert.Equal(certo, CompraRegras.Whatsapp(digitado));

    [Theory]
    [InlineData("")]
    [InlineData("999990001")]
    [InlineData("349999900012345")]
    public void WhatsappErradoNaoPassa(string digitado) => Assert.Throws<PagamentoException>(() => CompraRegras.Whatsapp(digitado));

    [Fact]
    public void EmailENomeSaoArrumados()
    {
        Assert.Equal("ana@exemplo.com", CompraRegras.Email("  Ana@Exemplo.com "));
        Assert.Throws<PagamentoException>(() => CompraRegras.Email("ana@"));
        Assert.Equal("Ana Souza", CompraRegras.Nome(" Ana \n  Souza "));
        Assert.Throws<PagamentoException>(() => CompraRegras.Nome("A"));
    }

    [Theory]
    [InlineData("GET", "/api/pedido/lista", true)]
    [InlineData("PUT", "/api/v2/delivery/pedidos/123/status", true)]
    [InlineData("POST", "/api/v2/delivery/pedidos", false)]
    [InlineData("POST", "/api/v2/delivery/pedidos/123/reabrir", false)]
    [InlineData("POST", "/api/pedido", false)]
    [InlineData("POST", "/api/v2/cardapio/produtos/123", false)]
    public void PausadaTerminaOsPedidosMasNaoAbreNovos(string metodo, string rota, bool pode) =>
        Assert.Equal(pode, SituacaoComercialRules.PermitidoNaPausaPorPagamento(rota, metodo));

    [Fact]
    public void AReservaNaoMostraALojaNemAProximaCobranca()
    {
        var f = new FatosDaCompra { C = new CompraRowZippy { Compra = Guid.NewGuid(), EstabelecimentoId = Guid.NewGuid(), Forma = "cartao", Fase = FaseCompra.Reservada, Tentativa = TentativaCartao.Recusada },
            LojaNome = "Loja de Ana", CobrancaVence = Noite.AddDays(15) };
        var s = CompraRegras.Situacao(f, Noite);
        Assert.Equal("recusada", s.Estado);
        Assert.Null(s.LojaId);
        Assert.Null(s.LojaNome);
        Assert.Null(s.ProximaCobranca);
    }
}
