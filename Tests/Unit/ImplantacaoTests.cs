using APIBack.Acompanhamento.Fases;
using APIBack.Acompanhamento.Implantacao;
using APIBack.Service;
using APIBack.Service.Interface;
using Moq;
using Xunit;
using F = APIBack.Acompanhamento.Fases.FasesAcompanhamento;
using I = APIBack.Acompanhamento.Implantacao.ItensImplantacao;

namespace APIBack.Tests.Unit;

/// <summary>Ficha da loja, fase 2: checklist e dependencias, idempotencia, caminho, acoes por fase e historico sem repeticao.</summary>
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
    public async Task Desconto_so_em_loja_operando_e_nao_mexe_na_cobranca()
    {
        var c = new Cenario();
        var pedido = new DescontoRequest { Valor = 20m, Meses = 3, Motivo = "atraso nosso", ChaveIdempotencia = "d1" };
        await Assert.ThrowsAsync<AcompanhamentoException>(() => c.Servico.DarDescontoAsync(c.Estado.Id, pedido, 7));

        c.Estado.Fase = F.Operando;
        var primeiro = await c.Servico.DarDescontoAsync(c.Estado.Id, pedido, 7);
        var segundo = await c.Servico.DarDescontoAsync(c.Estado.Id, pedido, 7);

        Assert.False(primeiro.Repetido);
        Assert.True(segundo.Repetido);
        Assert.False(primeiro.AplicadoNaCobranca);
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
        Assert.Equal(new[] { "plano", "desconto", "reimplantar", "passar", "sinalizar", "pediu_cancelar" }, AcoesPorFase.Todas[F.Operando].Select(a => a.Chave));
        Assert.DoesNotContain(PassagensCatalogo.Todas, p => p.Nome.StartsWith("Voltar a operar", StringComparison.Ordinal));
    }

    // ---- historico

    [Fact]
    public void Historico_tem_um_fato_por_linha_sem_codigo_cru_e_com_reais()
    {
        var f = new FontesHistorico();
        f.Nomes[7] = "Ana";
        var passagem = Guid.NewGuid();
        f.Passagens.Add(new PassagemFonte(passagem, "Proposta aceita", "feita", "aceite verbal", "{\"aceite\":\"verbal\"}", 99m, Agora, 7));
        f.Fases.Add(new FaseFonte(1, null, "conversa", "Início do acompanhamento", Agora.AddDays(-3), null));
        f.Fases.Add(new FaseFonte(2, "implantacao", "teste", "Situação da loja na Gestão: teste", Agora.AddDays(1), null));
        f.Relacionamento.Add(new RelacionamentoFonte(1, "lead_criado", "{\"Origem\":\"porta_a_porta\",\"Decisor\":\"Mario\"}", Agora.AddDays(-3), 7));
        f.Eventos.Add(new EventoFonte(1, "implantacao", "Loja criada", null, Agora, 7));
        f.Eventos.Add(new EventoFonte(2, "implantacao", "Loja criada", null, Agora.AddSeconds(5), 7));
        f.Pagamentos.Add(new PagamentoFonte("c1", "Mensalidade", 0m, Agora));

        var fatos = HistoricoRegras.Montar(f);

        Assert.Single(fatos, x => x.Titulo == "Proposta aceita");
        Assert.Single(fatos, x => x.Titulo == "Loja criada");
        Assert.DoesNotContain(fatos, x => x.Titulo == "Acompanhamento começou"); // o lead criado ja conta esse fato
        Assert.Equal("Aceite: De boca · R$ 99,00 por mês", fatos.Single(x => x.Titulo == "Proposta aceita").Detalhe);
        Assert.Equal("Porta a porta · Decide: Mario", fatos.Single(x => x.Titulo == "Lead criado").Detalhe);
        Assert.Equal("Pela situação da loja", fatos.Single(x => x.Titulo == "Teste começou").Detalhe);
        Assert.Contains("R$ 0,00", fatos.Single(x => x.Titulo == "Pagamento recebido").Detalhe);
        Assert.Equal("Ana", fatos.Single(x => x.Titulo == "Proposta aceita").Quem);
        Assert.All(fatos, x => Assert.DoesNotContain("_", x.Titulo + x.Detalhe));
        Assert.All(fatos, x => Assert.Contains(x.Grupo, new[] { "marco", "contato", "implantacao" }));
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
            var chaves = new HashSet<string>();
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
            Store.Setup(s => s.RegistrarDescontoAsync(It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<EventoNovo>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, decimal _, int _, string _, string chave, EventoNovo _, CancellationToken _) => chaves.Add(chave));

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
