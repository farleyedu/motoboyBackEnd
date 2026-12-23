using System.Text.Json;
using APIBack.DTOs.Common;
using APIBack.GestaoProdutos;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>Gestão > Produtos (apps de assinatura e Cartinhas). Só o dono da plataforma. Repassa ao servidor dos produtos; nada fica no banco da Zippy.</summary>
    [ApiController]
    [Route("api/gestao/produtos")]
    public sealed class GestaoProdutosController(IProdutosDigitaisService produtos) : GestaoControllerBase
    {
        [HttpGet]
        public async Task<IActionResult> Obter() => Barrar() ?? Responder(await produtos.EstadoAsync(HttpContext.RequestAborted));

        [HttpPost("acao/{*rota}")]
        public async Task<IActionResult> Acao(string rota, [FromBody] JsonElement corpo) =>
            Barrar() ?? Responder(await produtos.AcaoAsync(rota, corpo, CurrentUserId!.Value, HttpContext.RequestAborted));

        [HttpPost("arquivo")]
        [RequestSizeLimit(ProdutosDigitaisService.TetoPdf + 1024)]
        public async Task<IActionResult> Arquivo()
        {
            if (Barrar() is { } barrado) return barrado;
            if (Request.ContentType != "application/pdf") return StatusCode(415, ApiResponse<object>.Fail("Envie um PDF."));
            return Responder(await produtos.EnviarPdfAsync(Request.Body, CurrentUserId!.Value, HttpContext.RequestAborted));
        }

        private IActionResult? Barrar()
        {
            Response.Headers.CacheControl = "no-store";
            return !CurrentUserId.HasValue ? UnauthorizedResponse() : !CurrentIsPlatformAdmin ? ForbiddenResponse() : null;
        }

        private IActionResult Responder(ProdutosResultado r) => r.Ok
            ? Ok(ApiResponse<object>.Ok(new { gestorUrl = produtos.GestorUrl, dados = r.Dados }))
            : StatusCode(r.Status, ApiResponse<object>.Fail(r.Erro ?? "Algo deu errado. Tente de novo.", r.Codigo, r.Dados));
    }
}
