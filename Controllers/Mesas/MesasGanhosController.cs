using APIBack.Mesas.Ganhos;
using APIBack.Mesas.Nucleo;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers.Mesas;

/// <summary>
/// Gorjeta, avaliação e ganhos do garçom (CONTRATO-API §3.7, §4.1). Deixar gorjeta e avaliar gravam a regra de repasse vigente;
/// as leituras de ganhos e avaliações respeitam o escopo do garçom (ele só vê o que é dele).
/// </summary>
[Route("api/v2/mesas/ganhos")]
public sealed class MesasGanhosController(IMesasNucleoService nucleo, GanhosService ganhos) : MesasControllerBase(nucleo)
{
    private CancellationToken Ct => HttpContext.RequestAborted;
    private Task<IActionResult> Ir<T>(string acao, Func<MesasContexto, Task<T>> f) where T : notnull => Run(acao, async ctx => await f(ctx));

    [HttpPost("deixar-gorjeta")]
    public Task<IActionResult> DeixarGorjeta([FromBody] DeixarGorjetaRequest? req) =>
        Ir(MesasPermissoes.Caixa, ctx => ganhos.DeixarGorjetaAsync(ctx, req ?? new(null, null, null, null, null, null, null, null), Ct));

    [HttpPost("avaliar")]
    public Task<IActionResult> Avaliar([FromBody] AvaliarRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => ganhos.AvaliarAsync(ctx, req ?? new(null, null, null, null, null, null, null, null, null), Ct));

    [HttpGet("{garcomId:guid}")]
    public Task<IActionResult> Ganhos([FromRoute] Guid garcomId, [FromQuery] DateOnly? dia) =>
        Ir(MesasPermissoes.Ver, ctx => ganhos.GanhosAsync(ctx, garcomId, dia, Ct));

    [HttpGet("{garcomId:guid}/avaliacoes")]
    public Task<IActionResult> Avaliacoes([FromRoute] Guid garcomId) =>
        Ir(MesasPermissoes.Ver, ctx => ganhos.AvaliacoesAsync(ctx, garcomId, Ct));
}
