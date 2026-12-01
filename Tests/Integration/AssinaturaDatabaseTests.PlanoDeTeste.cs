using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Plano de teste padrão: cada opção do cadastro, a edição da lista e colocar ou tirar a loja em cada fase.</summary>
public sealed partial class AssinaturaDatabaseTests
{
    private static SituacaoComercialService Situacoes(Banco db) =>
        new(db.Get<NpgsqlDataSource>(), db.Get<IMemoryCache>(), null!);

    /// <summary>Loja recem-criada: nunca operou e passa pela mesma gravacao do cadastro.</summary>
    private static async Task Cadastrar(Banco db, string modo, string[]? escolhidos = null, string plano = "rota")
    {
        await db.Execute("UPDATE estabelecimentos SET situacao_comercial = 'implantacao', operacao_iniciada_em = NULL, " +
            "plano_comercial = @P, modulos_ativos = (SELECT modulos_ativos FROM pacotes_comerciais WHERE chave = @P)", new { P = plano });
        await using var cx = await db.Abrir();
        await using var tx = await cx.BeginTransactionAsync();
        await PlanoDeTeste.AplicarNaCriacaoAsync(cx, tx, db.Loja, modo, escolhidos, CancellationToken.None);
        await tx.CommitAsync();
    }

    private static Task<string?> Uso(Banco db) => db.Scalar<string?>("SELECT plano_teste_uso FROM estabelecimentos");

    [DeliveryDatabaseFact]
    public async Task LojaNovaNasceComOPlanoDeTestePadraoSemConfirmacao()
    {
        await using var db = await Banco.Criar(situacao: "implantacao");
        await Cadastrar(db, ModosDoTeste.Padrao);

        var loja = await Modulos(db).ObterDaLojaAsync(db.Loja);
        Assert.True(loja.TesteConfirmado);
        Assert.Equal("teste", loja.ListaVigente);
        Assert.Equal(new[] { "Cardapio", "CardapioWeb", "Clientes", "Delivery", "Financeiro", "Impressao", "Mapa", "Mesas", "Pedidos",
            "Remuneracao", "WhatsApp", "iFood" }.OrderBy(x => x), loja.Vigentes.OrderBy(x => x));
        Assert.True(await Situacoes(db).TemModuloAsync(db.Loja, "FINANCEIRO"));
        Assert.False(await Situacoes(db).TemModuloAsync(db.Loja, "INTELIGENCIA"));
        Assert.Null(await Uso(db));
    }

    [DeliveryDatabaseFact]
    public async Task ModulosEscolhidosNoCadastroLevamAsDependencias()
    {
        await using var db = await Banco.Criar(situacao: "implantacao");
        await Cadastrar(db, ModosDoTeste.Personalizado, new[] { "DELIVERY" });

        var loja = await Modulos(db).ObterDaLojaAsync(db.Loja);
        Assert.Equal(new[] { "Delivery", "Mapa", "Pedidos" }, loja.Vigentes.OrderBy(x => x));
    }

    [DeliveryDatabaseFact]
    public async Task SemPlanoDeTesteALojaUsaOPlanoDesdeOComeco()
    {
        await using var db = await Banco.Criar(situacao: "implantacao");
        await Cadastrar(db, ModosDoTeste.Nenhum);

        Assert.Equal("sem", await Uso(db));
        var loja = await Modulos(db).ObterDaLojaAsync(db.Loja);
        Assert.Equal("plano", loja.ListaVigente);
        Assert.Equal(new[] { "Mapa", "Pedidos" }, loja.Vigentes.OrderBy(x => x));
        Assert.False(await Situacoes(db).TemModuloAsync(db.Loja, "DELIVERY"));
    }

    [DeliveryDatabaseFact]
    public async Task EditarOPlanoDeTesteSoValeDaliEmDianteENaoViraPlanoAVenda()
    {
        await using var db = await Banco.Criar(situacao: "implantacao");
        await Cadastrar(db, ModosDoTeste.Padrao);
        var svc = Modulos(db);
        var antes = (await svc.ObterDaLojaAsync(db.Loja)).Vigentes;
        var planos = await db.Scalar<long>("SELECT count(*) FROM pacotes_comerciais");
        var catalogo = (await db.Catalogo().ListarAsync()).Count;

        var salvo = await svc.SalvarPlanoDeTesteAsync(new SalvarPlanoDeTesteRequest { Modulos = new() { "Delivery" } }, 1);

        Assert.Equal(new[] { "Delivery", "Mapa", "Pedidos" }, salvo.Modulos.OrderBy(x => x));
        Assert.Equal(antes, (await svc.ObterDaLojaAsync(db.Loja)).Vigentes);
        Assert.Equal(planos, await db.Scalar<long>("SELECT count(*) FROM pacotes_comerciais"));
        Assert.Equal(catalogo, (await db.Catalogo().ListarAsync()).Count);
        Assert.Equal(1, await db.Scalar<long>("SELECT count(*) FROM gestao_acao_log WHERE acao = 'plano_teste_editado'"));

        await Cadastrar(db, ModosDoTeste.Padrao);
        Assert.Equal(new[] { "Delivery", "Mapa", "Pedidos" }, (await svc.ObterDaLojaAsync(db.Loja)).Vigentes.OrderBy(x => x));

        var vazio = await Assert.ThrowsAsync<ModuloDaLojaException>(() => svc.SalvarPlanoDeTesteAsync(new SalvarPlanoDeTesteRequest(), 1));
        Assert.Equal(422, vazio.Status);
    }

