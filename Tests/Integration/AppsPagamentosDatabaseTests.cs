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
            foreach (var t in feature.Controllers.Where(c => c.AsType() != typeof(AppsPagamentosController) && c.AsType() != typeof(MercadoPagoCallbackController)).ToList())
                feature.Controllers.Remove(t);
        }
    }

    private sealed class Servidor : IAsyncDisposable
    {
        public HttpClient Http { get; private set; } = null!;
        public MpFalso Mp { get; } = new();
        private readonly Guid _loja = Guid.NewGuid(), _outra = Guid.NewGuid();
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
INSERT INTO estabelecimentos VALUES (@L, 'Mensagens'), (@O, 'Outro');", new { L = s._loja, O = s._outra });
            foreach (var m in new[] { "20261031_01_mercadopago_nucleo", "20261101_20_pagamentos_gestao_oauth", "20261102_60_mercadopago_orders", "20261104_10_pagamentos_multigateway", "chat e comercial", "20261129_01_infinitepay_checkout",
                         "20261129_07_cobranca_chat_link", "20261202_01_infinitepay_conta_zippy", "",
                         "20270108_01_pagamentos_apps", "20270108_01_pagamentos_apps", "20270108_02_pagamentos_apps_verify" })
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

        private static async Task<JsonNode> Dados(HttpResponseMessage r)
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
        private long _proximo = 9_000_000_000;
        private readonly ConcurrentDictionary<string, long> _porChave = new();
        private JsonObject? _mensal;
        public JsonObject? Mensal => _mensal;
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
                        Id = n, Status = pix ? "pending" : ProximoCartao.Status, StatusDetail = pix ? "pending_waiting_transfer" : ProximoCartao.Detalhe, CollectorId = Dono,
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
                _mensal = JsonNode.Parse(texto!)!.AsObject();
                _mensal["id"] = "assin1";
                return Json(_mensal);
            }
            if (caminho == "preapproval/search") return Json(new JsonObject { ["results"] = new JsonArray(_mensal!.DeepClone()) });
            if (caminho == "preapproval/assin1")
            {
                if (q.Method == HttpMethod.Put) _mensal!["status"] = "cancelled";
                return Json(_mensal!);
            }
            if (caminho == "authorized_payments/search")
                return Json(JsonNode.Parse("{\"results\":[{\"id\":1,\"preapproval_id\":\"assin1\",\"status\":\"processed\",\"transaction_amount\":9.9,\"currency_id\":\"BRL\",\"debit_date\":\"2026-12-23T10:00:00.000-04:00\",\"payment\":{\"id\":777,\"status\":\"approved\",\"status_detail\":\"accredited\"}},{\"id\":2,\"status\":\"scheduled\",\"transaction_amount\":9.9}]}")!);
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
        }

        private static HttpResponseMessage Json(JsonNode n) => new(HttpStatusCode.OK) { Content = new StringContent(n.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}
