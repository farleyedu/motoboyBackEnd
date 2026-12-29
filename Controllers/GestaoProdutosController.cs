using System.Text.Json;
using APIBack.DTOs.Common;
using APIBack.GestaoProdutos;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>
    /// Produtos digitais da loja (apps de assinatura, Cartinhas e os criados no painel). Cada loja só enxerga o sistema cadastrado para ELA; a Zippy
    /// não vê o de ninguém por aqui. Repassa ao servidor dos produtos; nada fica no banco da Zippy.
    /// </summary>
    [ApiController]
    [Route("api/gestao/produtos")]
    public sealed class GestaoProdutosController(IProdutosDigitaisService produtos) : GestaoControllerBase
    {
        /// <summary>A loja atual tem produtos para esta pessoa cuidar? O menu do painel pergunta antes de mostrar o item.</summary>
        [HttpGet("acesso")]
        public IActionResult Acesso() => !CurrentUserId.HasValue ? UnauthorizedResponse() : Ok(ApiResponse<object>.Ok(new { vende = PodeVer() }));

        [HttpGet]
        public async Task<IActionResult> Obter() => Barrar() ?? Responder(await produtos.EstadoAsync(Loja, HttpContext.RequestAborted));

        [HttpPost("acao/{*rota}")]
        public async Task<IActionResult> Acao(string rota, [FromBody] JsonElement corpo) =>
            Barrar() ?? Responder(await produtos.AcaoAsync(Loja, rota, corpo, CurrentUserId!.Value, HttpContext.RequestAborted));

        [HttpPost("arquivo")]
        [RequestSizeLimit(ProdutosDigitaisService.TetoPdf + 1024)]
        public async Task<IActionResult> Arquivo()
        {
            if (Barrar() is { } barrado) return barrado;
            if (Request.ContentType is not { } tipo || !ProdutosDigitaisService.Tipos.Contains(tipo)) return StatusCode(415, ApiResponse<object>.Fail("Envie um PDF ou uma foto."));
            // O arquivo inteiro chega primeiro ao disco daqui: a internet lenta de quem envia nao segura a conexao com o servidor dos produtos, que tem prazo.
            Request.EnableBuffering();
            await Request.Body.CopyToAsync(Stream.Null, HttpContext.RequestAborted);
            Request.Body.Position = 0;
            return Responder(await produtos.EnviarArquivoAsync(Loja, Request.Body, tipo, CurrentUserId!.Value, HttpContext.RequestAborted));
        }

        private Guid Loja => CurrentEstabelecimentoId ?? Guid.Empty;

        private bool PodeVer() => produtos.Vende(Loja) && HasAnyPermission(("Configuracoes", "configurar"));

        private IActionResult? Barrar()
        {
            Response.Headers.CacheControl = "no-store";
            return !CurrentUserId.HasValue ? UnauthorizedResponse() : !PodeVer() ? ForbiddenResponse() : null;
        }

        private IActionResult Responder(ProdutosResultado r) => r.Ok
            ? Ok(ApiResponse<object>.Ok(new { gestorUrl = produtos.GestorUrl(Loja), dados = r.Dados }))
            : StatusCode(r.Status, ApiResponse<object>.Fail(r.Erro ?? "Algo deu errado. Tente de novo.", r.Codigo, r.Dados));
    }
}
