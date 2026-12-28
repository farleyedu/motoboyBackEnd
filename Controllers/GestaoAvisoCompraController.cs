using APIBack.DTOs.Common;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>Gestão > Plataforma > Aviso da compra: a mensagem que leva o link a quem pagou. Só o dono da plataforma vê e muda.</summary>
    [ApiController]
    [Route("api/gestao/aviso-compra")]
    public sealed class GestaoAvisoCompraController(IAvisoCompraPainelService service) : GestaoControllerBase
    {
        public sealed record LigarBody(bool Ligado);
        public sealed record NumeroBody(Guid CanalId);
        public sealed record LojaBody(bool Parada);
        public sealed record TesteBody(string? Telefone, Guid Referencia);

        [HttpGet]
        public Task<IActionResult> Obter() => Fazer(ct => service.ObterAsync(ct));

        [HttpPut("ligado")]
        public Task<IActionResult> Ligar([FromBody] LigarBody b) => Fazer(ct => service.LigarAsync(b.Ligado, CurrentUserId!.Value, ct));

        [HttpPut("numero")]
        public Task<IActionResult> Numero([FromBody] NumeroBody b) => Fazer(ct => service.EscolherNumeroAsync(b.CanalId, CurrentUserId!.Value, ct));

        [HttpPut("lojas/{id:guid}")]
        public Task<IActionResult> Loja(Guid id, [FromBody] LojaBody b) => Fazer(ct => service.PararLojaAsync(id, b.Parada, CurrentUserId!.Value, ct));

        [HttpPost("teste")]
        public Task<IActionResult> Teste([FromBody] TesteBody b) => Fazer(ct => service.TestarAsync(b.Telefone, b.Referencia, CurrentUserId!.Value, ct));

        private async Task<IActionResult> Fazer<T>(Func<CancellationToken, Task<T>> acao)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            try { return Ok(ApiResponse<T>.Ok(await acao(HttpContext.RequestAborted))); }
            catch (PagamentoException ex) { return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message, ex.Codigo, ex.Detalhes)); }
        }
    }
}
