using APIBack.Acompanhamento.Fases;
using APIBack.Acompanhamento.Implantacao;
using APIBack.Service;
using APIBack.Service.Interface;
using Microsoft.Extensions.Configuration;
using Moq;
using Xunit;
using F = APIBack.Acompanhamento.Fases.FasesAcompanhamento;
using I = APIBack.Acompanhamento.Implantacao.ItensImplantacao;

namespace APIBack.Tests.Unit;

/// <summary>Ficha da loja, fase 2: checklist e dependencias, idempotencia, caminho, pausa, ativacao direta e acoes por fase.</summary>
public class ImplantacaoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    // ---- checklist

    [Fact]
    public void Antes_da_loja_existir_so_ela_esta_livre()
    {
        var itens = ImplantacaoRegras.Avaliar(new FatosImplantacao(), Agora);

        Assert.Equal(9, itens.Count);
        Assert.Equal(7, ImplantacaoRegras.Pendentes(itens));
        Assert.Equal(EstadosItem.Livre, itens.Single(i => i.Chave == I.Loja).Estado);
        Assert.All(itens.Where(i => i.Chave != I.Loja), i => Assert.Equal(EstadosItem.Travado, i.Estado));
        Assert.Equal(new[] { I.Motoboy, I.Impressora }, itens.Where(i => !i.Obrigatorio).Select(i => i.Chave));
    }

    [Fact]
    public void Dependencias_liberam_na_ordem_e_dizem_o_que_falta()
    {
        var itens = ImplantacaoRegras.Avaliar(Fatos(I.Loja, I.UsuarioDono), Agora);
        ItemImplantacaoDto Item(string chave) => itens.Single(i => i.Chave == chave);

        Assert.Equal(EstadosItem.Feito, Item(I.Loja).Estado);
        Assert.Equal(EstadosItem.EsperandoLoja, Item(I.DonoEntrou).Estado);
        Assert.Equal(Agora, Item(I.DonoEntrou).EsperandoDesde);
        Assert.Equal(EstadosItem.Livre, Item(I.Cardapio).Estado);
        Assert.Equal(EstadosItem.Travado, Item(I.Whatsapp).Estado);
        Assert.Equal(new[] { I.DonoEntrou }, Item(I.Whatsapp).Faltam);
        Assert.Equal(new[] { I.Cardapio, I.AreaEntrega, I.Whatsapp }, Item(I.PedidoTeste).Faltam);
    }

    [Fact]
    public void A_lista_segue_os_modulos_da_loja()
    {
        static string[] De(params string[] modulos) => ImplantacaoRegras.ItensDe(modulos).Select(i => i.Chave).ToArray();
        var deSempre = ImplantacaoRegras.Itens.Select(i => i.Chave).ToArray();

        Assert.Equal(deSempre, De());
        Assert.Equal(deSempre, De("PEDIDOS", "DELIVERY"));
        Assert.Equal(new[] { I.Loja, I.UsuarioDono, I.DonoEntrou, I.ZcSuporte, I.ZcMercadoPago, I.ZcProduto, I.ZcCompraTeste }, De("GERAL", "ZC_CHECKOUT", "ZC_PAGINA"));
        Assert.Equal(new[] { I.Loja, I.UsuarioDono, I.DonoEntrou, I.ZcSuporte, I.ZcPagina }, De("ZC_PAGINA"));
        Assert.Equal(deSempre.Length + 4, De("PEDIDOS", "ZC_CHECKOUT").Length);
    }

    [Fact]
    public void Item_do_ZippyClick_feito_tambem_vira_evento()
    {
        var fatos = Fatos(I.Loja, I.UsuarioDono, I.DonoEntrou, I.ZcMercadoPago);
        fatos.Modulos = new[] { "ZC_CHECKOUT" };
        var (_, eventos) = ImplantacaoRegras.Mudancas(fatos, ImplantacaoRegras.Avaliar(fatos, Agora));
        Assert.Contains(eventos, e => e.Titulo == "Mercado Pago conectado");
    }

    [Fact]
    public async Task Loja_so_ZippyClick_recusa_o_pedido_de_teste_do_delivery()
    {
        var c = new Cenario();
        c.Fatos = Fatos(I.Loja, I.UsuarioDono, I.DonoEntrou);
        c.Fatos.Modulos = new[] { "ZC_CHECKOUT" };
        var ex = await Assert.ThrowsAsync<AcompanhamentoException>(() => c.Servico.CriarPedidoTesteAsync(c.Estado.Id, null, 7));
        Assert.Equal("PEDIDO_TESTE_NAO_SE_APLICA", ex.Code);
    }

    [Fact]
    public void Item_feito_gera_um_evento_so_mesmo_relendo()
    {
        var fatos = Fatos(I.Loja);
        var (registros, eventos) = ImplantacaoRegras.Mudancas(fatos, ImplantacaoRegras.Avaliar(fatos, Agora));
        Assert.Equal("Loja criada", Assert.Single(eventos).Titulo);

        fatos.Registros = registros.ToDictionary(r => r.Chave);
        var depois = ImplantacaoRegras.Mudancas(fatos, ImplantacaoRegras.Avaliar(fatos, Agora.AddDays(2)));
        Assert.Empty(depois.Eventos);
        Assert.Empty(depois.Registros); // "desde quando espera" nao anda a cada leitura
    }

    [Theory]
    [InlineData("2026-11-02", 10, "2026-11-10")]
    [InlineData("2026-11-10", 10, "2026-12-10")]
    [InlineData("2027-01-31", 31, "2027-02-28")]
    public void Cobranca_direta_comeca_no_proximo_vencimento(string hoje, int dia, string esperado) =>
        Assert.Equal(DateOnly.Parse(esperado), ImplantacaoRegras.ProximoVencimento(DateOnly.Parse(hoje), dia));

    [Fact]
    public void Etapas_do_pedido_de_teste_seguem_o_pedido_e_as_confirmacoes()
    {
        var registro = new PedidoTesteRegistro { Id = Guid.NewGuid(), PedidoId = 1, CriadoEm = Agora, StatusPedido = 1 };
        var criado = ImplantacaoRegras.PedidoTeste(registro);
        Assert.Equal("criado", criado.Etapa);
        Assert.Equal("aceito", criado.Proxima);

        registro.AceitoEm = registro.AvisadoEm = Agora;
        registro.StatusPedido = 3; // entregue
        var entregue = ImplantacaoRegras.PedidoTeste(registro);
        Assert.True(entregue.Entregue);
        Assert.Null(entregue.Proxima);
    }

    // ---- servico: idempotencia e caminho

    [Fact]
    public async Task Criar_a_loja_duas_vezes_cria_uma_so()
    {
        var c = new Cenario { Estado = { EstabelecimentoId = null } };

        var primeira = await c.Servico.CriarLojaAsync(c.Estado.Id, new CriarLojaRequest { Nome = "Loja" }, 7);
        var segunda = await c.Servico.CriarLojaAsync(c.Estado.Id, new CriarLojaRequest { Nome = "Loja" }, 7);

        Assert.True(primeira.Criada);
        Assert.False(segunda.Criada);
        Assert.Equal(primeira.EstabelecimentoId, segunda.EstabelecimentoId);
    }

    [Fact]
    public async Task Mesmo_email_nao_cria_outro_usuario()
    {
        var c = new Cenario();
        var pedido = new CriarUsuarioDonoRequest { Nome = "Mario", Email = "mario@exemplo.com", Whatsapp = "(34) 99148-0112", Perfil = "dono" };

        var primeiro = await c.Servico.CriarUsuarioDonoAsync(c.Estado.Id, pedido, 7);
        var segundo = await c.Servico.CriarUsuarioDonoAsync(c.Estado.Id, pedido, 7);

        Assert.True(primeiro.Criado);
        Assert.Equal("/auth/definir-senha?token=abc", primeiro.CaminhoConvite);
        Assert.StartsWith("https://wa.me/", primeiro.WhatsappUrl);
        Assert.False(segundo.Criado);
        Assert.Null(segundo.Token);
        c.Acoes.Verify(a => a.CriarUsuarioAsync(It.IsAny<Guid>(), "Mario", "mario@exemplo.com", It.IsAny<string>(), "empresa", 7, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("https://painel.exemplo.com/", null, "https://painel.exemplo.com")]
    [InlineData(null, "https://rastreio.exemplo.com", "https://rastreio.exemplo.com")]
    [InlineData(null, "__SET_IN_ENV__", null)]
    public void Convite_usa_o_endereco_do_painel_e_nunca_o_da_api(string? painel, string? rastreio, string? esperado)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = "https://api.exemplo.com",
            ["Payments:MercadoPago:PainelUrl"] = painel,
            ["Rastreio:PublicBaseUrl"] = rastreio
        }).Build();

        Assert.Equal(esperado, ImplantacaoAcoes.EnderecoDoPainel(configuracao));
    }

    [Fact]
    public async Task Pedido_de_teste_repetido_devolve_o_mesmo()
    {
        var c = new Cenario();
        c.Fatos = Fatos(I.Loja, I.UsuarioDono, I.DonoEntrou, I.Cardapio, I.AreaEntrega, I.Whatsapp);

        var primeiro = await c.Servico.CriarPedidoTesteAsync(c.Estado.Id, null, 7);
        var segundo = await c.Servico.CriarPedidoTesteAsync(c.Estado.Id, null, 7);

        Assert.False(primeiro.Repetido);
        Assert.True(segundo.Repetido);
        Assert.Equal(primeiro.PedidoId, segundo.PedidoId);
        c.Acoes.Verify(a => a.CriarPedidoTesteAsync(It.IsAny<Guid>(), 7, It.IsAny<Guid>(), It.IsAny<DadosLojaPedido>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        var fora = await Assert.ThrowsAsync<AcompanhamentoException>(() =>
            c.Servico.AvancarPedidoTesteAsync(c.Estado.Id, new EtapaPedidoTesteRequest { Etapa = "entregue" }, 7));
        Assert.Equal("ETAPA_FORA_DE_ORDEM", fora.Code);
    }

    [Fact]
    public async Task Pedido_de_teste_travado_enquanto_falta_preparar_a_loja()
    {
        var c = new Cenario();
        var ex = await Assert.ThrowsAsync<AcompanhamentoException>(() => c.Servico.CriarPedidoTesteAsync(c.Estado.Id, null, 7));
        Assert.Equal("PEDIDO_TESTE_TRAVADO", ex.Code);
    }

    [Fact]
    public async Task Caminho_muda_na_implantacao_uma_vez_e_e_recusado_depois_do_inicio()
    {
        var c = new Cenario();
        var pedido = new CaminhoRequest { Caminho = "direto", Motivo = "ja conhece o produto" };

        await c.Servico.DefinirCaminhoAsync(c.Estado.Id, pedido, 7);
        var depois = await c.Servico.DefinirCaminhoAsync(c.Estado.Id, pedido, 7);
        Assert.Equal("direto", depois.Caminho.Atual);
        Assert.Equal(F.Operando, depois.Caminho.Para);
        c.Store.Verify(s => s.DefinirCaminhoAsync(c.Estado.Id, "direto", It.IsAny<EventoNovo>(), It.IsAny<CancellationToken>()), Times.Once);

        c.Estado.Fase = F.Teste;
        var ex = await Assert.ThrowsAsync<AcompanhamentoException>(() =>
            c.Servico.DefinirCaminhoAsync(c.Estado.Id, new CaminhoRequest { Caminho = "teste", Motivo = "x" }, 7));
        Assert.Equal(422, ex.Status);
        Assert.Equal("CAMINHO_SO_NA_IMPLANTACAO", ex.Code);
    }

    [Fact]
    public async Task Quem_ja_operou_nao_volta_para_o_caminho_com_teste()
    {
        var c = new Cenario { Estado = { Caminho = "direto", OperacaoIniciadaEm = Agora.AddMonths(-3) } };

        var ex = await Assert.ThrowsAsync<AcompanhamentoException>(() =>
            c.Servico.DefinirCaminhoAsync(c.Estado.Id, new CaminhoRequest { Caminho = "teste", Motivo = "x" }, 7));
        Assert.Equal("TESTE_JA_FEITO", ex.Code);
        Assert.False((await c.Servico.ObterAsync(c.Estado.Id)).Caminho.PodeMudar);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(0, false)]
    [InlineData(-5, true)] // nada volta sozinho: a pausa vencida continua a vista
    public async Task Pausa_continua_ate_alguem_retomar(int diasParaAData, bool vencida)
    {
        var c = new Cenario();
        c.Fatos.PausaAte = DateOnly.FromDateTime(Agora.AddDays(diasParaAData).UtcDateTime);

        var pausa = (await c.Servico.ObterAsync(c.Estado.Id)).Pausa;

        Assert.NotNull(pausa);
        Assert.Equal(vencida, pausa!.Vencida);
    }

    // ---- passagem implantacao -> operando

    [Fact]
    public void Ativar_direto_pede_o_plano_e_quem_ja_operou_so_volta()
    {
        var loja = new LojaFatos { Fase = F.Implantacao, TemLoja = true, Caminho = "direto", PendenciasBloqueantes = 0 };

        var nova = PassagemMotor.Avaliar(Guid.NewGuid(), 1, loja, F.Operando, new DadosPassagem(), Agora);
        Assert.Equal("Ativar direto", nova.Passagem!.Nome);
        Assert.Equal("plano", Assert.Single(nova.Requisitos, r => !r.Pronto).Chave);
        Assert.Equal(EfeitoPassagem.AtivarDireto,
            PassagemMotor.Planejar(loja, F.Operando, new DadosPassagem { Plano = "turbo" }, "k", 7, AutoresPassagem.Usuario, Agora).Efeito);

        var reimplantada = loja with { OperacaoIniciada = true };
        var volta = PassagemMotor.Avaliar(Guid.NewGuid(), 1, reimplantada, F.Operando, new DadosPassagem(), Agora);
        Assert.True(volta.PodeExecutar);
        Assert.Equal("Voltar a operar (reimplantação)", volta.Passagem!.Nome);
        Assert.Equal(EfeitoPassagem.VoltarAOperar,
            PassagemMotor.Planejar(reimplantada, F.Operando, new DadosPassagem(), "k", 7, AutoresPassagem.Usuario, Agora).Efeito);
    }

    [Fact]
    public void Caminho_da_proposta_vai_para_a_versao()
    {
        var versao = new PropostaVersao();
        PropostaRegras.Sobrepor(versao, new PropostaRequest { ComTeste = false });
        PropostaRegras.Sobrepor(versao, new PropostaRequest { Observacoes = "outra coisa" });

        Assert.False(versao.Dados.ComTeste);
    }

    // ---- acoes por fase

    [Fact]
    public void Acoes_por_fase_apontam_para_passagens_que_existem()
    {
        Assert.Equal(new[] { F.Implantacao, F.Teste, F.Operando }, AcoesPorFase.Todas.Keys);
        foreach (var (fase, acoes) in AcoesPorFase.Todas)
        foreach (var acao in acoes.Where(a => a.Para != null))
            Assert.True(PassagensCatalogo.Obter(fase, acao.Para!) != null, $"{fase}: {acao.Chave}");

        Assert.Equal(new[] { "caminho", "pausar", "passar", "sinalizar", "perder" }, AcoesPorFase.Todas[F.Implantacao].Select(a => a.Chave));
        Assert.Equal(new[] { "prorrogar", "ativar", "passar", "sinalizar", "pediu_cancelar" }, AcoesPorFase.Todas[F.Teste].Select(a => a.Chave));
        Assert.Equal(new[] { "plano", "reimplantar", "passar", "sinalizar", "pediu_cancelar" }, AcoesPorFase.Todas[F.Operando].Select(a => a.Chave));
        // Mudar o plano e o fluxo de assinatura da Gestao, onde se escolhe cobranca ou cortesia.
        var plano = AcoesPorFase.Todas[F.Operando].Single(a => a.Chave == "plano");
        Assert.Equal("/api/gestao/estabelecimentos/{estabelecimentoId}/assinatura/alterar", plano.Rota);
        Assert.Contains("cortesia", plano.Campos);
        Assert.DoesNotContain(PassagensCatalogo.Todas, p => p.Nome.StartsWith("Voltar a operar", StringComparison.Ordinal));
    }

    // ---- apoio

    private static FatosImplantacao Fatos(params string[] feitos) => new()
    {
        Inicio = Agora.AddDays(-2),
        Feitos = feitos.ToDictionary(c => c, _ => new FatoItem(Agora.AddDays(-1), null))
    };

    private sealed class Relogio : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    /// <summary>Uma loja em implantacao com os bancos e servicos de fora simulados (com memoria do que foi gravado).</summary>
    private sealed class Cenario
    {
        public AcompanhamentoEstado Estado { get; } = new()
        {
            Id = Guid.NewGuid(), EstabelecimentoId = Guid.NewGuid(), Fase = F.Implantacao, Caminho = "teste"
        };
        public FatosImplantacao Fatos { get; set; } = new();
        public Mock<IImplantacaoStore> Store { get; } = new();
        public Mock<IImplantacaoAcoes> Acoes { get; } = new();
        public ImplantacaoService Servico { get; }

        public Cenario()
        {
            var usuarios = new List<UsuarioLoja>();
            PedidoTesteRegistro? teste = null;

            var tx = new Mock<IAcompanhamentoTransacao>();
            tx.SetupGet(t => t.Estado).Returns(Estado);
            tx.Setup(t => t.CriarOuAtualizarLojaAsync(It.IsAny<CriarLojaRequest>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Estado.EstabelecimentoId ??= Guid.NewGuid());
            var acompanhamento = new Mock<IAcompanhamentoStore>();
            acompanhamento.Setup(a => a.ResolverAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Estado);
            acompanhamento.Setup(a => a.AbrirAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(tx.Object);

            Store.Setup(s => s.FatosAsync(It.IsAny<AcompanhamentoEstado>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Fatos);
            Store.Setup(s => s.UsuariosAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => usuarios);
            Store.Setup(s => s.DefinirCaminhoAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<EventoNovo>(), It.IsAny<CancellationToken>()))
                .Callback<Guid, string, EventoNovo, CancellationToken>((_, caminho, _, _) => Estado.Caminho = caminho).ReturnsAsync(true);
            Store.Setup(s => s.DadosPedidoAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DadosLojaPedido("Rua", "1", "Centro", "Uberlandia", "MG", -18.9, -48.2, "+5534991480112"));
            Store.Setup(s => s.PedidoTesteAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => teste);
            Store.Setup(s => s.ReservarPedidoTesteAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    teste = new PedidoTesteRegistro { Id = Guid.NewGuid(), EstabelecimentoId = Estado.EstabelecimentoId!.Value, CriadoEm = Agora };
                    return teste.Id;
                });
            Store.Setup(s => s.VincularPedidoTesteAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Callback<Guid, int, CancellationToken>((_, pedido, _) => { teste!.PedidoId = pedido; teste.StatusPedido = 1; });

            Acoes.SetupGet(a => a.BaseDoPainel).Returns("https://painel.exemplo.com");
            Acoes.Setup(a => a.CriarUsuarioAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, string nome, string email, string fone, string _, int _, CancellationToken _) =>
                {
                    usuarios.Add(new UsuarioLoja(10, nome, email, fone, "dono", true));
                    return new AcessoLinkDto(10, nome, email, "convite", "abc", Agora.AddDays(7));
                });
            Acoes.Setup(a => a.CriarPedidoTesteAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<Guid>(), It.IsAny<DadosLojaPedido>(), It.IsAny<string>(),
                    It.IsAny<CancellationToken>())).ReturnsAsync(55);

            Servico = new ImplantacaoService(acompanhamento.Object, Store.Object, Acoes.Object, Mock.Of<ICrmService>(), new Relogio());
        }
    }
}
