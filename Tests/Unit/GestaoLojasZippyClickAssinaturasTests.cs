using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Controllers;
using APIBack.Payments.Apps;
using APIBack.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Cancelar todas as assinaturas de uma loja (golpe): quem pode, em qual loja, e com a quantidade que a pessoa viu.</summary>
public class GestaoLojasZippyClickAssinaturasTests
{
    private static readonly Guid Principal = Guid.NewGuid(), Outra = Guid.NewGuid();
    private readonly Mock<IAppsPagamentosService> _pagamentos = new();
    private readonly AppSistemaAtual _atual = new();

    private GestaoLojasZippyClickController Rota(bool super, Guid empresaDaVez)
    {
        var lojas = new Mock<ILojasZippyClickService>();
        lojas.Setup(l => l.ObterAsync(Outra, It.IsAny<CancellationToken>())).ReturnsAsync(new LojaZippyClick { Id = Outra, Ligada = false });
        _pagamentos.Setup(p => p.AssinaturasDaLojaAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new AssinaturasDaLojaDto { Ativas = 3 });
        _pagamentos.Setup(p => p.CancelarTodasAsync(3, 7, It.IsAny<CancellationToken>())).ReturnsAsync(new AssinaturasDaLojaDto { Canceladas = 3 });
        var apps = new AppsPagamentosOptions();
        apps.Sistemas["produtos"] = new AppSistema { Chave = new string('x', AppSistema.ChaveMinima), IdEstabelecimento = Principal, RetornoUrl = "https://exemplo.test/volta" };
        var c = new DefaultHttpContext();
        c.Items["UserId"] = 7; c.Items["EstabelecimentoId"] = empresaDaVez; c.Items["IsSuperAdmin"] = super;
        return new(lojas.Object, _pagamentos.Object, _atual, Microsoft.Extensions.Options.Options.Create(apps)) { ControllerContext = new() { HttpContext = c } };
    }

    private static int Status(IActionResult r) => Assert.IsAssignableFrom<ObjectResult>(r).StatusCode ?? 200;

    [Fact]
    public async Task So_o_dono_da_plataforma_ve_e_cancela()
    {
        foreach (var c in new[] { Rota(false, PlatformAdministration.EstablishmentId), Rota(true, Outra) })
        {
            Assert.Equal(403, Status(await c.Assinaturas(Outra)));
            Assert.Equal(403, Status(await c.CancelarAssinaturas(Outra, new(3))));
        }
        _pagamentos.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Vale_para_loja_parada_e_nunca_para_a_principal_ou_a_que_nao_foi_liberada()
    {
        var c = Rota(true, PlatformAdministration.EstablishmentId);
        Assert.Equal(409, Status(await c.CancelarAssinaturas(Principal, new(3))));
        Assert.Equal(404, Status(await c.CancelarAssinaturas(Guid.NewGuid(), new(3))));
        _pagamentos.VerifyNoOtherCalls();
        Assert.Equal(200, Status(await c.Assinaturas(Outra)));
        Assert.Equal(200, Status(await c.CancelarAssinaturas(Outra, new(3))));
        Assert.Equal(Outra, _atual.Loja!.Id);
        _pagamentos.Verify(p => p.CancelarTodasAsync(3, 7, It.IsAny<CancellationToken>()), Times.Once());
    }
}
