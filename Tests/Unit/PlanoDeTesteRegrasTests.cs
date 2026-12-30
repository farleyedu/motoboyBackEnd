using APIBack.Model.Gestao;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Regras puras do plano de teste: opções do cadastro e qual lista de módulos vale.</summary>
public sealed class PlanoDeTesteRegrasTests
{
    [Theory]
    [InlineData(null, "padrao")]
    [InlineData("", "padrao")]
    [InlineData(" Personalizado ", "personalizado")]
    [InlineData("nenhum", "nenhum")]
    [InlineData("outro", null)]
    public void O_cadastro_aceita_tres_opcoes_e_o_padrao_vem_marcado(string? entrada, string? esperado) =>
        Assert.Equal(esperado, ModosDoTeste.Normalizar(entrada));

    [Theory]
    [InlineData("implantacao", null, true)]
    [InlineData("teste", null, true)]
    [InlineData("ativo", null, false)]
    [InlineData("bloqueado", null, false)]
    [InlineData("implantacao", "sem", false)]
    [InlineData("teste", "sem", false)]
    [InlineData("ativo", "fixo", true)]
    [InlineData("bloqueado", "fixo", true)]
    public void A_escolha_da_loja_decide_qual_lista_vale(string situacao, string? uso, bool usaTeste) =>
        Assert.Equal(usaTeste, ModulosVigentes.UsaListaDoTeste(situacao, uso));

    [Fact]
    public void A_lista_do_teste_leva_geral_e_as_dependencias() =>
        Assert.Equal(new[] { "DELIVERY", "GERAL", "MAPA", "PEDIDOS", "REMUNERACAO" }, PlanoDeTeste.Completar(new[] { "REMUNERACAO" }));

    [Theory]
    [InlineData("Delivery", true)]
    [InlineData("iFood", true)]
    [InlineData("inexistente", false)]
    [InlineData("", false)]
    public void So_aceita_modulo_conhecido(string nome, bool conhecido) =>
        Assert.Equal(conhecido, PlanoDeTeste.ModuloConhecido(nome));

    [Fact]
    public void Loja_so_ZippyClick_testa_os_modulos_dela_e_com_entrega_junto_soma()
    {
        var padrao = new[] { "PEDIDOS", "DELIVERY" };
        Assert.Equal(new[] { "GERAL", "ZC_CHECKOUT" }, ZippyClickModulos.ListaDoTeste(padrao, new[] { "GERAL", "ZC_CHECKOUT" }));
        Assert.Equal(new[] { "PEDIDOS", "DELIVERY", "ZC_PAGINA" }, ZippyClickModulos.ListaDoTeste(padrao, new[] { "PEDIDOS", "ZC_PAGINA" }));
        Assert.Equal(padrao, ZippyClickModulos.ListaDoTeste(padrao, new[] { "PEDIDOS" }));
        Assert.Equal(padrao, ZippyClickModulos.ListaDoTeste(padrao, null));
    }
}
