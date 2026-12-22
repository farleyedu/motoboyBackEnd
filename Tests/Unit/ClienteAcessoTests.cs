using APIBack.Automation.Interfaces;
using APIBack.DTOs.Clientes;
using APIBack.Model.Cardapio;
using APIBack.Repository.Interface;
using APIBack.Service;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>P36: o cardápio identifica o cliente pelo link com código do WhatsApp, nunca pelo telefone digitado.</summary>
public sealed class ClienteAcessoTests
{
    private readonly Guid _est = Guid.NewGuid();
    private readonly Guid _client = Guid.NewGuid();
    private readonly Guid _conversa = Guid.NewGuid();
    private readonly Mock<IClienteEnderecoRepository> _addresses = new();
    private readonly Mock<ICardapioPedidoWebRepository> _orders = new();
    private readonly Mock<ICardapioRepository> _menu = new();
    private readonly Mock<IWabaPhoneRepository> _waba = new();
    private readonly Mock<IClienteLinkCardapioRepository> _links = new();
    private readonly Mock<IClienteLinkCardapioService> _envio = new();
    private readonly string _codigo = ClienteLinkCardapioRules.GerarCodigo();
    private DateTimeOffset? _sessaoCriadaAte;

    private ClienteAcessoService Service => new(_addresses.Object, _orders.Object, _menu.Object, _waba.Object, _links.Object, _envio.Object);

    public ClienteAcessoTests()
    {
        _menu.Setup(m => m.ObterEstabelecimentoPublicoAsync(_est, null)).ReturnsAsync(new CardapioEstabelecimentoPublico { Id = _est, Publicado = true });
        _waba.Setup(w => w.ObterDisplayPhoneParaServicoAsync(_est, "cardapio_web")).ReturnsAsync("+553433330000");
        _addresses.Setup(a => a.ListAsync(_est, _client)).ReturnsAsync(new[] { new ClienteEnderecoDto { Id = Guid.NewGuid(), Principal = true, Logradouro = "Rua A" } });
        _addresses.Setup(a => a.GetSessionAsync(_est, It.IsAny<string>())).ReturnsAsync(new ClienteSessao(_client, _est, "+5534991230001", "Ana", DateTimeOffset.UtcNow.AddDays(7)));
        _addresses.Setup(a => a.CreateSessionAsync(_est, _client, It.IsAny<string>(), It.IsAny<DateTimeOffset>()))
            .Callback<Guid, Guid, string, DateTimeOffset>((_, _, _, expira) => _sessaoCriadaAte = expira).Returns(Task.CompletedTask);
        _links.Setup(l => l.RegistrarPedidoAsync(_est, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<TimeSpan>())).ReturnsAsync(true);
        _envio.Setup(e => e.EnviarNaConversaAsync(_est, It.IsAny<Guid>())).ReturnsAsync(true);
    }

    private void Link(TimeSpan expiraEm) => _links.Setup(l => l.ObterAsync(_est, ClienteLinkCardapioRules.Hash(_codigo), ClienteLinkCardapioRules.ReconhecerVencidoPor))
        .ReturnsAsync(new LinkCardapioCliente(_client, "+5534991230001", DateTimeOffset.UtcNow.Add(expiraEm)));

    private void Conversa(bool janelaAberta) => _orders.Setup(o => o.ObterConversaPorTelefoneAsync(_est, It.IsAny<IReadOnlyList<string>>()))
        .ReturnsAsync(new ConversaPorTelefone(_conversa, DateTimeOffset.UtcNow.AddHours(janelaAberta ? 5 : -5), DateTimeOffset.UtcNow.AddHours(-1)));

