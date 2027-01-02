using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.AtendimentoZippy;
using APIBack.ComprasZippy;
using APIBack.Controllers;
using APIBack.Payments;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using APIBack.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace APIBack.Tests.Integration;

public sealed partial class ComprasZippyDatabaseTests
{
    private static PainelDaChave Painel(Banco db, Guid? loja)
    {
        var apps = new AppsPagamentosOptions();
        if (loja is { } id) apps.Sistemas["vendas"] = new AppSistema { Chave = new string('k', 64), IdEstabelecimento = id, RetornoUrl = "https://vendas.teste" };
        var opcoes = Microsoft.Extensions.Options.Options.Create(apps);
        return new PainelDaChave(db.Get<ChaveDasVendas>(), db.Get<IMercadoPagoCredencialResolver>(), new LojaDaZippy(new ConfigurationBuilder().Build(), opcoes), opcoes, db.Fonte);
    }

    private static async Task<Guid> LojaDaVenda(Banco db)
    {
        var id = Guid.NewGuid();
        await db.Execute("INSERT INTO estabelecimentos (id, nome_fantasia, situacao_comercial) VALUES (@id, 'Zippy', 'ativo')", new { id });
        return id;
    }

    [DeliveryDatabaseFact]
    public async Task ChaveValeSemReiniciarEGuardaQuemMudou()
    {
        await using var db = await Banco.Criar();
        var painel = Painel(db, await LojaDaVenda(db));
        await db.Chave(false);
        await db.Execute("DELETE FROM compra_zippy_chave");

        // Nasce desligada: nem compra, nem demonstração.
        Assert.False((await painel.VerAsync()).Ligado);
        Assert.False((await db.Compras.ConfigAsync()).Ligado);
        Assert.Equal(CompraCodigos.Desligado, (await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.IniciarAsync(NoCartao(Guid.NewGuid())))).Codigo);
        var pedido = new DemonstracaoPedido("Bia", "34999990000", "bia@exemplo.com");
        Assert.Equal(CompraCodigos.Desligado, (await Assert.ThrowsAsync<PagamentoException>(() => db.Get<ICriacaoDeLoja>().CriarDemonstracaoAsync(pedido, default))).Codigo);

        var ligada = await painel.MudarAsync(true, 1);
        Assert.True(ligada.Ligado);
        Assert.Equal("Zippy", ligada.Ultima!.Por);
        await painel.MudarAsync(true, 1); // de novo não é mudança
        Assert.True((await db.Compras.ConfigAsync()).Ligado);
        Assert.NotNull(await db.Get<ICriacaoDeLoja>().CriarDemonstracaoAsync(pedido, default));

        Assert.False((await painel.MudarAsync(false, 1)).Ligado);
        Assert.False((await db.Compras.ConfigAsync()).Ligado);
        Assert.Equal(2, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_chave WHERE usuario_id = 1 AND em IS NOT NULL"));
    }

    [DeliveryDatabaseFact]
    public async Task SemPagamentoOuLojaNaoLigaMasDesliga()
    {
        await using var db = await Banco.Criar();
        await db.Chave(false);
        var semLoja = Painel(db, null);
        Assert.False((await semLoja.VerAsync()).LojaDefinida);
        await Assert.ThrowsAsync<PagamentoException>(() => semLoja.MudarAsync(true, 1));

        var painel = Painel(db, await LojaDaVenda(db));
        await db.Execute("DELETE FROM mp_conta_zippy");
        Assert.False((await painel.VerAsync()).PagamentoPronto);
        await Assert.ThrowsAsync<PagamentoException>(() => painel.MudarAsync(true, 1));
        Assert.False((await painel.VerAsync()).Ligado);

        await db.Chave(true);
        Assert.False((await painel.MudarAsync(false, 1)).Ligado);
    }

    [DeliveryDatabaseFact]
    public async Task SoODonoVeEMudaAChave()
    {
        await using var db = await Banco.Criar();
        var painel = Painel(db, await LojaDaVenda(db));
        GestaoComprasZippyController Como(bool superAdmin, Guid loja)
        {
            var http = new DefaultHttpContext();
            http.Items["UserId"] = 1;
            http.Items["IsSuperAdmin"] = superAdmin;
            http.Items["EstabelecimentoId"] = loja;
            return new(db.Compras, painel, NullLogger<GestaoComprasZippyController>.Instance) { ControllerContext = new ControllerContext { HttpContext = http } };
        }

        foreach (var quem in new[] { Como(false, PlatformAdministration.EstablishmentId), Como(false, Guid.NewGuid()) })
        {
            Assert.Equal(403, Assert.IsAssignableFrom<ObjectResult>(await quem.MudarChave(new(false))).StatusCode);
            Assert.Equal(403, Assert.IsAssignableFrom<ObjectResult>(await quem.Chave()).StatusCode);
        }
        Assert.Equal(1, await db.Um<int>("SELECT COUNT(*) FROM compra_zippy_chave"));
        // O dono mexe também estando na loja do sistema de vendas, que é onde o produto da Zippy fica.
        Assert.IsType<OkObjectResult>(await Como(true, Guid.NewGuid()).Chave());
        var dono = Como(true, PlatformAdministration.EstablishmentId);
        Assert.IsType<OkObjectResult>(await dono.Chave());
        Assert.IsType<OkObjectResult>(await dono.MudarChave(new(false)));
        Assert.False(await db.Get<ChaveDasVendas>().LigadaAsync());
    }
}
