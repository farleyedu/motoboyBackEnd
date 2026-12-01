using APIBack.Mesas.Garcom;
using APIBack.Mesas.Nucleo;
using APIBack.Service;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers.Mesas;

/// <summary>App do garçom (P12): resumo que junta o que as outras leituras não trazem e o registro do aparelho que recebe avisos.</summary>
[Route("api/v2/mesas/garcom")]
public sealed class MesasGarcomController(IMesasNucleoService nucleo, GarcomService garcom, GarcomPushService push, WebOfferPushService web, GarcomCardapioService cardapio)
    : MesasControllerBase(nucleo)
{
    private CancellationToken Ct => HttpContext.RequestAborted;

    [HttpGet("resumo")]
    public Task<IActionResult> Resumo() => Run(MesasPermissoes.Operar, async ctx => await garcom.ResumoAsync(ctx, Ct));

    /// <summary>Cardápio para lançar pedido (P13), com a autonomia do garçom na loja.</summary>
    [HttpGet("cardapio")]
    public Task<IActionResult> Cardapio() => Run(MesasPermissoes.Operar, async ctx => await cardapio.CardapioAsync(ctx, Ct));

    /// <summary>Itens da mesa com a conta de cada um (P13). Pessoas e contas: <c>GET sessoes/mesa/{id}</c>.</summary>
    [HttpGet("mesa/{mesaId:guid}/itens")]
    public Task<IActionResult> Itens(Guid mesaId) => Run(MesasPermissoes.Operar, async ctx => await cardapio.ItensAsync(ctx, mesaId, Ct));

    /// <summary>Chave pública do Web Push (a mesma das ofertas de entrega).</summary>
    [HttpGet("push/configuracao")]
    public Task<IActionResult> PushConfig() =>
        Run(MesasPermissoes.Operar, _ => Task.FromResult<object>(new GarcomPushConfigDto(web.Configured, web.PublicKey)));

    [HttpPut("push")]
    public Task<IActionResult> Registrar([FromBody] GarcomPushRequest? req) => Run(MesasPermissoes.Operar, async ctx =>
    {
        await push.RegistrarAsync(ctx, req ?? new(null, null, null, null), Ct);
        return new { registrado = true };
    });

    [HttpPost("push/sair")]
    public Task<IActionResult> Sair([FromBody] GarcomPushSairRequest? req) => Run(MesasPermissoes.Ver, async ctx =>
    {
        await push.SairAsync(ctx, req ?? new(null, null), Ct);
        return new { registrado = false };
    });
}
