using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.ComprasZippy;
using APIBack.Controllers;
using APIBack.Payments;
using APIBack.Payments.MercadoPago;
using APIBack.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace APIBack.Tests.Integration;

public sealed partial class ComprasZippyDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task VendaSegueOPagamentoSemBotaoESemReiniciar()
    {
        await using var db = await Banco.Criar();
        await db.Chave(false);

        // Sem Public Key nenhuma: nem compra, nem demonstração.
        Assert.False((await db.Get<ChaveDasVendas>().PagamentoAsync()).Pronto);
        Assert.False((await db.Compras.ConfigAsync()).Ligado);
        Assert.Equal(CompraCodigos.Desligado, (await Assert.ThrowsAsync<PagamentoException>(() => db.Compras.IniciarAsync(NoCartao(Guid.NewGuid())))).Codigo);
        var pedido = new DemonstracaoPedido("Bia", "34999990000", "bia@exemplo.com");
        Assert.Equal(CompraCodigos.Desligado, (await Assert.ThrowsAsync<PagamentoException>(() => db.Get<ICriacaoDeLoja>().CriarDemonstracaoAsync(pedido, default))).Codigo);

        await db.Chave(true);
        Assert.Equal(new PagamentoDaZippyDto(true, true), await db.Get<ChaveDasVendas>().PagamentoAsync());
        Assert.True((await db.Compras.ConfigAsync()).Ligado);
        Assert.NotNull(await db.Get<ICriacaoDeLoja>().CriarDemonstracaoAsync(pedido, default));

        await db.Execute("DELETE FROM mp_conta_zippy");
        Assert.False((await db.Compras.ConfigAsync()).Ligado);
    }

    [DeliveryDatabaseFact]
    public async Task ContaSemPublicKeyUsaADaAplicacaoSoSeOTokenForDela()
    {
        await using var db = await Banco.Criar();
        await db.Chave(false);
        var cofre = db.Get<IPagamentoSegredoProtector>();
        var conta = await db.Um<Guid>("SELECT id FROM mp_conta_zippy");
        Task Token(string t) => db.Execute("UPDATE mp_conta_zippy SET access_token_cifrado = @T", new { T = cofre.Proteger(t, SegredoContexto.ZippyAccessToken(conta)) });
        await db.Execute("DELETE FROM mp_aplicacao");
        await db.Execute(@"INSERT INTO mp_aplicacao (id, ambiente, client_id, client_secret_cifrado, public_key, redirect_uri, ativo)
VALUES (gen_random_uuid(), 'sandbox', '3088440608949271', 'x', 'TEST-pk-app', 'https://x.teste', TRUE)");

        await Token("APP_USR-9999999999999999-010203-abc-7001"); // token de outra aplicação: a chave dela não serve
        Assert.Null((await db.Compras.ConfigAsync()).PublicKey);

        await Token("APP_USR-3088440608949271-010203-abc-7001");
        var config = await db.Compras.ConfigAsync();
        Assert.True(config.Ligado);
        Assert.Equal("TEST-pk-app", config.PublicKey);

        await db.Chave(true); // a chave da própria conta manda
        Assert.Equal("TEST-pk-zippy", (await db.Compras.ConfigAsync()).PublicKey);
    }

    [DeliveryDatabaseFact]
    public async Task SoODonoVeOPagamento()
    {
        await using var db = await Banco.Criar();
        GestaoComprasZippyController Como(bool superAdmin, Guid loja)
        {
            var http = new DefaultHttpContext();
            http.Items["UserId"] = 1;
            http.Items["IsSuperAdmin"] = superAdmin;
            http.Items["EstabelecimentoId"] = loja;
            return new(db.Compras, db.Get<ChaveDasVendas>(), NullLogger<GestaoComprasZippyController>.Instance) { ControllerContext = new ControllerContext { HttpContext = http } };
        }

        foreach (var quem in new[] { Como(false, PlatformAdministration.EstablishmentId), Como(false, Guid.NewGuid()) })
            Assert.Equal(403, Assert.IsAssignableFrom<ObjectResult>(await quem.Pagamento()).StatusCode);
        // O dono vê também estando na loja do sistema de vendas, que é onde o produto da Zippy fica.
        Assert.IsType<OkObjectResult>(await Como(true, Guid.NewGuid()).Pagamento());
    }
}
