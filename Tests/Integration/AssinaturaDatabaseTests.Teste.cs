using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// Implantação, teste e operação: na implantação não se contrata; no teste contrata e paga na hora; o plano pago só entra quando o
/// teste acaba, sem gastar dias pagos e sem tirar nada do teste.
/// </summary>
public sealed partial class AssinaturaDatabaseTests
{
    private const string ModulosDoTeste = "{GERAL,PEDIDOS,MAPA,DELIVERY,FINANCEIRO}";

    private static async Task<Banco> NoTeste()
    {
        var db = await Banco.Criar(situacao: "teste");
        await db.Execute($"UPDATE estabelecimentos SET modulos_ativos = '{ModulosDoTeste}', motoboys_base = 7");
        return db;
    }

    private static async Task ContinuaNoTeste(Banco db)
    {
        Assert.Equal("teste", await db.Scalar<string>("SELECT situacao_comercial FROM estabelecimentos"));
        Assert.Equal(ModulosDoTeste, await db.Scalar<string>("SELECT modulos_ativos::text FROM estabelecimentos"));
        Assert.Equal(7, await db.Scalar<int>("SELECT motoboys_base FROM estabelecimentos"));
        Assert.Null(await db.Scalar<string?>("SELECT plano_comercial FROM estabelecimentos"));
    }

    private static Task<AssinaturaDto> Contratar(Banco db, string plano = "partida") =>
        db.Assinaturas.ContratarAsync(db.Loja, new ContratarRequest { Plano = plano, IdempotencyKey = Guid.NewGuid().ToString("N") }, 7);

    private static async Task<DateOnly> Dia(Banco db, string sql) =>
        FusoComercial.Data(new DateTimeOffset(await db.Scalar<DateTime>(sql), TimeSpan.Zero));

    [DeliveryDatabaseFact]
    public async Task ImplantacaoNaoContrataNemPelaApi()
    {
        await using var db = await Banco.Criar(situacao: "implantacao");

        var erro = await Assert.ThrowsAsync<PagamentoException>(() => Contratar(db));

        Assert.Equal(AssinaturaCodigos.EmImplantacao, erro.Codigo);
        Assert.Equal(422, erro.Http);
        Assert.Equal(0, await db.Scalar<long>("SELECT count(*) FROM assinatura"));
        Assert.Equal(0, await db.Scalar<long>("SELECT count(*) FROM comercial_cobranca"));
        var painel = await db.Assinaturas.PainelAsync(db.Loja, true);
        Assert.False(painel.Acoes.Assinar.Pode);
        Assert.Equal(AssinaturaCodigos.EmImplantacao, painel.Acoes.Assinar.Codigo);
        Assert.Null(painel.Contratacao);
    }

    [DeliveryDatabaseFact]
    public async Task TesteSemPlanoPodeEscolherQualquerUm()
    {
        await using var db = await NoTeste();

        var painel = await db.Assinaturas.PainelAsync(db.Loja, true);

        Assert.Equal("teste", painel.Estado);
        Assert.True(painel.Acoes.Assinar.Pode);
        Assert.False(painel.Acoes.Pagar.Pode);
        Assert.Null(painel.Contratacao);
        Assert.Equal(new[] { "partida", "rota", "turbo" }, painel.Planos.Select(p => p.Chave));
    }

    [DeliveryDatabaseFact]
    public async Task NoTesteACobrancaNasceNaHoraEPodeSerPaga()
    {
        await using var db = await NoTeste();

        var a = await Contratar(db);

        var cobranca = Assert.Single(await db.Assinaturas.CobrancasAsync(db.Loja));
        Assert.True(cobranca.PodePagar);
        Assert.False(cobranca.Atrasada);
        Assert.Equal(cobranca.Id, a.ProximaCobranca!.Id);
        var pix = await db.Assinaturas.PagarAsync(db.Loja, cobranca.Id, new PagarCobrancaRequest { Metodo = "pix" }, 7);
        Assert.NotNull(pix.Pix);
        var painel = await db.Assinaturas.PainelAsync(db.Loja, true);
        Assert.Equal("teste", painel.Estado);
        Assert.True(painel.Acoes.Pagar.Pode);
        Assert.Equal("aguardando_pagamento", painel.Contratacao!.Etapa);
        Assert.Equal("partida", painel.Contratacao.PlanoContratado.Chave);
        Assert.False(painel.Contratacao.PagamentoConfirmado);
        Assert.Null(painel.Contratacao.PlanoAplicado);
        await ContinuaNoTeste(db);
    }

