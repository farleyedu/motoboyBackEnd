using System.Linq;
using APIBack.Security;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit;

public class FuncoesDaLojaTests
{
    [Fact]
    public void Funcao_desligada_sai_das_permissoes_de_todos_os_papeis()
    {
        var desligadas = new[] { FuncoesDaLoja.CriarPedido, "CardapioWeb.publicar", FuncoesDaLoja.CaixaFechar };
        var modulos = new[] { "PEDIDOS", "CARDAPIO", "CARDAPIOWEB", "FINANCEIRO" };

        var dono = EstablishmentPermissions.ResolveForAccess(null, modulos, "dono", null, desligadas);
        var atendente = EstablishmentPermissions.ResolveForAccess(
            "{\"Delivery\":[\"visualizar\",\"criar_pedido\"]}", modulos, null, "atendente", desligadas);

        Assert.DoesNotContain("criar_pedido", dono["Delivery"]);
        Assert.Contains("editar_pedido", dono["Delivery"]);
        Assert.DoesNotContain("publicar", dono["CardapioWeb"]);
        Assert.DoesNotContain("fechar", dono["Caixa"]);
        Assert.Equal(new[] { "visualizar" }, atendente["Delivery"]);
    }

    [Fact]
    public void Toda_funcao_do_catalogo_e_uma_permissao_que_existe()
    {
        var catalogo = EstablishmentPermissions.Catalog();
        Assert.All(FuncoesDaLoja.Catalogo, f =>
        {
            var partes = f.Chave.Split('.');
            Assert.Contains(partes[1], catalogo[partes[0]]);
        });
    }

    [Theory]
    [InlineData("/api/gestao/caixa/movimentos", "POST", "Caixa.lancar")]
    [InlineData("/api/gestao/caixa/fechar", "POST", "Caixa.fechar")]
    [InlineData("/api/gestao/caixa/balcao", "POST", "Caixa.lancar,Delivery.criar_pedido")]
    [InlineData("/api/gestao/estoque/inventario", "POST", "Estoque.contar")]
    [InlineData("/api/gestao/estoque/baixa-vendas", "POST", "Estoque.confirmar")]
    [InlineData("/api/gestao/estoque/baixa-vendas/previa", "POST", "")]
    [InlineData("/api/gestao/compras/abc/itens/1/conferencia", "POST", "Estoque.confirmar")]
    [InlineData("/api/gestao/caixa/dias/2026-11-30", "GET", "")]
    [InlineData("/api/gestao/caixa/config", "PUT", "")]
    public void Caixa_e_estoque_travam_pela_rota(string rota, string metodo, string funcoes) =>
        Assert.Equal(funcoes, string.Join(",", FuncoesDaLoja.PorRota(rota, metodo)));

    [Fact]
    public void Conjuntos_acumulam_e_o_sugerido_cai_em_partida()
    {
        var nomes = ConjuntosDeModulos.Todos.ToDictionary(c => c.Chave, c => c.Modulos);

        Assert.Equal(7, nomes["partida"].Count);
        Assert.Equal(new[] { "Mapa" }, nomes["rota"].Except(nomes["partida"]));
        Assert.Equal(new[] { "Delivery", "Remuneracao" }, nomes["turbo"].Except(nomes["rota"]));
        Assert.Equal(new[] { "Inteligencia" }, nomes["frota"].Except(nomes["turbo"]));
        Assert.Empty(nomes["personalizado"]);
        Assert.Equal("turbo", ConjuntosDeModulos.Sugerido("turbo"));
        Assert.Equal("partida", ConjuntosDeModulos.Sugerido(null));
    }
}
