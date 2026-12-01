using System;
using System.Threading.Tasks;
using APIBack.DTOs.Common;
using APIBack.Service;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>Gestão (super admin): módulos de uma loja e o plano de teste padrão.</summary>
    [ApiController]
    public sealed class GestaoModulosController : GestaoControllerBase
    {
        private readonly IModulosDaLojaService _service;

        public GestaoModulosController(IModulosDaLojaService service) => _service = service;

        [HttpGet("api/gestao/estabelecimentos/{id:guid}/modulos")]
        public Task<IActionResult> Obter(Guid id) => Gestao(() => _service.ObterAsync(id, HttpContext.RequestAborted));

        [HttpPut("api/gestao/estabelecimentos/{id:guid}/modulos/{modulo}")]
        public Task<IActionResult> Alterar(Guid id, string modulo, [FromBody] AlterarModuloRequest? body) =>
            Gestao(() => _service.AlterarAsync(id, modulo, body ?? new AlterarModuloRequest(), CurrentUserId, HttpContext.RequestAborted));

        [HttpPost("api/gestao/estabelecimentos/{id:guid}/modulos/teste/confirmar")]
        public Task<IActionResult> ConfirmarTeste(Guid id, [FromBody] ConfirmarTesteRequest? body) =>
            Gestao(() => _service.ConfirmarTesteAsync(id, body ?? new ConfirmarTesteRequest(), CurrentUserId, HttpContext.RequestAborted));

        [HttpGet("api/gestao/comercial/plano-teste")]
        public Task<IActionResult> ObterPlanoDeTeste() =>
            Gestao(() => _service.ObterPlanoDeTesteAsync(HttpContext.RequestAborted));

        [HttpPut("api/gestao/comercial/plano-teste")]
        public Task<IActionResult> SalvarPlanoDeTeste([FromBody] SalvarPlanoDeTesteRequest? body) =>
            Gestao(() => _service.SalvarPlanoDeTesteAsync(body ?? new SalvarPlanoDeTesteRequest(), CurrentUserId, HttpContext.RequestAborted));

        [HttpPost("api/gestao/estabelecimentos/{id:guid}/plano-teste")]
        public Task<IActionResult> ColocarNoPlanoDeTeste(Guid id) =>
            Gestao(() => _service.ColocarNoPlanoDeTesteAsync(id, CurrentUserId, HttpContext.RequestAborted));

        [HttpDelete("api/gestao/estabelecimentos/{id:guid}/plano-teste")]
        public Task<IActionResult> TirarDoPlanoDeTeste(Guid id) =>
            Gestao(() => _service.TirarDoPlanoDeTesteAsync(id, CurrentUserId, HttpContext.RequestAborted));

        [HttpPut("api/gestao/estabelecimentos/{id:guid}/funcoes/{chave}")]
        public Task<IActionResult> AlterarFuncao(Guid id, string chave, [FromBody] AlterarModuloRequest? body) =>
            Gestao(() => _service.AlterarFuncaoAsync(id, chave, body ?? new AlterarModuloRequest(), CurrentUserId, HttpContext.RequestAborted));

        private async Task<IActionResult> Gestao<T>(Func<Task<T>> acao)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            try
            {
                return Ok(ApiResponse<T>.Ok(await acao()));
            }
            catch (ModuloDaLojaException ex)
            {
                return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message, ex.Codigo, ex.Detalhes));
            }
        }
    }
}
