using System.Text.Json;
using APIBack.DTOs.Common;
using APIBack.DTOs.Gestao;
using APIBack.Service;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>
    /// Gestão > App do motoboy (docs/app-motoboy em zippy-admin). Só o dono da plataforma. A tela só lê e orienta: nenhuma rota
    /// publica, envia ao Google, apaga ou bloqueia motoboy. O PUT grava apenas as anotações do dono.
    /// </summary>
    [ApiController]
    [Route("api/gestao/app-motoboy")]
    public sealed class GestaoAppMotoboyController(IAppMotoboyService service) : GestaoControllerBase
    {
        [HttpGet]
        public async Task<IActionResult> Obter([FromQuery] bool atualizar = false)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            return Ok(ApiResponse<AppMotoboyResposta>.Ok(await service.ObterAsync(atualizar, HttpContext.RequestAborted)));
        }

        [HttpPut("manual")]
        public async Task<IActionResult> SalvarManual([FromBody] JsonElement corpo)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            var erro = await service.SalvarManualAsync(corpo, CurrentUserId.Value, HttpContext.RequestAborted);
            if (erro != null) return BadRequest(new { campo = erro.Campo, mensagem = erro.Mensagem });
            return Ok(ApiResponse<AppMotoboyResposta>.Ok(await service.ObterAsync(true, HttpContext.RequestAborted)));
        }
    }
}
