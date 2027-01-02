using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using APIBack.ComprasZippy;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using APIBack.Repository;
using APIBack.Service;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>A compra do site, do clique ao fim da assinatura, em PostgreSQL de verdade e com um Mercado Pago falso.</summary>
public sealed partial class ComprasZippyDatabaseTests
{
    private const string Zap = "34999990001";
    private const string Email = "ana@exemplo.com";

    private static CartaoCheckoutRequest Card() => new() { Token = "tok", PaymentMethodId = "visa", Pagador = new PagadorInfo { Email = Email } };
    private static CartaoCompraRequest Troca() => new() { Cartao = Card(), AutorizoRenovacao = true };
    private static CriarCompraZippyRequest NoCartao(Guid id, bool gratis = true, string zap = Zap, string email = Email, string? demo = null) =>
        new() { Compra = id, Forma = "cartao", Nome = "Ana Souza", Whatsapp = zap, Email = email, Gratis = gratis, Cartao = Card(), AutorizoRenovacao = true, Demonstracao = demo };
    private static CriarCompraZippyRequest NoPix(Guid id) => new() { Compra = id, Forma = "pix", Nome = "Ana Souza", Whatsapp = Zap, Email = Email };
    private static DateOnly Hoje => FusoComercial.Data(DateTimeOffset.UtcNow);

    private static async Task<(Guid Compra, Guid Loja)> Comprada(Banco db)
    {
        var s = await db.Compras.IniciarAsync(NoCartao(Guid.NewGuid()));
        Assert.Equal("acesso_pronto", s.Estado);
        return (s.Compra, s.LojaId!.Value);
    }

    /// <summary>Comprou, entrou e começou a operar.</summary>
    private static async Task<(Guid Compra, Guid Loja)> Operando(Banco db)
    {
        var c = await Comprada(db);
        await db.Execute("UPDATE usuario SET senha_pendente = FALSE");
        await db.ComecarAOperar(c.Loja);
        return c;
    }

    private static async Task<(int Lojas, int Donos, int Assinaturas, int Cobrancas, int Fichas)> Contar(Banco db) => (
        await db.Um<int>("SELECT COUNT(*) FROM estabelecimentos"), await db.Um<int>("SELECT COUNT(*) FROM usuario WHERE NOT is_super_admin"),
        await db.Um<int>("SELECT COUNT(*) FROM assinatura"), await db.Um<int>("SELECT COUNT(*) FROM comercial_cobranca"), await db.Um<int>("SELECT COUNT(*) FROM crm_oportunidade"));