    [DeliveryDatabaseFact]
    public async Task PagarPlanoMenorNoTesteFicaAgendadoENaoTiraNada()
    {
        await using var db = await NoTeste();
        var a = await Contratar(db);

        await db.Baixa(a.ProximaCobranca!.Id);
        await db.Worker().RodarAsync(DateTimeOffset.UtcNow, CancellationToken.None);

        await ContinuaNoTeste(db);
        var painel = await db.Assinaturas.PainelAsync(db.Loja, true);
        Assert.Equal("pago_agendado", painel.Estado);
        Assert.Equal("pago_agendado", painel.Contratacao!.Etapa);
        Assert.True(painel.Contratacao.PagamentoConfirmado);
        Assert.Null(painel.Contratacao.PlanoAplicado);
        Assert.Equal(painel.Situacao.TesteTerminaEm, painel.Contratacao.ValeAPartirDe);
        Assert.False(painel.Acoes.Pagar.Pode);
        // O período pago começa no fim do teste: nenhum dia é gasto antes.
        Assert.Equal(await Dia(db, "SELECT teste_termina_em FROM estabelecimentos"), await Dia(db, "SELECT periodo_inicio FROM assinatura"));
    }

    [DeliveryDatabaseFact]
    public async Task NaUltimaHoraDoTesteOPlanoPagoAindaEspera()
    {
        await using var db = await NoTeste();
        // O período começa à meia-noite do dia em que o teste acaba: já "começou", mas o teste não.
        await db.Execute("UPDATE estabelecimentos SET teste_termina_em = NOW() + INTERVAL '2 minutes'");
        var a = await Contratar(db);

        await db.Baixa(a.ProximaCobranca!.Id);
        await db.Worker().RodarAsync(DateTimeOffset.UtcNow, CancellationToken.None);

        await ContinuaNoTeste(db);
        await db.Worker().RodarAsync(DateTimeOffset.UtcNow.AddDays(1), CancellationToken.None);
        Assert.Equal("ativo", await db.Scalar<string>("SELECT situacao_comercial FROM estabelecimentos"));
    }

    [DeliveryDatabaseFact]
    public async Task FimDoTesteAplicaOPlanoPagoSemCobrarDeNovo()
    {
        await using var db = await NoTeste();
        var a = await Contratar(db);
        await db.Baixa(a.ProximaCobranca!.Id);

        await db.Worker().RodarAsync(DateTimeOffset.UtcNow.AddDays(11), CancellationToken.None);

        Assert.Equal("ativo", await db.Scalar<string>("SELECT situacao_comercial FROM estabelecimentos"));
        Assert.Equal("partida", await db.Scalar<string>("SELECT plano_comercial FROM estabelecimentos"));
        Assert.Equal("{GERAL,PEDIDOS}", await db.Scalar<string>("SELECT ARRAY(SELECT unnest(modulos_ativos) ORDER BY 1)::text FROM estabelecimentos"));
        Assert.Equal(0, await db.Scalar<int>("SELECT motoboys_base FROM estabelecimentos"));
        Assert.Equal(1, await db.Scalar<long>("SELECT count(*) FROM comercial_cobranca"));
        var painel = await db.Assinaturas.PainelAsync(db.Loja, true);
        Assert.Equal("em_dia", painel.Estado);
        Assert.Equal("vigente", painel.Contratacao!.Etapa);
        Assert.Equal("partida", painel.Contratacao.PlanoAplicado!.Chave);
        Assert.Null(painel.Contratacao.ValeAPartirDe);
    }

    [DeliveryDatabaseFact]
    public async Task FimDoTesteSemPagamentoNaoAtivaNada()
    {
        await using var db = await NoTeste();
        await Contratar(db);
        await db.Execute("UPDATE estabelecimentos SET teste_termina_em = NOW() - INTERVAL '1 minute'");

        await db.Worker().RodarAsync(DateTimeOffset.UtcNow, CancellationToken.None);

        await ContinuaNoTeste(db);
        Assert.Equal("pendente", await db.Scalar<string>("SELECT status FROM assinatura"));
    }

