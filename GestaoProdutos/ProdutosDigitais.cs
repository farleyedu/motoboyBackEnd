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
        /// <summary>Endereco do servidor dos produtos desta loja: as previas e as fotos do painel abrem dele. Null = nao configurado.</summary>
        string? GestorUrl(Guid loja);
        /// <summary>Ha um sistema de produtos cadastrado para esta loja.</summary>
        bool Vende(Guid loja);
        /// <summary>A loja cuida de produtos aqui: a do sistema ou uma que a Gestao liberou (mesmo parada, para cuidar de quem ja comprou).</summary>
        Task<bool> AtendeAsync(Guid loja, CancellationToken ct);
        /// <summary>Tem o modulo do ZippyClick, mas a Gestao ainda nao liberou.</summary>
        Task<bool> EmPreparoAsync(Guid loja, CancellationToken ct);
        /// <summary>O que o "Para operar" confere: produto publicado, compra de teste, pagina e pixel.</summary>
        Task<ProdutosResultado> FatosAsync(Guid loja, CancellationToken ct);
        Task<ProdutosResultado> EstadoAsync(Guid loja, CancellationToken ct);
        Task<ProdutosResultado> AcaoAsync(Guid loja, string rota, JsonElement corpo, int usuarioId, CancellationToken ct);
        Task<ProdutosResultado> EnviarArquivoAsync(Guid loja, Stream arquivo, string tipo, int usuarioId, CancellationToken ct);
    }

    /// <summary>
    /// Produtos da loja: os apps de assinatura, as Cartinhas e os criados no painel, que tem servidor e banco proprios. A Zippy so repassa, de servidor para servidor,
    /// uma lista fechada de rotas, e sempre para o sistema da loja que pediu. O endereco vem do sistema ja cadastrado em <c>Payments:Apps:Sistemas</c> e a senha e tirada da chave dele
    /// (HMAC), entao nao ha segredo novo e a chave de cobrar nunca sai daqui.
    /// </summary>
    public sealed class ProdutosDigitaisService(IHttpClientFactory http, IOptions<AppsPagamentosOptions> apps, ILogger<ProdutosDigitaisService> log,
        ILojasZippyClickService? liberadas = null) : IProdutosDigitaisService
    {
        public const string Cliente = "produtos-digitais";
        public const string Cabecalho = "X-Zippy-Gestor";
        /// <summary>Nas portas por loja: de qual loja e o pedido. Vale so com a senha feita para ela.</summary>
        public const string CabecalhoLoja = "X-Zippy-Loja";
        public const long TetoPdf = 100L * 1024 * 1024;
        /// <summary>Um arquivo grande demora mais que as outras chamadas.</summary>
        private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(100), PrazoDoArquivo = TimeSpan.FromMinutes(10), PrazoDosFatos = TimeSpan.FromSeconds(5);

        /// <summary>O que o painel pode pedir. Conta que recebe, senha e convite ficam de fora de proposito.</summary>
        public static readonly IReadOnlySet<string> Rotas = new HashSet<string>(StringComparer.Ordinal)
        {
            "contato", "contato/desfazer", "salvar", "precos", "pdf", "pdf/mudar", "liberar", "recuperar", "conferir-conta", "conta/assinaturas",
            "produto/salvar", "produto/situacao", "produto/duplicar", "produto/aparencia", "produto/cria-loja", "acesso/link",
            "oferta/listar", "oferta/salvar", "oferta/ligar", "oferta/ordem", "oferta/tirar", "oferta/regras", "oferta/devolver",
            "aviso/mandar", "ligacao/ver", "ligacao/salvar", "ligacao/segredo", "ligacao/testar", "ligacao/reenviar",
            "pixel/ver", "pixel/salvar", "pixel/tirar"
        };

        /// <summary>O que a loja parada ainda pode fazer: ver e cuidar de quem ja comprou. Criar, mudar e publicar esperam ela voltar.</summary>
        public static readonly IReadOnlySet<string> RotasDaParada = new HashSet<string>(StringComparer.Ordinal)
        {
            "liberar", "recuperar", "conferir-conta", "conta/assinaturas", "acesso/link", "oferta/listar", "oferta/devolver", "aviso/mandar", "ligacao/ver", "pixel/ver"
        };

        /// <summary>Arquivo de entrega e foto do produto. O servidor dos produtos confere o conteudo e o tamanho de cada um.</summary>
        public static readonly IReadOnlySet<string> Tipos = new HashSet<string>(StringComparer.Ordinal) { "application/pdf", "image/jpeg", "image/png", "image/webp" };

        private AppSistema? Sistema(Guid loja) => apps.Value.Ligados.FirstOrDefault(s => s.IdEstabelecimento == loja);
        public string? GestorUrl(Guid loja) => (Sistema(loja) ?? apps.Value.DasLojas)?.RetornoUrl;
        public bool Vende(Guid loja) => Sistema(loja) != null;

        public static string Senha(string chave) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(chave), Encoding.UTF8.GetBytes("gestor-v1"))).ToLowerInvariant();

        /// <summary>A loja entra na conta da senha: a de uma loja nao abre outra, nem as portas antigas, que sao so da loja do sistema.</summary>
        public static string SenhaDaLoja(string chave, Guid loja) =>
            Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(chave), Encoding.UTF8.GetBytes("loja-v1:" + loja.ToString("D")))).ToLowerInvariant();

        public async Task<bool> AtendeAsync(Guid loja, CancellationToken ct) => Vende(loja) || await LiberadaAsync(loja, ct) != null;

        public async Task<bool> EmPreparoAsync(Guid loja, CancellationToken ct) =>
            liberadas != null && !await AtendeAsync(loja, ct) && await liberadas.TemModuloAsync(loja, ct);

        private Task<LojaZippyClick?> LiberadaAsync(Guid loja, CancellationToken ct) =>
            liberadas == null || apps.Value.DasLojas == null ? Task.FromResult<LojaZippyClick?>(null) : liberadas.ObterAsync(loja, ct);

        public Task<ProdutosResultado> EstadoAsync(Guid loja, CancellationToken ct) => ChamarAsync(loja, HttpMethod.Get, "estado", null, ct);

        public Task<ProdutosResultado> FatosAsync(Guid loja, CancellationToken ct) => ChamarAsync(loja, HttpMethod.Get, "fatos", null, ct, PrazoDosFatos);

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
            var dela = Sistema(loja);
            var liberada = dela == null ? await LiberadaAsync(loja, ct) : null;
            if ((dela ?? (liberada == null ? null : apps.Value.DasLojas)) is not { } s) return new(503, null, "Os produtos ainda não estão ligados à Zippy.", "nao_configurado");
            if (liberada is { Cria: false } && metodo != HttpMethod.Get && !RotasDaParada.Contains(rota))
                return new(403, null, "Esta loja está parada: não dá para criar nem mudar produtos agora. Quem já comprou continua com acesso.", "loja_parada");
            // As outras lojas tem portas proprias. Um servidor de produtos antigo nao as conhece e recusa: nunca mostra os produtos da loja do sistema.
            using var pedido = new HttpRequestMessage(metodo, new Uri(new Uri(new Uri(s.RetornoUrl!).GetLeftPart(UriPartial.Authority)), (liberada == null ? "/api/gestor/" : "/api/loja/") + rota)) { Content = corpo };
            pedido.Headers.Add(Cabecalho, liberada == null ? Senha(s.Chave!) : SenhaDaLoja(s.Chave!, loja));
            if (liberada != null) pedido.Headers.Add(CabecalhoLoja, loja.ToString("D"));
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
                if (liberada != null && (status is 401 or 404) && rota == "estado")
                    return new(503, null, "Os produtos desta loja ainda estão sendo preparados.", "em_preparo");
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
            services.AddScoped<APIBack.Service.IFatosZippyClickLeitor, FatosZippyClickLeitor>();
            services.AddScoped<APIBack.Payments.Conexao.IAssinaturasDaConta, AssinaturasDosProdutos>();
            return services.AddScoped<IProdutosDigitaisService, ProdutosDigitaisService>();
        }
    }
}
