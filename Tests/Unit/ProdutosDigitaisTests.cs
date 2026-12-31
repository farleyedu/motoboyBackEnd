using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Controllers;
using APIBack.GestaoProdutos;
using APIBack.Payments.Apps;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

public class ProdutosDigitaisTests
{
    private const string Chave = "chave-de-teste-0123456789abcdef0123456789";

    private static readonly Guid Loja = Guid.Parse("11111111-1111-1111-1111-111111111111"), Outra = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed class Falso : HttpMessageHandler, IHttpClientFactory
    {
        public readonly List<(string Url, string? Senha, string Corpo, string? Tipo)> Chamadas = new();
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string Resposta = "{\"ok\":true}";
        public Exception? Falha;
        public HttpClient CreateClient(string name) => new(this, false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Chamadas.Add((r.RequestUri!.ToString(), r.Headers.TryGetValues("X-Zippy-Gestor", out var s) ? string.Join("", s) : null,
                r.Content == null ? "" : await r.Content.ReadAsStringAsync(ct), r.Content?.Headers.ContentType?.MediaType));
            if (Falha != null) throw Falha;
            return new(Status) { Content = new StringContent(Resposta, Encoding.UTF8, "application/json") };
        }
    }

    private static ProdutosDigitaisService Servico(Falso f, bool ligado = true) => new(f, Microsoft.Extensions.Options.Options.Create(new AppsPagamentosOptions
    {
        Sistemas = ligado ? new() { ["mensagens"] = new AppSistema { Chave = Chave, IdEstabelecimento = Loja, RetornoUrl = "https://apps.teste/gestor" } } : new()
    }), NullLogger<ProdutosDigitaisService>.Instance);

    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    [Fact]
    public async Task Le_o_estado_com_a_senha_derivada_e_nunca_a_chave()
    {
        var f = new Falso();
        Assert.True((await Servico(f).EstadoAsync(Loja, default)).Ok);
        var c = Assert.Single(f.Chamadas);
        Assert.Equal("https://apps.teste/api/gestor/estado", c.Url);
        Assert.Matches("^[0-9a-f]{64}$", c.Senha);
        Assert.Equal(ProdutosDigitaisService.Senha(Chave), c.Senha);
        // O mesmo valor calculado pelo servidor dos apps (node:crypto). Se mudar de um lado, o outro para de abrir.
        Assert.Equal("74c75e4530a9a30072ee3f2e1aecedce41c8b737c2f2444d4b80090568b029bb", c.Senha);
    }

    [Theory]
    [InlineData("desligar")]
    [InlineData("receber")]
    [InlineData("conectar")]
    [InlineData("criar")]
    [InlineData("estado")]
    [InlineData("../pedido")]
    [InlineData("pdf/../desligar")]
    [InlineData("produto/apagar")]
    [InlineData("acesso/usar")]
    [InlineData("oferta/medir")]
    [InlineData("oferta/salvar/../../desligar")]
    [InlineData("acesso/link/../../entrar")]
    public async Task So_repassa_o_que_esta_na_lista(string rota)
    {
        var f = new Falso();
        Assert.Equal(404, (await Servico(f).AcaoAsync(Loja, rota, Json("{}"), 1, default)).Status);
        Assert.Empty(f.Chamadas);
    }

    [Fact]
    public async Task Repassa_o_pedido_de_um_novo_link_de_acesso()
    {
        var f = new Falso();
        await Servico(f).AcaoAsync(Loja, "acesso/link", Json("{\"venda\":\"a\"}"), 1, default);
        Assert.Equal(("https://apps.teste/api/gestor/acesso/link", "{\"venda\":\"a\"}"), (f.Chamadas[0].Url, f.Chamadas[0].Corpo));
    }

