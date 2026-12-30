using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.Conexao;
using APIBack.Payments.MercadoPago;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Payments.Apps
{
    /// <summary>Um sistema do dono (apps de mensagens, Cartinhas...) que cobra pela estrutura da Zippy. Sem os tres campos, fica fechado.</summary>
    public sealed class AppSistema
    {
        public const int ChaveMinima = 32;

        public string? Chave { get; set; }
        /// <summary>Loja da Zippy cadastrada so para este sistema: e nela que a conta Mercado Pago dele fica conectada.</summary>
        public Guid IdEstabelecimento { get; set; }
        /// <summary>Tela do sistema para onde a pessoa volta depois de autorizar no Mercado Pago.</summary>
        public string? RetornoUrl { get; set; }
        /// <summary>Quem aparece na auditoria da conexao.</summary>
        public int UsuarioId { get; set; }
        /// <summary>Nome na fatura do cartao de quem comprou (ate 13 caracteres).</summary>
        public string TextoFatura { get; set; } = "COMPRA ONLINE";

        public bool Ligado => Chave is { Length: >= ChaveMinima } && IdEstabelecimento != Guid.Empty &&
                              Uri.TryCreate(RetornoUrl, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.IsLoopback);

        public string Retorno(bool ok, string? codigo) => RetornoUrl + (RetornoUrl!.Contains('?') ? "&" : "?") + "mercadopago=" + (ok ? "ok" : "erro") +
              (codigo == null ? string.Empty : "&codigo=" + Uri.EscapeDataString(codigo));
    }

    /// <summary>
    /// Secao <c>Payments:Apps:Sistemas:{nome}</c>. Cada sistema fala de servidor para servidor com a chave DELE e so enxerga a loja DELE. Loja ou
    /// chave repetida e erro de configuracao: os envolvidos ficam fechados, para um nunca ver nem cobrar na conta do outro.
    /// </summary>
    public sealed class AppsPagamentosOptions
    {
        public const string Secao = "Payments:Apps";

        public Dictionary<string, AppSistema> Sistemas { get; set; } = new();

        public IReadOnlyList<AppSistema> Ligados
        {
            get
            {
                var l = Sistemas.Values.Where(s => s.Ligado).ToList();
                return l.Where(s => l.Count(o => o.IdEstabelecimento == s.IdEstabelecimento || o.Chave == s.Chave) == 1).ToList();
            }
        }

        public AppSistema? DaChave(string? recebida)
        {
            if (string.IsNullOrEmpty(recebida)) return null;
            var h = SHA256.HashData(Encoding.UTF8.GetBytes(recebida));
            return Ligados.FirstOrDefault(s => CryptographicOperations.FixedTimeEquals(h, SHA256.HashData(Encoding.UTF8.GetBytes(s.Chave!))));
        }

        /// <summary>O sistema onde moram os produtos das outras lojas ZippyClick (as que a Gestao libera). E um so: o primeiro ligado.</summary>
        public AppSistema? DasLojas => Ligados.FirstOrDefault();

        /// <summary>Endereco de volta do OAuth quando a loja e de um sistema; null para todas as outras (voltam ao painel da Zippy).</summary>
        public string? Retorno(Guid? loja, bool ok, string? codigo) => Ligados.FirstOrDefault(s => s.IdEstabelecimento == loja)?.Retorno(ok, codigo);
    }

    /// <summary>Quem esta chamando nesta requisicao. Preenchido so por <c>ChaveDosApps</c>, a partir da chave.</summary>
    public sealed class AppSistemaAtual
    {
        public AppSistema? Sistema { get; set; }
        /// <summary>Preenchida so nas portas <c>api/apps/lojas/{loja}</c>: outra loja, liberada pela Gestao, dentro do mesmo sistema. Null = a loja do sistema.</summary>
        public LojaZippyClick? Loja { get; set; }
        public Guid IdLoja => Loja?.Id ?? Sistema?.IdEstabelecimento ?? Guid.Empty;
    }

    public sealed class AppsContaDto
    {
        public bool Disponivel { get; set; }
        public bool Conectada { get; set; }
        /// <summary>nao_conectada | ativa | expirada | erro | revogada | desconectada.</summary>
        public string Estado { get; set; } = string.Empty;
        public string? Conta { get; set; }
        public string? PublicKey { get; set; }
        public bool Teste { get; set; }
        public DateTime? ConectadaEm { get; set; }
        /// <summary>De quantos em quantos meses a assinatura pode cobrar. O sistema dos apps so vende assinatura anual se o 12 estiver aqui.</summary>
        public int[] MesesAceitos { get; set; } = AppsMensalRequest.MesesAceitos;
        /// <summary>Quantos dias gratis a assinatura pode ter. O sistema dos apps so oferece dias gratis se este campo existir.</summary>
        public int DiasGratisMax { get; set; } = AppsMensalRequest.DiasGratisMax;
        /// <summary>So nas portas por loja: nome dela e se pode vender agora (liberada, ligada e com o Checkout).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Nome { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Vende { get; set; }
    }

    public sealed class AppsCartao
    {
        public string? Token { get; set; }
        public string? Metodo { get; set; }
        public string? Tipo { get; set; }
        public string? Documento { get; set; }
    }

    public sealed class AppsCobrarRequest
    {
        /// <summary>Id do pedido no sistema dos apps. Mesma referencia = mesma cobranca, mesmo se a chamada repetir.</summary>
        public Guid Referencia { get; set; }
        /// <summary>pix | cartao.</summary>
        public string? Forma { get; set; }
        public decimal Valor { get; set; }
        /// <summary>O que foi vendido, na lingua do sistema (ex.: cartinhas, manancial). Ate 40 caracteres.</summary>
        public string? Produto { get; set; }
        public string? Descricao { get; set; }
        public string? Email { get; set; }
        public AppsCartao? Cartao { get; set; }
    }

    public sealed class AppsDevolverRequest
    {
        /// <summary>Quanto devolver. Sempre dito por quem chama: devolver "o que sobrou" sem querer seria devolver a compra inteira.</summary>
        public decimal Valor { get; set; }
        /// <summary>O que esta sendo devolvido, no sistema dos apps (ex.: id do produto extra). Mesma chave = mesma devolucao, mesmo se a chamada repetir.</summary>
        public Guid Chave { get; set; }
    }

    public sealed class AppsDevolucaoDto
    {
        /// <summary>concluido | processando | solicitado (sem resposta do MP: conferir antes de repetir).</summary>
        public string Status { get; set; } = string.Empty;
        public decimal Valor { get; set; }
    }

    public class AppsCobrancaDto
    {
        public Guid Id { get; set; }
        public Guid Referencia { get; set; }
        public string? Produto { get; set; }
        /// <summary>Status da intencao (StatusIntent).</summary>
        public string Status { get; set; } = string.Empty;
        public string? Detalhe { get; set; }
        public decimal Valor { get; set; }
        public DateTime? PagoEm { get; set; }
        public DateTime AtualizadoEm { get; set; }
        public string? PixCodigo { get; set; }
        public string? PixImagem { get; set; }
    }

    public sealed class AppsMensalRequest
    {
        public Guid Referencia { get; set; }
        public decimal Valor { get; set; }
        public string? Descricao { get; set; }
        public string? Email { get; set; }
        public string? Token { get; set; }
        public string? Voltar { get; set; }
        /// <summary>De quantos em quantos meses cobra: 1 (todo mes, o padrao) ou 12 (todo ano). Valor e o preco de cada cobranca.</summary>
        public int Meses { get; set; } = 1;
        internal static int[] MesesAceitos => new[] { 1, 12 };
        /// <summary>Dias de uso antes da primeira cobranca. Zero (o padrao) cobra ja.</summary>
        public int DiasGratis { get; set; }
        internal const int DiasGratisMax = 90;
    }

    public sealed class AppsMensalParcela
    {
        public string Id { get; set; } = string.Empty;
        public string? Status { get; set; }
        public string? Detalhe { get; set; }
        public decimal Valor { get; set; }
        public string? Moeda { get; set; }
        public DateTimeOffset? Data { get; set; }
    }

    public sealed class AppsMensalDto
    {
        public string Id { get; set; } = string.Empty;
        /// <summary>authorized | pending | paused | cancelled (como o MP informa).</summary>
        public string? Status { get; set; }
        /// <summary>De quantos em quantos meses o MP confirmou que cobra. Nulo quando ele nao informou.</summary>
        public int? Meses { get; set; }
        /// <summary>Dias gratis que o MP confirmou antes da primeira cobranca. Zero quando ele nao confirmou nenhum.</summary>
        public int DiasGratis { get; set; }
        public List<AppsMensalParcela> Parcelas { get; set; } = new();
    }

    public interface IAppsPagamentosService
    {
        Task<AppsContaDto> ContaAsync(CancellationToken ct = default);
        Task<ConectarResultado> ConectarAsync(CancellationToken ct = default);
        Task<DesconectarResultado> DesconectarAsync(CancellationToken ct = default);
        Task<AppsCobrancaDto> CobrarAsync(AppsCobrarRequest r, CancellationToken ct = default);
        Task<AppsCobrancaDto> CobrancaAsync(Guid referencia, CancellationToken ct = default);
        /// <summary>Devolve uma parte de uma cobranca paga (ex.: so o produto extra). O resto da compra continua pago.</summary>
        Task<AppsDevolucaoDto> DevolverAsync(Guid referencia, AppsDevolverRequest r, CancellationToken ct = default);
        Task<IReadOnlyList<AppsCobrancaDto>> MudancasAsync(DateTime desde, CancellationToken ct = default);
        Task<AppsMensalDto> AssinarAsync(AppsMensalRequest r, CancellationToken ct = default);
        /// <param name="id">Id da assinatura no MP, se ja conhecido (a busca por referencia demora a enxergar a recem-criada).</param>
        Task<AppsMensalDto> MensalAsync(Guid referencia, string? id, CancellationToken ct = default);
        Task<AppsMensalDto> CancelarMensalAsync(Guid referencia, string? id, CancellationToken ct = default);
    }

    /// <summary>
    /// Cobra com os MESMOS servicos do cardapio (conexao OAuth, Pix, cartao, webhook, conciliador), sempre na conta que a loja dos apps
    /// conectou. A mensalidade (preapproval) tambem nasce nessa conta: nada daqui passa pela conta recebedora da Zippy.
    /// </summary>
    public sealed class AppsPagamentosService : IAppsPagamentosService
    {
        private readonly AppSistemaAtual _atual;
        private readonly NpgsqlDataSource _db;
        private readonly IMercadoPagoConexaoLojaService _conexao;
        private readonly IMercadoPagoCredencialResolver _credenciais;
        private readonly IPixChargeService _pix;
        private readonly ICardPaymentService _cartao;
        private readonly IPagamentoSincronizador _sync;
        private readonly IPagamentoEstornoService _estornos;
        private readonly IHttpClientFactory _http;
        private readonly ILogger<AppsPagamentosService> _logger;

        public AppsPagamentosService(AppSistemaAtual atual, NpgsqlDataSource db, IMercadoPagoConexaoLojaService conexao,
            IMercadoPagoCredencialResolver credenciais, IPixChargeService pix, ICardPaymentService cartao, IPagamentoSincronizador sync,
            IPagamentoEstornoService estornos, IHttpClientFactory http, ILogger<AppsPagamentosService> logger)
        {
            _atual = atual;
            _db = db;
            _conexao = conexao;
            _credenciais = credenciais;
            _pix = pix;
            _cartao = cartao;
            _sync = sync;
            _estornos = estornos;
            _http = http;
            _logger = logger;
        }

        private AppSistema Sistema => _atual.Sistema ?? throw PagamentoException.NaoConfigurado("Pagamentos dos apps não configurados.");
        /// <summary>Outra loja, que nao a do sistema. Ela so faz venda avulsa e nao mexe nas preferencias do cardapio.</summary>
        private LojaZippyClick? Outra => _atual.Loja;
        private Guid Loja => Outra?.Id ?? Sistema.IdEstabelecimento;
        private int? Usuario => Outra != null || Sistema.UsuarioId == 0 ? null : Sistema.UsuarioId;

        // ---- conta que recebe ----------------------------------------------------------------------------------------

        public async Task<AppsContaDto> ContaAsync(CancellationToken ct = default)
        {
            var c = await _conexao.EstadoAsync(Loja, ct);
            // O dono dos apps nao tem a tela de preferencias da loja: conectar ja liga Pix e cartao.
            if (Outra == null && c.Estado == "ativa" && !(c.Preferencias.PixAtivo && c.Preferencias.CartaoAtivo))
                await _conexao.SalvarPreferenciasAsync(Loja, Sistema.UsuarioId, new PreferenciasPagamentoDto
                {
                    PixAtivo = true, CartaoAtivo = true, PresencialAtivo = false, PixValidadeMinutos = 1440, CartaoParcelasMax = 1
                }, ct);
            var brick = await _cartao.ConfiguracaoAsync(Loja, ct);
            return new AppsContaDto
            {
                Disponivel = c.ConexaoDisponivel, Conectada = c.Conectada, Estado = c.Estado, Conta = c.MpUserIdMascarado, PublicKey = brick.PublicKey,
                Teste = c.LiveMode == false, ConectadaEm = c.ConectadoEm,
                MesesAceitos = Outra == null ? AppsMensalRequest.MesesAceitos : Array.Empty<int>(), DiasGratisMax = Outra == null ? AppsMensalRequest.DiasGratisMax : 0,
                Nome = Outra?.Nome, Vende = Outra?.Vende
            };
        }

        public Task<ConectarResultado> ConectarAsync(CancellationToken ct = default) =>
            Outra == null ? _conexao.ConectarAsync(Loja, Sistema.UsuarioId, true, ct) : throw SoNoPainel();

        public Task<DesconectarResultado> DesconectarAsync(CancellationToken ct = default) =>
            Outra == null ? _conexao.DesconectarAsync(Loja, Sistema.UsuarioId, true, ct) : throw SoNoPainel();

        private static PagamentoException SoNoPainel() => PagamentoException.SemPermissao("A conta desta loja se conecta no painel dela.");

        // ---- Pix e cartao --------------------------------------------------------------------------------------------

        public async Task<AppsCobrancaDto> CobrarAsync(AppsCobrarRequest r, CancellationToken ct = default)
        {
            if (Outra is { Vende: false }) throw new PagamentoException(PagamentoCodigos.LojaNaoLiberada, 403, "Esta loja não está vendendo agora.");
            if (r.Referencia == Guid.Empty) throw PagamentoException.Invalida("Referência obrigatória.", "referencia");
            var produto = string.IsNullOrWhiteSpace(r.Produto) ? null : r.Produto.Trim();
            if (produto?.Length > 40) throw PagamentoException.Invalida("Produto deve ter até 40 caracteres.", "produto");
            var pagador = new PagadorInfo { Email = r.Email, TipoDocumento = r.Cartao?.Tipo, NumeroDocumento = r.Cartao?.Documento };
            if (r.Forma == MetodosPagamento.Pix)
            {
                await _pix.CriarAsync(new PixChargeRequest
                {
                    IdEstabelecimento = Loja, Origem = OrigensPagamento.Apps, Valor = r.Valor, Descricao = r.Descricao ?? string.Empty,
                    IdempotencyKey = Chave(r.Referencia), OrigemRefId = r.Referencia, Pagador = pagador, ValidadeMinutos = 1440,
                    SemPreferencias = Outra != null, TaxaPercentual = Outra?.TaxaPercentual
                }, ct);
            }
            else if (r.Forma == MetodosPagamento.Cartao)
            {
                await _cartao.CriarAsync(new CardPaymentRequest
                {
                    IdEstabelecimento = Loja, Origem = OrigensPagamento.Apps, Valor = r.Valor, Descricao = r.Descricao ?? string.Empty,
                    IdempotencyKey = Chave(r.Referencia), OrigemRefId = r.Referencia, Pagador = pagador, Token = r.Cartao?.Token ?? string.Empty,
                    PaymentMethodId = r.Cartao?.Metodo ?? string.Empty, TextoFatura = Outra == null ? Sistema.TextoFatura : NomeNaFatura(Outra.Nome),
                    SemPreferencias = Outra != null, TaxaPercentual = Outra?.TaxaPercentual
                }, ct);
            }
            else throw PagamentoException.Invalida("Forma deve ser pix ou cartao.", "forma");
            if (produto != null)
            {
                await using var cx = await _db.OpenConnectionAsync(ct);
                await cx.ExecuteAsync(new CommandDefinition("UPDATE pagamento_intent SET produto = @P WHERE id_estabelecimento = @Loja AND origem = @Origem AND idempotency_key = @Chave AND produto IS NULL",
                    new { P = produto, Loja, Origem = OrigensPagamento.Apps, Chave = Chave(r.Referencia) }, cancellationToken: ct));
            }
            return (await LerAsync(r.Referencia, ct))!;
        }

        /// <summary>O nome da loja como cabe na fatura: sem acento, so letras e numeros, ate 13 caracteres.</summary>
        public static string NomeNaFatura(string? nome)
        {
            var s = new string((nome ?? string.Empty).Normalize(NormalizationForm.FormD).Where(c => char.IsAsciiLetterOrDigit(c) || c == ' ').ToArray()).ToUpperInvariant();
            s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            s = (s.Length > 13 ? s[..13] : s).Trim();
            return s.Length == 0 ? "COMPRA ONLINE" : s;
        }

        public async Task<AppsCobrancaDto> CobrancaAsync(Guid referencia, CancellationToken ct = default)
        {
            var linha = await LerAsync(referencia, ct) ?? throw PagamentoException.NaoEncontrado();
            if (!StatusIntent.Aberto(linha.Status) || linha.OrderId == null) return linha;
            // Quem comprou esta olhando a tela: pergunta ao MP agora, sem esperar o aviso ou o conciliador.
            try
            {
                // Pela conta em que a venda nasceu, mesmo que a loja ja tenha trocado.
                PagamentoIntent? venda;
                await using (var cx = await _db.OpenConnectionAsync(ct)) venda = await PagamentoIntentSql.ObterAsync(cx, null, linha.Id, false, ct);
                if (venda != null) await _sync.SincronizarOrderAsync(await _credenciais.ParaIntentAsync(venda, ct), linha.OrderId, "sistema", ct);
            }
            catch (Exception ex) when (ex is MercadoPagoApiException or PagamentoException)
            {
                _logger.LogWarning("[mp.apps] ev=consulta_falhou intent={Intent} erro={Erro}", linha.Id, ex.GetType().Name);
            }
            return (await LerAsync(referencia, ct))!;
        }

        /// <summary>O que mudou desde a ultima pergunta (pagou, recusou, devolveu). Repetir a mesma data nao causa problema.</summary>
        public async Task<IReadOnlyList<AppsCobrancaDto>> MudancasAsync(DateTime desde, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<Linha>(new CommandDefinition(Sql + " AND i.updated_at >= @Desde ORDER BY i.updated_at, i.id LIMIT 500",
                new { Loja, Origem = OrigensPagamento.Apps, Desde = desde.ToUniversalTime() }, cancellationToken: ct))).ToList();
        }

        public async Task<AppsDevolucaoDto> DevolverAsync(Guid referencia, AppsDevolverRequest r, CancellationToken ct = default)
        {
            if (r.Chave == Guid.Empty) throw PagamentoException.Invalida("Chave da devolução obrigatória.", "chave");
            if (r.Valor <= 0) throw PagamentoException.Regra(PagamentoCodigos.ValorInvalido, "Valor da devolução inválido.");
            var linha = await LerAsync(referencia, ct) ?? throw PagamentoException.NaoEncontrado();
            // Devolucao recusada pelo MP guarda a chave para sempre; a tentativa seguinte ganha a sua. Qualquer outro resultado e devolvido como esta, sem repetir.
            for (var n = 0; ; n++)
            {
                var e = await _estornos.EstornarAsync(new EstornoRequest
                {
                    IntentId = linha.Id, IdEstabelecimento = Loja, Valor = r.Valor, Motivo = "Produto extra devolvido", UsuarioId = Usuario,
                    IdempotencyKey = $"apps-devolver:{r.Chave:N}" + (n == 0 ? "" : $":{n}")
                }, ct);
                if (e.Status is not (StatusEstorno.Recusado or StatusEstorno.Falhou) || n >= 20) return new AppsDevolucaoDto { Status = e.Status, Valor = e.Valor };
            }
        }

        private static string Chave(Guid referencia) => $"apps:{referencia:N}";

        private const string Sql = @"
SELECT i.id, i.origem_ref_id AS referencia, i.produto, i.status, p.mp_status_detail AS detalhe, i.valor, i.pago_em, i.updated_at AS atualizado_em, p.mp_order_id AS order_id,
       CASE WHEN p.status = 'pendente' THEN p.pix_copia_cola END AS pix_codigo, CASE WHEN p.status = 'pendente' THEN p.pix_qr_code_base64 END AS pix_imagem
  FROM pagamento_intent i
  LEFT JOIN LATERAL (SELECT * FROM pagamento x WHERE x.id_intent = i.id ORDER BY x.created_at DESC LIMIT 1) p ON TRUE
 WHERE i.id_estabelecimento = @Loja AND i.origem = @Origem";

        private async Task<Linha?> LerAsync(Guid referencia, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await cx.QueryFirstOrDefaultAsync<Linha>(new CommandDefinition(Sql + " AND i.idempotency_key = @Chave",
                new { Loja, Origem = OrigensPagamento.Apps, Chave = Chave(referencia) }, cancellationToken: ct));
        }

        private sealed class Linha : AppsCobrancaDto
        {
            public string? OrderId { get; set; }
        }

        // ---- mensalidade ---------------------------------------------------------------------------------------------
        // O MP cobra sozinho todo mes (ou todo ano, com Meses = 12). Nao cria pagamento_intent: a referencia e do sistema dos apps, e e ele quem registra cada parcela.

        // As outras lojas so tem venda avulsa. A trava fica aqui, e nao so no servidor dos produtos.
        private void SoDoSistema()
        {
            if (Outra != null) throw PagamentoException.Regra(PagamentoCodigos.LojaNaoLiberada, "Esta loja só tem venda avulsa: assinatura e dias grátis ainda não estão liberados.");
        }

        /// <summary>Guarda em que conta a assinatura nasce, antes de falar com o MP. A mesma referencia nunca muda de conta.</summary>
        private async Task GuardarContaDaAssinaturaAsync(Guid referencia, Guid conta, CancellationToken ct)
        {
            try
            {
                await using var cx = await _db.OpenConnectionAsync(ct);
                await cx.ExecuteAsync(new CommandDefinition("INSERT INTO apps_assinatura_conta (id_estabelecimento, referencia, id_conta_loja) VALUES (@Loja, @Ref, @Conta) ON CONFLICT DO NOTHING",
                    new { Loja, Ref = referencia, Conta = conta }, cancellationToken: ct));
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { _logger.LogWarning("[mp.apps] ev=conta_da_assinatura_sem_tabela"); }
        }

        private async Task<Guid?> ContaGuardadaAsync(Guid referencia, CancellationToken ct)
        {
            try
            {
                await using var cx = await _db.OpenConnectionAsync(ct);
                return await cx.ExecuteScalarAsync<Guid?>(new CommandDefinition("SELECT id_conta_loja FROM apps_assinatura_conta WHERE id_estabelecimento = @Loja AND referencia = @Ref",
                    new { Loja, Ref = referencia }, cancellationToken: ct));
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { return null; }
        }

        /// <summary>A conta em que a assinatura nasceu. Assinatura antiga, sem registro: a conta atual, como sempre foi.</summary>
        private async Task<CredencialRecebedora> ContaDaAssinaturaAsync(Guid referencia, CancellationToken ct) =>
            await ContaGuardadaAsync(referencia, ct) is { } conta ? await _credenciais.ContaDaVendaAsync(Loja, conta, ct) : await _credenciais.LojaAsync(Loja, null, ct);

        public async Task<AppsMensalDto> AssinarAsync(AppsMensalRequest r, CancellationToken ct = default)
        {
            SoDoSistema();
            if (r.Referencia == Guid.Empty) throw PagamentoException.Invalida("Referência obrigatória.", "referencia");
            if (r.Valor <= 0 || r.Valor > 9_999.99m || decimal.Round(r.Valor, 2) != r.Valor)
                throw PagamentoException.Regra(PagamentoCodigos.ValorInvalido, "Valor da mensalidade inválido.");
            if (!AppsMensalRequest.MesesAceitos.Contains(r.Meses)) throw PagamentoException.Invalida("A assinatura cobra de 1 em 1 mês ou de 12 em 12.", "meses");
            if (r.DiasGratis is < 0 or > AppsMensalRequest.DiasGratisMax)
                throw PagamentoException.Invalida($"Os dias grátis vão de 0 a {AppsMensalRequest.DiasGratisMax}.", "diasGratis");
            if (string.IsNullOrWhiteSpace(r.Email) || string.IsNullOrWhiteSpace(r.Token) || string.IsNullOrWhiteSpace(r.Descricao) || r.Descricao.Length > 60)
                throw PagamentoException.Invalida("Confira e-mail, cartão e descrição.");
            var cred = await _credenciais.LojaAsync(Loja, null, ct);
            await GuardarContaDaAssinaturaAsync(r.Referencia, cred.IdContaLoja!.Value, ct);
            if (await ContaGuardadaAsync(r.Referencia, ct) is { } nasceu && nasceu != cred.IdContaLoja)
                throw PagamentoException.Estado("A loja trocou a conta que recebe. Comece a assinatura de novo.");
            var a = await MpAsync<MpPreapproval>(cred, HttpMethod.Post, "preapproval", new MpCriarPreapproval
            {
                Reason = r.Descricao, ExternalReference = r.Referencia.ToString(), PayerEmail = r.Email, CardTokenId = r.Token, BackUrl = r.Voltar,
                AutoRecurring = new MpPreapprovalRecorrencia
                {
                    TransactionAmount = r.Valor, Frequency = r.Meses,
                    FreeTrial = r.DiasGratis > 0 ? new MpTesteGratis { Frequency = r.DiasGratis } : null
                }
            }, r.Referencia.ToString("N"), ct);
            return new AppsMensalDto { Id = a.Id, Status = a.Status, Meses = MesesDe(a), DiasGratis = DiasGratisDe(a) };
        }

        // Vem da resposta do MP, nunca do pedido: e assim que quem chamou confere que a cobranca ficou como combinado.
        private static int? MesesDe(MpPreapproval a) => a.AutoRecurring?.FrequencyType == "months" ? a.AutoRecurring.Frequency : null;
        private static int DiasGratisDe(MpPreapproval a) => a.AutoRecurring?.FreeTrial is { FrequencyType: "days" } t ? t.Frequency : 0;

        public async Task<AppsMensalDto> MensalAsync(Guid referencia, string? id, CancellationToken ct = default)
        {
            SoDoSistema();
            var cred = await ContaDaAssinaturaAsync(referencia, ct);
            var a = await AcharMensalAsync(cred, referencia, id, ct);
            var parcelas = await MpAsync<Busca<MpAuthorizedPayment>>(cred, HttpMethod.Get,
                $"authorized_payments/search?preapproval_id={Uri.EscapeDataString(a.Id)}", null, null, ct);
            return new AppsMensalDto
            {
                Id = a.Id, Status = a.Status, Meses = MesesDe(a), DiasGratis = DiasGratisDe(a),
                Parcelas = parcelas.Results.Where(p => p.Payment?.Id != null).Select(p => new AppsMensalParcela
                {
                    Id = p.Payment!.Id!.Value.ToString(), Status = p.Payment.Status, Detalhe = p.Payment.StatusDetail, Valor = p.TransactionAmount,
                    Moeda = p.CurrencyId, Data = p.DebitDate
                }).ToList()
            };
        }

        public async Task<AppsMensalDto> CancelarMensalAsync(Guid referencia, string? id, CancellationToken ct = default)
        {
            SoDoSistema();
            var cred = await ContaDaAssinaturaAsync(referencia, ct);
            var a = await AcharMensalAsync(cred, referencia, id, ct);
            if (a.Status != "cancelled")
                a = await MpAsync<MpPreapproval>(cred, HttpMethod.Put, $"preapproval/{Uri.EscapeDataString(a.Id)}", new { status = "cancelled" }, null, ct);
            return new AppsMensalDto { Id = a.Id, Status = a.Status, Meses = MesesDe(a), DiasGratis = DiasGratisDe(a) };
        }

        private async Task<MpPreapproval> AcharMensalAsync(CredencialRecebedora cred, Guid referencia, string? id, CancellationToken ct)
        {
            var achadas = string.IsNullOrWhiteSpace(id)
                ? (await MpAsync<Busca<MpPreapproval>>(cred, HttpMethod.Get, $"preapproval/search?external_reference={referencia}", null, null, ct)).Results
                : new List<MpPreapproval> { await MpAsync<MpPreapproval>(cred, HttpMethod.Get, $"preapproval/{Uri.EscapeDataString(id)}", null, null, ct) };
            return achadas.FirstOrDefault(x => string.Equals(x.ExternalReference, referencia.ToString(), StringComparison.OrdinalIgnoreCase))
                   ?? throw PagamentoException.NaoEncontrado("Mensalidade não encontrada.");
        }

        private sealed class Busca<T>
        {
            public List<T> Results { get; set; } = new();
        }

        private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

        private async Task<T> MpAsync<T>(CredencialRecebedora cred, HttpMethod metodo, string caminho, object? corpo, string? chave, CancellationToken ct)
        {
            if (cred.Contexto != ContextoCredencial.Loja || cred.IdEstabelecimento != Loja)
                throw new PagamentoException(PagamentoCodigos.CredencialIncompativel, 500, "Mensalidade dos apps só usa a conta conectada por eles.");
            using var req = new HttpRequestMessage(metodo, caminho);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cred.AccessToken);
            if (chave != null) req.Headers.TryAddWithoutValidation("X-Idempotency-Key", chave);
            if (corpo != null) req.Content = JsonContent.Create(corpo, corpo.GetType());
            try
            {
                using var resp = await _http.CreateClient(MercadoPagoClient.NomeHttpClient).SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    _logger.LogWarning("[mp.apps] ev=erro op={Metodo} http={Http}", metodo.Method, (int)resp.StatusCode);
                    throw new MercadoPagoApiException((int)resp.StatusCode, null, $"Mercado Pago respondeu {(int)resp.StatusCode}.").ParaPagamento();
                }
                return await resp.Content.ReadFromJsonAsync<T>(Json, ct) ??
                       throw new PagamentoException(PagamentoCodigos.MercadoPagoRespostaInconsistente, 502, "Resposta vazia do Mercado Pago.");
            }
            catch (JsonException)
            {
                throw new PagamentoException(PagamentoCodigos.MercadoPagoRespostaInconsistente, 502, "Resposta inválida do Mercado Pago.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                throw new MercadoPagoApiException(0, null, "Sem resposta do Mercado Pago.", ex).ParaPagamento();
            }
        }
    }
}
