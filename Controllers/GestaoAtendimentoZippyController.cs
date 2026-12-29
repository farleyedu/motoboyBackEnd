using APIBack.AtendimentoZippy;
using APIBack.DTOs.Common;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>Gestão > Interessados na Zippy: conversas do atendimento automático e os textos dele. Só o dono da plataforma.</summary>
    [ApiController]
    [Route("api/gestao/atendimento-zippy")]
    public sealed class GestaoAtendimentoZippyController(IAtendimentoZippyPainel painel) : GestaoControllerBase
    {
        [HttpGet("config")]
        public Task<IActionResult> Config() => Fazer(painel.ConfigAsync);

        [HttpPut("config")]
        public Task<IActionResult> Salvar([FromBody] SalvarConfigBody body) => Fazer(ct => painel.SalvarAsync(body, CurrentUserId!.Value, ct));

        [HttpGet("conversas")]
        public Task<IActionResult> Conversas() => Fazer(painel.ListarAsync);

        [HttpGet("resumo")]
        public Task<IActionResult> Resumo() => Fazer(painel.ResumoAsync);

        [HttpGet("conversas/{id:guid}")]
        public Task<IActionResult> Conversa(Guid id) => Fazer(ct => painel.DetalheAsync(id, ct));

        [HttpPost("conversas/{id:guid}/responder")]
        public Task<IActionResult> Responder(Guid id, [FromBody] ResponderBody body) => Fazer(ct => painel.ResponderAsync(id, body.Texto, CurrentUserId!.Value, ct));

        [HttpPost("conversas/{id:guid}/encerrar")]
        public Task<IActionResult> Encerrar(Guid id) => Fazer(ct => painel.EncerrarAsync(id, ct));

        [HttpPost("conversas/{id:guid}/vista")]
        public Task<IActionResult> Vista(Guid id) => Fazer(ct => painel.VistaAsync(id, ct));

        private async Task<IActionResult> Fazer<T>(Func<CancellationToken, Task<T>> acao)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            try { return Ok(ApiResponse<T>.Ok(await acao(HttpContext.RequestAborted))); }
            catch (ZippyPainelException ex) { return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message)); }
        }
    }
}
