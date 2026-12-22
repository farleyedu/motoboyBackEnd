using System;
using System.Net;
using System.Reflection;
using System.Text;
using APIBack.Controllers;
using APIBack.Seguranca;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>
/// Rate limit da autenticacao (bloco B da auditoria): extracao do e-mail do corpo, chave de particao IP+e-mail e os
/// endpoints de login/refresh/esqueci-senha marcados com a politica. Sem servidor nem banco.
/// </summary>
public sealed class RateLimitAutenticacaoTests
{
    [Fact]
    public void ExtrairEmail_le_e_normaliza_o_campo_email()
    {
        var corpo = Encoding.UTF8.GetBytes("{\"email\":\"  Joao@Dominio.COM \",\"senha\":\"x\"}");
        Assert.Equal("joao@dominio.com", RateLimitAutenticacao.ExtrairEmail(corpo));
    }

    [Fact]
    public void ExtrairEmail_aceita_a_variante_com_E_maiusculo()
    {
        var corpo = Encoding.UTF8.GetBytes("{\"Email\":\"a@b.com\"}");
        Assert.Equal("a@b.com", RateLimitAutenticacao.ExtrairEmail(corpo));
    }

    [Theory]
    [InlineData("{\"senha\":\"x\"}")]
    [InlineData("nao e json")]
    [InlineData("")]
    public void ExtrairEmail_sem_email_valido_devolve_nulo(string texto)
    {
        Assert.Null(RateLimitAutenticacao.ExtrairEmail(Encoding.UTF8.GetBytes(texto)));
    }

    [Fact]
    public void ChaveDeParticao_combina_ip_e_email_quando_ha_email()
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("8.8.8.8");
        ctx.Items[RateLimitAutenticacao.ChaveEmailItem] = "joao@x.com";
        Assert.Equal("8.8.8.8|joao@x.com", RateLimitAutenticacao.ChaveDeParticao(ctx));
    }

    [Fact]
    public void ChaveDeParticao_usa_so_o_ip_quando_nao_ha_email()
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("8.8.8.8");
        Assert.Equal("8.8.8.8", RateLimitAutenticacao.ChaveDeParticao(ctx));
    }

    [Theory]
    [InlineData(typeof(AuthController), "Login")]
    [InlineData(typeof(AuthController), "Refresh")]
    [InlineData(typeof(AcessoController), "EsqueciSenha")]
    public void Endpoints_de_autenticacao_tem_a_politica_de_rate_limit(Type controller, string metodo)
    {
        var acao = controller.GetMethod(metodo);
        Assert.NotNull(acao);
        var attr = acao!.GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.NotNull(attr);
        Assert.Equal(RateLimitAutenticacao.Politica, attr!.PolicyName);
    }
}
