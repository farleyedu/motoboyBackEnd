using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.ComprasZippy;
using APIBack.Payments.Controllers;
using APIBack.Payments.MercadoPago;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace APIBack.AtendimentoZippy
{
    /// <summary>Quem já comprou pediu o link pelo WhatsApp. A mensagem veio do próprio número: é ela que prova de quem ele é.</summary>
    public sealed record PedidoDeLinkDto(Guid Conversa, string Telefone);
    /// <summary>Codigo nulo = não há compra neste número. CriarLoja = a compra ainda não tem loja.</summary>
    public sealed record LinkDaCompraRequest(string? Codigo, bool CriarLoja);
    public sealed record LinkDaCompraResposta(bool Enviado);

    public interface ILinkDaCompra
    {
        Task<IReadOnlyList<PedidoDeLinkDto>> PedidosAsync(CancellationToken ct = default);
        /// <summary>Responde uma vez só: quem repete o pedido, ou chega depois de uma pessoa assumir, recebe Enviado = false e nada sai.</summary>
        Task<LinkDaCompraResposta> ResponderPedidoAsync(Guid conversa, LinkDaCompraRequest pedido, CancellationToken ct = default);
    }

    /// <summary>O servidor das vendas guarda as compras: ele pergunta quem pediu o link e devolve o código. Nunca é chamada pelo navegador.</summary>
    [ApiController]
    [AllowAnonymous]
    [SistemaDasCompras]
    [Route("api/apps/compras-zippy/pedidos-de-link")]
    public sealed class LinkDaCompraController(ILinkDaCompra links, ILogger<LinkDaCompraController> logger) : PagamentoControllerBase
    {
        private Task<IActionResult> Fazer<T>(Func<Task<T>> acao)
        {
            Response.Headers.CacheControl = "no-store";
            return Executar(acao, logger);
        }

        [HttpGet] public Task<IActionResult> Pedidos() => Fazer(() => links.PedidosAsync(HttpContext.RequestAborted));
        // Sem o cancelamento da chamada: depois de pegar o pedido, a resposta à pessoa vai até o fim.
        [HttpPost("{conversa:guid}")] public Task<IActionResult> Responder(Guid conversa, [FromBody] LinkDaCompraRequest body) => Fazer(() => links.ResponderPedidoAsync(conversa, body));
    }
}