    [Theory]
    [InlineData("listar")]
    [InlineData("salvar")]
    [InlineData("ligar")]
    [InlineData("ordem")]
    [InlineData("tirar")]
    [InlineData("regras")]
    [InlineData("devolver")]
    public async Task Repassa_a_oferta_extra_so_para_o_sistema_da_loja(string acao)
    {
        var f = new Falso();
        Assert.True((await Servico(f).AcaoAsync(Loja, "oferta/" + acao, Json("{}"), 1, default)).Ok);
        Assert.Equal("https://apps.teste/api/gestor/oferta/" + acao, Assert.Single(f.Chamadas).Url);
        Assert.Equal(503, (await Servico(f).AcaoAsync(Outra, "oferta/" + acao, Json("{}"), 1, default)).Status);
        Assert.Single(f.Chamadas);
    }

    [Theory]
    [InlineData("produto/salvar")]
    [InlineData("produto/aparencia")]
    [InlineData("produto/cria-loja")]
    [InlineData("pixel/ver")]
    [InlineData("pixel/salvar")]
    [InlineData("pixel/tirar")]
    public async Task Repassa_as_acoes_do_produto_so_para_o_sistema_da_loja(string rota)
    {
        var f = new Falso();
        Assert.True((await Servico(f).AcaoAsync(Loja, rota, Json("{}"), 1, default)).Ok);
        Assert.Equal("https://apps.teste/api/gestor/" + rota, Assert.Single(f.Chamadas).Url);
        Assert.Equal(503, (await Servico(f).AcaoAsync(Outra, rota, Json("{}"), 1, default)).Status);
        Assert.Single(f.Chamadas);
    }

