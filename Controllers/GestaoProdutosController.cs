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
        public async Task<IActionResult> Acesso()
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            var ct = HttpContext.RequestAborted;
            var vende = await PodeVerAsync();
            // emPreparo: tem o ZippyClick, mas a Zippy ainda nao liberou os produtos dela.
            return Ok(ApiResponse<object>.Ok(new { vende, emPreparo = !vende && TemPermissao && await produtos.EmPreparoAsync(Loja, ct) }));
        }

        [HttpGet]
        public async Task<IActionResult> Obter() => await BarrarAsync() ?? Responder(await produtos.EstadoAsync(Loja, HttpContext.RequestAborted));

        [HttpPost("acao/{*rota}")]
        public async Task<IActionResult> Acao(string rota, [FromBody] JsonElement corpo) =>
            await BarrarAsync() ?? Responder(await produtos.AcaoAsync(Loja, rota, corpo, CurrentUserId!.Value, HttpContext.RequestAborted));

        [HttpPost("arquivo")]
        [RequestSizeLimit(ProdutosDigitaisService.TetoPdf + 1024)]
        public async Task<IActionResult> Arquivo()
        {
            if (await BarrarAsync() is { } barrado) return barrado;
            if (Request.ContentType is not { } tipo || !ProdutosDigitaisService.Tipos.Contains(tipo)) return StatusCode(415, ApiResponse<object>.Fail("Envie um PDF ou uma foto."));
            // O arquivo inteiro chega primeiro ao disco daqui: a internet lenta de quem envia nao segura a conexao com o servidor dos produtos, que tem prazo.
            Request.EnableBuffering();
            await Request.Body.CopyToAsync(Stream.Null, HttpContext.RequestAborted);
            Request.Body.Position = 0;
            return Responder(await produtos.EnviarArquivoAsync(Loja, Request.Body, tipo, CurrentUserId!.Value, HttpContext.RequestAborted));
        }

        private Guid Loja => CurrentEstabelecimentoId ?? Guid.Empty;

        private bool TemPermissao => HasAnyPermission(("Configuracoes", "configurar"));

        private async Task<bool> PodeVerAsync() => TemPermissao && await produtos.AtendeAsync(Loja, HttpContext.RequestAborted);

        private async Task<IActionResult?> BarrarAsync()
        {
            Response.Headers.CacheControl = "no-store";
            return !CurrentUserId.HasValue ? UnauthorizedResponse() : !await PodeVerAsync() ? ForbiddenResponse() : null;
        }

        private IActionResult Responder(ProdutosResultado r) => r.Ok
            ? Ok(ApiResponse<object>.Ok(new { gestorUrl = produtos.GestorUrl(Loja), dados = r.Dados }))
            : StatusCode(r.Status, ApiResponse<object>.Fail(r.Erro ?? "Algo deu errado. Tente de novo.", r.Codigo, r.Dados));
    }
}
