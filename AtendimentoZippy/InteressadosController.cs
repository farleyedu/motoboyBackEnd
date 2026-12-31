using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Controllers;
using APIBack.DTOs.Common;
using APIBack.GestaoProdutos;
using APIBack.Payments.Apps;
using APIBack.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace APIBack.AtendimentoZippy
{
    /// <summary>
    /// Qual loja do ZippyClick vende a Zippy: <c>AtendimentoZippy:Loja</c>; sem ela, a loja do sistema de vendas, quando só há um; senão, a central.
    /// Com mais de um sistema não se adivinha: mostrar as conversas da Zippy na loja errada seria um vazamento.
    /// </summary>
    public sealed class LojaDaZippy(IConfiguration config, IOptions<AppsPagamentosOptions> apps)
    {
        public Guid Id => Guid.TryParse(config["AtendimentoZippy:Loja"], out var escolhida) && escolhida != Guid.Empty ? escolhida
            : apps.Value.Ligados is { Count: 1 } so ? so[0].IdEstabelecimento : PlatformAdministration.EstablishmentId;
    }

    /// <summary>Quem procurou a loja para comprar. Cada loja do ZippyClick só vê e responde as conversas dela; a loja vem do login, nunca do pedido.</summary>
    [ApiController]
    [Route("api/zippyclick/interessados")]
    public sealed class InteressadosController(IAtendimentoZippyPainel painel, IProdutosDigitaisService produtos, LojaDaZippy zippy) : GestaoControllerBase
    {
        [HttpGet("config")]
        public Task<IActionResult> Config() => Fazer((loja, ct) => painel.ConfigAsync(loja, ct));

        [HttpPut("config")]
        public Task<IActionResult> Salvar([FromBody] SalvarConfigBody body) => Fazer((loja, ct) => painel.SalvarAsync(loja, body, CurrentUserId!.Value, ct));

        [HttpGet("conversas")]
        public Task<IActionResult> Conversas() => Fazer((loja, ct) => painel.ListarAsync(loja, ct));

        [HttpGet("resumo")]
        public Task<IActionResult> Resumo() => Fazer((loja, ct) => painel.ResumoAsync(loja, ct));

        [HttpGet("conversas/{id:guid}")]
        public Task<IActionResult> Conversa(Guid id) => Fazer((loja, ct) => painel.DetalheAsync(loja, id, ct));

        [HttpPost("conversas/{id:guid}/responder")]
        public Task<IActionResult> Responder(Guid id, [FromBody] ResponderBody body) => Fazer((loja, ct) => painel.ResponderAsync(loja, id, body.Texto, CurrentUserId!.Value, ct));

        [HttpPost("conversas/{id:guid}/encerrar")]
        public Task<IActionResult> Encerrar(Guid id) => Fazer((loja, ct) => painel.EncerrarAsync(loja, id, ct));

        [HttpPost("conversas/{id:guid}/vista")]
        public Task<IActionResult> Vista(Guid id) => Fazer((loja, ct) => painel.VistaAsync(loja, id, ct));

        private async Task<IActionResult> Fazer<T>(Func<Guid?, CancellationToken, Task<T>> acao)
        {
            Response.Headers.CacheControl = "no-store";
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            var ct = HttpContext.RequestAborted;
            if (CurrentEstabelecimentoId is not { } loja || loja == Guid.Empty || !HasAnyPermission(("Configuracoes", "configurar")) || !await produtos.AtendeAsync(loja, ct))
                return ForbiddenResponse();
            try { return Ok(ApiResponse<T>.Ok(await acao(loja == zippy.Id ? null : loja, ct))); }
            catch (ZippyPainelException ex) { return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message)); }
        }
    }
}