    [Fact]
    public async Task Repassa_o_corpo_e_o_pdf()
    {
        var f = new Falso();
        await Servico(f).AcaoAsync(Loja, "pdf/mudar", Json("{\"id\":\"a\",\"como\":\"tirar\"}"), 1, default);
        await Servico(f).EnviarArquivoAsync(Loja, new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1")), "application/pdf", 1, default);
        Assert.Equal(("https://apps.teste/api/gestor/pdf/mudar", "{\"id\":\"a\",\"como\":\"tirar\"}", "application/json"), (f.Chamadas[0].Url, f.Chamadas[0].Corpo, f.Chamadas[0].Tipo));
        Assert.Equal(("%PDF-1", "application/pdf"), (f.Chamadas[1].Corpo, f.Chamadas[1].Tipo));
    }

    [Fact]
    public async Task Falhas_viram_mensagem_e_nunca_401()
    {
        var f = new Falso { Status = HttpStatusCode.Unauthorized, Resposta = "{\"erro\":\"Entre de novo\"}" };
        var r = await Servico(f).EstadoAsync(Loja, default);
        Assert.Equal((502, "sem_acesso"), (r.Status, r.Codigo));
        f.Status = HttpStatusCode.Conflict; f.Resposta = "{\"erro\":\"O preço mudou\",\"precos\":{\"anual\":89.9}}";
        r = await Servico(f).AcaoAsync(Loja, "precos", Json("{}"), 1, default);
        Assert.Equal((409, "O preço mudou"), (r.Status, r.Erro));
        Assert.Equal(89.9, r.Dados!.Value.GetProperty("precos").GetProperty("anual").GetDouble());
        f.Status = HttpStatusCode.OK; f.Resposta = "<html>";
        Assert.Equal("fora_do_ar", (await Servico(f).EstadoAsync(Loja, default)).Codigo);
        f.Falha = new HttpRequestException("caiu");
        Assert.Equal("fora_do_ar", (await Servico(f).EstadoAsync(Loja, default)).Codigo);
        Assert.Equal((503, "nao_configurado"), ((await Servico(f, false).EstadoAsync(Loja, default)) is var n ? (n.Status, n.Codigo) : default));
    }

    [Fact]
    public async Task Cada_loja_so_alcanca_o_proprio_sistema()
    {
        const string outraChave = "outra-chave-de-teste-0123456789abcdef0123";
        var f = new Falso();
        var s = new ProdutosDigitaisService(f, Microsoft.Extensions.Options.Options.Create(new AppsPagamentosOptions
        {
            Sistemas = new()
            {
                ["mensagens"] = new AppSistema { Chave = Chave, IdEstabelecimento = Loja, RetornoUrl = "https://apps.teste/gestor" },
                ["outro"] = new AppSistema { Chave = outraChave, IdEstabelecimento = Outra, RetornoUrl = "https://outro.teste/gestor" }
            }
        }), NullLogger<ProdutosDigitaisService>.Instance);
        await s.EstadoAsync(Loja, default);
        await s.AcaoAsync(Outra, "produto/salvar", Json("{}"), 1, default);
        Assert.Equal(("https://apps.teste/api/gestor/estado", ProdutosDigitaisService.Senha(Chave)), (f.Chamadas[0].Url, f.Chamadas[0].Senha));
        Assert.Equal(("https://outro.teste/api/gestor/produto/salvar", ProdutosDigitaisService.Senha(outraChave)), (f.Chamadas[1].Url, f.Chamadas[1].Senha));
        Assert.Equal("https://outro.teste/gestor", s.GestorUrl(Outra));
        Assert.Equal("nao_configurado", (await s.EstadoAsync(Guid.NewGuid(), default)).Codigo);
        Assert.Equal(2, f.Chamadas.Count);
    }

    private static (ProdutosDigitaisService Servico, LojaZippyClick Loja) Liberada(Falso f)
    {
        var l = new LojaZippyClick { Id = Outra, Nome = "Outra", Ligada = true, TemCheckout = true };
        var lojas = new Moq.Mock<ILojasZippyClickService>();
        lojas.Setup(x => x.ObterAsync(Outra, Moq.It.IsAny<CancellationToken>())).ReturnsAsync(l);
        lojas.Setup(x => x.TemModuloAsync(Moq.It.IsAny<Guid>(), Moq.It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return (new(f, Microsoft.Extensions.Options.Options.Create(new AppsPagamentosOptions
        {
            Sistemas = new() { ["mensagens"] = new AppSistema { Chave = Chave, IdEstabelecimento = Loja, RetornoUrl = "https://apps.teste/gestor" } }
        }), NullLogger<ProdutosDigitaisService>.Instance, lojas.Object), l);
    }

    [Fact]
    public async Task A_loja_liberada_tem_porta_e_senha_so_dela()
    {
        var f = new Falso();
        var (s, l) = Liberada(f);
        await s.EstadoAsync(Loja, default);
        await s.EstadoAsync(Outra, default);
        await s.AcaoAsync(Outra, "produto/salvar", Json("{}"), 1, default);
        Assert.Equal(("https://apps.teste/api/gestor/estado", ProdutosDigitaisService.Senha(Chave)), (f.Chamadas[0].Url, f.Chamadas[0].Senha));
        Assert.Equal(("https://apps.teste/api/loja/estado", ProdutosDigitaisService.SenhaDaLoja(Chave, Outra)), (f.Chamadas[1].Url, f.Chamadas[1].Senha));
        Assert.Equal("https://apps.teste/api/loja/produto/salvar", f.Chamadas[2].Url);
        Assert.NotEqual(ProdutosDigitaisService.SenhaDaLoja(Chave, Loja), ProdutosDigitaisService.SenhaDaLoja(Chave, Outra));
        // As previas e as fotos dela abrem do mesmo servidor dos produtos.
        Assert.Equal("https://apps.teste/gestor", s.GestorUrl(Outra));
        Assert.False(s.Vende(Outra));
        Assert.True(await s.AtendeAsync(Outra, default));
        Assert.False(await s.EmPreparoAsync(Outra, default));

        // Quem nao foi liberada nao chama ninguem, mesmo tendo o modulo.
        var nenhuma = Guid.NewGuid();
        Assert.Equal((false, true), (await s.AtendeAsync(nenhuma, default), await s.EmPreparoAsync(nenhuma, default)));
        Assert.Equal("nao_configurado", (await s.EstadoAsync(nenhuma, default)).Codigo);
        Assert.Equal(3, f.Chamadas.Count);

        // Parada: so ver e cuidar de quem ja comprou.
        l.Ligada = false;
        Assert.Equal((403, "loja_parada"), (await s.AcaoAsync(Outra, "produto/salvar", Json("{}"), 1, default)) is var r ? (r.Status, r.Codigo) : default);
        Assert.Equal(3, f.Chamadas.Count);
        Assert.True((await s.EstadoAsync(Outra, default)).Ok);
        Assert.True((await s.AcaoAsync(Outra, "acesso/link", Json("{}"), 1, default)).Ok);

        // Servidor dos produtos ainda antigo.
        f.Status = HttpStatusCode.NotFound; f.Resposta = "{\"erro\":\"Não encontrado\"}";
        Assert.Equal("em_preparo", (await s.EstadoAsync(Outra, default)).Codigo);
        Assert.Equal(new APIBack.Service.FatosZippyClick(), await new FatosZippyClickLeitor(s).LerAsync(Outra, default));
        f.Status = HttpStatusCode.OK; f.Resposta = "{\"produtoPublicado\":true,\"compraDeTeste\":false,\"pixelLigado\":\"x\"}";
        Assert.Equal(new APIBack.Service.FatosZippyClick(true, false, null, null), await new FatosZippyClickLeitor(s).LerAsync(Outra, default));
    }

    private static GestaoProdutosController Rota(Falso f, Guid loja, bool superAdmin = false, string? permissao = null)
    {
        var c = new DefaultHttpContext();
        c.Items["UserId"] = 7; c.Items["EstabelecimentoId"] = loja; if (superAdmin) c.Items["IsSuperAdmin"] = true;
        if (permissao != null) c.Items["Permissoes"] = new Dictionary<string, List<string>> { ["Configuracoes"] = new() { permissao } };
        return new(Servico(f)) { ControllerContext = new() { HttpContext = c } };
    }

    private static async Task<bool> Vende(GestaoProdutosController c) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await c.Acesso()).Value).GetRawText().Contains("\"vende\":true");

    [Fact]
    public async Task So_abre_na_loja_dona_e_para_quem_cuida_dela()
    {
        var f = new Falso();
        // Nem o dono da plataforma ve daqui de fora: ele entra na loja.
        foreach (var c in new[] { Rota(f, APIBack.Security.PlatformAdministration.EstablishmentId, true), Rota(f, Outra, true), Rota(f, Loja) })
        {
            Assert.False(await Vende(c));
            Assert.Equal(403, Assert.IsType<ObjectResult>(await c.Obter()).StatusCode);
            Assert.Equal(403, Assert.IsType<ObjectResult>(await c.Acao("precos", Json("{}"))).StatusCode);
            Assert.Equal(403, Assert.IsType<ObjectResult>(await c.Arquivo()).StatusCode);
        }
        Assert.Empty(f.Chamadas);
        foreach (var c in new[] { Rota(f, Loja, true), Rota(f, Loja, permissao: "configurar") })
        {
            Assert.True(await Vende(c));
            Assert.IsType<OkObjectResult>(await c.Obter());
        }
        Assert.Equal(2, f.Chamadas.Count);
    }

    [Theory]
    [InlineData("application/pdf", 200)]
    [InlineData("image/webp", 200)]
    [InlineData("image/svg+xml", 415)]
    [InlineData("text/html", 415)]
    [InlineData(null, 415)]
    public async Task Arquivo_so_pdf_ou_foto(string? tipo, int esperado)
    {
        var f = new Falso();
        var c = Rota(f, Loja, true);
        c.Request.ContentType = tipo; c.Request.Body = new MemoryStream(new byte[] { 1 });
        Assert.Equal(esperado, Assert.IsAssignableFrom<ObjectResult>(await c.Arquivo()).StatusCode ?? 200);
        if (esperado == 200) Assert.Equal(tipo, Assert.Single(f.Chamadas).Tipo); else Assert.Empty(f.Chamadas);
    }
}
