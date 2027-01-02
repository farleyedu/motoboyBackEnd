using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Services;
using APIBack.ComprasZippy;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using APIBack.Repository;
using APIBack.Repository.Interface;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Npgsql;

namespace APIBack.Tests.Integration;

public sealed partial class ComprasZippyDatabaseTests
{
    private const string Tabelas = @"
CREATE TYPE modulo_enum AS ENUM ('GERAL','CARDAPIO','CARDAPIOWEB','PEDIDOS','CLIENTES','IMPRESSAO','IFOOD','WHATSAPP','MAPA','DELIVERY','REMUNERACAO','INTELIGENCIA','FINANCEIRO','MESAS');
CREATE TYPE tipo_unidade_enum AS ENUM ('matriz', 'filial');
CREATE TYPE crm_oportunidade_status AS ENUM ('ativo', 'perdido', 'fechado');
CREATE TYPE crm_kanban_col AS ENUM ('conversa', 'reuniao', 'proposta', 'quase', 'aguardando');
CREATE TYPE crm_tipo_servico AS ENUM ('saas', 'marketing', 'ambos');
CREATE TYPE crm_contrato_status AS ENUM ('implantacao', 'ativo', 'cancelado');
CREATE TABLE tipo_estabelecimento (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), slug text, nome text, ativo boolean DEFAULT TRUE);
INSERT INTO tipo_estabelecimento (slug, nome) VALUES ('restaurante', 'Restaurante');
CREATE TABLE empresas (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), nome_fantasia text, razao_social text, cnpj text, telefone text, email text, timezone_iana text);
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), id_empresa uuid, tipo_unidade tipo_unidade_enum, nome_fantasia text, whatsapp_e164 text, email text,
  ativo boolean DEFAULT TRUE, aceita_pedidos boolean, timezone_iana text, raio_entrega_km numeric, pedido_minimo numeric, taxa_entrega_fixa numeric, taxa_entrega_por_km numeric,
  tempo_preparo_min int, modulos_ativos modulo_enum[] NOT NULL DEFAULT '{}', id_tipo_estabelecimento uuid, slug text UNIQUE, status text, telefone text, cnpj_loja text,
  situacao_comercial text NOT NULL DEFAULT 'implantacao', plano_comercial text, motoboys_base int NOT NULL DEFAULT 0, operacao_iniciada_em timestamptz, teste_termina_em timestamptz,
  bloqueado_em timestamptz, bloqueado_por int, bloqueado_motivo text, data_atualizacao timestamptz, data_criacao timestamptz DEFAULT NOW(), url_logo text,
  inscricao_estadual text, inscricao_municipal text, logradouro text, numero text, complemento text, bairro text, cidade text, uf text, cep text, latitude numeric, longitude numeric);
CREATE TABLE usuario (id serial PRIMARY KEY, nome text, email text, telefone_e164 text UNIQUE, senha text NOT NULL, senha_pendente boolean NOT NULL DEFAULT FALSE,
  is_super_admin boolean, ultimo_estabelecimento_acessado uuid, provider text, created_at timestamptz, updated_at timestamptz, deleted_at timestamptz);
CREATE TABLE usuario_empresas (id uuid PRIMARY KEY, id_usuario int, id_empresa uuid, tipo_acesso text, status text, convidado_por int, aprovado_por int, data_convite timestamptz,
  data_aprovacao timestamptz, ativo boolean, created_at timestamptz, updated_at timestamptz, UNIQUE (id_usuario, id_empresa));
CREATE TABLE usuario_estabelecimentos (id uuid PRIMARY KEY, id_usuario int, id_estabelecimento uuid, tipo_acesso text, status text, convidado_por int, aprovado_por int,
  data_convite timestamptz, data_aprovacao timestamptz, permissoes_customizadas jsonb, ativo boolean, created_at timestamptz, updated_at timestamptz, UNIQUE (id_usuario, id_estabelecimento));
