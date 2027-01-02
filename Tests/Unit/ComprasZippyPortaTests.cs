using System;
using System.Collections.Generic;
using System.Linq;
using APIBack.ComprasZippy;
using APIBack.Payments.Apps;
using APIBack.Payments.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Só o servidor do ZippyClick cria loja na Gestão: a chave de outro sistema não passa da porta.</summary>
public sealed class ComprasZippyPortaTests
{
    private static readonly string DasLojas = new('a', AppSistema.ChaveMinima);
    private static readonly string DeOutro = new('b', AppSistema.ChaveMinima);

    private static IActionResult? Entrar(string? chave)
    {
        var apps = new AppsPagamentosOptions();
        apps.Sistemas["a"] = new AppSistema { Chave = DasLojas, IdEstabelecimento = Guid.NewGuid(), RetornoUrl = "https://exemplo.com/a" };
        apps.Sistemas["b"] = new AppSistema { Chave = DeOutro, IdEstabelecimento = Guid.NewGuid(), RetornoUrl = "https://exemplo.com/b" };
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(Microsoft.Extensions.Options.Options.Create(apps)).AddSingleton<AppSistemaAtual>().BuildServiceProvider()
        };
        if (chave != null) http.Request.Headers[ChaveDosAppsAttribute.Header] = chave;
        var c = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());
        new SistemaDasComprasAttribute().OnAuthorization(c);
        return c.Result;
    }

    [Fact]
    public void AChaveDoZippyClickEntra() => Assert.Null(Entrar(DasLojas));

    [Fact]
    public void AChaveDeOutroSistemaNaoCriaLoja() => Assert.IsType<NotFoundResult>(Entrar(DeOutro));

    [Fact]
    public void SemChaveOuComChaveErradaNaoEntra()
    {
        Assert.IsType<UnauthorizedObjectResult>(Entrar(null));
        Assert.IsType<UnauthorizedObjectResult>(Entrar(new string('c', AppSistema.ChaveMinima)));
    }

    /// <summary>Todas as rotas da compra ficam atrás dessa porta.</summary>
    [Fact]
    public void ARotaDaCompraUsaAPorta() => Assert.All(new[] { typeof(ComprasZippyController), typeof(APIBack.AtendimentoZippy.LinkDaCompraController) },
        c => Assert.Single(c.GetCustomAttributes(typeof(SistemaDasComprasAttribute), true).Cast<SistemaDasComprasAttribute>()));
}
