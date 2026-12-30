using APIBack.DTOs.Common;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace APIBack.Controllers
{
    /// <summary>Gestão > Plataforma > Lojas do ZippyClick: quais lojas podem ter os próprios produtos. Só o dono da plataforma vê e muda.</summary>
    [ApiController]
    [Route("api/gestao/lojas-zippyclick")]
    public sealed class GestaoLojasZippyClickController(ILojasZippyClickService lojas, IAppsPagamentosService pagamentos, AppSistemaAtual atual,
        IOptions<AppsPagamentosOptions> apps) : GestaoControllerBase
    {
        public sealed record LojaBody(bool Ligada);
        public sealed record CancelarTodasBody(int Quantidade);

        [HttpGet]
        public Task<IActionResult> Listar() => Fazer(_ => Task.CompletedTask);

        /// <summary>Ligar uma loja nova libera; desligar só para de criar e vender, e quem já comprou continua com o que é seu.</summary>
        [HttpPut("{id:guid}")]
        public Task<IActionResult> Definir(Guid id, [FromBody] LojaBody b) => Fazer(ct => lojas.DefinirAsync(id, b.Ligada, CurrentUserId!.Value, ct));

        /// <summary>Quantas assinaturas da loja ainda podem cobrar. Pergunta ao Mercado Pago na hora.</summary>
        [HttpGet("{id:guid}/assinaturas")]
        public Task<IActionResult> Assinaturas(Guid id) => NaLoja(id, ct => pagamentos.AssinaturasDaLojaAsync(ct));

        /// <summary>Em caso de golpe: cancela todas. Leva a quantidade que a pessoa viu, e nada acontece se ela mudou.</summary>
        [HttpPost("{id:guid}/assinaturas/cancelar")]
        public Task<IActionResult> CancelarAssinaturas(Guid id, [FromBody] CancelarTodasBody b) =>
            NaLoja(id, ct => pagamentos.CancelarTodasAsync(b.Quantidade, CurrentUserId!.Value, ct));

        private Task<IActionResult> NaLoja(Guid id, Func<CancellationToken, Task<AssinaturasDaLojaDto>> acao) => Responder(async ct =>
        {
            // A loja principal nao entra: as assinaturas dela nao se param por aqui.
            if (apps.Value.Ligados.Any(s => s.IdEstabelecimento == id)) throw PagamentoException.Estado("Esta é a loja principal: ela já vende e não muda por aqui.");
            atual.Loja = await lojas.ObterAsync(id, ct) ?? throw PagamentoException.NaoEncontrado("Esta loja ainda não foi liberada.");
            atual.Sistema = apps.Value.DasLojas;
            return await acao(ct);
        });

        private Task<IActionResult> Fazer(Func<CancellationToken, Task> acao) => Responder(async ct =>
        {
            await acao(ct);
            return await lojas.ListarAsync(ct);
        });

        private async Task<IActionResult> Responder<T>(Func<CancellationToken, Task<T>> acao)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            try
            {
                return Ok(ApiResponse<T>.Ok(await acao(HttpContext.RequestAborted)));
            }
            catch (PagamentoException ex) { return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message, ex.Codigo, ex.Detalhes)); }
        }
    }
}