CREATE TABLE usuario_refresh_tokens (id_usuario int, created_at timestamptz, revoked_at timestamptz, reason_revoked text);
CREATE TABLE usuario_convites (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), id_usuario int NOT NULL, tipo text NOT NULL, token_hash text NOT NULL UNIQUE, expira_em timestamptz NOT NULL,
  usado_em timestamptz, criado_por int, criado_em timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE crm_oportunidade (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), nome_empresa text, nome_contato text, telefone text, email text, cnpj text, tipo crm_tipo_servico, responsavel text,
  responsavel_usuario_id int, coluna crm_kanban_col, status crm_oportunidade_status, substatus text, proxima_acao text, estimativa_json jsonb, proposta_json jsonb,
  proposta_enviada_em timestamptz, reserva_reuniao_id uuid, reuniao_local text, reserva_resposta_id uuid, reserva_pagamento_id uuid, dt_resposta_prevista timestamptz,
  dt_pagamento_prevista timestamptz, prox_acao_data timestamptz, valor_mensal_est numeric, valor_impl_est numeric, id_empresa uuid, origem text, decisor text, whatsapp_e164 text,
  created_at timestamptz DEFAULT NOW(), updated_at timestamptz DEFAULT NOW(), deleted_at timestamptz, closed_at timestamptz);
CREATE TABLE crm_oportunidade_historico (id bigserial PRIMARY KEY, id_oportunidade uuid, id_usuario int NOT NULL, acao text, detalhe text);
CREATE TABLE crm_contrato (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), id_oportunidade uuid, empresa_id uuid, estabelecimento_id uuid, tipo crm_tipo_servico, status crm_contrato_status,
  responsavel_usuario_id int, mensalidade_saas numeric DEFAULT 0, mensalidade_marketing numeric, marketing_valor_fixo numeric, implantacao_valor numeric, implantacao_paga boolean,
  dia_vencimento int, dt_inicio_cobranca date, observacoes text, created_at timestamptz DEFAULT NOW());
