using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Controllers;
using APIBack.GestaoProdutos;
using APIBack.Payments.Conexao;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Trocar a conta muda para onde vai o dinheiro: quem pode, de qual loja, e o que o registro guarda.</summary>
public class ContaQueRecebeTests
{
    private static readonly Guid Loja = Guid.NewGuid(), Outra = Guid.NewGuid();
    private readonly Mock<IMercadoPagoConexaoLojaService> _conexao = new();
    private readonly Mock<IProdutosDigitaisService> _produtos = new();

    private GestaoProdutosContaController Rota(Guid loja, string? empresa, string? estab, bool super = false, bool configurar = true)
    {
        _produtos.Setup(p => p.Vende(Loja)).Returns(true);
        _produtos.Setup(p => p.AtendeAsync(Loja, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var c = new DefaultHttpContext();
        c.Items["UserId"] = 7; c.Items["EstabelecimentoId"] = loja; c.Items["IsSuperAdmin"] = super;
        c.Items["TipoAcessoEmpresa"] = empresa ?? ""; c.Items["TipoAcesso"] = estab ?? "";
        if (configurar) c.Items["Permissoes"] = new Dictionary<string, List<string>> { ["Configuracoes"] = new() { "configurar" } };
        var conta = new ContaQueRecebeService(_conexao.Object, new AssinaturasDosProdutos(_produtos.Object), _produtos.Object, null!);
        return new(conta, _produtos.Object, NullLogger<GestaoProdutosContaController>.Instance) { ControllerContext = new() { HttpContext = c } };
    }

    private static int Status(IActionResult r) => Assert.IsAssignableFrom<ObjectResult>(r).StatusCode ?? 200;

    [Theory]
    [InlineData("dono", null, false, true)]
    [InlineData("gerente_empresa", null, false, true)]
    [InlineData(null, "gerente_estabelecimento", false, true)]
    [InlineData(null, "atendente", false, false)]
    [InlineData("dono", null, true, false)] // o suporte da Zippy ve e confere, mas nao troca
    public async Task Dono_e_gerentes_trocam_e_o_registro_leva_quem_pediu(string? empresa, string? estab, bool super, bool pode)
    {
        var c = Rota(Loja, empresa, estab, super);
        var confirmou = estab != null; // o "vi quantas assinaturas ficam" chega ate a conexao, e so quando veio
        Assert.Equal(pode ? 200 : 403, Status(await c.Conectar(confirmou)));
        Assert.Equal(pode ? 200 : 403, Status(await c.Tentativa(Guid.NewGuid())));
        _conexao.Verify(x => x.ConectarAsync(Loja, 7, true, It.IsAny<CancellationToken>(), "produtos", confirmou), pode ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task Quem_tem_a_permissao_de_contas_exclui_e_o_servidor_dos_produtos_fica_sabendo()
    {
        _conexao.Setup(x => x.DesconectarAsync(Loja, 7, true, It.IsAny<CancellationToken>())).ReturnsAsync(new DesconectarResultado("desconectada"));
        _produtos.Setup(p => p.AcaoAsync(Loja, "conferir-conta", It.IsAny<JsonElement>(), 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProdutosResultado(200, JsonDocument.Parse("{}").RootElement.Clone(), null));

        var sem = Rota(Loja, null, "atendente");
        Assert.Equal(403, Status(await sem.Excluir(true)));

        var com = Rota(Loja, null, "atendente");
        com.HttpContext.Items["Permissoes"] = new Dictionary<string, List<string>> { ["Configuracoes"] = new() { "configurar", "gerenciar_contas" } };
        Assert.Equal(200, Status(await com.Excluir(true)));
        _conexao.Verify(x => x.DesconectarAsync(Loja, 7, true, It.IsAny<CancellationToken>()), Times.Once());
        _produtos.Verify(p => p.AcaoAsync(Loja, "conferir-conta", It.IsAny<JsonElement>(), 7, It.IsAny<CancellationToken>()), Times.Once());

        var suporte = Rota(Loja, "dono", null, super: true);
        Assert.Equal(403, Status(await suporte.Excluir(true)));
    }

    [Fact]
    public async Task Fora_da_loja_dona_ou_sem_a_permissao_nada_abre()
    {
        foreach (var c in new[] { Rota(Outra, "dono", null), Rota(Loja, "dono", null, configurar: false) })
            foreach (var r in new[] { await c.Ver(), await c.Conferir(), await c.Conectar(), await c.Tentativa(Guid.NewGuid()) })
                Assert.Equal(403, Status(r));
        _conexao.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(200, "{\"ativas\":4}", 4)]
    [InlineData(200, "{\"ok\":true}", null)]
    [InlineData(404, "{}", null)] // servidor dos produtos antigo: na duvida, nao libera a troca
    public async Task Conta_as_assinaturas_no_servidor_dos_produtos(int status, string corpo, int? esperado)
    {
        // Vale para a loja do sistema e para as liberadas: quem decide e o AtendeAsync.
        _produtos.Setup(p => p.AtendeAsync(Loja, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _produtos.Setup(p => p.AcaoAsync(Loja, "conta/assinaturas", It.IsAny<JsonElement>(), 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProdutosResultado(status, JsonDocument.Parse(corpo).RootElement.Clone(), null));
        var a = new AssinaturasDosProdutos(_produtos.Object);
        Assert.Equal(esperado, await a.AtivasAsync(Loja));
        Assert.Equal(0, await a.AtivasAsync(Outra));
    }
}