    [Fact]
    public async Task Codigo_valido_abre_sessao_de_7_dias_com_nome_e_enderecos_e_reabre_dentro_de_24h()
    {
        Link(TimeSpan.FromHours(20));
        var primeira = await Service.TrocarCodigoAsync(_est, _codigo);
        Assert.True(primeira.Autenticado); Assert.Equal("Ana", primeira.Nome); Assert.Single(primeira.Enderecos);
        Assert.Equal(64, primeira.Token!.Length);
        Assert.InRange(_sessaoCriadaAte!.Value, DateTimeOffset.UtcNow.AddDays(7).AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(7).AddMinutes(1));

        // Mesmo link aberto de novo (outro navegador, à noite): outra sessão, sem "uso único".
        var segunda = await Service.TrocarCodigoAsync(_est, _codigo);
        Assert.True(segunda.Autenticado); Assert.NotEqual(primeira.Token, segunda.Token);
        _addresses.Verify(a => a.CreateSessionAsync(_est, _client, It.IsAny<string>(), It.IsAny<DateTimeOffset>()), Times.Exactly(2));
    }

    [Fact]
    public void Sessao_vale_7_dias() => Assert.Equal(TimeSpan.FromDays(7), ClienteAcessoService.ValidadeDaSessao);

    [Fact]
    public async Task Codigo_vencido_nao_abre_dados_mas_avisa_que_venceu()
    {
        Link(TimeSpan.FromHours(-2));
        var result = await Service.TrocarCodigoAsync(_est, _codigo);
        Assert.True(result.LinkVencido); Assert.False(result.Autenticado);
        Assert.Null(result.Token); Assert.Null(result.Nome); Assert.Null(result.Telefone); Assert.Empty(result.Enderecos);
        _addresses.Verify(a => a.CreateSessionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("curto")]
    [InlineData("34991230001")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA!")]
    public async Task Codigo_inventado_ou_mal_formado_e_recusado(string? codigo)
    {
        Assert.Equal("LINK_INVALID", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.TrocarCodigoAsync(_est, codigo))).Code);
        Assert.Equal("LINK_INVALID", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.ReenviarLinkAsync(_est, codigo))).Code);
    }

    [Fact]
    public async Task Codigo_de_outra_loja_e_recusado()
    {
        Link(TimeSpan.FromHours(20)); // existe só na loja _est
        var outra = Guid.NewGuid();
        _menu.Setup(m => m.ObterEstabelecimentoPublicoAsync(outra, null)).ReturnsAsync(new CardapioEstabelecimentoPublico { Id = outra, Publicado = true });
        Assert.Equal("LINK_INVALID", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.TrocarCodigoAsync(outra, _codigo))).Code);
        Assert.Equal("LINK_INVALID", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.ReenviarLinkAsync(outra, _codigo))).Code);
    }

    [Fact]
    public async Task Reenviar_com_codigo_vencido_manda_o_link_novo_para_o_telefone_do_dono_do_codigo()
    {
        Link(TimeSpan.FromDays(-3));
        Conversa(janelaAberta: true);
        var result = await Service.ReenviarLinkAsync(_est, _codigo);
        Assert.True(result.LinkEnviado); Assert.Null(result.Nome); Assert.Empty(result.Enderecos);
        _orders.Verify(o => o.ObterConversaPorTelefoneAsync(_est, It.Is<IReadOnlyList<string>>(v => v.Contains("5534991230001"))), Times.Once);
        _envio.Verify(e => e.EnviarNaConversaAsync(_est, _conversa), Times.Once);
        _links.Verify(l => l.MarcarAtendidoAsync(_est, It.Is<IReadOnlyList<string>>(v => v.Contains("5534991230001"))), Times.Once);
    }

    [Fact]
    public async Task Telefone_digitado_so_envia_o_link_e_nunca_devolve_dados()
    {
        Conversa(janelaAberta: true);
        var result = await Service.PedirLinkAsync(_est, "34991230001");
        Assert.True(result.LinkEnviado); Assert.False(result.Autenticado);
        Assert.Null(result.Token); Assert.Null(result.Nome); Assert.Null(result.Telefone); Assert.Empty(result.Enderecos);
        _envio.Verify(e => e.EnviarNaConversaAsync(_est, _conversa), Times.Once);
        _addresses.Verify(a => a.CreateSessionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>()), Times.Never);
        _addresses.Verify(a => a.ListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Mesma_resposta_com_e_sem_cadastro_e_com_a_janela_fechada()
    {
        Conversa(janelaAberta: true);
        var comConversa = await Service.PedirLinkAsync(_est, "34991230001");
        _orders.Setup(o => o.ObterConversaPorTelefoneAsync(_est, It.IsAny<IReadOnlyList<string>>())).ReturnsAsync((ConversaPorTelefone?)null);
        var semCadastro = await Service.PedirLinkAsync(_est, "34998887777");
        Conversa(janelaAberta: false);
        var janelaFechada = await Service.PedirLinkAsync(_est, "34991230001");

        foreach (var r in new[] { semCadastro, janelaFechada })
        {
            Assert.Equal(comConversa.LinkEnviado, r.LinkEnviado);
            Assert.Equal(comConversa.WhatsappUrl, r.WhatsappUrl);
            Assert.Equal(comConversa.Autenticado, r.Autenticado);
            Assert.Equal(comConversa.Nome, r.Nome);
        }
        Assert.Contains("wa.me/553433330000", comConversa.WhatsappUrl);
        // Fora da janela não tenta mandar (a Meta recusaria): o pedido fica pendente para quando a pessoa escrever.
        _envio.Verify(e => e.EnviarNaConversaAsync(_est, _conversa), Times.Once);
        _links.Verify(l => l.RegistrarPedidoAsync(_est, It.IsAny<string>(), 3, TimeSpan.FromMinutes(10)), Times.Exactly(3));
    }

    [Fact]
    public async Task Passou_do_limite_por_telefone_recusa_sem_enviar()
    {
        _links.Setup(l => l.RegistrarPedidoAsync(_est, "5534991230001", 3, TimeSpan.FromMinutes(10))).ReturnsAsync(false);
        Assert.Equal("LINK_RATE_LIMIT", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.PedirLinkAsync(_est, "34991230001"))).Code);
        _envio.Verify(e => e.EnviarNaConversaAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Telefone_invalido_e_recusado()
        => Assert.Equal("INVALID_PHONE", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.PedirLinkAsync(_est, "123"))).Code);

    [Fact]
    public async Task Cliente_logado_carrega_enderecos_sem_consultar_whatsapp()
    {
        var result = await Service.ProfileAsync(_est, new string('A', 64));
        Assert.True(result.Autenticado); Assert.Single(result.Enderecos);
        _orders.Verify(o => o.ObterConversaPorTelefoneAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>()), Times.Never);
    }

    [Fact]
    public async Task Sessao_de_outra_loja_numero_diferente_e_credencial_ausente_sao_recusados()
    {
        Assert.Equal("CLIENT_UNAUTHENTICATED", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.RequireAsync(Guid.NewGuid(), new string('A', 64)))).Code);
        Assert.Equal("CLIENT_UNAUTHENTICATED", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.RequireAsync(_est, null))).Code);
        Assert.Equal("CLIENT_PHONE_MISMATCH", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.RequireAsync(_est, new string('A', 64), "34998887777"))).Code);
    }

    // ---- P47: checkout em outro aparelho (computador espera, celular libera) ----

    [Theory]
    [InlineData("k7p2", true)]
    [InlineData(" K7P2. ", true)]
    [InlineData("Código: K7P2", true)]
    [InlineData("K7P3", false)]
    [InlineData("casa", false)]
    [InlineData("quero o k7p2", false)]
    [InlineData(null, false)]
    public async Task Codigo_de_conferencia_mandado_na_conversa_e_explicado_sem_liberar_nada(string? texto, bool explica)
    {
        _links.Setup(l => l.ConferenciaAguardandoAsync(_est, It.Is<IReadOnlyList<string>>(v => v.Contains("5534991230001")))).ReturnsAsync("K7P2");
        var resposta = await Service.RespostaAoCodigoDeConferenciaAsync(_est, "+5534991230001", texto);
        if (explica) Assert.Contains("tocar no link", resposta); else Assert.Null(resposta);
        Assert.Null(await Service.RespostaAoCodigoDeConferenciaAsync(_est, "+5534998887777", texto));
        _links.Verify(l => l.LiberarEsperaAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<Guid>()), Times.Never);
    }

    private string? _esperaHash;

    private void EsperaCriada() => _links.Setup(l => l.CriarEsperaAsync(_est, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>()))
        .Callback<Guid, string, string, string, DateTimeOffset>((_, h, _, _, _) => _esperaHash = h).Returns(Task.CompletedTask);

    [Fact]
    public async Task Pedir_link_devolve_token_de_espera_guardado_so_pelo_hash_e_codigo_de_conferencia()
    {
        EsperaCriada();
        Conversa(janelaAberta: false);
        var result = await Service.PedirLinkAsync(_est, "34991230001");
        Assert.True(ClienteLinkCardapioRules.FormatoValido(result.Espera));
        Assert.True(ClienteLinkCardapioRules.ConferenciaValida(result.Conferencia));
        Assert.Equal(ClienteLinkCardapioRules.Hash(result.Espera!), _esperaHash);
        Assert.InRange(result.EsperaExpiraEm!.Value, DateTimeOffset.UtcNow.AddMinutes(59), DateTimeOffset.UtcNow.AddMinutes(61));
        _links.Verify(l => l.CriarEsperaAsync(_est, _esperaHash!, "5534991230001", result.Conferencia!, It.IsAny<DateTimeOffset>()), Times.Once);
        // Pedir o link não libera nada: só cria a espera.
        _links.Verify(l => l.LiberarEsperaAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<Guid>()), Times.Never);
        Assert.Null(result.Token); Assert.Null(result.Nome);
    }

    [Fact]
    public async Task Espera_so_entrega_sessao_depois_de_liberada_e_uma_vez()
    {
        var espera = ClienteLinkCardapioRules.GerarCodigo();
        var hash = ClienteLinkCardapioRules.Hash(espera);
        _links.SetupSequence(l => l.EntregarEsperaAsync(_est, hash)).ReturnsAsync((Guid?)null).ReturnsAsync(_client).ReturnsAsync((Guid?)null);
        _links.SetupSequence(l => l.ObterEsperaAsync(_est, hash))
            .ReturnsAsync(new EsperaLinkCardapio(DateTimeOffset.UtcNow.AddMinutes(50), false, false, false))
            .ReturnsAsync(new EsperaLinkCardapio(DateTimeOffset.UtcNow.AddMinutes(50), true, false, true));

        var antes = await Service.ConsultarEsperaAsync(_est, espera);
        Assert.Equal("aguardando", antes.SituacaoDaEspera); Assert.Null(antes.Token); Assert.Null(antes.Nome); Assert.Null(antes.Telefone);

        var liberada = await Service.ConsultarEsperaAsync(_est, espera);
        Assert.Equal("confirmada", liberada.SituacaoDaEspera); Assert.True(liberada.Autenticado);
        Assert.Equal(64, liberada.Token!.Length); Assert.Equal("Ana", liberada.Nome);

        var reusada = await Service.ConsultarEsperaAsync(_est, espera);
        Assert.Equal("encerrada", reusada.SituacaoDaEspera); Assert.Null(reusada.Token);
        _addresses.Verify(a => a.CreateSessionAsync(_est, _client, It.IsAny<string>(), It.IsAny<DateTimeOffset>()), Times.Once);
    }

    [Fact]
    public async Task Espera_vencida_recusada_ou_inventada_nao_entrega_sessao()
    {
        var vencida = ClienteLinkCardapioRules.GerarCodigo();
        _links.Setup(l => l.ObterEsperaAsync(_est, ClienteLinkCardapioRules.Hash(vencida)))
            .ReturnsAsync(new EsperaLinkCardapio(DateTimeOffset.UtcNow.AddMinutes(-1), false, false, false));
        var recusada = ClienteLinkCardapioRules.GerarCodigo();
        _links.Setup(l => l.ObterEsperaAsync(_est, ClienteLinkCardapioRules.Hash(recusada)))
            .ReturnsAsync(new EsperaLinkCardapio(DateTimeOffset.UtcNow.AddMinutes(30), false, true, false));

        foreach (var espera in new[] { vencida, recusada, ClienteLinkCardapioRules.GerarCodigo(), "curto", null })
        {
            var r = await Service.ConsultarEsperaAsync(_est, espera);
            Assert.Equal("encerrada", r.SituacaoDaEspera); Assert.Null(r.Token); Assert.False(r.Autenticado);
        }
        _addresses.Verify(a => a.CreateSessionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>()), Times.Never);
    }

    [Fact]
    public async Task Abrir_o_link_avisa_que_ha_outra_tela_mas_nao_libera()
    {
        Link(TimeSpan.FromHours(20));
        _links.Setup(l => l.ConferenciaAguardandoAsync(_est, It.Is<IReadOnlyList<string>>(v => v.Contains("5534991230001")))).ReturnsAsync("K7P2");
        var result = await Service.TrocarCodigoAsync(_est, _codigo);
        Assert.Equal("K7P2", result.OutraTelaAguardando);
        _links.Verify(l => l.LiberarEsperaAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Liberar_usa_o_telefone_e_o_cliente_da_sessao_de_quem_abriu_o_link()
    {
        _links.Setup(l => l.LiberarEsperaAsync(_est, It.IsAny<IReadOnlyList<string>>(), "K7P2", _client)).ReturnsAsync(true);
        Assert.True(await Service.LiberarOutraTelaAsync(_est, new string('A', 64), "K7P2"));
        _links.Verify(l => l.LiberarEsperaAsync(_est, It.Is<IReadOnlyList<string>>(v => v.Contains("5534991230001") && !v.Contains("5534998887777")), "K7P2", _client), Times.Once);

        // Código mal formado não chega ao banco; sem sessão (só digitou o número) é recusado.
        Assert.False(await Service.LiberarOutraTelaAsync(_est, new string('A', 64), "0000"));
        Assert.Equal("CLIENT_UNAUTHENTICATED", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.LiberarOutraTelaAsync(_est, null, "K7P2"))).Code);
        Assert.Equal("CLIENT_UNAUTHENTICATED", (await Assert.ThrowsAsync<DeliveryDomainException>(() => Service.RecusarOutraTelaAsync(_est, "", "K7P2"))).Code);
    }

    [Fact]
    public void Conferencia_tem_4_caracteres_sem_os_que_se_confundem()
    {
        for (var i = 0; i < 200; i++)
        {
            var c = ClienteLinkCardapioRules.GerarConferencia();
            Assert.True(ClienteLinkCardapioRules.ConferenciaValida(c));
            Assert.DoesNotContain(c, ch => ch is '0' or 'O' or '1' or 'I' or 'L');
        }
        Assert.False(ClienteLinkCardapioRules.ConferenciaValida("k7p2"));
        Assert.False(ClienteLinkCardapioRules.ConferenciaValida("K7P22"));
    }

    [Theory]
    [InlineData("", "10", "MG")]
    [InlineData("Rua A", "", "MG")]
    [InlineData("Rua A", "10", "M")]
    public void Endereco_incompleto_nao_e_salvo(string rua, string numero, string uf) => Assert.Throws<DeliveryDomainException>(() =>
        ClienteEnderecoRules.Validate(new ClienteEnderecoRequest { Logradouro = rua, Numero = numero, Uf = uf, Bairro = "Centro", Cidade = "Uberlândia" }));
}