    [DeliveryDatabaseFact]
    public async Task ColocarETirarDoPlanoDeTesteNaImplantacaoENoTeste()
    {
        await using var db = await Banco.Criar(situacao: "implantacao");
        await Cadastrar(db, ModosDoTeste.Nenhum);
        var svc = Modulos(db);

        var dentro = await svc.ColocarNoPlanoDeTesteAsync(db.Loja, 1);
        Assert.Equal("teste", dentro.ListaVigente);
        Assert.Null(dentro.UsoDoTeste);
        Assert.Contains("Financeiro", dentro.DoTeste);

        var fora = await svc.TirarDoPlanoDeTesteAsync(db.Loja, 1);
        Assert.Equal("plano", fora.ListaVigente);
        Assert.Equal("sem", fora.UsoDoTeste);

        await db.Execute("UPDATE estabelecimentos SET situacao_comercial = 'teste', teste_termina_em = NOW() + INTERVAL '10 days'");
        Assert.Equal("teste", (await svc.ColocarNoPlanoDeTesteAsync(db.Loja, 1)).ListaVigente);
        Assert.Equal("plano", (await svc.TirarDoPlanoDeTesteAsync(db.Loja, 1)).ListaVigente);

        // Quem segue a fase passa para o plano ao operar.
        await svc.ColocarNoPlanoDeTesteAsync(db.Loja, 1);
        await db.Execute("UPDATE estabelecimentos SET situacao_comercial = 'ativo'");
        Assert.Equal("plano", (await svc.ObterDaLojaAsync(db.Loja)).ListaVigente);
        Assert.False(await Situacoes(db).TemModuloAsync(db.Loja, "FINANCEIRO"));
    }

    [DeliveryDatabaseFact]
    public async Task PlanoDeTesteNaoDesbloqueiaEValeAteAGestaoTirar()
    {
        await using var db = await Banco.Criar(situacao: "bloqueado");
        await db.Execute("UPDATE estabelecimentos SET plano_comercial = 'rota', modulos_ativos = '{GERAL,PEDIDOS,MAPA}'");
        var svc = Modulos(db);

        var dto = await svc.ColocarNoPlanoDeTesteAsync(db.Loja, 1);

        Assert.Equal("bloqueado", dto.Fase);
        Assert.Equal("fixo", dto.UsoDoTeste);
        Assert.Equal("teste", dto.ListaVigente);
        await db.Execute("UPDATE estabelecimentos SET situacao_comercial = 'ativo'");
        Assert.True(await Situacoes(db).TemModuloAsync(db.Loja, "FINANCEIRO"));

        await svc.TirarDoPlanoDeTesteAsync(db.Loja, 1);
        Assert.False(await Situacoes(db).TemModuloAsync(db.Loja, "FINANCEIRO"));
        Assert.True(await Situacoes(db).TemModuloAsync(db.Loja, "MAPA"));
    }

    [DeliveryDatabaseFact]
    public async Task LojaOperandoAindaNaoEntraNoPlanoDeTesteESemPlanoNaoSai()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        var svc = Modulos(db);

        var operando = await Assert.ThrowsAsync<ModuloDaLojaException>(() => svc.ColocarNoPlanoDeTesteAsync(db.Loja, 1));
        Assert.Equal(ModulosDaLojaService.CodigoLojaOperando, operando.Codigo);

        await db.Execute("UPDATE estabelecimentos SET situacao_comercial = 'implantacao', plano_comercial = NULL");
        var semPlano = await Assert.ThrowsAsync<ModuloDaLojaException>(() => svc.TirarDoPlanoDeTesteAsync(db.Loja, 1));
        Assert.Equal(ModulosDaLojaService.CodigoSemPlano, semPlano.Codigo);
        Assert.Null(await Uso(db));
    }
}
