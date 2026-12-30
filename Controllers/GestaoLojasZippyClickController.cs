using APIBack.DTOs.Common;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>Gestão > Plataforma > Lojas do ZippyClick: quais lojas podem ter os próprios produtos. Só o dono da plataforma vê e muda.</summary>
    [ApiController]
    [Route("api/gestao/lojas-zippyclick")]
    public sealed class GestaoLojasZippyClickController(ILojasZippyClickService lojas) : GestaoControllerBase
    {
        public sealed record LojaBody(bool Ligada);

        [HttpGet]
        public Task<IActionResult> Listar() => Fazer(_ => Task.CompletedTask);

        /// <summary>Ligar uma loja nova libera; desligar só para de criar e vender, e quem já comprou continua com o que é seu.</summary>
        [HttpPut("{id:guid}")]
        public Task<IActionResult> Definir(Guid id, [FromBody] LojaBody b) => Fazer(ct => lojas.DefinirAsync(id, b.Ligada, CurrentUserId!.Value, ct));

        private async Task<IActionResult> Fazer(Func<CancellationToken, Task> acao)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            var ct = HttpContext.RequestAborted;
            try
            {
                await acao(ct);
                return Ok(ApiResponse<IReadOnlyList<LojaZippyClickView>>.Ok(await lojas.ListarAsync(ct)));
            }
            catch (PagamentoException ex) { return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message, ex.Codigo, ex.Detalhes)); }
        }
    }
}
