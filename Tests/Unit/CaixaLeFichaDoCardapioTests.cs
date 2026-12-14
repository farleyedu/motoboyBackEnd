using System;
using System.Collections.Generic;
using System.Linq;
using APIBack.Attributes;
using APIBack.Controllers;
using APIBack.Security;
using APIBack.Service;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>
/// Prompt 26, item 1: o operador de caixa vende no balcão (Caixa.lancar) e precisa ler a ficha do cardápio,
/// sem ganhar Delivery.criar_pedido.
/// </summary>
public class CaixaLeFichaDoCardapioTests
{
    private static RequirePermissionAttribute FiltroDaFicha() =>
        typeof(CardapioFichaController).GetMethod(nameof(CardapioFichaController.GetFicha))!
            .GetCustomAttributes(typeof(RequirePermissionAttribute), false).Cast<RequirePermissionAttribute>().Single();

    private static IActionResult? Rodar(Dictionary<string, string[]> permissoes, params string[] desligadas)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        http.Items["UserId"] = 42;
        http.Items["IsSuperAdmin"] = false;
        http.Items["Permissoes"] = permissoes.ToDictionary(p => p.Key, p => p.Value.ToList());
        if (desligadas.Length > 0) http.Items[FuncoesDaLoja.ItemContexto] = desligadas;
        var contexto = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());
        FiltroDaFicha().OnAuthorization(contexto);
        return contexto.Result;
    }

    [Fact]
    public void Operador_de_caixa_padrao_le_a_ficha()
    {
        var padrao = GestaoPapeis.PermissoesPadrao(GestaoPapeis.OperadorCaixa);
        Assert.False(padrao.ContainsKey("Delivery")); // continua sem o Delivery
        Assert.Null(Rodar(padrao));
    }

    [Fact]
    public void Atendente_com_criar_pedido_continua_lendo() =>
        Assert.Null(Rodar(new() { ["Delivery"] = new[] { "visualizar", "criar_pedido" } }));

    [Fact]
    public void Quem_so_ve_o_caixa_sem_lancar_nao_le() =>
        Assert.IsType<JsonResult>(Rodar(new() { ["Caixa"] = new[] { "visualizar" } }));

    [Fact]
    public void Criar_pedido_desligado_na_loja_nao_tranca_o_balcao_do_caixa() =>
        Assert.Null(Rodar(new() { ["Caixa"] = new[] { "visualizar", "lancar" } }, FuncoesDaLoja.CriarPedido));
}
