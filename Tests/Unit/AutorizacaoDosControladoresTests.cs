using System;
using System.Linq;
using System.Reflection;
using APIBack.ComprasZippy;
using Xunit;
using DoAspNet = Microsoft.AspNetCore.Authorization.AuthorizeAttribute;
using DaCasa = APIBack.Attributes.AuthorizeAttribute;

namespace APIBack.Tests.Unit;

/// <summary>
/// O servidor nao registra esquema de autenticacao do ASP.NET: quem entra e o JwtAuthenticationMiddleware.
/// Um [Authorize] do ASP.NET nesse cenario responde 500 (INTERNAL_ERROR) em toda chamada, logado ou nao.
/// </summary>
public class AutorizacaoDosControladoresTests
{
    private const BindingFlags Declarados = BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;

    [Fact]
    public void Nenhum_controlador_usa_o_authorize_do_aspnet()
    {
        var erradas = typeof(GestaoComprasZippyController).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(Declarados).Cast<MemberInfo>().Prepend(t))
            .Where(m => m.GetCustomAttributes(inherit: false).OfType<DoAspNet>().Any())
            .Select(m => m is Type ? m.Name : $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        Assert.True(erradas.Count == 0, "Troque pelo APIBack.Attributes.Authorize: " + string.Join(", ", erradas));
    }

    [Theory]
    [InlineData(typeof(GestaoComprasZippyController))]
    [InlineData(typeof(ComprasZippyConfirmarController))]
    public void Rotas_com_login_das_compras_usam_o_authorize_da_casa(Type controlador) =>
        Assert.NotEmpty(controlador.GetCustomAttributes<DaCasa>());
}