CREATE TABLE crm_contrato_historico (id bigserial PRIMARY KEY, contrato_id uuid, usuario_id int, acao text, detalhe text);
CREATE TABLE acompanhamento (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), oportunidade_id uuid UNIQUE, estabelecimento_id uuid UNIQUE, fase text NOT NULL);
CREATE TABLE pedido (id serial PRIMARY KEY, id_estabelecimento uuid, status_pedido int);
CREATE TABLE gestao_acao_log (id bigserial PRIMARY KEY, usuario_id int, estabelecimento_id uuid, acao text NOT NULL, detalhe text, criado_em timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE conversas (id uuid PRIMARY KEY);
CREATE TABLE clientes (id uuid PRIMARY KEY);
CREATE TABLE cardapio_pedido_publico (id uuid PRIMARY KEY, id_estabelecimento uuid, status_pagamento text, updated_at timestamptz);
CREATE TABLE cardapio_web_config (id_estabelecimento uuid PRIMARY KEY, nome_publico text);
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
CREATE TABLE estabelecimento_situacao_log (id bigserial PRIMARY KEY, estabelecimento_id uuid, acao text, situacao_antes text, situacao_depois text, motivo text,
  usuario_id int, detalhes jsonb, criado_em timestamptz DEFAULT NOW());
CREATE TABLE pacotes_comerciais (chave text PRIMARY KEY, nome text, modulos_ativos modulo_enum[], motoboys_base int, preco numeric(10,2), preco_anual numeric(10,2),
  cor text, icone text, frase text, arquivado boolean DEFAULT FALSE, ordem int DEFAULT 1, atualizado_em timestamptz, atualizado_por int, pacotes_motoboy_base int);
CREATE TABLE produtos_avulsos (id bigserial PRIMARY KEY, nome text, preco numeric(10,2), modulos_ativos modulo_enum[] DEFAULT '{}', motoboys int DEFAULT 0,
  cor text, arquivado boolean DEFAULT FALSE, atualizado_em timestamptz);
CREATE TABLE motoboy_pacotes (id bigserial PRIMARY KEY, estabelecimento_id uuid, quantidade int, periodicidade text,
  inicio_utc timestamptz, fim_utc timestamptz, lancado_por int, lancado_em timestamptz DEFAULT NOW(), cancelado_em timestamptz, cancelado_por int);
INSERT INTO pacotes_comerciais VALUES ('partida','Partida','{GERAL,PEDIDOS}',0,149,1490,null,null,null,false,1), ('rota','Rota','{GERAL,PEDIDOS,MAPA}',0,249,2490,null,null,null,false,2),
  ('turbo','Turbo','{GERAL,PEDIDOS,MAPA,DELIVERY}',3,349,3490,null,null,null,false,3);
INSERT INTO usuario (nome, email, senha, is_super_admin) VALUES ('Zippy', 'zippy@exemplo.com', 'x', TRUE);";

    private static readonly string[] Migracoes =
    {
        "20261031_01_mercadopago_nucleo.sql", "20261102_60_mercadopago_orders.sql", "20261101_40_assinaturas.sql", "20261104_10_pagamentos_multigateway.sql",
        "20261210_01_assinatura_regras.sql", "20261213_01_modulos_da_gestao.sql", "20261215_01_modulos_do_teste.sql", "20261216_01_fases_e_funcoes.sql",
        "20261028_03_chamados.sql", "20261028_04_chamado_anexos.sql", "20261217_01_liberacoes.sql", "20261217_03_cobranca_no_chat.sql",
        "20261219_01_plano_teste_padrao.sql", "20261223_01_ficha_da_loja.sql", "20270201_01_compras_zippy.sql", "20270204_01_chave_das_vendas.sql"
    };

    private static string Sql(params string[] caminho) => File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory, "Migrations", "Delivery" }.Concat(caminho).ToArray()));

    private sealed class Banco : IAsyncDisposable
    {
        public MpDaCompra Mp { get; } = new();
        public ComprasZippyOptions Opcoes { get; } = new();
        public string Conexao { get; private set; } = "";
        private ServiceProvider _sp = null!;
        private NpgsqlDataSource _source = null!;
        private readonly string _schema = "compra_" + Guid.NewGuid().ToString("N");
        private string _base = "";

        public T Get<T>() where T : notnull => _sp.CreateScope().ServiceProvider.GetRequiredService<T>();
        public ICompraZippyService Compras => Get<ICompraZippyService>();

        public static async Task<Banco> Criar()
        {
            APIBack.Infrastructure.DapperConfiguration.Configure();
            var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
            if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
            var db = new Banco { _base = options.ConnectionString };
            await using (var cx = new NpgsqlConnection(db._base)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {db._schema}"); }
            options.SearchPath = db._schema;
            db.Conexao = options.ConnectionString;
            // Os tipos do banco nascem antes da fonte de conexões, que os lê uma vez só.
            await using (var cx = new NpgsqlConnection(options.ConnectionString))
            {
                await cx.OpenAsync();
                await cx.ExecuteAsync(Tabelas);
                foreach (var m in Migracoes) await cx.ExecuteAsync(Sql(m));
            }
            db._source = NpgsqlDataSource.Create(options.ConnectionString);

            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Payments:ChaveMestra"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["Payments:MercadoPago:Ambiente"] = "sandbox",
                ["Payments:MercadoPago:NotificationUrl"] = "https://api.teste/api/webhooks/mercadopago",
                ["Payments:MercadoPago:PainelUrl"] = "https://painel.teste",
                ["ConnectionStrings:DefaultConnection"] = options.ConnectionString
            }).Build();
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
            services.AddMemoryCache();
            services.AddSingleton<IConfiguration>(config);
            services.AddSingleton(db._source);
            services.AddPagamentosMercadoPago(config);
            services.AddAssinaturasZippy();
            services.AddScoped<ICrmRepository>(_ => new CrmRepository(db._source));
            services.AddScoped<IAcessoService, AcessoService>();
            services.AddSingleton(Mock.Of<ICanalRepository>());
            services.AddSingleton(new WhatsAppSender(Mock.Of<IHttpClientFactory>(), Mock.Of<IWhatsAppTokenProvider>(), Mock.Of<ICanalRepository>(), Mock.Of<ITokenProtector>(),
                Mock.Of<IMessageService>(), config, Microsoft.Extensions.Logging.Abstractions.NullLogger<WhatsAppSender>.Instance, Mock.Of<ISimulatedCustomerGuard>()));
            services.AddComprasZippy(config);
            services.AddSingleton(Microsoft.Extensions.Options.Options.Create(db.Opcoes));
            services.AddHttpClient(MercadoPagoClient.NomeHttpClient).ConfigurePrimaryHttpMessageHandler(() => db.Mp);
            db._sp = services.BuildServiceProvider();

            var conta = Guid.NewGuid();
            await db.Execute("INSERT INTO mp_conta_zippy (id, ambiente, mp_user_id, mp_user_id_mascarado, access_token_cifrado, public_key) VALUES (@C, 'sandbox', @U, '**7001', @T, 'TEST-pk-zippy')",
                new { C = conta, U = MpDaCompra.Conta, T = db._sp.GetRequiredService<IPagamentoSegredoProtector>().Proteger("TOKEN-ZIPPY", SegredoContexto.ZippyAccessToken(conta)) });
            return db;
        }

        public NpgsqlDataSource Fonte => _source;
        /// <summary>A venda vale quando o pagamento está pronto: sem Public Key (nem a da aplicação), fica desligada.</summary>
        public Task Chave(bool ligado) => Execute("UPDATE mp_conta_zippy SET public_key = @Pk", new { Pk = ligado ? "TEST-pk-zippy" : null });
        public async Task Execute(string sql, object? args = null) { await using var cx = await _source.OpenConnectionAsync(); await cx.ExecuteAsync(sql, args); }
        public async Task<T> Um<T>(string sql, object? args = null) { await using var cx = await _source.OpenConnectionAsync(); return (await cx.ExecuteScalarAsync<T>(sql, args))!; }
        public async Task<List<T>> Lista<T>(string sql, object? args = null) { await using var cx = await _source.OpenConnectionAsync(); return (await cx.QueryAsync<T>(sql, args)).ToList(); }
        public ValueTask<NpgsqlConnection> Abrir() => _source.OpenConnectionAsync();

        /// <summary>Passam-se N dias: em vez de adiantar o relógio, todas as datas gravadas voltam N dias.</summary>
        public async Task Passar(int dias)
        {
            await using var cx = await _source.OpenConnectionAsync();
            // A auditoria só aceita inclusão: para voltar as datas dela, as travas do banco ficam de fora nesta conexão.
            await cx.ExecuteAsync("SET session_replication_role = replica");
            var colunas = (await cx.QueryAsync<(string T, string C, string Tipo)>(@"
SELECT c.table_name, c.column_name, c.data_type FROM information_schema.columns c JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name
 WHERE c.table_schema = @S AND t.table_type = 'BASE TABLE' AND c.is_generated = 'NEVER' AND c.data_type IN ('timestamp with time zone', 'date')", new { S = _schema })).ToList();
            foreach (var g in colunas.GroupBy(c => c.T))
                await cx.ExecuteAsync($"UPDATE {g.Key} SET " + string.Join(", ", g.Select(c => c.Tipo == "date" ? $"{c.C} = {c.C} - {dias}" : $"{c.C} = {c.C} - INTERVAL '{dias} days'")));
            // A chave do aviso diário traz o dia escrito: o de ontem não pode valer como o de hoje.
            await cx.ExecuteAsync("UPDATE compra_zippy_mensagem SET referencia = 'antes:' || id || ':' || referencia WHERE tipo = 'teste_acabando' AND referencia NOT LIKE 'antes:%'");
            await cx.ExecuteAsync("SET session_replication_role = DEFAULT");
            ((MemoryCache)_sp.GetRequiredService<IMemoryCache>()).Clear();
        }

        /// <summary>Uma volta dos dois programas de fundo, agora (de madrugada, às 9h: antes disso os avisos não saem).</summary>
        public async Task Volta()
        {
var nove = FusoComercial.InicioDoDia(FusoComercial.Data(DateTimeOffset.UtcNow)).AddHours(9);
            var agora = DateTimeOffset.UtcNow > nove ? DateTimeOffset.UtcNow : nove;
            await ActivatorUtilities.CreateInstance<AssinaturaWorker>(_sp).RodarAsync(agora, CancellationToken.None);
            await Get<CompraConferencia>().RodarAsync(agora, CancellationToken.None);
        }

        public async Task Dias(int dias) { for (var i = 0; i < dias; i++) { await Passar(1); await Volta(); } }

        /// <summary>O aviso do Mercado Pago sobre a cobrança automática.</summary>
        public async Task Debito(bool aprovado, long? id = null, int tentativa = 0)
        {
            var pre = Mp.Preapprovals.Values.Last(p => p["status"]!.GetValue<string>() == "authorized");
            var ap = Mp.Debitar(pre["id"]!.GetValue<string>(), aprovado, id, tentativa);
            await Get<AssinaturaWebhookHandler>().AplicarCobrancaRecorrenteAsync(await Get<IMercadoPagoCredencialResolver>().RecebedorZippyAsync(null), ap, "webhook", default);
        }

        public async Task PagarPix()
        {
            var id = Mp.Pagamentos.Values.Where(p => p.Status == "pending").Max(p => p.Id);
            Mp.Aprovar(id);
            await Get<IPagamentoSincronizador>().SincronizarAsync(await Get<IMercadoPagoCredencialResolver>().RecebedorZippyAsync(null), id, "webhook");
        }

        public async Task ComecarAOperar(Guid loja)
        {
            await using var cx = await _source.OpenConnectionAsync();
            await using var tx = await cx.BeginTransactionAsync();
            await SituacaoComercialService.AplicarNaTransacaoAsync(cx, tx, loja, new AcaoSituacaoRequest("iniciar_operacao", null, null, null), 1, "loja",
                SituacaoComercialService.AcoesInternas.Nenhuma, default);
            await tx.CommitAsync();
        }

        public Task<string> SituacaoLoja(Guid loja) => Um<string>("SELECT situacao_comercial FROM estabelecimentos WHERE id = @loja", new { loja });

        public async ValueTask DisposeAsync()
        {
            await _sp.DisposeAsync();
            await _source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base); await cx.OpenAsync(); await cx.ExecuteAsync($"DROP SCHEMA {_schema} CASCADE");
        }
    }

    private enum Cartao { Aprovado, Recusado, EmAnalise, PerdeResposta, SemResposta }

    /// <summary>Mercado Pago falso: cartão automático, Pix, devolução e quedas no meio do caminho.</summary>
    private sealed class MpDaCompra : HttpMessageHandler
    {
        public const long Conta = 777001;
        private long _proximo = 8_100_000_000;
        private int _pre;
        private readonly ConcurrentDictionary<string, long> _porChave = new();
        public Cartao Modo { get; set; } = Cartao.Aprovado;
        public bool BuscaFora { get; set; }
        public bool PerdeDevolucao { get; set; }
        public int Criados;
        public int Devolucoes;
        public ConcurrentDictionary<long, MpPagamento> Pagamentos { get; } = new();
        public List<JsonObject> Cobrancas { get; } = new();
        public SortedList<string, JsonObject> Preapprovals { get; } = new(StringComparer.Ordinal);

        public void Aprovar(long id)
        {
            var p = Pagamentos[id];
            (p.Status, p.StatusDetail) = ("approved", "accredited");
            p.DateApproved = p.DateLastUpdated = DateTimeOffset.UtcNow.AddSeconds(1);
        }

        public MpAuthorizedPayment Debitar(string pre, bool aprovado, long? id, int tentativa)
        {
            var valor = Preapprovals[pre]["auto_recurring"]!["transaction_amount"]!.GetValue<decimal>();
            var pagamento = Interlocked.Increment(ref _proximo);
            Pagamentos[pagamento] = new MpPagamento { Id = pagamento, Status = aprovado ? "approved" : "rejected", CollectorId = Conta, TransactionAmount = valor, CurrencyId = "BRL",
                DateCreated = DateTimeOffset.UtcNow, Card = new MpCard { LastFourDigits = "4242" } };
            var ap = new MpAuthorizedPayment { Id = id ?? pagamento + 500_000, PreapprovalId = pre, Status = aprovado ? "processed" : "recycling", TransactionAmount = valor, CurrencyId = "BRL",
                DebitDate = DateTimeOffset.UtcNow, RetryAttempt = tentativa, Payment = new MpAuthorizedPaymentPagamento { Id = pagamento, Status = aprovado ? "approved" : "rejected" } };
            lock (Cobrancas) Cobrancas.Add(JsonSerializer.SerializeToNode(ap)!.AsObject());
            return ap;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var caminho = request.RequestUri!.AbsolutePath.TrimStart('/');
            var busca = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var partes = caminho.Split('/');
            var texto = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            var corpo = string.IsNullOrWhiteSpace(texto) ? null : JsonNode.Parse(texto) as JsonObject;
            var chave = request.Headers.TryGetValues("X-Idempotency-Key", out var v) ? v.First() : null;
            var post = request.Method == HttpMethod.Post;
            await Task.Yield();

            if (caminho.StartsWith("v1/card_tokens/", StringComparison.Ordinal)) return Json(new { last_four_digits = "4242" });
            if (caminho == "preapproval/search")
            {
                if (BuscaFora) throw new HttpRequestException("sem resposta");
                lock (Preapprovals) return Json(new { results = Preapprovals.Values.Where(p => p["external_reference"]!.GetValue<string>() == busca["external_reference"]).ToList() });
            }
            if (caminho == "authorized_payments/search")
                lock (Cobrancas) return Json(new { results = Cobrancas.Where(c => c["preapproval_id"]!.GetValue<string>() == busca["preapproval_id"]).ToList() });
            if (post && caminho == "preapproval")
            {
                if (Modo == Cartao.SemResposta) throw new HttpRequestException("sem resposta");
                if (Modo == Cartao.Recusado) return Erro(HttpStatusCode.BadRequest, "cc_rejected");
                Interlocked.Increment(ref Criados);
                var id = $"pre{Interlocked.Increment(ref _pre):000}";
                var criado = JsonNode.Parse(corpo!.ToJsonString())!.AsObject();
                criado["id"] = id;
                criado["status"] = Modo == Cartao.EmAnalise ? "pending" : "authorized";
                criado["date_created"] = DateTimeOffset.UtcNow.ToString("O");
                lock (Preapprovals) Preapprovals[id] = criado;
                if (Modo == Cartao.PerdeResposta) throw new HttpRequestException("caiu depois de criar");
                return Json(criado);
            }
            if (partes.Length == 2 && partes[0] == "preapproval" && Preapprovals.TryGetValue(partes[1], out var pre))
            {
                if (request.Method == HttpMethod.Put && corpo!["status"] != null) pre["status"] = corpo["status"]!.GetValue<string>();
                if (request.Method == HttpMethod.Put && corpo!["auto_recurring"] is JsonObject valor) pre["auto_recurring"]!["transaction_amount"] = valor["transaction_amount"]!.GetValue<decimal>();
                return Json(pre);
            }
            if (post && caminho == "v1/orders")
            {
                var id = _porChave.GetOrAdd(chave!, _ =>
                {
                    var novo = Interlocked.Increment(ref _proximo);
                    Pagamentos[novo] = new MpPagamento
                    {
                        Id = novo, Status = "pending", StatusDetail = "pending_waiting_transfer", CollectorId = Conta, TransactionAmount = MpOrdersFalso.Valor(corpo!), CurrencyId = "BRL",
                        ExternalReference = MpOrdersFalso.Referencia(corpo!), PaymentMethodId = "pix", PaymentTypeId = "bank_transfer", DateCreated = DateTimeOffset.UtcNow,
                        DateLastUpdated = DateTimeOffset.UtcNow, PointOfInteraction = new MpPointOfInteraction { TransactionData = new MpTransactionData { QrCode = "00020126pix" + novo, QrCodeBase64 = "iVBOR" } }
                    };
                    return novo;
                });
                return MpOrdersFalso.Resposta(Pagamentos[id]);
            }
            if (partes.Length >= 3 && partes[1] == "orders" && MpOrdersFalso.TentaPagamento(partes[2], out var oid) && Pagamentos.TryGetValue(oid, out var pag))
            {
                if (post && partes[^1] == "cancel") { (pag.Status, pag.StatusDetail, pag.DateLastUpdated) = ("cancelled", "by_collector", DateTimeOffset.UtcNow); }
                if (post && partes[^1] == "refund") Devolver(pag);
                return MpOrdersFalso.Resposta(pag);
            }
            if (partes.Length >= 3 && partes[1] == "payments" && long.TryParse(partes[2], out var pid) && Pagamentos.TryGetValue(pid, out pag))
            {
                if (!post) return Json(pag);
                Devolver(pag);
                if (PerdeDevolucao) { PerdeDevolucao = false; throw new HttpRequestException("caiu depois de devolver"); }
                return Json(pag.Refunds![0]);
            }
            return Erro(HttpStatusCode.NotFound, "not_found");
        }

        private void Devolver(MpPagamento p)
        {
            Interlocked.Increment(ref Devolucoes);
            (p.Status, p.StatusDetail, p.DateLastUpdated) = ("refunded", "refunded", DateTimeOffset.UtcNow.AddSeconds(2));
            p.Refunds = new List<MpRefund> { new() { Id = p.Id + 1, Amount = p.TransactionAmount, Status = "approved", DateCreated = DateTimeOffset.UtcNow } };
        }

        private static HttpResponseMessage Json(object o) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json") };
        private static HttpResponseMessage Erro(HttpStatusCode s, string e) => new(s) { Content = new StringContent($"{{\"error\":\"{e}\"}}", Encoding.UTF8, "application/json") };
    }
}
