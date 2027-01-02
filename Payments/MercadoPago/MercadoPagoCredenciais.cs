using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.Payments.MercadoPago
{
    /// <summary>De quem e a credencial. Aplicacao so faz OAuth; RecebedorZippy e Loja recebem pagamentos.</summary>
    public enum ContextoCredencial
    {
        Aplicacao,
        RecebedorZippy,
        Loja
    }

    /// <summary>Credencial da APLICACAO MP da Zippy. Nao serve para criar ou consultar pagamentos (o cliente nem aceita este tipo).</summary>
    public sealed class CredencialAplicacao
    {
        public string Ambiente { get; init; } = Ambientes.Sandbox;
        public string ClientId { get; init; } = string.Empty;
        internal string ClientSecret { get; init; } = string.Empty;
        public string? PublicKey { get; init; }
        internal string? WebhookSecret { get; init; }
        public string? RedirectUri { get; init; }

        public bool TemWebhookSecret => !string.IsNullOrEmpty(WebhookSecret);

        public override string ToString() => $"CredencialAplicacao({Ambiente}, client={ClientId})";
    }

    /// <summary>Credencial de uma conta que RECEBE: a da Zippy ou a de uma loja. O token so e lido pelo cliente HTTP.</summary>
    public sealed class CredencialRecebedora
    {
        public ContextoCredencial Contexto { get; init; }
        public string Ambiente { get; init; } = Ambientes.Sandbox;
        public Guid? IdEstabelecimento { get; init; }
        public Guid? IdContaLoja { get; init; }
        public Guid? IdContaZippy { get; init; }
        /// <summary>user_id da conta no MP = collector_id esperado nos pagamentos dela.</summary>
        public long MpUserId { get; init; }
        public string? PublicKey { get; init; }
        internal string AccessToken { get; init; } = string.Empty;

        public override string ToString() => $"CredencialRecebedora({Contexto}, {Ambiente}, mp={MascararId(MpUserId)})";

        public static string MascararId(long id)
        {
            var texto = id.ToString();
            return texto.Length <= 4 ? "****" : new string('*', texto.Length - 4) + texto[^4..];
        }
    }

    /// <summary>Origem do pagamento -> qual conta recebe. Unica fonte da regra (o banco repete no ck_pagamento_intent_conta).</summary>
    public static class CredencialRegras
    {
        public static ContextoCredencial ContextoDaOrigem(string origem) => origem switch
        {
            OrigensPagamento.Cardapio or OrigensPagamento.Chat or OrigensPagamento.Apps => ContextoCredencial.Loja,
            OrigensPagamento.Assinatura or OrigensPagamento.CompraExtra => ContextoCredencial.RecebedorZippy,
            _ => throw PagamentoException.Invalida($"Origem de pagamento desconhecida: {origem}.", "origem")
        };

        public static string ContaTipo(ContextoCredencial contexto) => contexto switch
        {
            ContextoCredencial.Loja => "loja",
            ContextoCredencial.RecebedorZippy => "zippy",
            _ => throw new PagamentoException(PagamentoCodigos.CredencialIncompativel, 500, "A aplicação MP não recebe pagamentos.")
        };

        /// <summary>Barra o uso do token errado: origem x contexto e, para loja, a loja e a conta exatas da intencao.</summary>
        public static void Exigir(CredencialRecebedora credencial, string origem, Guid idEstabelecimento, Guid? idContaLoja = null, Guid? idContaZippy = null)
        {
            var esperado = ContextoDaOrigem(origem);
            var ok = credencial.Contexto == esperado && esperado switch
            {
                ContextoCredencial.Loja => credencial.IdEstabelecimento == idEstabelecimento &&
                                          (idContaLoja == null || credencial.IdContaLoja == idContaLoja),
                ContextoCredencial.RecebedorZippy => idContaZippy == null || credencial.IdContaZippy == idContaZippy,
                _ => false
            };
            if (!ok)
                throw new PagamentoException(PagamentoCodigos.CredencialIncompativel, 500, "Credencial de pagamento incompatível com a operação.");
        }
    }

    public interface IMercadoPagoCredencialResolver
    {
        string AmbienteAtivo { get; }
        Task<CredencialAplicacao> AplicacaoAsync(string? ambiente = null, CancellationToken ct = default);
        Task<CredencialRecebedora> RecebedorZippyAsync(string? ambiente = null, CancellationToken ct = default);
        /// <summary>Conta ativa da loja no ambiente (renova o token se estiver para vencer).</summary>
        Task<CredencialRecebedora> LojaAsync(Guid idEstabelecimento, string? ambiente = null, CancellationToken ct = default);
        /// <summary>Exatamente a conta gravada na intencao (mesmo que a loja tenha conectado outra depois).</summary>
        Task<CredencialRecebedora> ParaIntentAsync(PagamentoIntent intent, CancellationToken ct = default);
        /// <summary>Exatamente esta conta da loja, mesmo que ela ja tenha conectado outra. So para consultar, devolver e cancelar o que nasceu nela.</summary>
        Task<CredencialRecebedora> ContaDaVendaAsync(Guid idEstabelecimento, Guid idContaLoja, CancellationToken ct = default);
        /// <summary>Conta recebedora dona do user_id do MP (webhook sem pagamento local). Null quando nao e nossa.</summary>
        Task<CredencialRecebedora?> PorMpUserIdAsync(string ambiente, long mpUserId, CancellationToken ct = default);
    }

    public sealed class MercadoPagoCredencialResolver : IMercadoPagoCredencialResolver
    {
        private static readonly TimeSpan MargemRenovacao = TimeSpan.FromDays(7);
        private readonly NpgsqlDataSource _db;
        private readonly IPagamentoSegredoProtector _protector;
        private readonly MercadoPagoOptions _options;
        private readonly IMercadoPagoAmbienteAtivo _ambiente;
        private readonly IServiceProvider _services;
        private readonly ILogger<MercadoPagoCredencialResolver> _logger;

        public MercadoPagoCredencialResolver(NpgsqlDataSource db, IPagamentoSegredoProtector protector, IOptions<MercadoPagoOptions> options,
            IMercadoPagoAmbienteAtivo ambiente, IServiceProvider services, ILogger<MercadoPagoCredencialResolver> logger)
        {
            _db = db;
            _protector = protector;
            _options = options.Value;
            _ambiente = ambiente;
            _services = services;
            _logger = logger;
        }

        public string AmbienteAtivo => _ambiente.Atual;

        public async Task<CredencialAplicacao> AplicacaoAsync(string? ambiente = null, CancellationToken ct = default)
        {
            var amb = ambiente ?? AmbienteAtivo;
            await using var cx = await _db.OpenConnectionAsync(ct);
            var linha = await cx.QueryFirstOrDefaultAsync<LinhaAplicacao>(new CommandDefinition(@"
SELECT id, client_id, client_secret_cifrado, public_key, webhook_secret_cifrado, redirect_uri
  FROM mp_aplicacao WHERE ambiente = @Amb AND ativo", new { Amb = amb }, cancellationToken: ct));
            if (linha != null)
            {
                var secret = _protector.Revelar(linha.ClientSecretCifrado, SegredoContexto.AplicacaoClientSecret(linha.Id))
                    ?? throw PagamentoException.NaoConfigurado("Segredo da aplicação Mercado Pago não abre com a chave mestra atual.");
                return new CredencialAplicacao
                {
                    Ambiente = amb, ClientId = linha.ClientId, ClientSecret = secret, PublicKey = linha.PublicKey, RedirectUri = linha.RedirectUri,
                    WebhookSecret = _protector.Revelar(linha.WebhookSecretCifrado, SegredoContexto.AplicacaoWebhookSecret(linha.Id))
                };
            }

            // Sem linha no banco: bootstrap da configuracao, so do ambiente ativo.
            if (amb == AmbienteAtivo && !string.IsNullOrWhiteSpace(_options.BootstrapClientId) && !string.IsNullOrWhiteSpace(_options.BootstrapClientSecret))
            {
                return new CredencialAplicacao
                {
                    Ambiente = amb, ClientId = _options.BootstrapClientId!, ClientSecret = _options.BootstrapClientSecret!,
                    PublicKey = _options.BootstrapPublicKey, WebhookSecret = _options.BootstrapWebhookSecret, RedirectUri = _options.BootstrapRedirectUri
                };
            }

            if (amb == AmbienteAtivo && !string.IsNullOrWhiteSpace(_options.BootstrapWebhookSecret))
                return new CredencialAplicacao { Ambiente = amb, WebhookSecret = _options.BootstrapWebhookSecret };

            throw PagamentoException.NaoConfigurado("Aplicação Mercado Pago não configurada para este ambiente.");
        }

        /// <summary>Conta sem Public Key própria: vale a da aplicação quando o token é dela (o número da aplicação vem no token).</summary>
        private static async Task<string?> ChaveDaAplicacaoAsync(NpgsqlConnection cx, string amb, string token, CancellationToken ct)
        {
            var partes = token.Split('-');
            if (partes.Length < 3) return null;
            return await cx.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT public_key FROM mp_aplicacao WHERE ambiente = @Amb AND ativo AND client_id = @Id", new { Amb = amb, Id = partes[1] }, cancellationToken: ct));
        }

        public async Task<CredencialRecebedora> RecebedorZippyAsync(string? ambiente = null, CancellationToken ct = default)
        {
            var amb = ambiente ?? AmbienteAtivo;
            await using var cx = await _db.OpenConnectionAsync(ct);
            var linha = await cx.QueryFirstOrDefaultAsync<LinhaConta>(new CommandDefinition(@"
SELECT id, NULL::uuid AS id_estabelecimento, mp_user_id, access_token_cifrado, NULL::text AS refresh_token_cifrado, public_key,
       NULL::timestamptz AS token_expira_em, estado
  FROM mp_conta_zippy WHERE ambiente = @Amb", new { Amb = amb }, cancellationToken: ct));
            if (linha != null)
            {
                if (linha.Estado != "ativa") throw PagamentoException.NaoConfigurado("Conta recebedora da Zippy inativa.");
                var token = _protector.Revelar(linha.AccessTokenCifrado, SegredoContexto.ZippyAccessToken(linha.Id))
                    ?? throw PagamentoException.NaoConfigurado("Token da conta Zippy não abre com a chave mestra atual.");
                return new CredencialRecebedora
                {
                    Contexto = ContextoCredencial.RecebedorZippy, Ambiente = amb, IdContaZippy = linha.Id, MpUserId = linha.MpUserId,
                    PublicKey = string.IsNullOrWhiteSpace(linha.PublicKey) ? await ChaveDaAplicacaoAsync(cx, amb, token, ct) : linha.PublicKey, AccessToken = token
                };
            }

            throw PagamentoException.NaoConfigurado("Conta recebedora da Zippy não configurada para este ambiente.");
        }

        public async Task<CredencialRecebedora> LojaAsync(Guid idEstabelecimento, string? ambiente = null, CancellationToken ct = default)
        {
            var amb = ambiente ?? AmbienteAtivo;
            await using var cx = await _db.OpenConnectionAsync(ct);
            var linha = await cx.QueryFirstOrDefaultAsync<LinhaConta>(new CommandDefinition(SqlContaLoja + @"
 WHERE id_estabelecimento = @Loja AND ambiente = @Amb AND estado IN ('ativa', 'expirada', 'erro')", new { Loja = idEstabelecimento, Amb = amb }, cancellationToken: ct));
            if (linha == null)
                throw PagamentoException.Regra(PagamentoCodigos.ContaLojaNaoConectada, "A loja ainda não conectou a conta Mercado Pago.");
            return await AbrirContaLojaAsync(linha, amb, ct);
        }

        public async Task<CredencialRecebedora> ParaIntentAsync(PagamentoIntent intent, CancellationToken ct = default)
        {
            var contexto = CredencialRegras.ContextoDaOrigem(intent.Origem);
            if (CredencialRegras.ContaTipo(contexto) != intent.ContaTipo)
                throw new PagamentoException(PagamentoCodigos.CredencialIncompativel, 500, "Intencao com conta recebedora incoerente.");

            CredencialRecebedora credencial;
            if (contexto == ContextoCredencial.RecebedorZippy)
            {
                credencial = await RecebedorZippyAsync(intent.Ambiente, ct);
            }
            else
            {
                await using var cx = await _db.OpenConnectionAsync(ct);
                var linha = await cx.QueryFirstOrDefaultAsync<LinhaConta>(new CommandDefinition(SqlContaLoja + " WHERE id = @Id",
                    new { Id = intent.IdContaLoja }, cancellationToken: ct));
                if (linha == null || linha.AccessTokenCifrado == null)
                    throw PagamentoException.Regra(PagamentoCodigos.ContaLojaReautorizar, "A conta Mercado Pago que recebeu este pagamento foi desconectada.");
                credencial = await AbrirContaLojaAsync(linha, intent.Ambiente, ct, antiga: true);
            }

            CredencialRegras.Exigir(credencial, intent.Origem, intent.IdEstabelecimento, intent.IdContaLoja, intent.IdContaZippy);
            return credencial;
        }

        public async Task<CredencialRecebedora> ContaDaVendaAsync(Guid idEstabelecimento, Guid idContaLoja, CancellationToken ct = default)
        {
            var amb = AmbienteAtivo;
            await using var cx = await _db.OpenConnectionAsync(ct);
            var linha = await cx.QueryFirstOrDefaultAsync<LinhaConta>(new CommandDefinition(SqlContaLoja + " WHERE id = @Id AND id_estabelecimento = @Loja AND ambiente = @Amb",
                new { Id = idContaLoja, Loja = idEstabelecimento, Amb = amb }, cancellationToken: ct));
            if (linha == null || linha.AccessTokenCifrado == null)
                throw PagamentoException.Regra(PagamentoCodigos.ContaLojaReautorizar, "A conta Mercado Pago que recebeu esta venda foi desconectada.");
            return await AbrirContaLojaAsync(linha, amb, ct, antiga: true);
        }

        public async Task<CredencialRecebedora?> PorMpUserIdAsync(string ambiente, long mpUserId, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var zippy = await cx.ExecuteScalarAsync<long?>(new CommandDefinition(
                "SELECT mp_user_id FROM mp_conta_zippy WHERE ambiente = @Amb AND mp_user_id = @U", new { Amb = ambiente, U = mpUserId }, cancellationToken: ct));
            if (zippy != null) return await RecebedorZippyAsync(ambiente, ct);

            var linha = await cx.QueryFirstOrDefaultAsync<LinhaConta>(new CommandDefinition(SqlContaLoja + @"
 WHERE ambiente = @Amb AND mp_user_id = @U AND access_token_cifrado IS NOT NULL
 ORDER BY (estado IN ('ativa', 'expirada', 'erro')) DESC, conectado_em DESC LIMIT 1",
                new { Amb = ambiente, U = mpUserId }, cancellationToken: ct));
            return linha == null ? null : await AbrirContaLojaAsync(linha, ambiente, ct, antiga: true);
        }

        private const string SqlContaLoja = @"
SELECT id, id_estabelecimento, mp_user_id, access_token_cifrado, refresh_token_cifrado, public_key, token_expira_em, estado
  FROM mp_conta_loja";

        /// <param name="antiga">Aceita a conta que a loja ja trocou ou desconectou e que ficou guardada por ter vendas (<see cref="ContaComVendas"/>). Nunca para cobrar.</param>
        private async Task<CredencialRecebedora> AbrirContaLojaAsync(LinhaConta linha, string ambiente, CancellationToken ct, bool antiga = false)
        {
            if (linha.Estado == "revogada" || (linha.Estado == "desconectada" && !antiga))
                throw PagamentoException.Regra(PagamentoCodigos.ContaLojaReautorizar, "A conta Mercado Pago da loja precisa ser conectada de novo.");

            var token = _protector.Revelar(linha.AccessTokenCifrado, SegredoContexto.LojaAccessToken(linha.Id));
            if (token == null)
                throw PagamentoException.Regra(PagamentoCodigos.ContaLojaReautorizar, "A conta Mercado Pago da loja precisa ser conectada de novo.");

            if (linha.TokenExpiraEm is { } expira && expira - DateTime.UtcNow < MargemRenovacao)
            {
                var renovador = _services.GetService(typeof(IContaLojaTokenRenovador)) as IContaLojaTokenRenovador;
                var novo = renovador == null ? null : await renovador.RenovarAsync(linha.Id, ct);
                if (novo != null) token = novo;
                else if (expira <= DateTime.UtcNow)
                    throw PagamentoException.Regra(PagamentoCodigos.ContaLojaReautorizar, "O acesso a conta Mercado Pago da loja venceu. Conecte de novo.");
                else _logger.LogWarning("[mp.cred] ev=renovacao_falhou conta={Conta}", linha.Id);
            }

            return new CredencialRecebedora
            {
                Contexto = ContextoCredencial.Loja, Ambiente = ambiente, IdEstabelecimento = linha.IdEstabelecimento, IdContaLoja = linha.Id,
                MpUserId = linha.MpUserId, PublicKey = linha.PublicKey, AccessToken = token
            };
        }

        private sealed class LinhaAplicacao
        {
            public Guid Id { get; set; }
            public string ClientId { get; set; } = string.Empty;
            public string ClientSecretCifrado { get; set; } = string.Empty;
            public string? PublicKey { get; set; }
            public string? WebhookSecretCifrado { get; set; }
            public string? RedirectUri { get; set; }
        }

        private sealed class LinhaConta
        {
            public Guid Id { get; set; }
            public Guid? IdEstabelecimento { get; set; }
            public long MpUserId { get; set; }
            public string? AccessTokenCifrado { get; set; }
            public string? RefreshTokenCifrado { get; set; }
            public string? PublicKey { get; set; }
            public DateTime? TokenExpiraEm { get; set; }
            public string Estado { get; set; } = string.Empty;
        }
    }

    /// <summary>
    /// Trocar ou desconectar a conta apaga o acesso dela, menos quando ha vendas de produtos: ai o acesso fica guardado (cifrado, estado 'desconectada')
    /// so para consultar, devolver e cancelar o que ela vendeu. <see cref="IMercadoPagoCredencialResolver.LojaAsync"/>, que cobra, nunca a enxerga.
    /// </summary>
    internal static class ContaComVendas
    {
        public static async Task<bool> GuardarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid idContaLoja, CancellationToken ct)
        {
            if (await cx.ExecuteScalarAsync<bool>(new CommandDefinition(
                    "SELECT EXISTS (SELECT 1 FROM pagamento_intent WHERE id_conta_loja = @Conta AND origem = @Apps)",
                    new { Conta = idContaLoja, Apps = OrigensPagamento.Apps }, tx, cancellationToken: ct))) return true;
            // Consultar tabela que ainda nao existe derrubaria a transacao: pergunta antes.
            if (!await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT to_regclass('apps_assinatura_conta') IS NOT NULL",
                    transaction: tx, cancellationToken: ct))) return false;
            return await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS (SELECT 1 FROM apps_assinatura_conta WHERE id_conta_loja = @Conta)",
                new { Conta = idContaLoja }, tx, cancellationToken: ct));
        }
    }

    /// <summary>
    /// Lojas que recebem na mesma conta MP sao a mesma autorizacao no Mercado Pago (aplicacao + usuario). Todas guardam sempre o token mais novo:
    /// reconectar ou renovar por uma loja nunca deixa outra com um token velho.
    /// </summary>
    internal static class ContaMpCompartilhada
    {
        /// <summary>Uma troca de token por conta MP de cada vez, seja qual for a loja. Vem antes de travar as linhas.</summary>
        public static Task TravarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, string ambiente, long mpUserId, CancellationToken ct) =>
            cx.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(hashtext('mp_user:' || @Amb || ':' || @U::text))",
                new { Amb = ambiente, U = mpUserId }, tx, cancellationToken: ct));

        public static async Task RepassarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, IPagamentoSegredoProtector protector, Guid idOrigem, string ambiente,
            long mpUserId, string access, string refresh, string? publicKey, DateTime expira, CancellationToken ct)
        {
            var outras = (await cx.QueryAsync<Guid>(new CommandDefinition(@"
SELECT id FROM mp_conta_loja WHERE ambiente = @Amb AND mp_user_id = @U AND id <> @Id
   AND (estado IN ('ativa', 'expirada', 'erro') OR (estado = 'desconectada' AND access_token_cifrado IS NOT NULL)) ORDER BY id FOR UPDATE",
                new { Amb = ambiente, U = mpUserId, Id = idOrigem }, tx, cancellationToken: ct))).ToList();
            foreach (var id in outras)
                await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE mp_conta_loja SET access_token_cifrado = @A, refresh_token_cifrado = @R, public_key = COALESCE(@Pk, public_key), token_expira_em = @E,
       estado = CASE WHEN estado = 'desconectada' THEN estado ELSE 'ativa' END, ultimo_erro = CASE WHEN estado = 'desconectada' THEN ultimo_erro END,
       ultimo_refresh_em = NOW(), updated_at = CASE WHEN estado = 'desconectada' THEN updated_at ELSE NOW() END
 WHERE id = @Id", new
                {
                    Id = id, A = protector.Proteger(access, SegredoContexto.LojaAccessToken(id)), R = protector.Proteger(refresh, SegredoContexto.LojaRefreshToken(id)),
                    Pk = publicKey, E = expira
                }, tx, cancellationToken: ct));
        }
    }

    /// <summary>Renova o token OAuth de uma loja (refresh_token gira a cada uso: uma renovacao por vez, com a linha travada).</summary>
    public interface IContaLojaTokenRenovador
    {
        /// <summary>Novo access token, ou null se a renovacao falhou (a conta fica 'expirada' ou 'revogada').</summary>
        Task<string?> RenovarAsync(Guid idContaLoja, CancellationToken ct = default);
    }

    public sealed class ContaLojaTokenRenovador : IContaLojaTokenRenovador
    {
        private readonly NpgsqlDataSource _db;
        private readonly IPagamentoSegredoProtector _protector;
        private readonly IMercadoPagoClient _client;
        private readonly Lazy<IMercadoPagoCredencialResolver> _resolver;
        private readonly ILogger<ContaLojaTokenRenovador> _logger;

        public ContaLojaTokenRenovador(NpgsqlDataSource db, IPagamentoSegredoProtector protector, IMercadoPagoClient client,
            IServiceProvider services, ILogger<ContaLojaTokenRenovador> logger)
        {
            _db = db;
            _protector = protector;
            _client = client;
            _resolver = new Lazy<IMercadoPagoCredencialResolver>(() => (IMercadoPagoCredencialResolver)services.GetService(typeof(IMercadoPagoCredencialResolver))!);
            _logger = logger;
        }

        public async Task<string?> RenovarAsync(Guid idContaLoja, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            var dono = await cx.QueryFirstOrDefaultAsync<(string Ambiente, long MpUserId)>(new CommandDefinition(
                "SELECT ambiente, mp_user_id FROM mp_conta_loja WHERE id = @Id", new { Id = idContaLoja }, tx, cancellationToken: ct));
            if (dono.Ambiente == null) return null;
            await ContaMpCompartilhada.TravarAsync(cx, tx, dono.Ambiente, dono.MpUserId, ct);
            var linha = await cx.QueryFirstOrDefaultAsync<(string Ambiente, string? Refresh, string? Access, DateTime? Expira, Guid Loja, string Estado)>(new CommandDefinition(@"
SELECT ambiente, refresh_token_cifrado, access_token_cifrado, token_expira_em, id_estabelecimento, estado
  FROM mp_conta_loja WHERE id = @Id AND (estado IN ('ativa', 'expirada', 'erro') OR (estado = 'desconectada' AND access_token_cifrado IS NOT NULL)) FOR UPDATE", new { Id = idContaLoja }, tx, cancellationToken: ct));
            if (linha.Refresh == null) return null;

            // Outra requisicao ja renovou enquanto esperavamos a trava.
            if (linha.Expira is { } e && e - DateTime.UtcNow > TimeSpan.FromDays(7))
                return _protector.Revelar(linha.Access, SegredoContexto.LojaAccessToken(idContaLoja));

            var refresh = _protector.Revelar(linha.Refresh, SegredoContexto.LojaRefreshToken(idContaLoja));
            if (refresh == null) return null;
            try
            {
                var app = await _resolver.Value.AplicacaoAsync(linha.Ambiente, ct);
                var token = await _client.RenovarTokenAsync(app, refresh, ct);
                var expira = DateTime.UtcNow.AddSeconds(token.ExpiresIn);
                await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE mp_conta_loja SET access_token_cifrado = @A, refresh_token_cifrado = @R, token_expira_em = @E,
       estado = CASE WHEN estado = 'desconectada' THEN estado ELSE 'ativa' END, ultimo_erro = CASE WHEN estado = 'desconectada' THEN ultimo_erro END,
       ultimo_refresh_em = NOW(), updated_at = CASE WHEN estado = 'desconectada' THEN updated_at ELSE NOW() END
 WHERE id = @Id", new
                {
                    Id = idContaLoja,
                    A = _protector.Proteger(token.AccessToken, SegredoContexto.LojaAccessToken(idContaLoja)),
                    R = _protector.Proteger(token.RefreshToken, SegredoContexto.LojaRefreshToken(idContaLoja)),
                    E = expira
                }, tx, cancellationToken: ct));
                await ContaMpCompartilhada.RepassarAsync(cx, tx, _protector, idContaLoja, dono.Ambiente, dono.MpUserId, token.AccessToken, token.RefreshToken, null, expira, ct);
                await PagamentoAuditoria.RegistrarAsync(cx, tx, linha.Loja, "conta_loja", idContaLoja.ToString(), "token_renovado", "sistema", null, null, ct);
                await tx.CommitAsync(ct);
                return token.AccessToken;
            }
            catch (MercadoPagoApiException ex) when (ex.StatusHttp is 400 or 401 or 403)
            {
                // invalid_grant: a loja revogou o acesso no MP.
                // A conta guardada so pelas vendas antigas nao volta a viver: sem acesso, os tokens saem de vez.
                await cx.ExecuteAsync(new CommandDefinition(linha.Estado == "desconectada"
                    ? "UPDATE mp_conta_loja SET access_token_cifrado = NULL, refresh_token_cifrado = NULL, ultimo_erro = @Erro WHERE id = @Id"
                    : "UPDATE mp_conta_loja SET estado = 'expirada', ultimo_erro = @Erro, updated_at = NOW() WHERE id = @Id",
                    new { Id = idContaLoja, Erro = $"refresh {ex.StatusHttp}" }, tx, cancellationToken: ct));
                await tx.CommitAsync(ct);
                _logger.LogWarning("[mp.cred] ev=refresh_recusado conta={Conta} http={Http}", idContaLoja, ex.StatusHttp);
                return null;
            }
        }
    }
}
