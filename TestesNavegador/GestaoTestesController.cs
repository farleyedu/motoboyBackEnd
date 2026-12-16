using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.Controllers;
using APIBack.DTOs.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.TestesNavegador;

/// <summary>
/// Gestão > Testes (só a conta da plataforma): resultados dos testes no navegador, editáveis pelo dono.
/// O plano de cada módulo não passa por aqui: vem do repositório do painel (testes/&lt;modulo&gt;/plano.json).
/// </summary>
[ApiController]
public sealed class GestaoTestesController : GestaoControllerBase
{
    private readonly TesteResultadoStore _store;

    public GestaoTestesController(TesteResultadoStore store) => _store = store;

    [HttpGet("api/gestao/testes/resultados")]
    public Task<IActionResult> Listar([FromQuery] string? modulo) => Plataforma(() =>
    {
        if (modulo is not null && !TesteResultadoRegras.IdValido(modulo)) throw new TesteResultadoException("Módulo inválido.");
        return _store.ListarAsync(modulo, HttpContext.RequestAborted);
    });

    [HttpPut("api/gestao/testes/resultados/{modulo}/{caminho}")]
    public Task<IActionResult> Salvar(string modulo, string caminho, [FromBody] SalvarTesteResultadoRequest? body) => Plataforma(async () =>
        (await _store.SalvarAsync(modulo, new Dictionary<string, SalvarTesteResultadoRequest> { [caminho] = body ?? new() }, CurrentUserId, HttpContext.RequestAborted))[0]);

    /// <summary>Vários caminhos de um módulo de uma vez (o painel em local envia o que o teste gravou no disco).</summary>
    [HttpPut("api/gestao/testes/resultados/{modulo}")]
    public Task<IActionResult> SalvarLote(string modulo, [FromBody] SalvarLoteRequest? body) => Plataforma(() =>
    {
        var caminhos = body?.Caminhos ?? new();
        if (caminhos.Count > TesteResultadoRegras.MaxLote) throw new TesteResultadoException($"Mais de {TesteResultadoRegras.MaxLote} caminhos num lote.");
        return _store.SalvarAsync(modulo, caminhos, CurrentUserId, HttpContext.RequestAborted);
    });

    [HttpPost("api/gestao/testes/resultados/{modulo}/{caminho}/ok")]
    public Task<IActionResult> DarOk(string modulo, string caminho, [FromBody] DarOkRequest? body) =>
        Plataforma(() => _store.DarOkAsync(modulo, caminho, body?.Ok ?? true, CurrentUserId, HttpContext.RequestAborted));

    [HttpDelete("api/gestao/testes/resultados/{modulo}/{caminho}")]
    public Task<IActionResult> Apagar(string modulo, string caminho) =>
        Plataforma(() => _store.ApagarAsync(modulo, caminho, HttpContext.RequestAborted));

    /// <summary>Baterias de teste que já acabaram (todas, ou as de um módulo).</summary>
    [HttpGet("api/gestao/testes/baterias")]
    public Task<IActionResult> ListarBaterias([FromQuery] string? modulo) => Plataforma(() =>
    {
        if (modulo is not null && !TesteResultadoRegras.IdValido(modulo)) throw new TesteResultadoException("Módulo inválido.");
        return _store.ListarBateriasAsync(modulo, HttpContext.RequestAborted);
    });

    /// <summary>Encerra a bateria atual do módulo (todos os caminhos precisam ter passado) e abre outra, do zero.</summary>
    [HttpPost("api/gestao/testes/baterias/{modulo}/nova")]
    public Task<IActionResult> NovaBateria(string modulo, [FromBody] NovaBateriaRequest? body) =>
        Plataforma(() => _store.NovaBateriaAsync(modulo, body?.Total ?? 0, CurrentUserId, HttpContext.RequestAborted));

    private async Task<IActionResult> Plataforma<T>(Func<Task<T>> acao)
    {
        if (!CurrentUserId.HasValue) return UnauthorizedResponse();
        if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
        Response.Headers.CacheControl = "no-store";
        try
        {
            return Ok(ApiResponse<T>.Ok(await acao()));
        }
        catch (TesteResultadoException ex)
        {
            return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message));
        }
    }
}
