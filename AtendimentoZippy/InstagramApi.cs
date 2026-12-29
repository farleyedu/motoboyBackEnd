using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace APIBack.AtendimentoZippy
{
    public sealed record EnvioInstagram(string MensagemId, string? DestinatarioId);

    /// <summary>API do Instagram (login do Instagram). Toda falha vira nulo/falso: quem chama avisa a Gestao.</summary>
    public interface IInstagramApi
    {
        Task<EnvioInstagram?> EnviarAsync(string igsid, string texto, CancellationToken ct = default);
        /// <summary>A unica mensagem no Direct que a Meta permite a quem comentou.</summary>
        Task<EnvioInstagram?> EnviarPorComentarioAsync(string comentarioId, string texto, CancellationToken ct = default);
        Task<bool> ResponderComentarioAsync(string comentarioId, string texto, CancellationToken ct = default);
        /// <summary>Nome, ou "@usuario" quando o perfil nao tem nome.</summary>
        Task<string?> NomeAsync(string igsid, CancellationToken ct = default);
        Task<string?> LinkDoPostAsync(string mediaId, CancellationToken ct = default);
    }

    /// <summary>Credenciais no servidor: Instagram__Token, Instagram__AppSecret e Instagram__VerifyToken.</summary>
    public sealed class InstagramCredenciais(IConfiguration config)
    {
        public string? Token => config["Instagram:Token"];
        public string? AppSecret => config["Instagram:AppSecret"];
        public string? VerifyToken => config["Instagram:VerifyToken"];
        public bool Prontas => !string.IsNullOrWhiteSpace(Token) && !string.IsNullOrWhiteSpace(AppSecret) && !string.IsNullOrWhiteSpace(VerifyToken);

        public bool AssinaturaValida(string? cabecalho, byte[] corpo)
        {
            if (string.IsNullOrWhiteSpace(AppSecret) || cabecalho == null || !cabecalho.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)) return false;
            var esperado = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(AppSecret), corpo));
            return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(esperado), Encoding.ASCII.GetBytes(cabecalho[7..].ToUpperInvariant()));
        }
    }

    public sealed class InstagramApi(HttpClient http, InstagramCredenciais credenciais, ILogger<InstagramApi> logger) : IInstagramApi
    {
        private const string Base = "https://graph.instagram.com/v27.0/";

        public Task<EnvioInstagram?> EnviarAsync(string igsid, string texto, CancellationToken ct = default) => MensagemAsync(new { id = igsid }, texto, ct);

        public Task<EnvioInstagram?> EnviarPorComentarioAsync(string comentarioId, string texto, CancellationToken ct = default) =>
            MensagemAsync(new { comment_id = comentarioId }, texto, ct);

        private async Task<EnvioInstagram?> MensagemAsync(object destinatario, string texto, CancellationToken ct)
        {
            var r = await ChamarAsync(HttpMethod.Post, "me/messages", new { recipient = destinatario, message = new { text = texto } }, ct);
            return Campo(r, "message_id") is { } id ? new EnvioInstagram(id, Campo(r, "recipient_id")) : null;
        }

        public async Task<bool> ResponderComentarioAsync(string comentarioId, string texto, CancellationToken ct = default) =>
            Campo(await ChamarAsync(HttpMethod.Post, $"{Uri.EscapeDataString(comentarioId)}/replies", new { message = texto }, ct), "id") != null;

        public async Task<string?> NomeAsync(string igsid, CancellationToken ct = default)
        {
            var r = await ChamarAsync(HttpMethod.Get, $"{Uri.EscapeDataString(igsid)}?fields=name,username", null, ct);
            return Campo(r, "name") ?? (Campo(r, "username") is { } u ? "@" + u : null);
        }

        public async Task<string?> LinkDoPostAsync(string mediaId, CancellationToken ct = default) =>
            Campo(await ChamarAsync(HttpMethod.Get, $"{Uri.EscapeDataString(mediaId)}?fields=permalink", null, ct), "permalink");

        private static string? Campo(JsonElement? e, string nome) =>
            e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private async Task<JsonElement?> ChamarAsync(HttpMethod metodo, string caminho, object? corpo, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(credenciais.Token)) return null;
            try
            {
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limite.CancelAfter(TimeSpan.FromSeconds(10));
                using var pedido = new HttpRequestMessage(metodo, Base + caminho);
                pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credenciais.Token);
                if (corpo != null) pedido.Content = JsonContent.Create(corpo);
                using var resposta = await http.SendAsync(pedido, limite.Token);
                if (!resposta.IsSuccessStatusCode)
                {
                    logger.LogWarning("[zippy.ig] ev=meta_recusou status={Status} detalhe={Detalhe}", (int)resposta.StatusCode, await resposta.Content.ReadAsStringAsync(limite.Token));
                    return null;
                }
                return await resposta.Content.ReadFromJsonAsync<JsonElement>(limite.Token);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("[zippy.ig] ev=meta_falhou erro={Erro}", ex.GetType().Name);
                return null;
            }
        }
    }
}
