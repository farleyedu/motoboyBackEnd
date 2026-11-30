using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.GestaoMensagens;
using APIBack.Payments.Assinaturas;
using APIBack.Service;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Liberações da Gestão, extras vencidos e cobrança conversada no chamado.</summary>
public sealed partial class AssinaturaDatabaseTests
{
    private static ILiberacoesService Liberacoes(Banco db) => db.Get<ILiberacoesService>();

    private static Task<string> Situacao(Banco db, Guid liberacao) =>
        db.Scalar<string>($"SELECT situacao FROM comercial_liberacao WHERE id = '{liberacao}'");

    private static Task Baixar(Banco db, Guid cobranca) =>
        db.Get<IAssinaturaService>().BaixaManualAsync(cobranca, new BaixaManualRequest { Motivo = "teste" }, 1);

    private static Task Vencer(Banco db, DateTimeOffset agora) =>
        LiberacoesSql.VencerAsync(db.Get<NpgsqlDataSource>(), db.Get<IMemoryCache>(), agora, CancellationToken.None);

    private static async Task<Guid> ProximaFatura(Banco db)
    {
        var assinatura = await db.Scalar<Guid>("SELECT id FROM assinatura WHERE status = 'ativa'");
        var fim = await db.Scalar<DateTime>("SELECT periodo_fim FROM assinatura WHERE status = 'ativa'");
        await using var cx = await db.Abrir();
        await AssinaturaWorker.GerarProximoCicloAsync(cx, assinatura, new DateTimeOffset(fim, TimeSpan.Zero).AddDays(-1), CancellationToken.None);
        return await db.Scalar<Guid>(@"SELECT c.id FROM comercial_cobranca c JOIN assinatura_ciclo ci ON ci.id = c.id_ciclo
 WHERE c.status = 'aberta' ORDER BY ci.numero DESC LIMIT 1");
    }

    private static Task<decimal> Valor(Banco db, Guid cobranca) => db.Scalar<decimal>($"SELECT valor FROM comercial_cobranca WHERE id = '{cobranca}'");

    private static Task<LiberacaoGestaoDto> AssinarPelaGestao(Banco db, string condicao = "normal", decimal? valor = null, int? mensalidades = null) =>
        Liberacoes(db).CriarAsync(db.Loja, new CriarLiberacaoRequest
        {
            Tipo = "plano", Chave = "rota", Condicao = condicao, Valor = valor, Mensalidades = mensalidades, Libera = "agora"
        }, 7);

    [DeliveryDatabaseFact]
    public async Task ModuloComPagamentoSoLigaDepoisDePago()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await AssinarPelaGestao(db);

        var l = await Liberacoes(db).CriarAsync(db.Loja, new CriarLiberacaoRequest
        {
            Tipo = "modulo", Chave = "financeiro", Condicao = "normal", Valor = 50, Libera = "apos_pagamento", Motivo = "pediu"
        }, 7);

        Assert.Equal("aguardando_pagamento", l.Situacao);
        Assert.False(await Tem(db, "FINANCEIRO"));
        Assert.Equal("Gerente", l.Autor);
        Assert.NotEmpty(l.Historico);

        await Baixar(db, l.CobrancaId!.Value);

        Assert.True(await Tem(db, "FINANCEIRO"));
        Assert.Equal("ativa", await Situacao(db, l.Id));
    }

    [DeliveryDatabaseFact]
    public async Task CortesiaComDataVenceETiraSoOModuloDela()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await AssinarPelaGestao(db);
        var ate = DateTime.UtcNow.AddDays(5).ToString("yyyy-MM-dd");
        var fora = await Liberacoes(db).CriarAsync(db.Loja, new CriarLiberacaoRequest { Tipo = "modulo", Chave = "Financeiro", Condicao = "cortesia", ValidoAte = ate }, 7);
        var doPlano = await Liberacoes(db).CriarAsync(db.Loja, new CriarLiberacaoRequest { Tipo = "modulo", Chave = "Mapa", Condicao = "cortesia", ValidoAte = ate }, 7);
        Assert.Null(fora.CobrancaId);
        Assert.True(await Tem(db, "FINANCEIRO"));

