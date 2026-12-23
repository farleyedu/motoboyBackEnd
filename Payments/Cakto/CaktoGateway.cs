using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace APIBack.Payments.Cakto
{
    // Modulo apartado de proposito: nao usa banco, tabelas, lojas nem servicos de pagamento da Zippy. So o .NET que o hospeda.
    // Para tirar daqui, basta levar esta pasta e a linha AddCakto do Program.cs.

    /// <summary>Secao <c>Payments:Cakto</c>. Sem Chave, ClientId e ClientSecret a porta nao existe (404).</summary>
    public sealed class CaktoOptions
    {
        public const string Secao = "Payments:Cakto";
        public const int ChaveMinima = 32;

        /// <summary>Senha entre o servidor do sistema e esta porta (header X-Cakto-Chave).</summary>
        public string? Chave { get; set; }
        /// <summary>Chave de API da Cakto usada SO no servidor. Escopos: payments, write, read, orders, offers.</summary>
        public string? ClientId { get; set; }
        public string? ClientSecret { get; set; }
        /// <summary>client_id de OUTRA chave, publica, usada pelo SDK no navegador para o cartao. Vazio = so Pix.</summary>
        public string? SdkClientId { get; set; }
        public string BaseUrl { get; set; } = "https://api.cakto.com.br/";

        public bool Ligado => Chave is { Length: >= ChaveMinima } && !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

        public bool ChaveConfere(string? recebida) => Ligado && !string.IsNullOrEmpty(recebida) && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(recebida)), SHA256.HashData(Encoding.UTF8.GetBytes(Chave!)));
    }

    public sealed class CaktoCliente
    {
        public string? Nome { get; set; }
        public string? Email { get; set; }
        public string? Telefone { get; set; }
        public string? Documento { get; set; }
        public string? Fingerprint { get; set; }
        /// <summary>IP publico de quem comprou (nao o do servidor). A Cakto exige no cartao a partir de 02/02/2027.</summary>
        public string? Ip { get; set; }
    }

    public sealed class CaktoCartao
    {
        /// <summary>Token de uso unico criado no navegador pelo SDK da Cakto.</summary>
        public string? Token { get; set; }
        /// <summary>Referencia do antifraude gerada no navegador.</summary>
        public string? Antifraude { get; set; }
    }

    public sealed class CaktoCobrarRequest
    {
        /// <summary>Id do pedido no sistema que chama. Mesma referencia = mesma cobranca.</summary>
        public Guid Referencia { get; set; }
        /// <summary>pix | cartao.</summary>
        public string? Forma { get; set; }
        /// <summary>Preco anunciado. A Cakto cobra o da oferta, entao os dois precisam ser iguais.</summary>
        public decimal Valor { get; set; }
        public string? OfertaId { get; set; }
        public CaktoCliente? Cliente { get; set; }
        public CaktoCartao? Cartao { get; set; }
    }

    public sealed class CaktoCobranca
    {
        public string Id { get; set; } = string.Empty;
        public Guid? Referencia { get; set; }
        /// <summary>pendente | pago | recusado | cancelado | devolvido.</summary>
        public string Status { get; set; } = "pendente";
        public decimal Valor { get; set; }
        public DateTimeOffset? PagoEm { get; set; }
        public string? PixCodigo { get; set; }
    }

    /// <summary>Erro que ja sabe o HTTP. Abaixo de 500 = nada foi cobrado; 502 = nao se sabe, pergunte antes de cobrar de novo.</summary>
    public sealed class CaktoException : Exception
    {
        public CaktoException(int http, string codigo, string mensagem) : base(mensagem)
        {
            Http = http;
            Codigo = codigo;
        }

        public int Http { get; }
        public string Codigo { get; }
    }

    /// <summary>Token e precos guardados entre requisicoes.</summary>
    public sealed class CaktoCache
    {
        public (string Token, DateTime Ate)? Acesso { get; set; }
        public ConcurrentDictionary<string, (decimal Preco, DateTime Ate)> Ofertas { get; } = new();
    }

    public sealed class CaktoGateway
    {
        public const string NomeHttpClient = "cakto";

        private readonly IHttpClientFactory _http;
        private readonly CaktoOptions _o;
        private readonly CaktoCache _cache;
        private readonly ILogger<CaktoGateway> _logger;

        public CaktoGateway(IHttpClientFactory http, IOptions<CaktoOptions> o, CaktoCache cache, ILogger<CaktoGateway> logger)
        {
            _http = http;
            _o = o.Value;
            _cache = cache;
            _logger = logger;
        }

        public static string Status(string? daCakto) => daCakto switch
        {
            // Reembolso pedido ou em disputa continua pago ate a Cakto confirmar a devolucao
            "paid" or "refund_requested" or "in_settlement" or "in_protest" or "prechargeback" or "acquirer_error" => "pago",
            "refunded" or "chargedback" or "MED" => "devolvido",
            "declined" or "refused" or "blocked" => "recusado",
            "canceled" => "cancelado",
            _ => "pendente"
        };

        public async Task<CaktoCobranca> CobrarAsync(CaktoCobrarRequest r, CancellationToken ct = default)
        {
            var c = r.Cliente;
            var pix = r.Forma == "pix";
            if (r.Referencia == Guid.Empty || (!pix && r.Forma != "cartao") || string.IsNullOrWhiteSpace(r.OfertaId) || c == null ||
                Vazio(c.Nome) || Vazio(c.Email) || Vazio(c.Telefone) || Vazio(c.Documento) || Vazio(c.Fingerprint))
                throw new CaktoException(400, "CAKTO_DADOS", "Faltam dados para a cobrança.");
            if (!pix && (Vazio(r.Cartao?.Token) || Vazio(r.Cartao?.Antifraude)))
                throw new CaktoException(400, "CAKTO_DADOS", "Faltam dados do cartão.");

            // Antes de cobrar: se a oferta na Cakto estiver com outro preco, a pessoa pagaria um valor diferente do anunciado
            var preco = await PrecoAsync(r.OfertaId!, ct);
            if (preco != r.Valor)
            {
                _logger.LogError("[cakto] ev=preco_divergente oferta={Oferta} cakto={Cakto} anunciado={Anunciado}", r.OfertaId, preco, r.Valor);
                throw new CaktoException(424, "CAKTO_PRECO", "O preço da oferta na Cakto está diferente do anunciado.");
            }

            var cliente = new Dictionary<string, object?>
            {
                ["name"] = c.Nome!.Trim(), ["email"] = c.Email!.Trim(), ["phone"] = c.Telefone, ["fingerprint"] = c.Fingerprint,
                ["docType"] = c.Documento!.Length == 14 ? "cnpj" : "cpf", ["docNumber"] = c.Documento
            };
            if (!Vazio(c.Ip)) cliente["ip"] = c.Ip;
            var corpo = new Dictionary<string, object?>
            {
                ["paymentMethod"] = pix ? "pix" : "credit_card",
                ["customer"] = cliente,
                ["items"] = new[] { new { offerId = r.OfertaId } },
                ["metadata"] = new { sck = r.Referencia.ToString() }
            };
            if (!pix)
            {
                corpo["card"] = new { token = r.Cartao!.Token };
                corpo["installments"] = 1;
                corpo["antifraud_profiling_attempt_reference"] = r.Cartao.Antifraude; // unico campo em snake_case, a Cakto recusa outro nome
            }

            var d = await ChamarAsync(HttpMethod.Post, "public_api/payments/", corpo, r.Referencia.ToString(), ct);
            var cobranca = Ler(d);
            cobranca.Referencia = r.Referencia;
            if (cobranca.Id.Length == 0 || (pix && cobranca.Status == "pendente" && Vazio(cobranca.PixCodigo)))
                throw new CaktoException(502, "CAKTO_RESPOSTA", "Resposta incompleta da Cakto.");
            return cobranca;
        }

        public async Task<CaktoCobranca> ConsultarAsync(Guid id, CancellationToken ct = default) =>
            Ler(await ChamarAsync(HttpMethod.Get, $"public_api/orders/{id}/", null, null, ct));

        /// <summary>Para quando a resposta da cobranca se perdeu: procura o pedido pela referencia gravada em <c>sck</c>.</summary>
        public async Task<CaktoCobranca> ProcurarAsync(Guid referencia, string? ofertaId, DateTimeOffset desde, CancellationToken ct = default)
        {
            if (referencia == Guid.Empty || Vazio(ofertaId)) throw new CaktoException(400, "CAKTO_DADOS", "Informe a referência e a oferta.");
            for (var pagina = 1; pagina <= 10; pagina++)
            {
                var d = await ChamarAsync(HttpMethod.Get, $"public_api/orders/?offer={Uri.EscapeDataString(ofertaId!)}&createdAt__gte=" +
                    $"{desde.UtcDateTime:yyyy-MM-dd}&ordering=-createdAt&limit=100&page={pagina}", null, null, ct);
                if (d.TryGetProperty("results", out var lista))
                    foreach (var item in lista.EnumerateArray())
                        if (string.Equals(Texto(item, "sck"), referencia.ToString(), StringComparison.OrdinalIgnoreCase)) return Ler(item);
                if (Vazio(Texto(d, "next"))) break;
            }
            throw new CaktoException(404, "CAKTO_NAO_ENCONTRADO", "Cobrança não encontrada.");
        }

        private async Task<decimal> PrecoAsync(string ofertaId, CancellationToken ct)
        {
            if (_cache.Ofertas.TryGetValue(ofertaId, out var v) && v.Ate > DateTime.UtcNow) return v.Preco;
            var d = await ChamarAsync(HttpMethod.Get, $"public_api/offers/{Uri.EscapeDataString(ofertaId)}/", null, null, ct);
            var preco = Numero(d, "price") ?? throw new CaktoException(424, "CAKTO_PRECO", "Oferta sem preço na Cakto.");
            _cache.Ofertas[ofertaId] = (preco, DateTime.UtcNow.AddMinutes(2));
            return preco;
        }

        private static CaktoCobranca Ler(JsonElement d)
        {
            var cobranca = new CaktoCobranca
            {
                Id = Texto(d, "id") ?? string.Empty,
                Status = Status(Texto(d, "status")),
                Valor = Numero(d, "amount") ?? 0,
                PagoEm = DateTimeOffset.TryParse(Texto(d, "paidAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var p) ? p : null,
                Referencia = Guid.TryParse(Texto(d, "sck"), out var g) ? g : null
            };
            if (d.TryGetProperty("pix", out var pix) && pix.ValueKind == JsonValueKind.Object) cobranca.PixCodigo = Texto(pix, "qrCode");
            return cobranca;
        }

        private static bool Vazio(string? s) => string.IsNullOrWhiteSpace(s);

        private static string? Texto(JsonElement d, string nome) =>
            d.ValueKind == JsonValueKind.Object && d.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        // A Cakto manda dinheiro ora como numero, ora como texto ("49.90")
        private static decimal? Numero(JsonElement d, string nome)
        {
            if (d.ValueKind != JsonValueKind.Object || !d.TryGetProperty(nome, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Number) return v.GetDecimal();
            return v.ValueKind == JsonValueKind.String && decimal.TryParse(v.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;
        }

        private async Task<string> TokenAsync(CancellationToken ct)
        {
            if (_cache.Acesso is { } a && a.Ate > DateTime.UtcNow) return a.Token;
            using var req = new HttpRequestMessage(HttpMethod.Post, "public_api/token/")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = _o.ClientId!, ["client_secret"] = _o.ClientSecret! })
            };
            // Falhar aqui nunca cobrou ninguem: por isso 424 mesmo quando a Cakto esta fora do ar
            try
            {
                using var resp = await _http.CreateClient(NomeHttpClient).SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode) throw SemAcesso((int)resp.StatusCode);
                var d = await resp.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
                var token = Texto(d, "access_token") ?? throw SemAcesso((int)resp.StatusCode);
                var segundos = Numero(d, "expires_in") ?? 3600;
                _cache.Acesso = (token, DateTime.UtcNow.AddSeconds((double)segundos - 300));
                return token;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                throw SemAcesso(0);
            }
        }

        private CaktoException SemAcesso(int http)
        {
            _logger.LogError("[cakto] ev=sem_acesso http={Http}", http);
            return new CaktoException(424, "CAKTO_ACESSO", "Não deu para entrar na Cakto. Confira a chave de API.");
        }

        private async Task<JsonElement> ChamarAsync(HttpMethod metodo, string caminho, object? corpo, string? idempotencia, CancellationToken ct)
        {
            var token = await TokenAsync(ct);
            using var req = new HttpRequestMessage(metodo, caminho);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (idempotencia != null) req.Headers.TryAddWithoutValidation("X-Idempotency-Key", idempotencia);
            if (corpo != null) req.Content = JsonContent.Create(corpo);
            try
            {
                using var resp = await _http.CreateClient(NomeHttpClient).SendAsync(req, ct);
                var texto = await resp.Content.ReadAsStringAsync(ct);
                if (resp.IsSuccessStatusCode) return JsonSerializer.Deserialize<JsonElement>(texto);
                var http = (int)resp.StatusCode;
                if (resp.StatusCode == HttpStatusCode.Unauthorized) _cache.Acesso = null;
                // O corpo do erro descreve o campo recusado; nao leva cartao (so token) e e cortado para nao encher o log
                _logger.LogWarning("[cakto] ev=erro caminho={Caminho} http={Http} corpo={Corpo}", caminho.Split('?')[0], http,
                    texto.Length > 300 ? texto[..300] : texto);
                throw http switch
                {
                    401 or 403 => new CaktoException(424, "CAKTO_ACESSO", "A Cakto recusou a chave de API."),
                    404 => new CaktoException(404, "CAKTO_NAO_ENCONTRADO", "Não encontrado na Cakto."),
                    429 => new CaktoException(429, "CAKTO_LIMITE", "Muitas cobranças seguidas. Espere um minuto."),
                    // 409: a mesma cobranca ainda esta sendo processada, entao o resultado e desconhecido
                    409 or >= 500 => new CaktoException(502, "CAKTO_SEM_RESPOSTA", "A Cakto não respondeu."),
                    _ => new CaktoException(400, "CAKTO_RECUSOU", "A Cakto recusou a cobrança.")
                };
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                throw new CaktoException(502, "CAKTO_SEM_RESPOSTA", "A Cakto não respondeu.");
            }
        }
    }
}