    [DeliveryDatabaseFact]
    public async Task TesteProrrogadoEmpurraOPeriodoPagoJunto()
    {
        await using var db = await NoTeste();
        var a = await Contratar(db);
        await db.Baixa(a.ProximaCobranca!.Id);
        await db.Execute("UPDATE estabelecimentos SET teste_termina_em = teste_termina_em + INTERVAL '15 days'");

        await db.Worker().RodarAsync(DateTimeOffset.UtcNow.AddDays(11), CancellationToken.None);

        await ContinuaNoTeste(db);
        var fim = await Dia(db, "SELECT teste_termina_em FROM estabelecimentos");
        Assert.Equal(fim, await Dia(db, "SELECT periodo_inicio FROM assinatura"));
        Assert.Equal(CicloDatas.Somar(fim, 1), await Dia(db, "SELECT periodo_fim FROM assinatura"));
        Assert.Equal(1, await db.Scalar<long>("SELECT count(*) FROM comercial_cobranca"));
        await db.Worker().RodarAsync(DateTimeOffset.UtcNow.AddDays(26), CancellationToken.None);
        Assert.Equal("partida", await db.Scalar<string>("SELECT plano_comercial FROM estabelecimentos"));
    }

    [DeliveryDatabaseFact]
    public async Task ProrrogarAdiaOVencimentoDaFaturaAindaNaoPaga()
    {
        await using var db = await NoTeste();
        await Contratar(db);

        await db.Execute("UPDATE estabelecimentos SET teste_termina_em = teste_termina_em + INTERVAL '7 days'");
        await using (var cx = await db.Abrir())
        await using (var tx = await cx.BeginTransactionAsync())
        {
            await AssinaturaOperacoes.AlinharPrimeiroCicloAoTesteAsync(cx, tx, db.Loja, CancellationToken.None);
            await tx.CommitAsync();
        }

        Assert.Equal(await Dia(db, "SELECT teste_termina_em FROM estabelecimentos"), await Dia(db, "SELECT vencimento FROM comercial_cobranca"));
        Assert.Equal("aberta", await db.Scalar<string>("SELECT status FROM comercial_cobranca"));
    }

    [DeliveryDatabaseFact]
    public async Task UpgradeEDispensaNoTesteTambemEsperamOFimDele()
    {
        await using var db = await NoTeste();
        var a = await Contratar(db);
        await db.Execute("UPDATE estabelecimentos SET teste_termina_em = NOW() + INTERVAL '2 minutes'");
        await db.Execute("UPDATE assinatura_ciclo SET inicio = NOW() - INTERVAL '1 hour'");
        await db.Gestao.CancelarCobrancaAsync(a.ProximaCobranca!.Id, new GestaoMotivoRequest(), 1);
        await ContinuaNoTeste(db);

        await db.Baixa(await db.Upgrade("turbo"));

        await ContinuaNoTeste(db);
        Assert.Equal("turbo", await db.Scalar<string>("SELECT plano_chave FROM assinatura"));
        await db.Worker().RodarAsync(DateTimeOffset.UtcNow.AddDays(1), CancellationToken.None);
        Assert.Equal("turbo", await db.Scalar<string>("SELECT plano_comercial FROM estabelecimentos"));
    }

    [DeliveryDatabaseFact]
    public async Task NaImplantacaoOCicloPagoNaoEntra()
    {
        await using var db = await NoTeste();
        var a = await Contratar(db);
        await db.Baixa(a.ProximaCobranca!.Id);
        await db.Execute("UPDATE estabelecimentos SET situacao_comercial = 'implantacao'");

        await db.Worker().RodarAsync(DateTimeOffset.UtcNow.AddDays(11), CancellationToken.None);

        Assert.Null(await db.Scalar<string?>("SELECT plano_comercial FROM estabelecimentos"));
        Assert.True(await db.Scalar<bool>("SELECT aplicado_em IS NULL FROM assinatura_ciclo"));
    }

    [DeliveryDatabaseFact]
    public async Task QuemVoltaDevendoNoTestePagaHojeEComecaNoFimDoTeste()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Assinar("rota");
        await db.Vencer(5);
        await db.Gestao.CancelarAsync(db.Loja, new GestaoCancelarAssinaturaRequest { Quando = "agora" }, 1);
        await db.Execute($@"UPDATE estabelecimentos SET situacao_comercial = 'teste', teste_termina_em = NOW() + INTERVAL '10 days',
            plano_comercial = NULL, modulos_ativos = '{ModulosDoTeste}', motoboys_base = 7");

        var a = await Contratar(db);

        Assert.Equal(398m, a.ProximaCobranca!.Valor);
        Assert.Equal(FusoComercial.Data(DateTimeOffset.UtcNow), FusoComercial.Data(a.ProximaCobranca.Vencimento));
        await db.Baixa(a.ProximaCobranca.Id);
        await ContinuaNoTeste(db);
        Assert.Equal(await Dia(db, "SELECT teste_termina_em FROM estabelecimentos"),
            await Dia(db, "SELECT periodo_inicio FROM assinatura WHERE status = 'ativa'"));
    }
}
