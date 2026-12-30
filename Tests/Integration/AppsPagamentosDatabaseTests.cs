using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using APIBack.Payments.Controllers;
using APIBack.Payments.MercadoPago;
using Dapper;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// A porta dos apps (api/apps/pagamentos) por HTTP, contra PostgreSQL real e um MP falso. Prova: sem a chave nao entra, a conexao OAuth volta
/// para o Gestor dos apps, Pix/cartao/mensalidade caem na conta CONECTADA (nunca na da Zippy) e a devolucao aparece nas mudancas.
/// </summary>
public sealed class AppsPagamentosDatabaseTests
{
    private const string Chave = "chave-de-teste-0123456789abcdef0123456789", ChaveOutro = "outro-sistema-0123456789abcdef0123456789";

    [DeliveryDatabaseFact]
    public async Task DaConexaoAVendaTudoNaContaConectada()
    {
        await using var s = await Servidor.Criar();

        // A migracao so acrescenta 'apps': as regras das contas da Zippy (MP e InfinitePay) ficam identicas.
        var regra = await s.Regra();
        Assert.Contains("'apps'", regra);
        Assert.Contains("id_infinitepay_zippy_versao IS NOT NULL", s.RegraAntes);
        Assert.Equal(s.RegraAntes, regra.Replace(", 'apps'::text", "").Replace(", 'apps'::character varying", ""));

        // Porta fechada sem a chave certa.
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Http.GetAsync("api/apps/pagamentos/conta")).StatusCode);
        s.Http.DefaultRequestHeaders.Add(ChaveDosAppsAttribute.Header, Chave);

        var conta = await s.Get("conta");
        Assert.False((bool)conta["conectada"]!);
        Assert.True((bool)conta["disponivel"]!);
        var antes = await s.Http.PostAsJsonAsync("api/apps/pagamentos/cobrancas", Pix(Guid.NewGuid()));
        Assert.Equal(422, (int)antes.StatusCode);

        // Conectar: a pessoa autoriza no MP e volta para o Gestor dos apps, nao para o painel da Zippy.
        var ir = await s.Post("conta/conectar", new { });
        var state = HttpUtility.ParseQueryString(new Uri((string)ir["urlAutorizacao"]!).Query)["state"];
        var volta = await s.Http.GetAsync($"api/integracoes/mercadopago/callback?code=abc&state={state}");
        Assert.Equal("https://apps.teste/gestor?mercadopago=ok", volta.Headers.Location!.ToString());
        conta = await s.Get("conta");
        Assert.True((bool)conta["conectada"]!);
        Assert.Equal("APP_USR-publica-do-dono", (string)conta["publicKey"]!);
        Assert.DoesNotContain("TOKEN", conta.ToJsonString());

        // Pix: repetir a mesma referencia nao cobra de novo.
        var r = Guid.NewGuid();
        var p1 = await s.Post("cobrancas", Pix(r));
        var p2 = await s.Post("cobrancas", Pix(r));
        Assert.Equal((string)p1["id"]!, (string)p2["id"]!);
        Assert.Equal("aguardando_pagamento", (string)p1["status"]!);
        Assert.StartsWith("00020126pix", (string)p1["pixCodigo"]!);
        Assert.Equal("cartinhas", (string)p1["produto"]!);

        // Outro sistema, outra chave: nao ve a conta nem a venda deste, e nao cobra na conta dele.
        s.Trocar(ChaveOutro);
        Assert.False((bool)(await s.Get("conta"))["conectada"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Http.GetAsync($"api/apps/pagamentos/cobrancas/{r}")).StatusCode);
        Assert.Empty((await s.Get("cobrancas?desde=2020-01-01T00:00:00Z")).AsArray());
        Assert.Equal(422, (int)(await s.Http.PostAsJsonAsync("api/apps/pagamentos/cobrancas", Pix(r))).StatusCode);
        var irOutro = await s.Post("conta/conectar", new { });
        var stateOutro = HttpUtility.ParseQueryString(new Uri((string)irOutro["urlAutorizacao"]!).Query)["state"];
        Assert.StartsWith("https://outro.teste/painel?mercadopago=erro", (await s.Http.GetAsync($"api/integracoes/mercadopago/callback?error=access_denied&state={stateOutro}")).Headers.Location!.ToString());
        s.Trocar(Chave);
        Assert.Equal("Bearer TOKEN-DO-DONO", Assert.Single(s.Mp.Autorizacoes, a => a.Caminho == "v1/orders").Token);

        // Pagou: a consulta pergunta ao MP na hora, e a mudanca aparece na lista.
        s.Mp.Mudar(s.Mp.Pagamentos.Keys.Max(), "approved", "accredited");
        var pago = await s.Get($"cobrancas/{r}");
        Assert.Equal("pago", (string)pago["status"]!);
        Assert.Null(pago["pixCodigo"]);
        Assert.NotNull(pago["pagoEm"]);
        var desde = Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(-5).ToString("O"));
        Assert.Equal(r.ToString(), (string)Assert.Single((await s.Get($"cobrancas?desde={desde}")).AsArray())!["referencia"]!);

        // Devolveu no app do MP.
        s.Mp.Devolver(s.Mp.Pagamentos.Keys.Max());
        await s.Sincronizar(s.Mp.Pagamentos.Keys.Max());
        Assert.Equal("estornado", (string)(await s.Get($"cobrancas?desde={desde}"))[0]!["status"]!);

        // Cartao: fatura com o nome dos apps, sem ZIPPY.
        s.Mp.ProximoCartao = ("approved", "accredited");
        var cartao = await s.Post("cobrancas", new { referencia = Guid.NewGuid(), forma = "cartao", valor = 24.9, descricao = "Cartinhas", email = "a@b.com",
            cartao = new { token = "tok", metodo = "visa", tipo = "CPF", documento = "12345678909" } });
        Assert.Equal("pago", (string)cartao["status"]!);
        Assert.Contains("\"statement_descriptor\":\"MENSAGENS\"", s.Mp.UltimaOrder);

        // Devolver so o produto extra: volta a parte pedida, uma vez so, e o resto da compra continua pago. Outro sistema nao alcanca.
        var compra = Guid.NewGuid();
        await s.Post("cobrancas", new { referencia = compra, forma = "cartao", valor = 24.9, descricao = "Cartinhas e mais 1", email = "a@b.com",
            cartao = new { token = "tok", metodo = "visa", tipo = "CPF", documento = "12345678909" } });
        object Parte(Guid chave, decimal valor) => new { valor, chave };
        var extra = Guid.NewGuid();
        s.Mp.RecusarDevolucao = true;
        Assert.False((await s.Http.PostAsJsonAsync($"api/apps/pagamentos/cobrancas/{compra}/devolver", Parte(extra, 7.9m))).IsSuccessStatusCode);
        s.Mp.RecusarDevolucao = false;
        Assert.Equal("concluido", (string)(await s.Post($"cobrancas/{compra}/devolver", Parte(extra, 7.9m)))["status"]!);
        Assert.Equal("concluido", (string)(await s.Post($"cobrancas/{compra}/devolver", Parte(extra, 7.9m)))["status"]!);
        Assert.Equal(7.9m, s.Mp.Pagamentos[s.Mp.Pagamentos.Keys.Max()].Refunds!.Sum(x => x.Amount));
        Assert.Equal("estornado_parcial", (string)(await s.Get($"cobrancas/{compra}"))["status"]!);
        Assert.False((await s.Http.PostAsJsonAsync($"api/apps/pagamentos/cobrancas/{compra}/devolver", Parte(Guid.NewGuid(), 20m))).IsSuccessStatusCode);
        Assert.False((await s.Http.PostAsJsonAsync($"api/apps/pagamentos/cobrancas/{compra}/devolver", Parte(Guid.Empty, 1m))).IsSuccessStatusCode);
        Assert.False((await s.Http.PostAsJsonAsync($"api/apps/pagamentos/cobrancas/{compra}/devolver", Parte(Guid.NewGuid(), 0m))).IsSuccessStatusCode);
        s.Trocar(ChaveOutro);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Http.PostAsJsonAsync($"api/apps/pagamentos/cobrancas/{compra}/devolver", Parte(Guid.NewGuid(), 1m))).StatusCode);
        s.Trocar(Chave);

        // Mensalidade na conta conectada; acha pela referencia e cancela.
        var m = Guid.NewGuid();
        var mensal = await s.Post("mensalidades", new { referencia = m, valor = 9.9, descricao = "Manancial, plano mensal", email = "a@b.com", token = "tok" });
        Assert.Equal("authorized", (string)mensal["status"]!);
        Assert.Equal("777", (string)Assert.Single((await s.Get($"mensalidades/{m}")).AsObject()["parcelas"]!.AsArray())!["id"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Http.GetAsync($"api/apps/pagamentos/mensalidades/{Guid.NewGuid()}")).StatusCode);
        var fim = await s.Http.DeleteAsync($"api/apps/pagamentos/mensalidades/{m}?id={mensal["id"]}");
        Assert.Contains("cancelled", await fim.Content.ReadAsStringAsync());
        Assert.Equal(1, (int)mensal["meses"]!);

        // Assinatura anual: o MP recebe 12 meses e a resposta devolve o que ele confirmou. Outro intervalo nao passa.
        Assert.Equal(new[] { 1, 12 }, (await s.Get("conta"))["mesesAceitos"]!.AsArray().Select(x => (int)x!));
        var a = Guid.NewGuid();
        var anual = await s.Post("mensalidades", new { referencia = a, valor = 59.9, descricao = "Manancial, todo ano", email = "a@b.com", token = "tok", meses = 12 });
        Assert.Equal(12, (int)anual["meses"]!);
        Assert.Equal(12, (int)s.Mp.Mensal!["auto_recurring"]!["frequency"]!);
        Assert.Equal("months", (string)s.Mp.Mensal["auto_recurring"]!["frequency_type"]!);
        Assert.Equal(12, (int)(await s.Get($"mensalidades/{a}"))["meses"]!);
        var errado = await s.Http.PostAsJsonAsync("api/apps/pagamentos/mensalidades", new { referencia = Guid.NewGuid(), valor = 9.9, descricao = "x", email = "a@b.com", token = "tok", meses = 6 });
        Assert.False(errado.IsSuccessStatusCode);

        // Dias gratis: o MP recebe o teste antes da primeira cobranca e a resposta devolve o que ele confirmou. Sem pedir, nada muda.
        Assert.Null(s.Mp.Mensal!["auto_recurring"]!["free_trial"]);
        Assert.Equal(0, (int)anual["diasGratis"]!);
        Assert.Equal(90, (int)(await s.Get("conta"))["diasGratisMax"]!);
        var g = Guid.NewGuid();
        var gratis = await s.Post("mensalidades", new { referencia = g, valor = 94.99, descricao = "Zippy Delivery", email = "a@b.com", token = "tok", diasGratis = 15 });
        Assert.Equal(15, (int)gratis["diasGratis"]!);
        Assert.Equal(15, (int)s.Mp.Mensal!["auto_recurring"]!["free_trial"]!["frequency"]!);
        Assert.Equal("days", (string)s.Mp.Mensal["auto_recurring"]!["free_trial"]!["frequency_type"]!);
        Assert.Equal(15, (int)(await s.Get($"mensalidades/{g}"))["diasGratis"]!);
        foreach (var dias in new[] { -1, 91 })
            Assert.False((await s.Http.PostAsJsonAsync("api/apps/pagamentos/mensalidades", new { referencia = Guid.NewGuid(), valor = 9.9, descricao = "x", email = "a@b.com", token = "tok", diasGratis = dias })).IsSuccessStatusCode);

        Assert.All(s.Mp.Autorizacoes.Where(a => a.Caminho != "oauth/token"), a => Assert.Equal("Bearer TOKEN-DO-DONO", a.Token));
        Assert.Equal(0, await s.Scalar<long>("SELECT count(*) FROM pagamento_intent WHERE conta_tipo <> 'loja' OR id_conta_zippy IS NOT NULL"));

        (await s.Http.DeleteAsync("api/apps/pagamentos/conta")).EnsureSuccessStatusCode();
        Assert.False((bool)(await s.Get("conta"))["conectada"]!);
    }

    private static object Cartao(Guid r, decimal valor = 24.9m) => new { referencia = r, forma = "cartao", valor, descricao = "Curso", email = "a@b.com",
        cartao = new { token = "tok", metodo = "visa", tipo = "CPF", documento = "12345678909" } };

    /// <summary>Duas lojas no mesmo sistema: a que ja vendia (portas antigas) e outra, liberada pela Gestao (portas por loja).</summary>
    [DeliveryDatabaseFact]
    public async Task CadaLojaVendeNaPropriaConta()
    {
        await using var s = await Servidor.Criar();
        s.Trocar(Chave);
        s.Mp.Donos["dela"] = 777002;
        await s.Conectar(s.Loja, "abc");
        await s.Conectar(s.Nova, "dela");
        Task<HttpResponseMessage> Da(Guid loja, string rota) => s.Http.GetAsync($"api/apps/lojas/{loja}/pagamentos/{rota}");
        Task<HttpResponseMessage> Para(Guid loja, string rota, object corpo) => s.Http.PostAsJsonAsync($"api/apps/lojas/{loja}/pagamentos/{rota}", corpo);
        async Task Recusa(int status, HttpResponseMessage r, string? texto = null)
        {
            var t = await r.Content.ReadAsStringAsync();
            Assert.True(status == (int)r.StatusCode, $"{(int)r.StatusCode} {t}");
            if (texto != null) Assert.Contains(texto, t);
        }

        // Ninguem liberou: fechada. A loja principal e a de outro sistema nunca entram por aqui, nem com a chave certa.
        await Recusa(403, await Da(s.Nova, "conta"), "PAG_LOJA_NAO_LIBERADA");
        await s.Definir(s.Nova, true);
        await Assert.ThrowsAsync<PagamentoException>(() => s.Definir(s.Loja, true));
        await Assert.ThrowsAsync<PagamentoException>(() => s.Definir(s.Loja, false));
        await Recusa(403, await Da(s.Loja, "conta"));
        await Recusa(403, await Da(s.DoOutro, "conta"));
        s.Trocar(ChaveOutro);
        await Recusa(403, await Da(s.Nova, "conta"));
        s.Trocar("errada");
        await Recusa(401, await Da(s.Nova, "conta"));
        s.Trocar(Chave);

        var conta = await Servidor.Dados(await Da(s.Nova, "conta"));
        Assert.True((bool)conta["conectada"]! && (bool)conta["vende"]!);
        Assert.Equal("Lojinha da Ação", (string)conta["nome"]!);
        Assert.True((bool)conta["assina"]! && (int)conta["mesesAceitos"]!.AsArray().Single()! == 1 && (int)conta["diasGratisMax"]! == 90);
        var principal = await s.Get("conta");
        Assert.True(principal["vende"] == null && principal["assina"] == null && principal["mesesAceitos"]!.AsArray().Count == 2);

        // O dinheiro cai na conta dela, a fatura leva o nome dela, e o cardapio dela nao muda (as preferencias estao desligadas de proposito).
        await s.Execute("INSERT INTO pagamento_preferencia_loja (id_estabelecimento, pix_ativo, cartao_ativo) VALUES (@L, FALSE, FALSE) ON CONFLICT (id_estabelecimento) DO UPDATE SET pix_ativo = FALSE, cartao_ativo = FALSE", new { L = s.Nova });
        var antes = await s.Scalar<string>($"SELECT COALESCE(json_agg(p)::text, '') FROM pagamento_preferencia_loja p WHERE id_estabelecimento = '{s.Nova}'");
        var pix = Guid.NewGuid();
        await Servidor.Dados(await Para(s.Nova, "cobrancas", Pix(pix)));
        Assert.Equal("Bearer TOKEN-777002", s.Mp.Autorizacoes.Last(a => a.Caminho == "v1/orders").Token);
        var compra = Guid.NewGuid();
        Assert.Equal("pago", (string)(await Servidor.Dados(await Para(s.Nova, "cobrancas", Cartao(compra))))["status"]!);
        Assert.Contains("\"statement_descriptor\":\"LOJINHA DA AC\"", s.Mp.UltimaOrder);
        Assert.DoesNotContain("marketplace_fee", s.Mp.UltimaOrder);
        Assert.Equal(antes, await s.Scalar<string>($"SELECT COALESCE(json_agg(p)::text, '') FROM pagamento_preferencia_loja p WHERE id_estabelecimento = '{s.Nova}'"));
        await s.Post("cobrancas", Cartao(Guid.NewGuid()));
        Assert.Equal("Bearer TOKEN-DO-DONO", s.Mp.Autorizacoes.Last(a => a.Caminho == "v1/orders").Token);

        // Trocar os codigos entre as lojas nao mostra nem devolve nada.
        await Recusa(404, await s.Http.GetAsync($"api/apps/pagamentos/cobrancas/{compra}"));
        await Recusa(404, await s.Http.PostAsJsonAsync($"api/apps/pagamentos/cobrancas/{compra}/devolver", new { valor = 1m, chave = Guid.NewGuid() }));
        Assert.DoesNotContain(compra.ToString(), (await s.Get("cobrancas?desde=2020-01-01T00:00:00Z")).ToJsonString());
        Assert.Contains(compra.ToString(), (await Servidor.Dados(await Da(s.Nova, "cobrancas?desde=2020-01-01T00:00:00Z"))).ToJsonString());

        // Sem o modulo Assinaturas: so venda avulsa, e nada chega ao MP.
        s.SemModulos.Add("ZC_ASSINATURAS");
        await Recusa(403, await Para(s.Nova, "mensalidades", new { referencia = Guid.NewGuid(), valor = 9.9, descricao = "x", email = "a@b.com", token = "tok", diasGratis = 7 }), "módulo Assinaturas");
        conta = await Servidor.Dados(await Da(s.Nova, "conta"));
        Assert.True((bool)conta["vende"]! && !(bool)conta["assina"]! && conta["mesesAceitos"]!.AsArray().Count == 0 && (int)conta["diasGratisMax"]! == 0);
        s.SemModulos.Clear();
        Assert.DoesNotContain(s.Mp.Autorizacoes, a => a.Caminho == "preapproval");

        // Trocou de conta com um Pix aberto e um cartao recusado: a compra antiga e consultada e devolvida pela conta antiga, a repetida nao cobra, e a nova cai na nova.
        var negada = Guid.NewGuid();
        s.Mp.ProximoCartao = ("rejected", "cc_rejected_other_reason");
        await Para(s.Nova, "cobrancas", Cartao(negada));
        s.Mp.ProximoCartao = ("approved", "accredited");
        s.Mp.Donos["nova"] = 888003;
        await s.Conectar(s.Nova, "nova");
        s.Mp.Autorizacoes.Clear();
        await Recusa(409, await Para(s.Nova, "cobrancas", Cartao(negada)), "trocou a conta");
        Assert.DoesNotContain(s.Mp.Autorizacoes, a => a.Caminho == "v1/orders");
        await Servidor.Dados(await Da(s.Nova, $"cobrancas/{pix}"));
        Assert.Equal("concluido", (string)(await Servidor.Dados(await Para(s.Nova, $"cobrancas/{compra}/devolver", new { valor = 5m, chave = Guid.NewGuid() })))["status"]!);
        Assert.NotEmpty(s.Mp.Autorizacoes);
        Assert.All(s.Mp.Autorizacoes, a => Assert.Equal("Bearer TOKEN-777002", a.Token));
        await Servidor.Dados(await Para(s.Nova, "cobrancas", Cartao(Guid.NewGuid())));
        Assert.Equal("Bearer TOKEN-888003", s.Mp.Autorizacoes.Last(a => a.Caminho == "v1/orders").Token);

        // O acesso guardado tambem se renova sozinho, sem a conta antiga voltar a receber.
        await s.Execute("UPDATE mp_conta_loja SET token_expira_em = NOW() + INTERVAL '1 hour' WHERE mp_user_id = 777002");
        s.Mp.Autorizacoes.Clear();
        await Servidor.Dados(await Da(s.Nova, $"cobrancas/{pix}"));
        Assert.Contains(s.Mp.Autorizacoes, a => a.Caminho == "oauth/token");
        Assert.True(await s.Scalar<bool>("SELECT estado = 'desconectada' AND token_expira_em > NOW() + INTERVAL '30 days' FROM mp_conta_loja WHERE mp_user_id = 777002"));

        // Parada pela Zippy, ou sem o modulo: nao vende, mas a compra feita continua com consulta e devolucao.
        await s.Definir(s.Nova, false);
        await Recusa(403, await Para(s.Nova, "cobrancas", Pix(Guid.NewGuid())), "PAG_LOJA_NAO_LIBERADA");
        Assert.False((bool)(await Servidor.Dados(await Da(s.Nova, "conta")))["vende"]!);
        Assert.Equal("concluido", (string)(await Servidor.Dados(await Para(s.Nova, $"cobrancas/{compra}/devolver", new { valor = 5m, chave = Guid.NewGuid() })))["status"]!);
        await s.Definir(s.Nova, true);
        s.TemModulo = false;
        await Recusa(403, await Para(s.Nova, "cobrancas", Pix(Guid.NewGuid())), "PAG_LOJA_NAO_LIBERADA");
        s.TemModulo = true;

        // O MP avisou que a loja tirou a autorizacao da conta antiga: o acesso guardado some.
        await s.Desautorizar(777002);
        Assert.Equal(0, await s.Scalar<long>("SELECT count(*) FROM mp_conta_loja WHERE mp_user_id = 777002 AND (access_token_cifrado IS NOT NULL OR refresh_token_cifrado IS NOT NULL)"));
        await Servidor.Dados(await Para(s.Nova, "cobrancas", Cartao(Guid.NewGuid())));
        // Sem conta conectada: nao vende.
        await s.Desautorizar(888003);
        await Recusa(422, await Para(s.Nova, "cobrancas", Pix(Guid.NewGuid())));
    }

    [DeliveryDatabaseFact]
    public async Task AssinaturaCancelaNaContaEmQueNasceu()
    {
        await using var s = await Servidor.Criar();
        s.Trocar(Chave);
        await s.Conectar(s.Loja, "abc");
        object Nova(Guid r) => new { referencia = r, valor = 9.9, descricao = "Manancial", email = "a@b.com", token = "tok" };
        var m = Guid.NewGuid();
        await s.Post("mensalidades", Nova(m));
        s.Mp.Donos["nova"] = 888003;
        await s.Conectar(s.Loja, "nova");
        s.Mp.Autorizacoes.Clear();
        Assert.Equal("authorized", (string)(await s.Get($"mensalidades/{m}"))["status"]!);
        Assert.False((await s.Http.PostAsJsonAsync("api/apps/pagamentos/mensalidades", Nova(m))).IsSuccessStatusCode);
        Assert.Contains("cancelled", await (await s.Http.DeleteAsync($"api/apps/pagamentos/mensalidades/{m}")).Content.ReadAsStringAsync());
        Assert.All(s.Mp.Autorizacoes, a => Assert.Equal("Bearer TOKEN-DO-DONO", a.Token));

        // Sem venda nenhuma, desconectar continua apagando o acesso.
        await s.Conectar(s.Nova, "abc");
        await s.Desconectar(s.Nova);
        Assert.Equal(0, await s.Scalar<long>($"SELECT count(*) FROM mp_conta_loja WHERE id_estabelecimento = '{s.Nova}' AND access_token_cifrado IS NOT NULL"));
    }

    private static object Mensalidade(Guid r, int dias = 0, decimal valor = 9.9m, int meses = 1) =>
        new { referencia = r, valor, descricao = "Clube", email = "a@b.com", token = "tok", diasGratis = dias, meses };

    /// <summary>Duas lojas assinando na mesma hora: cada uma na conta dela, com os dias dela, e uma nao ve nem cancela a da outra.</summary>
    [DeliveryDatabaseFact]
    public async Task CadaLojaAssinaNaContaDela()
    {
        await using var s = await Servidor.Criar();
        s.Trocar(Chave);
        (s.Mp.Donos["a"], s.Mp.Donos["b"]) = (777002, 888003);
        foreach (var (loja, code) in new[] { (s.Nova, "a"), (s.Segunda, "b") }) { await s.Definir(loja, true); await s.Conectar(loja, code); }
        await s.Conectar(s.Loja, "abc");

        // 0, 1, 15 e 90 dias: o MP recebe os dias combinados e a primeira cobranca cai no dia certo. 91 nem sai daqui.
        foreach (var dias in new[] { 0, 1, 15, 90 })
        {
            var a = await Servidor.Dados(await s.Para(s.Nova, "mensalidades", Mensalidade(Guid.NewGuid(), dias)));
            Assert.Equal(dias, (int)a["diasGratis"]!);
            Assert.Equal(dias == 0 ? null : dias, (int?)s.Mp.Mensal!["auto_recurring"]!["free_trial"]?["frequency"]);
            Assert.Equal(MpFalso.Hoje.AddDays(dias == 0 ? 30 : dias), (DateTimeOffset)a["proximaCobranca"]!);
        }
        var chamadas = s.Mp.Autorizacoes.Count;
        foreach (var ruim in new[] { Mensalidade(Guid.NewGuid(), 91), Mensalidade(Guid.NewGuid(), -1), Mensalidade(Guid.NewGuid(), 0, 9.9m, 12) })
            Assert.Equal(HttpStatusCode.BadRequest, (await s.Para(s.Nova, "mensalidades", ruim)).StatusCode);
        Assert.Equal(chamadas, s.Mp.Autorizacoes.Count);

        var (da, db, dona) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Servidor.Dados(await s.Para(s.Nova, "mensalidades", Mensalidade(da, 7, 19.9m)));
        Assert.Equal("Bearer TOKEN-777002", s.Mp.Autorizacoes.Last(x => x.Caminho == "preapproval").Token);
        await Servidor.Dados(await s.Para(s.Segunda, "mensalidades", Mensalidade(db, 30, 29.9m)));
        Assert.Equal("Bearer TOKEN-888003", s.Mp.Autorizacoes.Last(x => x.Caminho == "preapproval").Token);
        await s.Post("mensalidades", Mensalidade(dona, 15));
        Assert.Equal("Bearer TOKEN-DO-DONO", s.Mp.Autorizacoes.Last(x => x.Caminho == "preapproval").Token);

        // Repetir o mesmo pedido nao cria outra.
        var total = s.Mp.Mensais.Count;
        await Servidor.Dados(await s.Para(s.Nova, "mensalidades", Mensalidade(da, 7, 19.9m)));
        Assert.Equal(total, s.Mp.Mensais.Count);

        // Uma nao ve nem cancela a da outra, mesmo sabendo o codigo dela no MP.
        var idDaA = (string)(await Servidor.Dados(await s.Da(s.Nova, $"mensalidades/{da}")))["id"]!;
        foreach (var q in new[] { "", "?id=" + idDaA })
        {
            foreach (var rota in new[] { $"api/apps/lojas/{s.Segunda}/pagamentos/mensalidades/{da}{q}", $"api/apps/pagamentos/mensalidades/{da}{q}" })
            {
                Assert.False((await s.Http.GetAsync(rota)).IsSuccessStatusCode);
                Assert.False((await s.Http.DeleteAsync(rota)).IsSuccessStatusCode);
            }
            Assert.Equal(HttpStatusCode.NotFound, (await s.Da(s.Nova, $"mensalidades/{dona}{q}")).StatusCode);
        }
        Assert.All(s.Mp.Mensais.Values, m => Assert.NotEqual("cancelled", (string?)m.Dados["status"]));

        // Cancelar nos dias gratis: nada foi nem sera cobrado.
        var fim = await Servidor.Dados(await s.Http.DeleteAsync($"api/apps/lojas/{s.Nova}/pagamentos/mensalidades/{da}"));
        Assert.True((string)fim["status"]! == "cancelled" && fim["proximaCobranca"] == null);
        Assert.Empty((await Servidor.Dados(await s.Da(s.Nova, $"mensalidades/{da}")))["parcelas"]!.AsArray());
        Assert.Equal("authorized", (string)(await Servidor.Dados(await s.Da(s.Segunda, $"mensalidades/{db}")))["status"]!);
    }

    /// <summary>Sem o modulo, parada ou sem conta: recusa com motivo. As que existem seguem com consulta e cancelamento.</summary>
    [DeliveryDatabaseFact]
    public async Task SemModuloOuParadaSoBarraAssinaturaNova()
    {
        await using var s = await Servidor.Criar();
        s.Trocar(Chave);
        s.Mp.Donos["a"] = 777002;
        await s.Definir(s.Nova, true);
        async Task Recusa(int status, string texto)
        {
            var r = await s.Para(s.Nova, "mensalidades", Mensalidade(Guid.NewGuid(), 7));
            var t = JsonNode.Parse(await r.Content.ReadAsStringAsync())!.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            Assert.True(status == (int)r.StatusCode && t.Contains(texto), $"{(int)r.StatusCode} {t}");
        }
        await Recusa(422, "conectou a conta Mercado Pago");
        await s.Conectar(s.Nova, "a");
        var refs = new List<Guid>();
        foreach (var _ in Enumerable.Range(0, 2)) { refs.Add(Guid.NewGuid()); await Servidor.Dados(await s.Para(s.Nova, "mensalidades", Mensalidade(refs[^1], 7))); }

        s.Mp.RecusarAssinatura = true;
        await Recusa(502, "recusou");
        s.Mp.RecusarAssinatura = false;

        s.SemModulos.Add("ZC_ASSINATURAS");
        await Recusa(403, "módulo Assinaturas");
        Assert.Equal("authorized", (string)(await Servidor.Dados(await s.Da(s.Nova, $"mensalidades/{refs[0]}")))["status"]!);
        await Servidor.Dados(await s.Http.DeleteAsync($"api/apps/lojas/{s.Nova}/pagamentos/mensalidades/{refs[0]}"));
        s.SemModulos.Clear();

        await s.Definir(s.Nova, false);
        await Recusa(403, "não está vendendo");
        Assert.Equal("authorized", (string)(await Servidor.Dados(await s.Da(s.Nova, $"mensalidades/{refs[1]}")))["status"]!);
        Assert.Equal("cancelled", (string)(await Servidor.Dados(await s.Http.DeleteAsync($"api/apps/lojas/{s.Nova}/pagamentos/mensalidades/{refs[1]}")))["status"]!);
    }

    /// <summary>Trocou de conta: a antiga segue na conta em que nasceu e a nova vai para a outra. A Gestao cancela as duas, so as desta loja.</summary>
    [DeliveryDatabaseFact]
    public async Task TrocaDeContaEGestaoCancelaTodas()
    {
        await using var s = await Servidor.Criar();
        s.Trocar(Chave);
        (s.Mp.Donos["a"], s.Mp.Donos["b"], s.Mp.Donos["c"]) = (777002, 888003, 777002);
        await s.Definir(s.Nova, true);
        await s.Definir(s.Segunda, true);
        await s.Conectar(s.Nova, "a");
        await s.Conectar(s.Segunda, "c"); // a mesma conta do MP recebe pelas duas lojas
        var (antiga, nova, alheia, recusada) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Servidor.Dados(await s.Para(s.Nova, "mensalidades", Mensalidade(antiga, 7)));
        await Servidor.Dados(await s.Para(s.Segunda, "mensalidades", Mensalidade(alheia, 7)));
        s.Mp.RecusarAssinatura = true;
        await s.Para(s.Nova, "mensalidades", Mensalidade(recusada));
        s.Mp.RecusarAssinatura = false;
        await s.Conectar(s.Nova, "b");
        await Servidor.Dados(await s.Para(s.Nova, "mensalidades", Mensalidade(nova)));
        s.Mp.Autorizacoes.Clear();
        Assert.Equal("authorized", (string)(await Servidor.Dados(await s.Da(s.Nova, $"mensalidades/{antiga}")))["status"]!);
        Assert.All(s.Mp.Autorizacoes, x => Assert.Equal("Bearer TOKEN-777002", x.Token));
        s.Mp.Autorizacoes.Clear();
        await Servidor.Dados(await s.Da(s.Nova, $"mensalidades/{nova}"));
        Assert.All(s.Mp.Autorizacoes, x => Assert.Equal("Bearer TOKEN-888003", x.Token));

        // A recusada acabou de nascer: por alguns minutos nao da para garantir que ela nao existe.
        var gestao = await s.Assinaturas(s.Nova);
        Assert.True(gestao is { Ativas: 2, SemConferir: 1 }, $"{gestao.Ativas} {gestao.SemConferir}");
        await s.Execute("UPDATE apps_assinatura_conta SET criada_em = NOW() - INTERVAL '1 day'");
        Assert.Equal(0, (await s.Assinaturas(s.Nova)).SemConferir);

        var mudou = await Assert.ThrowsAsync<PagamentoException>(() => s.CancelarTodas(s.Nova, 1));
        Assert.True(mudou.Http == 409 && (int)mudou.Detalhes!["ativas"]! == 2);
        Assert.Equal(2, (await s.Assinaturas(s.Nova)).Ativas);

        // O MP falhou em uma: diz quantas faltaram, e repetir termina.
        s.Mp.FalharCancelamentos = 1;
        var parte = await s.CancelarTodas(s.Nova, 2);
        Assert.True(parte is { Canceladas: 1, Ativas: 1 });
        Assert.True(await s.CancelarTodas(s.Nova, 1) is { Canceladas: 1, Ativas: 0 });
        Assert.Equal(1, (await s.Assinaturas(s.Segunda)).Ativas);
        Assert.Equal(2L, await s.Scalar<long>("SELECT count(*) FROM pagamento_auditoria WHERE acao = 'assinaturas_canceladas' AND ator_id = 1"));
        Assert.True(await s.CancelarTodas(s.Nova, 0) is { Canceladas: 0, Ativas: 0 });

        // A loja tirou a autorizacao no MP: nao da para saber, e isso aparece.
        await s.Desautorizar(777002);
        Assert.True(await s.Assinaturas(s.Segunda) is { Ativas: 0, SemConferir: 1 });
    }

    /// <summary>As assinaturas que a loja principal ja tinha, de antes do registro da conta, nao se perdem quando ela troca de conta.</summary>
    [DeliveryDatabaseFact]
    public async Task AssinaturaAntigaSemRegistroSobreviveATroca()
    {
        await using var s = await Servidor.Criar();
        s.Trocar(Chave);
        await s.Conectar(s.Loja, "abc");
        var (m, anual) = (Guid.NewGuid(), Guid.NewGuid());
        await s.Post("mensalidades", Mensalidade(m, 15));
        await s.Post("mensalidades", Mensalidade(anual, 0, 99m, 12));
        await s.Execute("DELETE FROM apps_assinatura_conta");
        Assert.Equal(15, (int)(await s.Get($"mensalidades/{m}"))["diasGratis"]!);
        s.Mp.Donos["nova"] = 888003;
        s.Produtos.Ativas = 2;
        Assert.Contains("PAG_TROCA_COM_ASSINATURAS", await s.Ligar(s.Loja, "nova"));
        await s.Conectar(s.Loja, "nova");
        Assert.Equal("authorized", (string)(await s.Get($"mensalidades/{m}"))["status"]!);
        s.Mp.Autorizacoes.Clear();
        Assert.Contains("cancelled", await (await s.Http.DeleteAsync($"api/apps/pagamentos/mensalidades/{m}")).Content.ReadAsStringAsync());
        Assert.All(s.Mp.Autorizacoes, a => Assert.Equal("Bearer TOKEN-DO-DONO", a.Token)); // achou uma vez, ficou registrada
        Assert.Equal(12, (int)(await s.Get($"mensalidades/{anual}"))["meses"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Http.GetAsync($"api/apps/pagamentos/mensalidades/{Guid.NewGuid()}")).StatusCode);
    }

    private sealed class ProdutosFalsos : APIBack.Payments.Conexao.IAssinaturasDaConta
    {
        public int? Ativas = 0;
        public Task<int?> AtivasAsync(Guid loja, CancellationToken ct = default) => Task.FromResult(Ativas);
    }

    /// <summary>API publicada antes da migracao, ou migracao desfeita: a loja que ja vendia segue igual e nenhuma outra entra.</summary>
    [DeliveryDatabaseFact]
    public async Task SemAsTabelasNovasALojaAtualSegueIgual()
    {
        await using var s = await Servidor.Criar();
        s.Trocar(Chave);
        await s.Migrar("20270111_02_lojas_zippyclick_verify");
        await s.Migrar("20270111_01_lojas_zippyclick");
        await s.Migrar(Path.Combine("rollback", "20270111_01_lojas_zippyclick.down"));
        Assert.True(await s.Scalar<bool>("SELECT to_regclass('zippyclick_loja') IS NULL AND to_regclass('apps_assinatura_conta') IS NULL"));
        await s.Conectar(s.Loja, "abc");
        await s.Get("conta"); // liga Pix e cartao da loja do sistema, como sempre fez
        Assert.Equal("pago", (string)(await s.Post("cobrancas", Cartao(Guid.NewGuid())))["status"]!);
        var m = Guid.NewGuid();
        await s.Post("mensalidades", new { referencia = m, valor = 9.9, descricao = "Manancial", email = "a@b.com", token = "tok" });
        Assert.Contains("cancelled", await (await s.Http.DeleteAsync($"api/apps/pagamentos/mensalidades/{m}")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Http.GetAsync($"api/apps/lojas/{s.Nova}/pagamentos/conta")).StatusCode);
        await s.Desconectar(s.Loja);
    }

    /// <summary>A lista da Gestao: a principal primeiro, depois quem foi liberada ou tem o modulo. Loja sem nada disso nao aparece.</summary>
    [DeliveryDatabaseFact]
    public async Task GestaoListaPrincipalLiberadasEQuemTemOModulo()
    {
        await using var s = await Servidor.Criar();
        await s.Execute(@"
CREATE TYPE modulo_enum AS ENUM ('GERAL', 'ZC_CHECKOUT', 'ZC_PAGINA');
ALTER TABLE estabelecimentos ADD COLUMN situacao_comercial text DEFAULT 'ativo', ADD COLUMN modulos_ativos modulo_enum[] DEFAULT '{}';
UPDATE estabelecimentos SET modulos_ativos = '{ZC_PAGINA}' WHERE id = @N;
INSERT INTO estabelecimentos (id, nome_fantasia) VALUES (gen_random_uuid(), 'Sem nada');", new { N = s.Nova });
        var antes = await s.Listar();
        Assert.Equal(3, antes.Count);
        Assert.All(antes.Take(2), l => Assert.True(l.Principal && l.Liberada && l.Ligada));
        Assert.True(antes[2].Id == s.Nova && antes[2].Pagina && !antes[2].Checkout && !antes[2].Liberada && !antes[2].Ligada && !antes[2].MercadoPago);
        await s.Definir(s.Nova, true);
        await s.Conectar(s.Nova, "abc");
        var depois = (await s.Listar())[2];
        Assert.True(depois.Liberada && depois.Ligada && depois.MercadoPago && depois.TaxaPercentual == 0);
        await s.Definir(s.Nova, false);
        Assert.False((await s.Listar())[2].Ligada);
        s.TemModulo = false;
        await Assert.ThrowsAsync<PagamentoException>(() => s.Definir(s.Nova, true));
    }

    [Theory]
    [InlineData("Lojinha da Ação", "LOJINHA DA AC")]
    [InlineData("  Pão & Cia. ", "PAO CIA")]
    [InlineData("日本", "COMPRA ONLINE")]
    [InlineData(null, "COMPRA ONLINE")]
    public void NomeDaLojaCabeNaFatura(string? nome, string esperado) => Assert.Equal(esperado, APIBack.Payments.Apps.AppsPagamentosService.NomeNaFatura(nome));

    [Fact]
    public void LojaOuChaveRepetidaFechaOsDois()
    {
        APIBack.Payments.Apps.AppSistema S(string chave, Guid loja) => new() { Chave = chave, IdEstabelecimento = loja, RetornoUrl = "https://a.teste" };
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        APIBack.Payments.Apps.AppsPagamentosOptions O(params APIBack.Payments.Apps.AppSistema[] l) => new() { Sistemas = l.Select((x, i) => (x, i)).ToDictionary(t => "s" + t.i, t => t.x) };
        Assert.Equal(a, O(S(Chave, a), S(ChaveOutro, b)).DaChave(Chave)!.IdEstabelecimento);
        Assert.Empty(O(S(Chave, a), S(ChaveOutro, a)).Ligados);
        Assert.Empty(O(S(Chave, a), S(Chave, b)).Ligados);
        Assert.Null(O(S(Chave, a)).DaChave(Chave[..^1]));
        Assert.Empty(O(S("curta", a)).Ligados);
    }

    private static object Pix(Guid r) => new { referencia = r, forma = "pix", valor = 24.9, produto = "cartinhas", descricao = "Cartinhas", email = "a@b.com" };

    private sealed class SoAPortaDosApps : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            foreach (var t in feature.Controllers.Where(c => c.AsType() != typeof(AppsPagamentosController) && c.AsType() != typeof(AppsLojasPagamentosController) && c.AsType() != typeof(MercadoPagoCallbackController)).ToList())
                feature.Controllers.Remove(t);
        }
    }

    private sealed class Servidor : IAsyncDisposable
    {
        public HttpClient Http { get; private set; } = null!;
        public MpFalso Mp { get; } = new();
        private readonly Guid _loja = Guid.NewGuid(), _outra = Guid.NewGuid();
        public Guid Loja => _loja;
        public Guid DoOutro => _outra;
        public Guid Nova { get; } = Guid.NewGuid();
        public Guid Segunda { get; } = Guid.NewGuid();
        public bool TemModulo { get; set; } = true;
        public HashSet<string> SemModulos { get; } = new();
        public ProdutosFalsos Produtos { get; } = new();
        private readonly string _schema = "apps_pag_" + Guid.NewGuid().ToString("N");
        private WebApplication _app = null!;
        private NpgsqlDataSource _source = null!;
        private string _base = "";

        public static async Task<Servidor> Criar()
        {
            APIBack.Infrastructure.DapperConfiguration.Configure();
            var o = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
            if (o.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
            var s = new Servidor { _base = o.ConnectionString };
            await using (var cx = new NpgsqlConnection(s._base)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {s._schema}"); }
            o.SearchPath = s._schema;
            s._source = NpgsqlDataSource.Create(o.ConnectionString);
            await s.Execute(@"
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, nome_fantasia text);
CREATE TABLE conversas (id uuid PRIMARY KEY);
CREATE TABLE clientes (id uuid PRIMARY KEY);
CREATE TABLE cardapio_pedido_publico (id uuid PRIMARY KEY, id_estabelecimento uuid, status_pagamento text);
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
INSERT INTO estabelecimentos VALUES (@L, 'Mensagens'), (@O, 'Outro'), (@N, 'Lojinha da Ação'), (@S, 'Segunda');", new { L = s._loja, O = s._outra, N = s.Nova, S = s.Segunda });
            foreach (var m in new[] { "20261031_01_mercadopago_nucleo", "20261101_20_pagamentos_gestao_oauth", "20261102_60_mercadopago_orders", "20261104_10_pagamentos_multigateway", "chat e comercial", "20261129_01_infinitepay_checkout",
                         "20261129_07_cobranca_chat_link", "20261202_01_infinitepay_conta_zippy", "",
                         "20270108_01_pagamentos_apps", "20270108_01_pagamentos_apps", "20270108_02_pagamentos_apps_verify", "20270111_01_lojas_zippyclick", "20270111_01_lojas_zippyclick", "20270111_02_lojas_zippyclick_verify" })
                if (m == "") s.RegraAntes = await s.Regra();
                else if (m == "chat e comercial") await s.Execute("CREATE TABLE IF NOT EXISTS cobranca_chat (id uuid PRIMARY KEY); CREATE TABLE IF NOT EXISTS cobranca_chat_config (id uuid PRIMARY KEY); CREATE TABLE IF NOT EXISTS comercial_cobranca (id uuid PRIMARY KEY, meio text, pago_via text);");
                else await s.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", m + ".sql")));

            var b = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            b.WebHost.UseUrls("http://127.0.0.1:0");
            b.Logging.SetMinimumLevel(LogLevel.Warning);
            b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Payments:ChaveMestra"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["Payments:MercadoPago:Ambiente"] = "producao",
                ["Payments:Apps:Sistemas:mensagens:Chave"] = Chave, ["Payments:Apps:Sistemas:mensagens:IdEstabelecimento"] = s._loja.ToString(),
                ["Payments:Apps:Sistemas:mensagens:RetornoUrl"] = "https://apps.teste/gestor", ["Payments:Apps:Sistemas:mensagens:TextoFatura"] = "MENSAGENS",
                ["Payments:Apps:Sistemas:outro:Chave"] = ChaveOutro, ["Payments:Apps:Sistemas:outro:IdEstabelecimento"] = s._outra.ToString(),
                ["Payments:Apps:Sistemas:outro:RetornoUrl"] = "https://outro.teste/painel"
            });
            b.Services.AddSingleton(s._source);
            b.Services.AddPagamentosMercadoPago(b.Configuration);
            var situacao = new Moq.Mock<APIBack.Service.ISituacaoComercialService>();
            situacao.Setup(x => x.TemModuloAsync(Moq.It.IsAny<Guid>(), Moq.It.IsAny<string>(), Moq.It.IsAny<CancellationToken>())).ReturnsAsync((Guid _, string m, CancellationToken _) => s.TemModulo && !s.SemModulos.Contains(m));
            b.Services.AddSingleton<APIBack.Payments.Conexao.IAssinaturasDaConta>(s.Produtos);
            b.Services.AddSingleton(situacao.Object);
            foreach (var h in b.Services.Where(x => x.ServiceType == typeof(IHostedService) && x.ImplementationType?.Namespace?.StartsWith("APIBack") == true).ToList())
                b.Services.Remove(h);
            b.Services.AddHttpClient(MercadoPagoClient.NomeHttpClient).ConfigurePrimaryHttpMessageHandler(() => s.Mp);
            b.Services.AddControllers().AddApplicationPart(typeof(AppsPagamentosController).Assembly).ConfigureApplicationPartManager(p => p.FeatureProviders.Add(new SoAPortaDosApps()));
            s._app = b.Build();
            s._app.MapControllers();

            var protector = s._app.Services.GetRequiredService<IPagamentoSegredoProtector>();
            var app = Guid.NewGuid();
            await s.Execute(@"
INSERT INTO mp_aplicacao (id, ambiente, client_id, client_secret_cifrado, redirect_uri) VALUES (@App, 'producao', '123', @Cs, 'https://api.teste/callback');
INSERT INTO mp_ambiente_estado (ambiente, habilitado, lojas_podem_conectar) VALUES ('producao', TRUE, TRUE)
ON CONFLICT (ambiente) DO UPDATE SET habilitado = TRUE, lojas_podem_conectar = TRUE;",
                new { App = app, Cs = protector.Proteger("segredo", SegredoContexto.AplicacaoClientSecret(app)) });

            await s._app.StartAsync();
            s.Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(s._app.Urls.First() + "/") };
            return s;
        }

        public void Trocar(string chave) { Http.DefaultRequestHeaders.Remove(ChaveDosAppsAttribute.Header); Http.DefaultRequestHeaders.Add(ChaveDosAppsAttribute.Header, chave); }
        public async Task<JsonNode> Get(string rota) => await Dados(await Http.GetAsync("api/apps/pagamentos/" + rota));
        public async Task<JsonNode> Post(string rota, object corpo) => await Dados(await Http.PostAsJsonAsync("api/apps/pagamentos/" + rota, corpo));

        public Task Migrar(string m) => Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", m + ".sql")));

        private async Task Com<T>(Func<T, Task> fazer) where T : notnull { using var e = _app.Services.CreateScope(); await fazer(e.ServiceProvider.GetRequiredService<T>()); }
        public Task Definir(Guid loja, bool ligada) => Com<APIBack.Payments.Apps.ILojasZippyClickService>(x => x.DefinirAsync(loja, ligada, 1));
        public async Task<IReadOnlyList<APIBack.Payments.Apps.LojaZippyClickView>> Listar()
        {
            using var e = _app.Services.CreateScope();
            return await e.ServiceProvider.GetRequiredService<APIBack.Payments.Apps.ILojasZippyClickService>().ListarAsync();
        }
        public Task Desconectar(Guid loja) => Com<APIBack.Payments.Conexao.IMercadoPagoConexaoLojaService>(x => x.DesconectarAsync(loja, 1, true));
        public async Task Conectar(Guid loja, string codigo) => Assert.Contains("mercadopago=ok", await Ligar(loja, codigo, true));
        public async Task<string> Ligar(Guid loja, string codigo, bool trocar = false)
        {
            var volta = "";
            await Com<APIBack.Payments.Conexao.IMercadoPagoConexaoLojaService>(async x => volta = await x.ConcluirAsync(codigo,
                HttpUtility.ParseQueryString(new Uri((await x.ConectarAsync(loja, 1, true, default, null, trocar)).UrlAutorizacao).Query)["state"], null));
            return volta;
        }

        public Task<HttpResponseMessage> Da(Guid loja, string rota) => Http.GetAsync($"api/apps/lojas/{loja}/pagamentos/{rota}");
        public Task<HttpResponseMessage> Para(Guid loja, string rota, object corpo) => Http.PostAsJsonAsync($"api/apps/lojas/{loja}/pagamentos/{rota}", corpo);
        public Task<APIBack.Payments.Apps.AssinaturasDaLojaDto> Assinaturas(Guid loja) => NaGestao(loja, x => x.AssinaturasDaLojaAsync());
        public Task<APIBack.Payments.Apps.AssinaturasDaLojaDto> CancelarTodas(Guid loja, int quantas) => NaGestao(loja, x => x.CancelarTodasAsync(quantas, 1));
        private async Task<APIBack.Payments.Apps.AssinaturasDaLojaDto> NaGestao(Guid loja, Func<APIBack.Payments.Apps.IAppsPagamentosService, Task<APIBack.Payments.Apps.AssinaturasDaLojaDto>> fazer)
        {
            using var e = _app.Services.CreateScope();
            e.ServiceProvider.GetRequiredService<APIBack.Payments.Apps.AppSistemaAtual>().Loja = await e.ServiceProvider.GetRequiredService<APIBack.Payments.Apps.ILojasZippyClickService>().ObterAsync(loja);
            return await fazer(e.ServiceProvider.GetRequiredService<APIBack.Payments.Apps.IAppsPagamentosService>());
        }
        public Task Desautorizar(long usuario) => Com<IEnumerable<IMercadoPagoTopicoHandler>>(async x =>
            Assert.Equal("processado", (await x.Single(h => h.Atende("mp-connect")).ProcessarAsync(new MpWebhookEvento { Ambiente = "producao", Topico = "mp-connect", Acao = "application.deauthorized", MpUserId = usuario, DataId = "1" }, CancellationToken.None)).Status));

        public static async Task<JsonNode> Dados(HttpResponseMessage r)
        {
            var t = await r.Content.ReadAsStringAsync();
            Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {t}");
            return JsonNode.Parse(t)!["data"]!;
        }

        /// <summary>O que o webhook e o conciliador fazem.</summary>
        public async Task Sincronizar(long id)
        {
            using var e = _app.Services.CreateScope();
            var cred = await e.ServiceProvider.GetRequiredService<IMercadoPagoCredencialResolver>().LojaAsync(_loja);
            await e.ServiceProvider.GetRequiredService<IPagamentoSincronizador>().SincronizarAsync(cred, id, "webhook");
        }

        public string RegraAntes { get; private set; } = "";
        public Task<string> Regra() => Scalar<string>("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'ck_pagamento_intent_conta' AND conrelid = 'pagamento_intent'::regclass");
        public async Task Execute(string sql, object? args = null) { await using var cx = await _source.OpenConnectionAsync(); await cx.ExecuteAsync(sql, args); }
        public async Task<T> Scalar<T>(string sql) { await using var cx = await _source.OpenConnectionAsync(); return (await cx.ExecuteScalarAsync<T>(sql))!; }

        public async ValueTask DisposeAsync()
        {
            Http?.Dispose();
            if (_app != null) await _app.DisposeAsync();
            await _source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base);
            await cx.OpenAsync();
            await cx.ExecuteAsync($"DROP SCHEMA {_schema} CASCADE");
        }
    }

    private sealed class MpFalso : HttpMessageHandler
    {
        private const long Dono = 555001;
        /// <summary>Conta do MP que cada codigo de autorizacao conecta; sem registro, a do dono.</summary>
        public Dictionary<string, long> Donos { get; } = new();
        private long _proximo = 9_000_000_000;
        private readonly ConcurrentDictionary<string, long> _porChave = new();
        public static readonly DateTimeOffset Hoje = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);
        public ConcurrentDictionary<string, (long Conta, JsonObject Dados)> Mensais { get; } = new();
        public JsonObject? Mensal { get; private set; }
        public bool RecusarAssinatura { get; set; }
        public int FalharCancelamentos;
        public ConcurrentDictionary<long, MpPagamento> Pagamentos { get; } = new();
        public ConcurrentQueue<(string Caminho, string? Token)> Autorizacoes { get; } = new();
        public (string Status, string Detalhe) ProximoCartao { get; set; } = ("approved", "accredited");
        public string UltimaOrder { get; private set; } = "";
        public bool RecusarDevolucao { get; set; }

        public void Mudar(long id, string status, string detalhe)
        {
            var p = Pagamentos[id];
            (p.Status, p.StatusDetail, p.DateLastUpdated) = (status, detalhe, DateTimeOffset.UtcNow);
            if (status == "approved") p.DateApproved = DateTimeOffset.UtcNow;
        }

        public void Devolver(long id)
        {
            var p = Pagamentos[id];
            p.Refunds = new() { new MpRefund { Id = Interlocked.Increment(ref _proximo), Amount = p.TransactionAmount, Status = "approved" } };
            p.TransactionAmountRefunded = p.TransactionAmount;
            Mudar(id, "refunded", "refunded");
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken ct)
        {
            var caminho = q.RequestUri!.AbsolutePath.TrimStart('/');
            var texto = q.Content == null ? null : await q.Content.ReadAsStringAsync(ct);
            Autorizacoes.Enqueue((caminho, q.Headers.Authorization?.ToString()));
            var usuario = long.TryParse(q.Headers.Authorization?.Parameter?.Split('-').Last(), out var u) ? u : Dono;
            if (caminho == "oauth/token" && (Donos.TryGetValue((string?)JsonNode.Parse(texto!)!["code"] ?? "", out var outro)
                    || long.TryParse(((string?)JsonNode.Parse(texto!)!["refresh_token"])?.Split('-').Last(), out outro)))
                return Json(new JsonObject { ["access_token"] = "TOKEN-" + outro, ["refresh_token"] = "REFRESH-" + outro, ["public_key"] = "APP_USR-publica-" + outro, ["user_id"] = outro,
                    ["live_mode"] = true, ["expires_in"] = 15552000, ["scope"] = "read write offline_access" });
            if (caminho == "oauth/token")
                return Json(new JsonObject { ["access_token"] = "TOKEN-DO-DONO", ["refresh_token"] = "REFRESH", ["public_key"] = "APP_USR-publica-do-dono", ["user_id"] = Dono,
                    ["live_mode"] = true, ["expires_in"] = 15552000, ["scope"] = "read write offline_access" });
            if (caminho == "v1/orders")
            {
                UltimaOrder = texto!;
                var corpo = JsonNode.Parse(texto!)!.AsObject();
                var pix = MpOrdersFalso.Metodo(corpo)["id"]!.GetValue<string>() == "pix";
                var id = _porChave.GetOrAdd(q.Headers.GetValues("X-Idempotency-Key").First(), _ =>
                {
                    var n = Interlocked.Increment(ref _proximo);
                    Pagamentos[n] = new MpPagamento
                    {
                        Id = n, Status = pix ? "pending" : ProximoCartao.Status, StatusDetail = pix ? "pending_waiting_transfer" : ProximoCartao.Detalhe, CollectorId = usuario,
                        TransactionAmount = MpOrdersFalso.Valor(corpo), CurrencyId = "BRL", LiveMode = true, ExternalReference = MpOrdersFalso.Referencia(corpo),
                        PaymentMethodId = pix ? "pix" : "visa", PaymentTypeId = pix ? "bank_transfer" : "credit_card", DateCreated = DateTimeOffset.UtcNow, DateLastUpdated = DateTimeOffset.UtcNow,
                        PointOfInteraction = pix ? new MpPointOfInteraction { TransactionData = new MpTransactionData { QrCode = "00020126pix" + n, QrCodeBase64 = "iVBOR" } } : null
                    };
                    return n;
                });
                return MpOrdersFalso.Resposta(Pagamentos[id]);
            }
            if (q.Method == HttpMethod.Post && caminho.EndsWith("/refund") && MpOrdersFalso.TentaPagamento(caminho.Split('/')[2], out var dev))
            {
                if (RecusarDevolucao) return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
                var p = Pagamentos[dev];
                var valor = string.IsNullOrEmpty(texto) ? p.TransactionAmount : decimal.Parse(JsonNode.Parse(texto)!["transactions"]![0]!["amount"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
                p.Refunds = (p.Refunds ?? new()).Append(new MpRefund { Id = Interlocked.Increment(ref _proximo), Amount = valor, Status = "approved" }).ToList();
                p.TransactionAmountRefunded = p.Refunds.Sum(x => x.Amount);
                p.DateLastUpdated = DateTimeOffset.UtcNow;
                return MpOrdersFalso.Resposta(p);
            }
            if (caminho.StartsWith("v1/orders/") && MpOrdersFalso.TentaPagamento(caminho.Split('/')[2], out var pid) && Pagamentos.TryGetValue(pid, out var pag))
                return MpOrdersFalso.Resposta(pag);
            if (caminho == "preapproval")
            {
                if (RecusarAssinatura) return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
                // Mesma chave na mesma conta = a mesma assinatura, como o MP faz.
                return Json(Mensal = Mensais.GetOrAdd("assin" + usuario + "-" + q.Headers.GetValues("X-Idempotency-Key").First(), id =>
                {
                    var m = JsonNode.Parse(texto!)!.AsObject();
                    m["id"] = id;
                    m["next_payment_date"] = Hoje.AddDays((int?)m["auto_recurring"]!["free_trial"]?["frequency"] ?? 30).ToString("O");
                    return (usuario, m);
                }).Dados);
            }
            // Cada conta so enxerga as suas.
            if (caminho == "preapproval/search")
            {
                var referencia = HttpUtility.ParseQueryString(q.RequestUri.Query)["external_reference"];
                return Json(new JsonObject { ["results"] = new JsonArray(Mensais.Values.Where(m => m.Conta == usuario && (string?)m.Dados["external_reference"] == referencia).Select(m => m.Dados.DeepClone()).ToArray()) });
            }
            if (caminho.StartsWith("preapproval/") && Mensais.TryGetValue(caminho.Split('/')[1], out var achada) && achada.Conta == usuario)
            {
                if (q.Method == HttpMethod.Put && Interlocked.Decrement(ref FalharCancelamentos) >= 0) return new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("{}") };
                if (q.Method == HttpMethod.Put) achada.Dados["status"] = "cancelled";
                return Json(achada.Dados);
            }
            if (caminho == "authorized_payments/search" && Mensais.GetValueOrDefault(HttpUtility.ParseQueryString(q.RequestUri.Query)["preapproval_id"]!).Dados?["auto_recurring"]?["free_trial"] != null)
                return Json(new JsonObject { ["results"] = new JsonArray() });
            if (caminho == "authorized_payments/search")
                return Json(JsonNode.Parse("{\"results\":[{\"id\":1,\"preapproval_id\":\"assin1\",\"status\":\"processed\",\"transaction_amount\":9.9,\"currency_id\":\"BRL\",\"debit_date\":\"2026-12-23T10:00:00.000-04:00\",\"payment\":{\"id\":777,\"status\":\"approved\",\"status_detail\":\"accredited\"}},{\"id\":2,\"status\":\"scheduled\",\"transaction_amount\":9.9}]}")!);
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
        }

        private static HttpResponseMessage Json(JsonNode n) => new(HttpStatusCode.OK) { Content = new StringContent(n.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}