    private static async Task<List<Guid>> LojasNaGestao(Banco db)
    {
        var repo = new GestaoRepository(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = db.Conexao }).Build());
        return (await repo.ListarEstabelecimentosAsync(null, null)).Select(x => x.Id).ToList();
    }

    [DeliveryDatabaseFact]
    public async Task CartaoAprovadoCriaTudoELiberaOAcesso()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Comprada(db);
        Assert.Equal((1, 1, 1, 1, 1), await Contar(db));
        var fim = FusoComercial.InicioDoDia(Hoje.AddDays(15));
        var s = await db.Compras.SituacaoAsync(compra);
        Assert.Equal(fim, s.TesteAte);
        Assert.Equal(fim, s.ProximaCobranca);
        Assert.Equal(94.99m, s.Valor);
        Assert.Equal(94.99m, await db.Um<decimal>("SELECT valor FROM comercial_cobranca"));
        var recorrencia = db.Mp.Preapprovals.Values.Single()["auto_recurring"]!;
        Assert.Equal(94.99m, recorrencia["transaction_amount"]!.GetValue<decimal>());
        Assert.Equal(Hoje.AddDays(15), FusoComercial.Data(DateTimeOffset.Parse(recorrencia["start_date"]!.GetValue<string>())));
        Assert.Equal("turbo", await db.Um<string>("SELECT plano_comercial FROM estabelecimentos"));
        Assert.Contains(loja, await LojasNaGestao(db));
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM usuario_estabelecimentos ue JOIN usuario u ON u.id = ue.id_usuario WHERE NOT u.is_super_admin AND ue.ativo"));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM crm_oportunidade WHERE deleted_at IS NOT NULL"));

        var entrar = await db.Compras.EntrarAsync(compra);
        Assert.StartsWith("https://painel.teste/auth/definir-senha?token=", entrar.Url);
        Assert.True((await db.Compras.SituacaoAsync(compra)).AcessoEnviado);
        await db.Execute("UPDATE usuario SET senha_pendente = FALSE");
        Assert.Equal("em_teste", (await db.Compras.SituacaoAsync(compra)).Estado);
        Assert.Equal("https://painel.teste/auth/login", (await db.Compras.EntrarAsync(compra)).Url);
    }

    [DeliveryDatabaseFact]
    public async Task RecusadoFicaEscondidoEDepoisAceitoLiberaAMesmaLoja()
    {
        await using var db = await Banco.Criar();
        db.Mp.Modo = Cartao.Recusado;
        var id = Guid.NewGuid();
        var s = await db.Compras.IniciarAsync(NoCartao(id));
        Assert.Equal("recusada", s.Estado);
        Assert.Null(s.LojaId);
        Assert.NotNull(s.Motivo);
        var loja = await db.Um<Guid>("SELECT id FROM estabelecimentos");
        Assert.Empty(await LojasNaGestao(db));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM usuario_estabelecimentos ue JOIN usuario u ON u.id = ue.id_usuario WHERE NOT u.is_super_admin"));
        await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.EntrarAsync(id));

        db.Mp.Modo = Cartao.Aprovado;
        s = await db.Compras.CartaoAsync(id, Troca());
        Assert.Equal("acesso_pronto", s.Estado);
        Assert.Equal(loja, s.LojaId);
        Assert.Equal((1, 1, 1, 1, 1), await Contar(db));
        Assert.Contains(loja, await LojasNaGestao(db));
    }

    [DeliveryDatabaseFact]
    public async Task ReservaSemCartaoAceitoCaiEm24HorasEPodeTentarDeNovo()
    {
        await using var db = await Banco.Criar();
        db.Mp.Modo = Cartao.Recusado;
        var id = Guid.NewGuid();
        await db.Compras.IniciarAsync(NoCartao(id));
        await db.Volta();
        Assert.Equal("reservada", await db.Um<string>("SELECT fase FROM compra_zippy"));
        await db.Dias(2);
        Assert.Equal("desistida", await db.Um<string>("SELECT fase FROM compra_zippy"));
        Assert.Equal("encerrada", await db.Um<string>("SELECT status FROM assinatura"));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM comercial_cobranca WHERE status IN ('aberta', 'processando')"));
        Assert.Empty(await LojasNaGestao(db));

        db.Mp.Modo = Cartao.Aprovado;
        var s = await db.Compras.CartaoAsync(id, Troca());
        Assert.Equal("acesso_pronto", s.Estado);
        Assert.Equal(FusoComercial.InicioDoDia(Hoje.AddDays(15)), s.TesteAte);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM estabelecimentos"));
    }

    [DeliveryDatabaseFact]
    public async Task AvisoRepetidoESimultaneoCriaUmaLojaSo()
    {
        await using var db = await Banco.Criar();
        var id = Guid.NewGuid();
        var r = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => db.Compras.IniciarAsync(NoCartao(id)))));
        Assert.All(r, s => Assert.Equal("acesso_pronto", s.Estado));
        Assert.Single(r.Select(s => s.LojaId).Distinct());
        Assert.Equal((1, 1, 1, 1, 1), await Contar(db));
        Assert.Equal(1, db.Mp.Criados);
    }

    [DeliveryDatabaseFact]
    public async Task DuasComprasDoMesmoContatoAoMesmoTempoLigamUmCartaoSo()
    {
        await using var db = await Banco.Criar();
        async Task<string> Tentar()
        {
            try { return (await db.Compras.IniciarAsync(NoCartao(Guid.NewGuid()))).Estado; }
            catch (PagamentoException ex) { return ex.Codigo; }
        }
        var r = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(Tentar)));
        Assert.Single(r, x => x == "acesso_pronto");
        Assert.All(r.Where(x => x != "acesso_pronto"), x => Assert.Contains(x, new[] { CompraCodigos.JaAssinante, CompraCodigos.TesteJaUsado }));
        Assert.Equal(1, db.Mp.Criados);
        Assert.Single(await LojasNaGestao(db));
    }

    [DeliveryDatabaseFact]
    public async Task RespostaPerdidaPerguntaAntesDeTentarDeNovo()
    {
        await using var db = await Banco.Criar();
        db.Mp.Modo = Cartao.PerdeResposta;
        await Comprada(db);
        Assert.Equal(1, db.Mp.Criados);
    }

    [DeliveryDatabaseFact]
    public async Task RespostaPerdidaESemConsultaAConferenciaAcha()
    {
        await using var db = await Banco.Criar();
        (db.Mp.Modo, db.Mp.BuscaFora) = (Cartao.PerdeResposta, true);
        var id = Guid.NewGuid();
        Assert.Equal("em_analise", (await db.Compras.IniciarAsync(NoCartao(id))).Estado);
        // A pessoa clica de novo enquanto não se sabe: não cobra outra vez.
        var criados = db.Mp.Criados;
        Assert.Equal("em_analise", (await db.Compras.IniciarAsync(NoCartao(id))).Estado);
        Assert.Equal(criados, db.Mp.Criados);
        db.Mp.BuscaFora = false;
        await db.Volta();
        Assert.Equal("acesso_pronto", (await db.Compras.SituacaoAsync(id)).Estado);
        // O que sobrou das tentativas não fica cobrando.
        await db.Execute("UPDATE compra_zippy SET tentativa_em = tentativa_em - INTERVAL '10 minutes'; UPDATE assinatura SET renovacao_autorizada_em = renovacao_autorizada_em - INTERVAL '10 minutes'");
        await db.Volta();
        Assert.Single(db.Mp.Preapprovals.Values, p => p["status"]!.GetValue<string>() == "authorized");
    }

    [DeliveryDatabaseFact]
    public async Task SemRespostaENadaCriadoPedeOCartaoDeNovo()
    {
        await using var db = await Banco.Criar();
        db.Mp.Modo = Cartao.SemResposta;
        var id = Guid.NewGuid();
        Assert.Equal("em_analise", (await db.Compras.IniciarAsync(NoCartao(id))).Estado);
        await db.Execute("UPDATE compra_zippy SET tentativa_em = tentativa_em - INTERVAL '30 minutes'");
        await db.Volta();
        Assert.Equal("recusada", (await db.Compras.SituacaoAsync(id)).Estado);
        db.Mp.Modo = Cartao.Aprovado;
        Assert.Equal("acesso_pronto", (await db.Compras.CartaoAsync(id, Troca())).Estado);
    }

    [DeliveryDatabaseFact]
    public async Task QuedaNoMeioNaoDeixaNadaPelaMetade()
    {
        await using var db = await Banco.Criar();
        // Cai criando: não sobra nem a ficha.
        await db.Execute("ALTER TABLE usuario_empresas RENAME TO fora");
        await Assert.ThrowsAnyAsync<Exception>(() => db.Compras.IniciarAsync(NoCartao(Guid.NewGuid())));
        Assert.Equal((0, 0, 0, 0, 0), await Contar(db));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM empresas"));
        await db.Execute("ALTER TABLE fora RENAME TO usuario_empresas; ALTER TABLE acompanhamento RENAME TO fora");
        // Cai liberando: o pagamento fica gravado, o dono é avisado e a conferência termina.
        var id = Guid.NewGuid();
        Assert.Equal("preparando", (await db.Compras.IniciarAsync(NoCartao(id))).Estado);
        Assert.Contains(await db.Compras.AlertasAsync(), a => a.Tipo == "paga_sem_loja");
        await db.Execute("UPDATE compra_zippy SET aceita_em = aceita_em - INTERVAL '10 minutes'");
        Assert.Equal("atencao", (await db.Compras.SituacaoAsync(id)).Estado);
        await db.Execute("ALTER TABLE fora RENAME TO acompanhamento");
        await db.Volta();
        Assert.Equal("acesso_pronto", (await db.Compras.SituacaoAsync(id)).Estado);
        Assert.DoesNotContain(await db.Compras.AlertasAsync(), a => a.Tipo == "paga_sem_loja");
        Assert.Equal(1, db.Mp.Criados);
    }

    [DeliveryDatabaseFact]
    public async Task PixSoCriaLojaVisivelDepoisDePagoERenovaTodoMes()
    {
        await using var db = await Banco.Criar();
        var id = Guid.NewGuid();
        var s = await db.Compras.IniciarAsync(NoPix(id));
        Assert.Equal("aguardando_pix", s.Estado);
        Assert.StartsWith("00020126pix", s.Pix!.CopiaECola);
        Assert.Null(s.LojaId);
        Assert.Null(s.TesteAte);
        Assert.Empty(await LojasNaGestao(db));

        await db.PagarPix();
        s = await db.Compras.SituacaoAsync(id);
        Assert.Equal("acesso_pronto", s.Estado);
        Assert.Contains(s.LojaId!.Value, await LojasNaGestao(db));
        Assert.Equal(Hoje, FusoComercial.Data(await db.Um<DateTime>("SELECT periodo_inicio FROM assinatura")));
        await db.Execute("UPDATE usuario SET senha_pendente = FALSE");
        await db.ComecarAOperar(s.LojaId.Value);
        await db.Volta();
        Assert.Equal("paga", (await db.Compras.SituacaoAsync(id)).Estado);
        Assert.Equal("ativo", await db.SituacaoLoja(s.LojaId.Value));

        // A fatura seguinte nasce antes de o mês acabar.
        await db.Dias(26);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM comercial_cobranca WHERE status = 'aberta' AND vencimento > NOW()"));
        Assert.Equal("paga", (await db.Compras.SituacaoAsync(id)).Estado);
    }

    [DeliveryDatabaseFact]
    public async Task PixVencidoNaoCriaNadaEPodeGerarOutro()
    {
        await using var db = await Banco.Criar();
        var id = Guid.NewGuid();
        await db.Compras.IniciarAsync(NoPix(id));
        await db.Dias(2);
        var s = await db.Compras.SituacaoAsync(id);
        Assert.Equal("recusada", s.Estado);
        Assert.Empty(await LojasNaGestao(db));
        s = await db.Compras.IniciarAsync(NoPix(id));
        Assert.Equal("aguardando_pix", s.Estado);
        Assert.NotNull(s.Pix);
        await db.PagarPix();
        Assert.Equal("acesso_pronto", (await db.Compras.SituacaoAsync(id)).Estado);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM estabelecimentos"));
    }

    [DeliveryDatabaseFact]
    public async Task EmailQueJaTemContaEsperaAPessoaConfirmar()
    {
        await using var db = await Banco.Criar();
        var velha = Guid.NewGuid();
        await db.Execute(@"INSERT INTO estabelecimentos (id, nome_fantasia, situacao_comercial) VALUES (@L, 'Antiga', 'ativo');
INSERT INTO usuario (id, nome, email, senha, is_super_admin) VALUES (50, 'Ana', 'Ana@Exemplo.com', 'senha-dela', FALSE), (51, 'Outra', 'outra@exemplo.com', 'x', FALSE);
INSERT INTO usuario_estabelecimentos (id, id_usuario, id_estabelecimento, tipo_acesso, status, ativo) VALUES (gen_random_uuid(), 50, @L, 'gerente_estabelecimento', 'ativo', TRUE);", new { L = velha });
        var (compra, loja) = await Comprada(db);
        Assert.NotEqual(velha, loja);
        Assert.Equal(2, await db.Um<int>("SELECT COUNT(*) FROM usuario WHERE NOT is_super_admin"));
        Assert.Equal("senha-dela", await db.Um<string>("SELECT senha FROM usuario WHERE id = 50"));
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM usuario_estabelecimentos WHERE id_usuario = 50"));
        Assert.Equal($"https://painel.teste/adicionar-loja?compra={compra}", (await db.Compras.EntrarAsync(compra)).Url);
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM usuario_convites"));

        Assert.Equal(loja, Assert.Single(await db.Compras.LojasAConfirmarAsync(50)).LojaId);
        Assert.Empty(await db.Compras.LojasAConfirmarAsync(51));
        await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.ConfirmarAsync(compra, 51));
        await db.Compras.ConfirmarAsync(compra, 50);
        await db.Compras.ConfirmarAsync(compra, 50);
        Assert.Equal(2, await db.Um<int>("SELECT COUNT(*) FROM usuario_estabelecimentos WHERE id_usuario = 50 AND ativo"));
        Assert.Equal("em_teste", (await db.Compras.SituacaoAsync(compra)).Estado);
    }

    [DeliveryDatabaseFact]
    public async Task CincoDiasParaMontarALojaNaoMudamAData()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Comprada(db);
        await db.Dias(5);
        await db.ComecarAOperar(loja);
        await db.Volta();
        var fim = FusoComercial.InicioDoDia(Hoje.AddDays(10));
        Assert.Equal(fim.UtcDateTime, await db.Um<DateTime>("SELECT teste_termina_em FROM estabelecimentos"));
        Assert.Equal(fim.UtcDateTime, await db.Um<DateTime>("SELECT vencimento FROM comercial_cobranca"));
        var s = await db.Compras.SituacaoAsync(compra);
        Assert.Equal((fim, fim), (s.TesteAte, s.ProximaCobranca));
    }

    [DeliveryDatabaseFact]
    public async Task FimDoTesteCobraUmaVezEALojaSegueAtiva()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Operando(db);
        await db.Dias(15);
        await db.Debito(true, 9001);
        await db.Debito(true, 9001);
        await db.Volta();
        Assert.Equal("paga", (await db.Compras.SituacaoAsync(compra)).Estado);
        Assert.Equal("ativo", await db.SituacaoLoja(loja));
        Assert.Equal(94.99m, await db.Um<decimal>("SELECT SUM(valor_pago) FROM comercial_cobranca"));
        await db.Dias(5);
        Assert.Equal("ativo", await db.SituacaoLoja(loja));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem WHERE tipo IN ('cobranca_falhou', 'loja_pausada')"));
    }

    [DeliveryDatabaseFact]
    public async Task NaoPagouAvisaTolera3DiasPausaEVoltaPagando()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Operando(db);
        await db.Dias(15);
        await db.Debito(false, 9001);
        await db.Debito(false, 9001);
        Assert.Equal("cobranca_falhou", (await db.Compras.SituacaoAsync(compra)).Estado);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem WHERE tipo = 'cobranca_falhou'"));
        await db.Dias(3);
        Assert.NotEqual("bloqueado", await db.SituacaoLoja(loja));
        // Pedido na rua no dia da pausa: espera.
        await db.Execute("INSERT INTO pedido (id_estabelecimento, status_pedido) VALUES (@L, 1)", new { L = loja });
        await db.Passar(1);
        await db.Get<CompraConferencia>().RodarAsync(FusoComercial.InicioDoDia(Hoje).AddHours(1), default);
        Assert.NotEqual("bloqueado", await db.SituacaoLoja(loja));
        await db.Execute("UPDATE pedido SET status_pedido = 3");
        await db.Get<CompraConferencia>().RodarAsync(FusoComercial.InicioDoDia(Hoje).AddHours(2), default);
        Assert.Equal("bloqueado", await db.SituacaoLoja(loja));
        Assert.Equal("pausada", (await db.Compras.SituacaoAsync(compra)).Estado);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem WHERE tipo = 'loja_pausada'"));
        await db.Dias(2);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM pedido"));

        var fatura = await db.Um<Guid>("SELECT id FROM comercial_cobranca WHERE status IN ('aberta', 'processando')");
        await db.Get<IAssinaturaService>().PagarAsync(loja, fatura, new PagarCobrancaRequest { Metodo = "pix" }, null);
        await db.PagarPix();
        Assert.NotEqual("bloqueado", await db.SituacaoLoja(loja));
        await db.Volta();
        Assert.Equal("ativo", await db.SituacaoLoja(loja));
        Assert.Equal("paga", (await db.Compras.SituacaoAsync(compra)).Estado);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem WHERE tipo = 'loja_voltou'"));
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM estabelecimentos"));
    }

    [DeliveryDatabaseFact]
    public async Task GestaoDesbloqueouAMaoEAMesmaFaturaNaoPausaDeNovo()
    {
        await using var db = await Banco.Criar();
        var (_, loja) = await Operando(db);
        await db.Dias(19);
        Assert.Equal("bloqueado", await db.SituacaoLoja(loja));
        await using (var cx = await db.Abrir())
        {
            await using var tx = await cx.BeginTransactionAsync();
            await SituacaoComercialService.AplicarNaTransacaoAsync(cx, tx, loja, new AcaoSituacaoRequest("desbloquear", null, null, null), 1, "gestao", SituacaoComercialService.AcoesInternas.Nenhuma, default);
            await tx.CommitAsync();
        }
        await db.Dias(2);
        Assert.NotEqual("bloqueado", await db.SituacaoLoja(loja));
    }

    [DeliveryDatabaseFact]
    public async Task CancelarNoTesteNaoCobraEALojaValeAteOFim()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Operando(db);
        await db.Dias(3);
        var s = await db.Compras.CancelarAsync(compra);
        Assert.Equal("cancelada_valendo", s.Estado);
        Assert.Equal(FusoComercial.InicioDoDia(Hoje.AddDays(12)), s.ValidaAte);
        Assert.Null(s.ProximaCobranca);
        Assert.Equal("cancelled", db.Mp.Preapprovals.Values.Single()["status"]!.GetValue<string>());
        await db.Dias(11);
        Assert.Equal("teste", await db.SituacaoLoja(loja));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem"));
        await db.Dias(1);
        Assert.Equal("bloqueado", await db.SituacaoLoja(loja));
        Assert.Equal("pausada", (await db.Compras.SituacaoAsync(compra)).Estado);
        Assert.Equal(0m, await db.Um<decimal>("SELECT COALESCE(SUM(valor_pago), 0) FROM comercial_cobranca"));

        // O teste não se repete, nem com outra compra.
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.IniciarAsync(NoCartao(Guid.NewGuid())));
        Assert.Equal(CompraCodigos.TesteJaUsado, ex.Codigo);

        // Voltar depois do fim: cobra hoje e a mesma loja volta quando o pagamento passar.
        s = await db.Compras.VoltarAsync(compra, Troca());
        Assert.Equal("pausada", s.Estado);
        await db.Debito(true);
        await db.Volta();
        Assert.Equal("ativo", await db.SituacaoLoja(loja));
        Assert.Equal("paga", (await db.Compras.SituacaoAsync(compra)).Estado);
    }

    [DeliveryDatabaseFact]
    public async Task VoltarAntesDoFimDoTesteMantemAData()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Operando(db);
        await db.Dias(2);
        await db.Compras.CancelarAsync(compra);
        await db.Dias(1);
        var s = await db.Compras.VoltarAsync(compra, Troca());
        var fim = FusoComercial.InicioDoDia(Hoje.AddDays(12));
        Assert.Equal("em_teste", s.Estado);
        Assert.Equal((fim, fim), (s.TesteAte, s.ProximaCobranca));
        Assert.Single(db.Mp.Preapprovals.Values, p => p["status"]!.GetValue<string>() == "authorized");
        await db.Volta();
        Assert.Equal("teste", await db.SituacaoLoja(loja));
    }

    [DeliveryDatabaseFact]
    public async Task CancelarDepoisDePagoValeAteOFimDoMes()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Operando(db);
        await db.Dias(15);
        await db.Debito(true);
        await db.Dias(10);
        var s = await db.Compras.CancelarAsync(compra);
        Assert.Equal("cancelada_valendo", s.Estado);
        Assert.True(s.ValidaAte > DateTimeOffset.UtcNow.AddDays(17));
        await db.Dias(17);
        Assert.Equal("ativo", await db.SituacaoLoja(loja));
        await db.Dias(5);
        Assert.Equal("bloqueado", await db.SituacaoLoja(loja));
        Assert.Equal(94.99m, await db.Um<decimal>("SELECT SUM(valor_pago) FROM comercial_cobranca"));
    }

    [DeliveryDatabaseFact]
    public async Task DevolverEm7DiasDevolveUmaVezSo()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Operando(db);
        Assert.Equal(CompraCodigos.NadaPago, (await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.DevolverAsync(compra))).Codigo);
        await db.Dias(15);
        await db.Debito(true);
        await db.Dias(6);
        db.Mp.PerdeDevolucao = true;
        var s = await db.Compras.DevolverAsync(compra);
        Assert.Equal("pausada", s.Estado); // resposta perdida: a conferência termina
        await db.Volta();
        await db.Compras.DevolverAsync(compra);
        await db.Volta();
        Assert.Equal("devolvida", (await db.Compras.SituacaoAsync(compra)).Estado);
        Assert.Equal(1, db.Mp.Devolucoes);
        Assert.Equal("bloqueado", await db.SituacaoLoja(loja));
        Assert.DoesNotContain(db.Mp.Preapprovals.Values, p => p["status"]!.GetValue<string>() == "authorized");
        await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.VoltarAsync(compra, null));
    }

    [DeliveryDatabaseFact]
    public async Task DevolverPixEForaDoPrazo()
    {
        await using var db = await Banco.Criar();
        var id = Guid.NewGuid();
        await db.Compras.IniciarAsync(NoPix(id));
        await db.PagarPix();
        await db.Passar(8);
        Assert.Equal(CompraCodigos.ForaDoPrazo, (await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.DevolverAsync(id))).Codigo);
        await db.Passar(-2);
        await db.Compras.DevolverAsync(id);
        await db.Volta();
        Assert.Equal("devolvida", (await db.Compras.SituacaoAsync(id)).Estado);
        Assert.Equal(1, db.Mp.Devolucoes);
    }

    [DeliveryDatabaseFact]
    public async Task ContestacaoPausaEAvisaODono()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Operando(db);
        await db.Dias(15);
        await db.Debito(true);
        db.Mp.Pagamentos.Values.Single().Status = "charged_back";
        await db.Dias(1);
        Assert.Equal("bloqueado", await db.SituacaoLoja(loja));
        Assert.Contains(await db.Compras.AlertasAsync(), a => a.Tipo == "contestacao");
        Assert.Equal("pausada", (await db.Compras.SituacaoAsync(compra)).Estado);
    }

    [DeliveryDatabaseFact]
    public async Task AvisosDoFimDoTesteSaoUmPorDiaNosUltimos5()
    {
        await using var db = await Banco.Criar();
        await Operando(db);
        await db.Dias(9);
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem"));
        for (var i = 1; i <= 5; i++)
        {
            await db.Dias(1);
            await db.Volta();
            Assert.Equal(i, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem WHERE tipo = 'teste_acabando'"));
        }
        await db.Dias(1);
        Assert.Equal(5, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem WHERE tipo = 'teste_acabando'"));
        Assert.Equal("Falta 1 dia", await db.Um<string>("SELECT parametros[2] FROM compra_zippy_mensagem ORDER BY id DESC LIMIT 1"));
    }

    [DeliveryDatabaseFact]
    public async Task SemTesteSoLiberaQuandoOPagamentoPassa()
    {
        await using var db = await Banco.Criar();
        var id = Guid.NewGuid();
        var s = await db.Compras.IniciarAsync(NoCartao(id, gratis: false));
        Assert.Equal("em_analise", s.Estado);
        Assert.Empty(await LojasNaGestao(db));
        await db.Debito(true);
        s = await db.Compras.SituacaoAsync(id);
        Assert.Equal("acesso_pronto", s.Estado);
        Assert.Null(s.TesteAte);
        Assert.Equal(CompraCodigos.JaAssinante, (await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.IniciarAsync(NoCartao(Guid.NewGuid(), gratis: false)))).Codigo);
    }

    [DeliveryDatabaseFact]
    public async Task DemonstracaoViraLojaDefinitivaSoComOCodigo()
    {
        await using var db = await Banco.Criar();
        var criar = db.Get<ICriacaoDeLoja>();
        var d = await criar.CriarDemonstracaoAsync(new("Ana Souza", Zap, Email));
        var de_novo = await criar.CriarDemonstracaoAsync(new("Ana Souza", "55" + Zap, Email));
        Assert.Equal((d.LojaId, true), (de_novo.LojaId, de_novo.JaExistia));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM comercial_cobranca"));
        await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.IniciarAsync(NoCartao(Guid.NewGuid(), demo: "inventado")));

        await db.ComecarAOperar(d.LojaId);
        await db.Dias(4);
        var s = await db.Compras.IniciarAsync(NoCartao(Guid.NewGuid(), demo: d.Codigo));
        Assert.Equal((d.LojaId, "acesso_pronto"), (s.LojaId, s.Estado));
        Assert.Equal(FusoComercial.InicioDoDia(Hoje.AddDays(15)), s.TesteAte);
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM estabelecimentos"));
        await db.Dias(14);
        Assert.Equal("teste", await db.SituacaoLoja(d.LojaId)); // o fim da demonstração não vale mais
    }

    [DeliveryDatabaseFact]
    public async Task DemonstracaoSemCodigoFicaSeparadaEPausaNoFim()
    {
        await using var db = await Banco.Criar();
        var d = await db.Get<ICriacaoDeLoja>().CriarDemonstracaoAsync(new("Ana Souza", Zap, Email));
        var (_, loja) = await Comprada(db);
        Assert.NotEqual(d.LojaId, loja);
        Assert.Contains(await db.Compras.AlertasAsync(), a => a.Tipo == "demonstracao_separada");
        await db.Dias(15);
        Assert.Equal("bloqueado", await db.SituacaoLoja(d.LojaId));
        Assert.NotEqual("bloqueado", await db.SituacaoLoja(loja));
    }

    [DeliveryDatabaseFact]
    public async Task QuemComprouAntesDoSiteCriarLojaCriaADeleENaoPausaSozinha()
    {
        await using var db = await Banco.Criar();
        await db.Chave(false); // não é venda nova
        var criar = db.Get<ICriacaoDeLoja>();
        var pedido = new DemonstracaoPedido("Ana Souza", Zap, Email, new(Guid.NewGuid(), "cartao", Hoje.AddDays(12)));
        var d = await criar.CriarDemonstracaoAsync(pedido);
        Assert.StartsWith("https://painel.teste/auth/definir-senha?token=", d.UrlDeEntrada);
        Assert.Equal(FusoComercial.InicioDoDia(Hoje.AddDays(12)), d.ValidaAte); // termina no dia da primeira cobrança
        Assert.Equal((d.LojaId, true), ((await criar.CriarDemonstracaoAsync(pedido)) is var x ? (x.LojaId, x.JaExistia) : default));
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM estabelecimentos"));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM comercial_cobranca"));
        await Assert.ThrowsAsync<PagamentoException>(() => criar.CriarDemonstracaoAsync(pedido with { JaComprou = pedido.JaComprou! with { Forma = "" } }));
        await db.ComecarAOperar(d.LojaId);
        await db.Dias(16);
        Assert.NotEqual("bloqueado", await db.SituacaoLoja(d.LojaId));
        Assert.Contains(await db.Compras.AlertasAsync(), a => a.Tipo == "compra_antiga");
    }

    [DeliveryDatabaseFact]
    public async Task CompraAntigaComEmailQueJaTemContaPodeCriarAcessoComOutroEmail()
    {
        await using var db = await Banco.Criar();
        await db.Execute("INSERT INTO usuario (nome, email, senha, is_super_admin) VALUES ('Ana', 'ana@exemplo.com', 'x', FALSE)");
        var criar = db.Get<ICriacaoDeLoja>();
        var pedido = new DemonstracaoPedido("Ana Souza", Zap, Email, new(Guid.NewGuid(), "cartao", Hoje.AddDays(12)));
        var d = await criar.CriarDemonstracaoAsync(pedido);
        Assert.Contains("/adicionar-loja?compra=", d.UrlDeEntrada);
        await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.EmailDaCompraAntigaAsync(d.Compra, "sem-arroba"));

        await db.Compras.EmailDaCompraAntigaAsync(d.Compra, "nova@exemplo.com");
        var nova = await criar.CriarDemonstracaoAsync(pedido);
        Assert.Equal((d.LojaId, true), (nova.LojaId, nova.JaExistia));
        Assert.StartsWith("https://painel.teste/auth/definir-senha?token=", nova.UrlDeEntrada);
        Assert.Equal("nova@exemplo.com", await db.Um<string>("SELECT u.email FROM usuario_estabelecimentos ue JOIN usuario u ON u.id = ue.id_usuario WHERE NOT u.is_super_admin AND ue.ativo AND ue.id_estabelecimento = @L", new { L = d.LojaId }));
        Assert.Equal("x", await db.Um<string>("SELECT senha FROM usuario WHERE email = 'ana@exemplo.com'")); // a conta antiga não muda

        // Depois que alguém entrou, a loja não troca mais de dono por aqui.
        await db.Execute("UPDATE usuario SET senha_pendente = FALSE");
        Assert.Equal(CompraCodigos.JaEntrou, (await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.EmailDaCompraAntigaAsync(d.Compra, "outra@exemplo.com"))).Codigo);
    }

    [DeliveryDatabaseFact]
    public async Task DemonstracaoDoWhatsappDeQuemJaComprouTambemNaoPausa()
    {
        await using var db = await Banco.Criar();
        var criar = db.Get<ICriacaoDeLoja>();
        var d = await criar.CriarDemonstracaoAsync(new("Ana Souza", Zap, Email));
        var mesma = await criar.CriarDemonstracaoAsync(new("Ana Souza", Zap, Email, new(Guid.NewGuid(), "pix", null)));
        Assert.Equal((d.LojaId, true), (mesma.LojaId, mesma.JaExistia));
        await db.Dias(16);
        Assert.NotEqual("bloqueado", await db.SituacaoLoja(d.LojaId));
    }

    [DeliveryDatabaseFact]
    public async Task ContatoErradoECorrigidoAntesDeEntrar()
    {
        await using var db = await Banco.Criar();
        var (compra, loja) = await Comprada(db);
        await db.Compras.EntrarAsync(compra);
        await db.Compras.ContatoAsync(compra, new() { Whatsapp = "34999990002", Email = "certo@exemplo.com" });
        Assert.Equal("certo@exemplo.com", await db.Um<string>("SELECT email FROM usuario WHERE NOT is_super_admin"));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM usuario_convites WHERE usado_em IS NULL"));
        // O e-mail certo já era de outra pessoa cadastrada: a loja espera ela confirmar.
        await db.Execute("INSERT INTO usuario (nome, email, senha, is_super_admin) VALUES ('Bia', 'bia@exemplo.com', 'x', FALSE)");
        await db.Compras.ContatoAsync(compra, new() { Email = "bia@exemplo.com" });
        Assert.Contains("/adicionar-loja?compra=", (await db.Compras.EntrarAsync(compra)).Url);
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM usuario_estabelecimentos ue JOIN usuario u ON u.id = ue.id_usuario WHERE NOT u.is_super_admin AND ue.ativo AND ue.id_estabelecimento = @loja", new { loja }));
    }

    [DeliveryDatabaseFact]
    public async Task DesligadoNaoVendeMasContinuaConferindo()
    {
        await using var db = await Banco.Criar();
        var (compra, _) = await Operando(db);
        await db.Chave(false);
        Assert.False((await db.Compras.ConfigAsync()).Ligado);
        Assert.Equal(CompraCodigos.Desligado, (await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.IniciarAsync(NoCartao(Guid.NewGuid(), zap: "34999990009", email: "x@exemplo.com")))).Codigo);
        Assert.Equal((1, 1, 1, 1, 1), await Contar(db));
        await db.Dias(15);
        await db.Debito(true);
        Assert.Equal("paga", (await db.Compras.SituacaoAsync(compra)).Estado);
    }

    [DeliveryDatabaseFact]
    public async Task LojaAtualQueNaoPagouNuncaEPausadaSozinha()
    {
        await using var db = await Banco.Criar();
        var loja = Guid.NewGuid();
        await db.Execute("INSERT INTO estabelecimentos (id, nome_fantasia, situacao_comercial, operacao_iniciada_em) VALUES (@L, 'Atual', 'ativo', NOW())", new { L = loja });
        await db.Get<IAssinaturaService>().ContratarAsync(loja, new ContratarRequest { Plano = "rota", Periodicidade = "mensal" }, null);
        await db.Dias(12);
        Assert.Equal("ativo", await db.SituacaoLoja(loja));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy"));
        Assert.Equal(0, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_mensagem"));
        Assert.Equal(249m, await db.Um<decimal>("SELECT valor FROM comercial_cobranca ORDER BY vencimento LIMIT 1"));
    }

    [DeliveryDatabaseFact]
    public async Task MudancasEVersaoSoAndamQuandoAlgoMuda()
    {
        await using var db = await Banco.Criar();
        var antes = DateTimeOffset.UtcNow.AddMinutes(-1);
        var (compra, _) = await Comprada(db);
        var v = (await db.Compras.SituacaoAsync(compra)).Versao;
        await db.Volta();
        Assert.Equal(v, (await db.Compras.SituacaoAsync(compra)).Versao);
        Assert.Equal(compra, Assert.Single(await db.Compras.MudancasAsync(antes)).Compra);
        await db.Execute("UPDATE usuario SET senha_pendente = FALSE");
        Assert.True((await db.Compras.SituacaoAsync(compra)).Versao > v);
    }

    [DeliveryDatabaseFact]
    public async Task MigracaoPodeRodarDeNovoConferirEVoltar()
    {
        await using var db = await Banco.Criar();
        await Comprada(db);
        await db.Execute(Sql("20270201_01_compras_zippy.sql"));
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy"));
        await db.Execute(Sql("20270201_02_compras_zippy_verify.sql"));
        await db.Execute(Sql("rollback", "20270201_01_compras_zippy.down.sql"));
        Assert.True(await db.Um<bool>("SELECT to_regclass('compra_zippy') IS NULL"));
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM estabelecimentos"));
        // Sem as tabelas, o resto do sistema segue.
        await ((Func<Task>)(async () => await LojasNaGestao(db)))();
        await db.Debito(true);
        Assert.Equal("paga", await db.Um<string>("SELECT status FROM comercial_cobranca"));
    }
}
