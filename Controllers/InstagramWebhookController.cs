using System.IO;
using System.Text.Json;
using APIBack.AtendimentoZippy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>Avisos do Instagram do perfil da Zippy (Direct e comentários).</summary>
    [ApiController]
    [Route("ig/webhook")]
    public sealed class InstagramWebhookController(InstagramCredenciais credenciais, IAtendimentoInstagram atendimento) : ControllerBase
    {
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Verificar([FromQuery(Name = "hub.mode")] string? modo, [FromQuery(Name = "hub.verify_token")] string? token,
            [FromQuery(Name = "hub.challenge")] string? desafio) =>
            modo == "subscribe" && !string.IsNullOrWhiteSpace(credenciais.VerifyToken) && token == credenciais.VerifyToken
                ? Content(desafio ?? "", "text/plain")
                : StatusCode(403);

        [HttpPost]
        [AllowAnonymous]
        [RequestSizeLimit(1_000_000)]
        public async Task<IActionResult> Receber()
        {
            using var memoria = new MemoryStream();
            await Request.Body.CopyToAsync(memoria, HttpContext.RequestAborted);
            var corpo = memoria.ToArray();
            if (!credenciais.AssinaturaValida(Request.Headers["X-Hub-Signature-256"].ToString(), corpo)) return Unauthorized();
            using var documento = JsonDocument.Parse(corpo);
            // Sem o token do pedido: se a Meta desistir de esperar, a resposta ainda sai uma vez.
            await atendimento.ReceberAsync(documento.RootElement, CancellationToken.None);
            return Ok();
        }
    }
}