        await Vencer(db, DateTimeOffset.UtcNow.AddDays(8));

        Assert.False(await Tem(db, "FINANCEIRO"));
        Assert.True(await Tem(db, "MAPA"));
        Assert.Equal("vencida", await Situacao(db, fora.Id));
        Assert.Equal("vencida", await Situacao(db, doPlano.Id));
    }

    [DeliveryDatabaseTheory]
    [InlineData("reduzir", 249)]
    [InlineData("manter", 299)]
    public async Task ItemMensalEntraNaFaturaERemoverMantemOuReduz(string precoPlano, int esperado)
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await AssinarPelaGestao(db);
        var l = await Liberacoes(db).CriarAsync(db.Loja, new CriarLiberacaoRequest
        {
            Tipo = "modulo", Chave = "Financeiro", Condicao = "normal", Valor = 50, Recorrente = true
        }, 7);
        var proxima = await ProximaFatura(db);
        Assert.Equal(299m, await Valor(db, proxima));

        var removida = await Liberacoes(db).RemoverAsync(db.Loja, l.Id, new RemoverLiberacaoRequest { PrecoPlano = precoPlano }, 7);

        Assert.Equal("removida", removida.Situacao);
        Assert.False(await Tem(db, "FINANCEIRO"));
        Assert.Equal((decimal)esperado, await Valor(db, proxima));
        Assert.Equal((decimal)esperado, await db.Scalar<decimal>("SELECT preco FROM assinatura"));
    }

    [DeliveryDatabaseFact]
    public async Task DescontoDoPlanoPorUmaMensalidadeVoltaAoPrecoNormal()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        var l = await AssinarPelaGestao(db, "desconto", 100, mensalidades: 1);
        Assert.Equal(249m, l.PrecoNormal);
        Assert.Equal(100m, await Valor(db, l.CobrancaId!.Value));

        Assert.Equal(249m, await Valor(db, await ProximaFatura(db)));
        Assert.True(await Tem(db, "MAPA"));
    }

    [DeliveryDatabaseFact]
    public async Task ExtraVencidoEInformadoAteALojaRecuperarOModulo()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await AssinarPelaGestao(db);
        var produto = await db.Scalar<long>(
            "INSERT INTO produtos_avulsos (nome, preco, modulos_ativos) VALUES ('Financeiro', 59, '{FINANCEIRO}') RETURNING id");
        var l = await Liberacoes(db).CriarAsync(db.Loja, new CriarLiberacaoRequest { Tipo = "extra", Chave = produto.ToString(), Condicao = "cortesia" }, 7);
        Assert.Null(l.ValidoAte);
        Assert.True(await Tem(db, "FINANCEIRO"));
        var painel = db.Get<IAssinaturaService>();
        Assert.Empty((await painel.PainelAsync(db.Loja, true)).ExtrasVencidos);

        await db.Execute("UPDATE compra_extra SET status = 'expirada', vigencia_fim = NOW() - INTERVAL '1 hour'; UPDATE estabelecimentos SET modulos_ativos = '{GERAL,PEDIDOS,MAPA}'");

        var vencido = Assert.Single((await painel.PainelAsync(db.Loja, true)).ExtrasVencidos);
        Assert.Equal(produto, vencido.ProdutoAvulsoId);
        Assert.Equal(new[] { "FINANCEIRO" }, vencido.Modulos);
        Assert.True(vencido.PodeRecomprar);
        Assert.Equal("vencida", Assert.Single(await Liberacoes(db).ListarAsync(db.Loja), x => x.Tipo == "extra").Situacao);

        await Liberacoes(db).CriarAsync(db.Loja, new CriarLiberacaoRequest { Tipo = "modulo", Chave = "Financeiro", Condicao = "cortesia" }, 7);
        Assert.Empty((await painel.PainelAsync(db.Loja, true)).ExtrasVencidos);
    }

    [DeliveryDatabaseFact]
    public async Task ExtraLancadoPeloOutroCaminhoApareceEPodeSerRemovido()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        var produto = await db.Scalar<long>(
            "INSERT INTO produtos_avulsos (nome, preco, modulos_ativos) VALUES ('Financeiro', 59, '{FINANCEIRO}') RETURNING id");
        await db.Get<IGestaoAssinaturaService>().ExtraAsync(db.Loja, new GestaoExtraRequest { ProdutoAvulsoId = produto, Dias = 30, Cortesia = true }, 7);
        var extra = Assert.Single(await Liberacoes(db).ListarAsync(db.Loja));
        Assert.Equal(("extra", "ativa", "cortesia", 59m), (extra.Tipo, extra.Situacao, extra.Condicao, extra.PrecoNormal));

        var removida = await Liberacoes(db).RemoverAsync(db.Loja, extra.Id, new RemoverLiberacaoRequest { PrecoPlano = "manter" }, 7);

        Assert.Equal("removida", removida.Situacao);
        Assert.False(await Tem(db, "FINANCEIRO"));
        Assert.Single(await Liberacoes(db).ListarAsync(db.Loja));
    }

    [DeliveryDatabaseFact]
    public async Task MigrationsDeLiberacaoRepetemVerificamEVoltam()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        Task Rodar(string arquivo) => db.Execute(System.IO.File.ReadAllText(
            System.IO.Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", arquivo)));
        foreach (var (migracao, verificacao) in new[]
                 {
                     ("20261217_01_liberacoes", "20261217_02_liberacoes_verify"),
                     ("20261217_03_cobranca_no_chat", "20261217_04_cobranca_no_chat_verify")
                 })
        {
            await Rodar(migracao + ".sql");
            var consulta = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", verificacao + ".sql"));
            Assert.True(await db.Scalar<bool>($"SELECT bool_and(ok) FROM ({consulta.TrimEnd().TrimEnd(';')}) v"));
        }
        await Rodar("rollback/20261217_03_cobranca_no_chat.down.sql");
        await Rodar("rollback/20261217_01_liberacoes.down.sql");
        Assert.True(await db.Scalar<bool>("SELECT to_regclass('comercial_liberacao') IS NULL AND to_regclass('comercial_envio') IS NULL"));
        await Rodar("20261217_01_liberacoes.sql");
        await Rodar("20261217_03_cobranca_no_chat.sql");
    }

    private static (EnviosService Envios, ChamadosService Chamados) Conversas(Banco db)
    {
        var dados = db.Get<NpgsqlDataSource>();
        var chamados = new ChamadosService(dados, new ChamadoAnexoService(Mock.Of<IChamadoAnexoStorage>(), NullLogger<ChamadoAnexoService>.Instance));
        var guardadas = new Dictionary<Guid, MensagemRegistro>();
        var store = new Mock<IGestaoMensagensStore>();
        store.Setup(s => s.ObterAlvoAsync(db.Loja, null, It.IsAny<CancellationToken>())).ReturnsAsync(new AlvoMensagem("loja", db.Loja, null, "Loja"));
        store.Setup(s => s.ContatosAsync(It.IsAny<AlvoMensagem>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new ContatoAlvo("7", "Gerente", "+5562999990000", true) });
        store.Setup(s => s.CanaisAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<CanalGestao>());
        store.Setup(s => s.InserirAsync(It.IsAny<MensagemRegistro>(), It.IsAny<CancellationToken>()))
            .Callback((MensagemRegistro m, CancellationToken _) => guardadas[m.Id] = m).ReturnsAsync(true);
        store.Setup(s => s.ObterAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) => guardadas[id]);
        store.Setup(s => s.AtualizarAsync(It.IsAny<MensagemRegistro>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var mensagens = new GestaoMensagensService(store.Object, Mock.Of<IGestaoEnviadorMeta>(), new GestaoPainelChamados(chamados), Mock.Of<IGestaoMarcos>());
        return (new EnviosService(dados, mensagens, chamados, new ConfigurationBuilder().Build()), chamados);
    }

    private static readonly AtorGestao Equipe = new(7, "Gerente", true);

    [DeliveryDatabaseFact]
    public async Task UmaConversaPorCobrancaEncerraNoPagamento()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        var cobranca = (await AssinarPelaGestao(db)).CobrancaId!.Value;
        var (envios, chamados) = Conversas(db);
        var pedido = new CriarEnvioRequest { Tipo = "cobranca", CobrancaId = cobranca, Texto = "Segue a fatura", Canal = "chat" };

        var a = await envios.EnviarAsync(db.Loja, pedido, Equipe);
        var b = await envios.EnviarAsync(db.Loja, pedido, Equipe);

        Assert.Equal(a.ChamadoId, b.ChamadoId);
        Assert.EndsWith($"/apps/configuracoes/assinatura?pagar={cobranca}", a.Link);
        var aberto = Assert.Single(await chamados.AbertosAsync(db.Loja));
        Assert.Equal(("cobranca", 2, cobranca), (aberto.Tipo, aberto.NaoLidas, aberto.Cobranca!.Id));
        await chamados.MarcarLidoAsync(aberto.Id, db.Loja);
        Assert.Equal(0, Assert.Single(await chamados.AbertosAsync(db.Loja)).NaoLidas);

        await Baixar(db, cobranca);

        var (dto, _) = await chamados.ObterAsync(a.ChamadoId!.Value, db.Loja);
        Assert.Equal(("resolvido", "pagamento", "paga"), (dto.Status, dto.EncerradoPor, dto.Cobranca!.Status));
        await Assert.ThrowsAsync<APIBack.Payments.MercadoPago.PagamentoException>(() => envios.EnviarAsync(db.Loja, pedido, Equipe));
    }

    [DeliveryDatabaseFact]
    public async Task PerguntaDaLojaSegueAbertaEEncerrarNaoCancelaACobranca()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        var cobranca = (await AssinarPelaGestao(db)).CobrancaId!.Value;
        var (envios, chamados) = Conversas(db);
        var envio = await envios.EnviarAsync(db.Loja,
            new CriarEnvioRequest { Tipo = "cobranca", CobrancaId = cobranca, Texto = "Segue a fatura", Canal = "meu_whatsapp" }, Equipe);
        Assert.Equal("aguardando_confirmacao", envio.Situacao);
        Assert.Contains("wa.me", envio.LinkWhatsapp);
        Assert.Empty(await chamados.AbertosAsync(db.Loja));

        var confirmado = await envios.ConfirmarAsync(db.Loja, envio.Id, Equipe);
        Assert.Equal("enviado_por_fora", confirmado.Situacao);
        await chamados.ResponderAsync(envio.ChamadoId!.Value, db.Loja, 9, false, "Posso pagar sexta?");
        await chamados.EncerrarAsync(envio.ChamadoId.Value, db.Loja);
        Assert.Equal("aberta", await db.Scalar<string>($"SELECT status FROM comercial_cobranca WHERE id = '{cobranca}'"));

        await chamados.ResponderAsync(envio.ChamadoId.Value, db.Loja, 9, false, "E aí?");
        await Baixar(db, cobranca);
        Assert.Equal("aberto", (await chamados.ObterAsync(envio.ChamadoId.Value, db.Loja)).Item1.Status);
    }

    [DeliveryDatabaseFact]
    public async Task PedidoDeCartaoExigeAssinaturaCobrada()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        var (envios, _) = Conversas(db);
        var pedido = new CriarEnvioRequest { Tipo = "cartao", Texto = "Cadastre o cartão", Canal = "chat" };

        await Assert.ThrowsAsync<APIBack.Payments.MercadoPago.PagamentoException>(() => envios.EnviarAsync(db.Loja, pedido, Equipe));
        await AssinarPelaGestao(db, "cortesia");
        await Assert.ThrowsAsync<APIBack.Payments.MercadoPago.PagamentoException>(() => envios.EnviarAsync(db.Loja, pedido, Equipe));
        await AssinarPelaGestao(db);
        Assert.EndsWith("?cartao=1", (await envios.EnviarAsync(db.Loja, pedido, Equipe)).Link);
    }
}

public sealed class DeliveryDatabaseTheoryAttribute : TheoryAttribute
{
    public DeliveryDatabaseTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")))
            Skip = "Defina TEST_DELIVERY_DATABASE com um PostgreSQL local para executar a integracao.";
    }
}
