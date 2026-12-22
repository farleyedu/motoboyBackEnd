using System;
using System.IO;
using System.Text.Json;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace APIBack.Seguranca
{
    /// <summary>
    /// Rate limit dos endpoints de autenticacao (login, refresh, esqueci-senha). Particiona por IP e, quando o corpo
    /// traz e-mail, por IP+e-mail, para travar forca-bruta tanto por origem quanto por conta. O IP real vem do
    /// X-Forwarded-For apenas quando a conexao chega do proxy (rede privada, reaproveitando
    /// <see cref="APIBack.Controllers.LimitePublicoDoCardapio.EnderecoEncaminhado"/>); conexao direta usa o endereco
    /// da conexao, entao o cabecalho nao pode ser forjado por quem acessa direto.
    /// </summary>
    public static class RateLimitAutenticacao
    {
        public const string Politica = "auth";
        public const int MaxTentativas = 5;
        public static readonly TimeSpan Janela = TimeSpan.FromMinutes(5);

        internal const string ChaveEmailItem = "auth-email";
        private const long TamanhoMaximoCorpo = 8 * 1024;

        /// <summary>Chave da particao: "ip" quando nao ha e-mail no corpo, "ip|email" quando ha.</summary>
        public static string ChaveDeParticao(HttpContext contexto)
        {
            var ip = APIBack.Controllers.LimitePublicoDoCardapio.EnderecoEncaminhado(contexto, contexto.Connection.RemoteIpAddress)
                     ?? contexto.Connection.RemoteIpAddress?.ToString()
                     ?? "desconhecido";
            var email = contexto.Items.TryGetValue(ChaveEmailItem, out var valor) ? valor as string : null;
            return string.IsNullOrEmpty(email) ? ip : $"{ip}|{email}";
        }

        public static RateLimitPartition<string> Particionar(HttpContext contexto) =>
            RateLimitPartition.GetFixedWindowLimiter(
                ChaveDeParticao(contexto),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = MaxTentativas,
                    Window = Janela,
                    QueueLimit = 0
                });

        /// <summary>Le o campo "email"/"Email" de um corpo JSON; devolve normalizado (trim + minusculas) ou nulo.</summary>
        internal static string? ExtrairEmail(byte[]? corpo)
        {
            if (corpo is null || corpo.Length == 0) return null;
            try
            {
                using var doc = JsonDocument.Parse(corpo);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
                foreach (var nome in new[] { "email", "Email" })
                {
                    if (doc.RootElement.TryGetProperty(nome, out var prop) && prop.ValueKind == JsonValueKind.String)
                    {
                        var email = prop.GetString();
                        return string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
                    }
                }
            }
            catch (JsonException)
            {
                // Corpo invalido: cai para o limite so por IP.
            }
            return null;
        }

        /// <summary>
        /// Coleta o e-mail do corpo das rotas de login/esqueci-senha e guarda em <c>HttpContext.Items</c> para o
        /// particionador. Precisa rodar antes de <c>UseRateLimiter</c>. Reposiciona o corpo para o model binding ler depois.
        /// </summary>
        public sealed class EmailMiddleware
        {
            private readonly RequestDelegate _next;
            public EmailMiddleware(RequestDelegate next) => _next = next;

            public async Task InvokeAsync(HttpContext context)
            {
                if (HttpMethods.IsPost(context.Request.Method) && EhRotaComEmail(context.Request.Path))
                {
                    var email = await LerEmailAsync(context.Request);
                    if (!string.IsNullOrEmpty(email)) context.Items[ChaveEmailItem] = email;
                }

                await _next(context);
            }

            private static bool EhRotaComEmail(PathString path) =>
                path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/api/auth/esqueci-senha", StringComparison.OrdinalIgnoreCase);

            private static async Task<string?> LerEmailAsync(HttpRequest request)
            {
                if (request.ContentLength is null or 0 or > TamanhoMaximoCorpo) return null;
                if (request.ContentType is null || !request.ContentType.Contains("json", StringComparison.OrdinalIgnoreCase)) return null;

                try
                {
                    request.EnableBuffering();
                    using var ms = new MemoryStream();
                    await request.Body.CopyToAsync(ms);
                    if (request.Body.CanSeek) request.Body.Position = 0;
                    return ExtrairEmail(ms.ToArray());
                }
                catch
                {
                    if (request.Body.CanSeek) request.Body.Position = 0;
                    return null;
                }
            }
        }
    }
}
