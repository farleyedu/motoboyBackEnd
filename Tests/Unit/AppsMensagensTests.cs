using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Atendimento.Templates;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Services;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using APIBack.Security;
using APIBack.Service;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

public class AppsMensagensTests
{
    private const string Codigo = "0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly Guid Loja = Guid.NewGuid();

    private sealed class Meta(Func<HttpResponseMessage> resposta) : HttpMessageHandler
    {
        public string? Corpo;
        public string? Url;
        public int Chamadas;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Chamadas++;
            Url = request.RequestUri!.ToString();
            if (request.Content != null) Corpo = await request.Content.ReadAsStringAsync(ct);
            return resposta();
        }
    }

    /// <summary>Guarda em memoria com a mesma regra do banco: uma linha por loja + referencia.</summary>
    private sealed class Guarda : IAvisoCompraStore
    {
        public AvisoCompraConfig Config = new() { Ligado = true, LojaNome = "Doces da Ana" };
        public readonly Dictionary<(Guid, Guid), AvisoEnvio> Envios = new();
        public readonly List<string> Mudancas = new();
        public int Testes;

        public Task<AvisoCompraConfig> ConfigAsync(Guid? loja, CancellationToken ct = default) => Task.FromResult(Config);
        public Task<(bool Novo, AvisoEnvio Envio)> IniciarAsync(Guid loja, Guid referencia, Guid compra, bool teste, CancellationToken ct = default)
        {
            if (Envios.TryGetValue((loja, referencia), out var ja)) return Task.FromResult((false, ja));
            return Task.FromResult((true, Envios[(loja, referencia)] = new AvisoEnvio { Id = Guid.NewGuid(), Referencia = referencia }));
        }
        public Task ConcluirAsync(Guid id, string estado, string? motivo, string? wamid)
        {
            var e = Envios.Values.Single(x => x.Id == id);
            (e.Estado, e.Motivo) = (estado, motivo);
            return Task.CompletedTask;
        }
        public Task<bool> AplicarReciboAsync(string wamid, Guid? envio, string status, string? motivo, CancellationToken ct = default) { Mudancas.Add($"{wamid}|{envio}|{status}|{motivo}"); return Task.FromResult(true); }
        public Task<IReadOnlyList<AvisoEnvio>> MudancasAsync(Guid loja, DateTime desde, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AvisoEnvio>>(Envios.Where(e => e.Key.Item1 == loja).Select(e => e.Value).ToList());
        public Task<IReadOnlyList<AvisoLojaMes>> MesAsync(IReadOnlyCollection<Guid> lojas, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AvisoLojaMes>>(new[] { new AvisoLojaMes { Id = Loja, Nome = "Doces da Ana", Enviadas = 7, Falhas = 2, Duvidas = 1 } });
        public Task<int> TestesNaHoraAsync(CancellationToken ct = default) => Task.FromResult(Testes);
        public Task SalvarLigadoAsync(bool ligado, int usuario, CancellationToken ct = default) { Config.Ligado = ligado; return Task.CompletedTask; }
        public Task SalvarCanalAsync(Guid canal, int usuario, CancellationToken ct = default) { Config.IdCanal = canal; return Task.CompletedTask; }
        public Task SalvarParadaAsync(Guid loja, bool parada, int usuario, CancellationToken ct = default) { Mudancas.Add($"{loja}={parada}"); return Task.CompletedTask; }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string corpo) => new(status) { Content = new StringContent(corpo) };
    private static HttpResponseMessage Aceita() => Json(HttpStatusCode.OK, "{\"messages\":[{\"id\":\"wamid.1\"}]}");

    private static CanalWhatsapp Oficial() => new()
    {
        Id = Guid.NewGuid(), IdEstabelecimento = PlatformAdministration.EstablishmentId, PhoneNumberId = "821317791056700", NumeroE164 = "+5534999990000", Status = StatusCanal.Ativo
    };

    private sealed class Cenario
    {
        public readonly Guarda Guarda = new();
        public CanalWhatsapp Canal = Oficial();
        public MetaTemplate? Modelo = Aprovado();
        public string Pagina = "<meta name=\"zippy-pagina\" content=\"compra\">";
        private readonly Meta _meta;
        private readonly Mock<ICanalRepository> _canais = new();

        public Cenario(Meta meta)
        {
            _meta = meta;
            Guarda.Config.IdCanal = Canal.Id;
            _canais.Setup(c => c.ObterAsync(It.IsAny<Guid>())).ReturnsAsync((Guid id) => id == Canal.Id ? Canal : null);
            _canais.Setup(c => c.ListarPorLojaAsync(PlatformAdministration.EstablishmentId)).ReturnsAsync(() => new[] { Canal });
        }

        private AvisoCompraEnvio Envio()
        {
            var http = new Mock<IHttpClientFactory>();
            http.Setup(h => h.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(_meta, false));
            var token = new Mock<IWhatsAppTokenProvider> { DefaultValue = DefaultValue.Empty };
            token.Setup(t => t.GetAccessToken()).Returns("token-de-teste");
            var sender = new WhatsAppSender(http.Object, token.Object, _canais.Object, Mock.Of<ITokenProtector>(), Mock.Of<IMessageService>(),
                new ConfigurationBuilder().Build(), NullLogger<WhatsAppSender>.Instance, Mock.Of<ISimulatedCustomerGuard>());
            return new AvisoCompraEnvio(Guarda, sender, Microsoft.Extensions.Options.Options.Create(new AvisoCompraOptions()), NullLogger<AvisoCompraEnvio>.Instance);
        }

        public AppsMensagensService Servico(Guid? loja = null) =>
            new(new AppSistemaAtual { Sistema = new AppSistema { IdEstabelecimento = loja ?? Loja } }, Guarda, _canais.Object, Envio());

        /// <summary>Outra loja, liberada pela Gestao, no mesmo sistema.</summary>
        public AppsMensagensService DaLiberada(Guid loja) =>
            new(new AppSistemaAtual { Sistema = new AppSistema { IdEstabelecimento = Loja }, Loja = new LojaZippyClick { Id = loja, Nome = "Outra" } }, Guarda, _canais.Object, Envio());

        public AvisoCompraPainelService Painel()
        {
            var http = new Mock<IHttpClientFactory>();
            http.Setup(h => h.CreateClient(AvisoCompraPainelService.Cliente)).Returns(() => new HttpClient(new Meta(() => Json(HttpStatusCode.OK, Pagina)), false));
            var modelos = new Mock<ITemplatesWhatsappService>();
            modelos.Setup(m => m.ConsultarNaMetaAsync(It.IsAny<CanalWhatsapp>(), "compra_aprovada_link", "pt_BR")).ReturnsAsync(() => Modelo);
            var apps = new AppsPagamentosOptions { Sistemas = { ["x"] = new AppSistema { Chave = new string('a', 40), IdEstabelecimento = Loja, RetornoUrl = "https://apps.teste/gestor" } } };
            return new AvisoCompraPainelService(Guarda, _canais.Object, modelos.Object, http.Object, Envio(), Microsoft.Extensions.Options.Options.Create(new AvisoCompraOptions()), Microsoft.Extensions.Options.Options.Create(apps), NullLogger<AvisoCompraPainelService>.Instance);
        }
    }

    private static MetaTemplate Aprovado(string status = "APPROVED", string categoria = "UTILITY", string? corpo = null, string url = "https://compra.zippygo.com.br/#{{1}}") =>
        new("1", "compra_aprovada_link", "pt_BR", status, categoria, null, null, JsonSerializer.SerializeToElement(new object[]
        {
            new { type = "BODY", text = corpo ?? AvisoCompraTexto.Corpo }, new { type = "FOOTER", text = AvisoCompraTexto.Rodape },
            new { type = "BUTTONS", buttons = new[] { new { type = "URL", text = AvisoCompraTexto.Botao, url } } }
        }));

    private static AppsAvisoCompraRequest Pedido(string? telefone = "34998210112", string? codigo = Codigo, string? nome = "Maria", string? produto = "Curso de Bolos") =>
        new() { Referencia = Guid.NewGuid(), Compra = Guid.NewGuid(), Telefone = telefone, Codigo = codigo, Nome = nome, Produto = produto };

    [Fact]
    public async Task Envia_pelo_numero_escolhido_com_nome_produto_loja_e_o_codigo_so_no_botao()
    {
        var meta = new Meta(Aceita);
        var c = new Cenario(meta);
        Assert.Equal("enviado", (await c.Servico().AvisarCompraAsync(Pedido(), default)).Estado);
        Assert.Contains("/821317791056700/messages", meta.Url);
        using var d = JsonDocument.Parse(meta.Corpo!);
        Assert.StartsWith("55", d.RootElement.GetProperty("to").GetString());
        Assert.Equal("aviso_compra:" + c.Guarda.Envios.Values.Single().Id, d.RootElement.GetProperty("biz_opaque_callback_data").GetString());
        var t = d.RootElement.GetProperty("template");
        Assert.Equal("compra_aprovada_link", t.GetProperty("name").GetString());
        Assert.Equal("pt_BR", t.GetProperty("language").GetProperty("code").GetString());
        var partes = t.GetProperty("components").EnumerateArray().ToList();
        Assert.Equal(new[] { "Maria", "Curso de Bolos", "Doces da Ana" }, partes[0].GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("text").GetString()));
        Assert.Equal("url", partes[1].GetProperty("sub_type").GetString());
        Assert.Equal(Codigo, partes[1].GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_mesma_referencia_nunca_manda_duas_mensagens()
    {
        var meta = new Meta(Aceita);
        var c = new Cenario(meta);
        var p = Pedido();
        await c.Servico().AvisarCompraAsync(p, default);
        Assert.Equal("enviado", (await c.Servico().AvisarCompraAsync(p, default)).Estado);
        Assert.Equal(1, meta.Chamadas);
        c.Guarda.Envios.Values.Single().Estado = "enviando"; // caiu no meio: nao da para saber
        Assert.Equal("incerto", (await c.Servico().AvisarCompraAsync(p, default)).Estado);
        Assert.Equal(1, meta.Chamadas);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Desligado_ou_loja_parada_nada_sai(bool ligado, bool parada)
    {
        var meta = new Meta(() => throw new InvalidOperationException());
        var c = new Cenario(meta);
        (c.Guarda.Config.Ligado, c.Guarda.Config.Parada) = (ligado, parada);
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => c.Servico().AvisarCompraAsync(Pedido(), default));
        Assert.Equal((409, PagamentoCodigos.AvisoDesligado), (ex.Http, ex.Codigo));
        Assert.Equal(0, meta.Chamadas);
        Assert.Empty(c.Guarda.Envios);
        Assert.False((await c.Servico().AvisosAsync(DateTime.UtcNow, default)).Ligado);
    }

    [Theory]
    [InlineData("sem numero")]
    [InlineData("central")]
    [InlineData("de teste")]
    [InlineData("de uma loja")]
    [InlineData("inativo")]
    public async Task So_sai_por_numero_oficial_da_Zippy_em_uso(string caso)
    {
        var meta = new Meta(() => throw new InvalidOperationException());
        var c = new Cenario(meta);
        if (caso == "sem numero") c.Guarda.Config.IdCanal = null;
        if (caso == "central") c.Canal.Central = true;
        if (caso == "de teste") c.Canal.Teste = true;
        if (caso == "de uma loja") c.Canal.IdEstabelecimento = Guid.NewGuid();
        if (caso == "inativo") c.Canal.Status = StatusCanal.Inativo;
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => c.Servico().AvisarCompraAsync(Pedido(), default));
        Assert.Equal(503, ex.Http);
        Assert.Equal(0, meta.Chamadas);
    }

    [Theory]
    [InlineData("123", Codigo)]
    [InlineData(null, Codigo)]
    [InlineData("5534998210112", Codigo)]
    [InlineData("34998210112", "curto")]
    [InlineData("34998210112", "0123456789abcdef0123456789abcdef/../../outro")]
    [InlineData("34998210112", null)]
    public async Task Telefone_ou_codigo_ruim_e_recusado(string? telefone, string? codigo)
    {
        var meta = new Meta(() => throw new InvalidOperationException());
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => new Cenario(meta).Servico().AvisarCompraAsync(Pedido(telefone, codigo), default));
        Assert.Equal(400, ex.Http);
        Assert.Equal(0, meta.Chamadas);
    }

    [Theory]
    [InlineData(132001, 502, PagamentoCodigos.AvisoNaoEnviado, "mensagem")]
    [InlineData(131026, 422, PagamentoCodigos.AvisoSemWhatsapp, "sem_whatsapp")]
    public async Task Recusa_da_Meta_vira_erro_com_motivo_e_nao_repete(int codigo, int http, string esperado, string motivo)
    {
        var meta = new Meta(() => Json(HttpStatusCode.BadRequest, "{\"error\":{\"code\":" + codigo + ",\"message\":\"nao\"}}"));
        var c = new Cenario(meta);
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => c.Servico().AvisarCompraAsync(Pedido(), default));
        Assert.Equal((http, esperado), (ex.Http, ex.Codigo));
        Assert.Equal(1, meta.Chamadas);
        Assert.Equal(("falhou", motivo), (c.Guarda.Envios.Values.Single().Estado, c.Guarda.Envios.Values.Single().Motivo));
    }

    [Fact]
    public async Task Meta_sem_resposta_fica_incerto()
    {
        var c = new Cenario(new Meta(() => throw new TaskCanceledException()));
        Assert.Equal("incerto", (await c.Servico().AvisarCompraAsync(Pedido(), default)).Estado);
        Assert.Equal("incerto", c.Guarda.Envios.Values.Single().Estado);
    }

    [Fact]
    public async Task Uma_loja_so_ve_os_proprios_envios()
    {
        var c = new Cenario(new Meta(Aceita));
        await c.Servico().AvisarCompraAsync(Pedido(), default);
        Assert.Single((await c.Servico().AvisosAsync(DateTime.UnixEpoch, default)).Envios);
        Assert.Empty((await c.Servico(Guid.NewGuid()).AvisosAsync(DateTime.UnixEpoch, default)).Envios);
        var outra = Guid.NewGuid();
        await c.DaLiberada(outra).AvisarCompraAsync(Pedido(), default);
        Assert.Single(c.Guarda.Envios.Keys, k => k.Item1 == outra);
        Assert.Single((await c.Servico().AvisosAsync(DateTime.UnixEpoch, default)).Envios);
    }

    [Theory]
    [InlineData(null, "cliente")]
    [InlineData("  ", "cliente")]
    [InlineData("🎁🎁", "cliente")]
    [InlineData("José  da\nSilva", "José da Silva")]
    [InlineData("D'Ávila 🎂", "D'Ávila")]
    [InlineData("Ganhe em http://golpe.com", "cliente")]
    [InlineData("golpe.com.br", "cliente")]
    [InlineData("www.golpe", "cliente")]
    [InlineData("ｇｏｌｐｅ．ｃｏｍ", "cliente")]
    [InlineData("gol\u200Bpe.com", "cliente")]
    [InlineData("{{1}}", "cliente")]
    [InlineData("<script>oi", "cliente")]
    [InlineData("*Promo*", "cliente")]
    [InlineData("Ligue 34998210112", "cliente")]
    public void Nome_so_passa_limpo(string? entra, string sai) => Assert.Equal(sai, AvisoCompraTexto.Nome(entra));

    [Fact]
    public void Texto_enorme_e_cortado()
    {
        Assert.Equal(40, AvisoCompraTexto.Nome(new string('a', 5000)).Length);
        Assert.Equal(90, AvisoCompraTexto.Produto(string.Concat(Enumerable.Repeat("Curso ", 500))).Length);
        Assert.Equal("Curso de Bolos e mais 1 item", AvisoCompraTexto.Produto("Curso de Bolos e mais 1 item"));
        Assert.Equal("Pai Nosso: 30 cartinhas (PDF)", AvisoCompraTexto.Produto("Pai Nosso: 30 cartinhas (PDF)"));
    }

    [Fact]
    public async Task Recibo_leva_a_marca_do_envio_e_o_motivo()
    {
        var g = new Guarda();
        var id = Guid.NewGuid();
        var r = new AvisoCompraRecibos(g, NullLogger<AvisoCompraRecibos>.Instance);
        Assert.True(await r.AplicarAsync("wamid.9", "aviso_compra:" + id, "failed", "131026"));
        Assert.True(await r.AplicarAsync("wamid.8", "outra coisa", "delivered", null));
        Assert.Equal(new[] { $"wamid.9|{id}|failed|sem_whatsapp", "wamid.8||delivered|outro" }, g.Mudancas);
    }

    // ---- Gestao > Plataforma ----

    [Fact]
    public async Task So_liga_com_os_tres_itens_prontos_e_mostra_o_que_falta()
    {
        var c = new Cenario(new Meta(Aceita));
        c.Guarda.Config.Ligado = false;
        c.Pagina = "<html>outra pagina</html>";
        var p = await c.Painel().ObterAsync(default);
        Assert.False(p.Pronto);
        Assert.Equal((false, true, true), (p.Endereco.Ok, p.Numero.Ok, p.Mensagem.Ok));
        await Assert.ThrowsAsync<PagamentoException>(() => c.Painel().LigarAsync(true, 1, default));
        Assert.False(c.Guarda.Config.Ligado);

        c.Pagina = "<meta name=\"zippy-pagina\" content=\"compra\">";
        Assert.True((await c.Painel().LigarAsync(true, 1, default)).Ligado);
        Assert.Equal((7, 2, 1), (p.Enviadas, p.Falhas, p.Duvidas));

        // Desligar vale sempre, mesmo com algo fora do ar.
        c.Modelo = null;
        Assert.False((await c.Painel().LigarAsync(false, 1, default)).Ligado);
        await Assert.ThrowsAsync<PagamentoException>(() => c.Painel().LigarAsync(true, 1, default));
    }

    [Fact]
    public void Mensagem_so_vale_aprovada_como_utilidade_e_com_o_texto_combinado()
    {
        const string url = "https://compra.zippygo.com.br/#{{1}}";
        Assert.True(AvisoCompraPainelService.AvaliarMensagem(Aprovado(), url).Ok);
        foreach (var t in new[] { null, Aprovado("PENDING"), Aprovado("REJECTED"), Aprovado("PAUSED"), Aprovado(categoria: "MARKETING"), Aprovado(corpo: "Aproveite!"), Aprovado(url: "https://outro.com/#{{1}}") })
            Assert.False(AvisoCompraPainelService.AvaliarMensagem(t, url).Ok);
    }

    [Fact]
    public async Task Numero_de_teste_nao_pode_ser_escolhido_e_nao_troca_com_o_aviso_ligado()
    {
        var c = new Cenario(new Meta(Aceita));
        await Assert.ThrowsAsync<PagamentoException>(() => c.Painel().EscolherNumeroAsync(c.Canal.Id, 1, default)); // ligado
        c.Guarda.Config.Ligado = false;
        await c.Painel().EscolherNumeroAsync(c.Canal.Id, 1, default);
        c.Canal.Teste = true;
        await Assert.ThrowsAsync<PagamentoException>(() => c.Painel().EscolherNumeroAsync(c.Canal.Id, 1, default));
    }

    [Fact]
    public async Task Teste_usa_dados_inventados_uma_vez_e_tem_limite()
    {
        var meta = new Meta(Aceita);
        var c = new Cenario(meta);
        c.Guarda.Config.Ligado = false;
        var r = Guid.NewGuid();
        Assert.Equal("enviado", (await c.Painel().TestarAsync("34998210112", r, 1, default)).Estado);
        await c.Painel().TestarAsync("34998210112", r, 1, default); // dois cliques
        Assert.Equal(1, meta.Chamadas);
        Assert.Contains("exemplo000", meta.Corpo);
        c.Guarda.Testes = AvisoCompraPainelService.TestesPorHora;
        await Assert.ThrowsAsync<PagamentoException>(() => c.Painel().TestarAsync("34998210112", Guid.NewGuid(), 1, default));
    }

    [Fact]
    public async Task So_para_loja_que_vende_produtos()
    {
        var c = new Cenario(new Meta(Aceita));
        await c.Painel().PararLojaAsync(Loja, true, 1, default);
        await Assert.ThrowsAsync<PagamentoException>(() => c.Painel().PararLojaAsync(Guid.NewGuid(), true, 1, default));
        Assert.Equal(new[] { $"{Loja}=True" }, c.Guarda.Mudancas);
    }
}