/// <summary>Formato do código, troca do link no texto do robô e o link pendente pedido pelo site.</summary>
public sealed class ClienteLinkCardapioTests
{
    private readonly Guid _loja = Guid.NewGuid();
    private readonly Guid _conversa = Guid.NewGuid();
    private readonly Mock<IClienteLinkCardapioRepository> _repo = new();
    private readonly Mock<ITrackingNoticeSender> _sender = new();

    private ClienteLinkCardapioService Service(string? baseUrl = "https://app.zippygo.com.br/") => new(_repo.Object, _sender.Object,
        new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Atendimento:CardapioBaseUrl"] = baseUrl }).Build(),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<ClienteLinkCardapioService>.Instance);

    [Fact]
    public void Codigo_tem_32_bytes_aleatorios_e_vai_em_base64url()
    {
        var a = ClienteLinkCardapioRules.GerarCodigo();
        Assert.Equal(43, a.Length); Assert.True(ClienteLinkCardapioRules.FormatoValido(a));
        Assert.NotEqual(a, ClienteLinkCardapioRules.GerarCodigo());
        Assert.DoesNotContain(a, c => c is '+' or '/' or '=');
    }

    [Fact]
    public void Troca_so_o_link_inteiro_do_cardapio()
    {
        var url = $"https://app.zippygo.com.br/cardapio/{_loja}";
        var texto = $"Peça aqui: {url}\nOu veja {url}.\nPromo: {url}/produto/x";
        var trocado = ClienteLinkCardapioRules.TrocarNoTexto(texto, url, url + "?c=ABC");
        Assert.Equal($"Peça aqui: {url}?c=ABC\nOu veja {url}?c=ABC.\nPromo: {url}/produto/x", trocado);
    }

    [Fact]
    public async Task Link_da_conversa_leva_codigo_novo_guardado_so_pelo_hash_e_vale_24h()
    {
        var cliente = Guid.NewGuid();
        string? hash = null; DateTimeOffset expira = default;
        _repo.Setup(r => r.ObterClienteDaConversaAsync(_loja, _conversa)).ReturnsAsync(cliente);
        _repo.Setup(r => r.CriarAsync(_loja, cliente, _conversa, It.IsAny<string>(), "robo", It.IsAny<DateTimeOffset>(), TimeSpan.FromDays(30)))
            .Callback<Guid, Guid, Guid?, string, string, DateTimeOffset, TimeSpan>((_, _, _, h, _, e, _) => { hash = h; expira = e; }).Returns(Task.CompletedTask);

        var link = await Service().GerarLinkParaConversaAsync(_loja, _conversa);

        Assert.StartsWith($"https://app.zippygo.com.br/cardapio/{_loja}?c=", link);
        var codigo = link![(link.IndexOf("?c=") + 3)..];
        Assert.DoesNotContain("5534", link); // o telefone não vai no link
        Assert.Equal(ClienteLinkCardapioRules.Hash(codigo), hash);
        Assert.NotEqual(codigo, hash);
        Assert.InRange(expira, DateTimeOffset.UtcNow.AddHours(24).AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(24).AddMinutes(1));
    }

    [Fact]
    public async Task Sem_endereco_configurado_ou_sem_cliente_nao_gera_link()
    {
        Assert.Null(await Service(null).GerarLinkParaConversaAsync(_loja, _conversa));
        _repo.Setup(r => r.ObterClienteDaConversaAsync(_loja, _conversa)).ReturnsAsync((Guid?)null);
        Assert.Null(await Service().GerarLinkParaConversaAsync(_loja, _conversa));
        Assert.False(await Service().EnviarNaConversaAsync(_loja, _conversa));
        _sender.Verify(s => s.SendAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Enviar_na_conversa_manda_toque_aqui_com_o_link()
    {
        _repo.Setup(r => r.ObterClienteDaConversaAsync(_loja, _conversa)).ReturnsAsync(Guid.NewGuid());
        Assert.True(await Service().EnviarNaConversaAsync(_loja, _conversa));
        _sender.Verify(s => s.SendAsync(_conversa, _loja, It.Is<string>(t => t.StartsWith("Toque aqui para continuar seu pedido: https://app.zippygo.com.br/cardapio/") && t.Contains("?c="))), Times.Once);
    }

    [Fact]
    public async Task Envio_recusado_pela_meta_devolve_falso()
    {
        _repo.Setup(r => r.ObterClienteDaConversaAsync(_loja, _conversa)).ReturnsAsync(Guid.NewGuid());
        _sender.Setup(s => s.SendAsync(_conversa, _loja, It.IsAny<string>())).ThrowsAsync(new InvalidOperationException("janela fechada"));
        Assert.False(await Service().EnviarNaConversaAsync(_loja, _conversa));
    }

    [Fact]
    public async Task Mensagem_depois_de_pedir_no_site_recebe_o_link_uma_vez()
    {
        _repo.Setup(r => r.ObterClienteDaConversaAsync(_loja, _conversa)).ReturnsAsync(Guid.NewGuid());
        _repo.SetupSequence(r => r.ConsumirPendenteAsync(_loja, It.Is<IReadOnlyList<string>>(v => v.Contains("5534991230001")), TimeSpan.FromHours(1)))
            .ReturnsAsync(true).ReturnsAsync(false);
        Assert.StartsWith("Toque aqui para continuar seu pedido:", await Service().TextoDoLinkPendenteAsync(_loja, _conversa, "+5534991230001"));
        Assert.Null(await Service().TextoDoLinkPendenteAsync(_loja, _conversa, "+5534991230001"));
    }
}

/// <summary>#109: o código de acesso do cliente (?c=…) nunca pode escapar para o painel.</summary>
public sealed class MascararCodigoLinkClienteTests
{
    [Fact]
    public void Esconde_o_codigo_do_link_e_mantem_o_resto()
    {
        var codigo = ClienteLinkCardapioRules.GerarCodigo();
        var texto = $"Toque aqui para continuar seu pedido: https://app.zippygo.com.br/cardapio/{Guid.NewGuid()}?c={codigo}";
        var mascarado = ClienteLinkCardapioRules.MascararCodigo(texto)!;
        Assert.DoesNotContain(codigo, mascarado);
        Assert.Contains("?c=" + ClienteLinkCardapioRules.CodigoOculto, mascarado);
        Assert.StartsWith("Toque aqui para continuar seu pedido:", mascarado);
    }

    [Fact]
    public void Preserva_nulo_vazio_e_textos_sem_codigo()
    {
        Assert.Null(ClienteLinkCardapioRules.MascararCodigo(null));
        Assert.Equal("", ClienteLinkCardapioRules.MascararCodigo(""));
        const string semCodigo = "Pedido #5016 confirmado. Veja o cardápio em /cardapio/loja";
        Assert.Equal(semCodigo, ClienteLinkCardapioRules.MascararCodigo(semCodigo));
        // c= curto (não é o código de 43 chars) não é tocado.
        Assert.Equal("x?c=ab", ClienteLinkCardapioRules.MascararCodigo("x?c=ab"));
    }

    [Fact]
    public void Esconde_tambem_no_meio_do_texto_e_em_segundo_parametro()
    {
        var codigo = ClienteLinkCardapioRules.GerarCodigo();
        var mascarado = ClienteLinkCardapioRules.MascararCodigo($"antes http://x/cardapio/l?a=1&c={codigo} depois")!;
        Assert.DoesNotContain(codigo, mascarado);
        Assert.Contains("&c=" + ClienteLinkCardapioRules.CodigoOculto + " depois", mascarado);
        Assert.StartsWith("antes ", mascarado);
    }
}
