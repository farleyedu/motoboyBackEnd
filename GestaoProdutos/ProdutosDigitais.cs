using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using APIBack.Payments.Apps;
using Microsoft.Extensions.Options;

namespace APIBack.GestaoProdutos
{
    /// <summary>Resposta do sistema dos produtos, ja traduzida: nunca devolve 401 (derrubaria a sessao do painel).</summary>
    public sealed record ProdutosResultado(int Status, JsonElement? Dados, string? Erro, string? Codigo = null)
    {
        public bool Ok => Status is >= 200 and < 300;
    }

    public interface IProdutosDigitaisService
    {
        /// <summary>Endereco do Gestor antigo, para o que continua la (conectar a conta que recebe). Null = nao configurado.</summary>
        string? GestorUrl(Guid loja);
        /// <summary>Ha um sistema de produtos cadastrado para esta loja.</summary>
        bool Vende(Guid loja);
        Task<ProdutosResultado> EstadoAsync(Guid loja, CancellationToken ct);
        Task<ProdutosResultado> AcaoAsync(Guid loja, string rota, JsonElement corpo, int usuarioId, CancellationToken ct);
        Task<ProdutosResultado> EnviarArquivoAsync(Guid loja, Stream arquivo, string tipo, int usuarioId, CancellationToken ct);
    }

    /// <summary>
    /// Produtos da loja: os apps de assinatura, as Cartinhas e os criados no painel, que tem servidor e banco proprios. A Zippy so repassa, de servidor para servidor,
    /// uma lista fechada de rotas, e sempre para o sistema da loja que pediu. O endereco vem do sistema ja cadastrado em <c>Payments:Apps:Sistemas</c> e a senha e tirada da chave dele
    /// (HMAC), entao nao ha segredo novo e a chave de cobrar nunca sai daqui.
    /// </summary>
    public sealed class ProdutosDigitaisService(IHttpClientFactory http, IOptions<AppsPagamentosOptions> apps, ILogger<ProdutosDigitaisService> log) : IProdutosDigitaisService
    {
        public const string Cliente = "produtos-digitais";
        public const string Cabecalho = "X-Zippy-Gestor";
        public const long TetoPdf = 100L * 1024 * 1024;
        /// <summary>Um arquivo grande demora mais que as outras chamadas.</summary>
        private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(100), PrazoDoArquivo = TimeSpan.FromMinutes(10);

        /// <summary>O que o painel pode pedir. Conta que recebe, senha e convite ficam de fora de proposito.</summary>
        public static readonly IReadOnlySet<string> Rotas = new HashSet<string>(StringComparer.Ordinal)
        {
            "contato", "contato/desfazer", "salvar", "precos", "pdf", "pdf/mudar", "liberar", "recuperar", "conferir-conta", "conta/assinaturas",
            "produto/salvar", "produto/situacao", "produto/duplicar", "produto/aparencia", "acesso/link",
            "oferta/listar", "oferta/salvar", "oferta/ligar", "oferta/ordem", "oferta/tirar", "oferta/regras", "oferta/devolver",
            "aviso/mandar", "ligacao/ver", "ligacao/salvar", "ligacao/segredo", "ligacao/testar", "ligacao/reenviar",
            "pixel/ver", "pixel/salvar", "pixel/tirar"
        };

        /// <summary>Arquivo de entrega e foto do produto. O servidor dos produtos confere o conteudo e o tamanho de cada um.</summary>
        public static readonly IReadOnlySet<string> Tipos = new HashSet<string>(StringComparer.Ordinal) { "application/pdf", "image/jpeg", "image/png", "image/webp" };

        private AppSistema? Sistema(Guid loja) => apps.Value.Ligados.FirstOrDefault(s => s.IdEstabelecimento == loja);
        public string? GestorUrl(Guid loja) => Sistema(loja)?.RetornoUrl;
        public bool Vende(Guid loja) => Sistema(loja) != null;

