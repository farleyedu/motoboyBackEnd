using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Relatorios;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers.Mesas;

/// <summary>"Como foi o dia" (CONTRATO-API §4.1): números do dia com o comparativo real do mesmo dia da semana passada. Só gestor.</summary>
[Route("api/v2/mesas/relatorios")]
public sealed class MesasRelatoriosController(IMesasNucleoService nucleo, RelatoriosService relatorios) : MesasControllerBase(nucleo)
{
    private CancellationToken Ct => HttpContext.RequestAborted;

    [HttpGet("dia")]
    public Task<IActionResult> Dia([FromQuery] DateOnly? data) =>
        Run(MesasPermissoes.Gerir, async ctx => await relatorios.DiaAsync(ctx, data, Ct));
}