        public static string Senha(string chave) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(chave), Encoding.UTF8.GetBytes("gestor-v1"))).ToLowerInvariant();

        public Task<ProdutosResultado> EstadoAsync(Guid loja, CancellationToken ct) => ChamarAsync(loja, HttpMethod.Get, "estado", null, ct);

        public Task<ProdutosResultado> AcaoAsync(Guid loja, string rota, JsonElement corpo, int usuarioId, CancellationToken ct)
        {
            if (!Rotas.Contains(rota)) return Task.FromResult(new ProdutosResultado(404, null, "Essa ação não existe."));
            if (corpo.ValueKind != JsonValueKind.Object) return Task.FromResult(new ProdutosResultado(400, null, "Dados inválidos."));
            log.LogInformation("Gestão de produtos: usuário {Usuario} da loja {Loja} pediu {Rota}", usuarioId, loja, rota);
            return ChamarAsync(loja, HttpMethod.Post, rota, new StringContent(corpo.GetRawText(), Encoding.UTF8, "application/json"), ct);
        }

        public Task<ProdutosResultado> EnviarArquivoAsync(Guid loja, Stream arquivo, string tipo, int usuarioId, CancellationToken ct)
        {
            log.LogInformation("Gestão de produtos: usuário {Usuario} da loja {Loja} enviou {Tipo}", usuarioId, loja, tipo);
            var corpo = new StreamContent(arquivo);
            corpo.Headers.ContentType = new MediaTypeHeaderValue(tipo);
            return ChamarAsync(loja, HttpMethod.Post, "arquivo", corpo, ct, PrazoDoArquivo);
        }

        private async Task<ProdutosResultado> ChamarAsync(Guid loja, HttpMethod metodo, string rota, HttpContent? corpo, CancellationToken ct, TimeSpan? prazo = null)
        {
            if (Sistema(loja) is not { } s) return new(503, null, "Os produtos ainda não estão ligados à Zippy.", "nao_configurado");
            using var pedido = new HttpRequestMessage(metodo, new Uri(new Uri(new Uri(s.RetornoUrl!).GetLeftPart(UriPartial.Authority)), "/api/gestor/" + rota)) { Content = corpo };
            pedido.Headers.Add(Cabecalho, Senha(s.Chave!));
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(prazo ?? Prazo);
            try
            {
                using var r = await http.CreateClient(Cliente).SendAsync(pedido, limite.Token);
                var texto = await r.Content.ReadAsStringAsync(limite.Token);
                JsonElement? dados = null;
                try { using var d = JsonDocument.Parse(texto); dados = d.RootElement.Clone(); } catch (JsonException) { }
                if (r.IsSuccessStatusCode && dados != null) return new(200, dados, null);

                var status = (int)r.StatusCode;
                var erro = dados is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty("erro", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                // 401 = o servidor dos produtos ainda nao tem esta porta, ou a chave dos dois lados nao bate.
                if (status == 401) return new(502, null, "O servidor dos produtos não reconheceu a Zippy.", "sem_acesso");
                if (erro != null && status is >= 400 and < 500) return new(status, dados, erro);
                log.LogWarning("Gestão de produtos: {Rota} respondeu {Status}", rota, status);
                return new(502, null, erro ?? "O servidor dos produtos não respondeu direito. Tente de novo.", "fora_do_ar");
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                log.LogWarning(ex, "Gestão de produtos: {Rota} sem resposta", rota);
                return new(502, null, "O servidor dos produtos não respondeu. Tente de novo.", "fora_do_ar");
            }
        }
    }

    public static class ProdutosDigitaisRegistro
    {
        public static IServiceCollection AddProdutosDigitais(this IServiceCollection services)
        {
            // Sem seguir redirecionamento: o cabecalho com a senha nunca vai para outro endereco.
            // O prazo e de cada chamada: o envio de arquivo espera mais que as outras.
            services.AddHttpClient(ProdutosDigitaisService.Cliente, c => c.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            services.AddScoped<ContaQueRecebeService>();
            services.AddScoped<APIBack.Payments.Conexao.IAssinaturasDaConta, AssinaturasDosProdutos>();
            return services.AddScoped<IProdutosDigitaisService, ProdutosDigitaisService>();
        }
    }
}
