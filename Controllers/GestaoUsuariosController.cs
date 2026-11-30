using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.DTOs.Common;
using APIBack.DTOs.Gestao;
using APIBack.DTOs.Motoboy;
using APIBack.Extensions;
using APIBack.IdentidadeWhatsapp;
using APIBack.Service;
using APIBack.Service.Interface;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace APIBack.Controllers
{
    [ApiController]
    [Route("api/gestao/usuarios")]
    public class GestaoUsuariosController : GestaoControllerBase
    {
        private readonly IGestaoService _service;
        private readonly ILogger<GestaoUsuariosController> _logger;
        private readonly IIdentidadeWhatsappService _identidadeWhatsapp;
        private readonly IIdentidadeWhatsappEscopo _escopoWhatsapp;

        public GestaoUsuariosController(IGestaoService service, ILogger<GestaoUsuariosController> logger,
            IIdentidadeWhatsappService identidadeWhatsapp, IIdentidadeWhatsappEscopo escopoWhatsapp)
        {
            _service = service;
            _logger = logger;
            _identidadeWhatsapp = identidadeWhatsapp;
            _escopoWhatsapp = escopoWhatsapp;
        }

        [HttpGet]
        [ProducesResponseType(typeof(ApiResponse<IReadOnlyCollection<GestaoUsuarioDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Listar()
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Usuarios", "visualizar"), ("Configuracoes", "visualizar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.ListarUsuariosAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin);
                return Ok(ApiResponse<IReadOnlyCollection<GestaoUsuarioDto>>.Ok(response));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao listar usuarios de gestao para UserId={UserId}", CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao listar usuarios."));
            }
        }

        [HttpPost]
        [ProducesResponseType(typeof(ApiResponse<GestaoUsuarioDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> Criar([FromBody] SalvarUsuarioRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Usuarios", "criar"), ("Configuracoes", "criar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.CriarUsuarioAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    request,
                    HttpContext.GetPermissoes());
                return StatusCode(StatusCodes.Status201Created, ApiResponse<GestaoUsuarioDto>.Ok(response));
            }
            catch (RequestValidationException ex)
            {
                _logger.LogWarning(
                    "Validacao ao criar usuario de gestao falhou para UserId={UserId}. Email={Email} TipoUsuario={TipoUsuario} EmpresaId={EmpresaId} EstabelecimentoIds={@EstabelecimentoIds} Errors={@Errors}",
                    CurrentUserId.Value,
                    request.Email,
                    request.TipoUsuario,
                    request.EmpresaId,
                    request.EstabelecimentoIds,
                    ex.Errors);
                return ValidationErrorResponse(ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao criar usuario de gestao para UserId={UserId}", CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao criar usuario."));
            }
        }

        [HttpPut("{userId:int}")]
        [ProducesResponseType(typeof(ApiResponse<GestaoUsuarioDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Atualizar(int userId, [FromBody] SalvarUsuarioRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Usuarios", "editar"), ("Configuracoes", "editar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.AtualizarUsuarioAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    userId,
                    request,
                    HttpContext.GetPermissoes());
                return Ok(ApiResponse<GestaoUsuarioDto>.Ok(response));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.Message));
            }
            catch (RequestValidationException ex)
            {
                _logger.LogWarning(
                    "Validacao ao atualizar usuario de gestao falhou para UserId={UserId} TargetUserId={TargetUserId}. Email={Email} TipoUsuario={TipoUsuario} EmpresaId={EmpresaId} EstabelecimentoIds={@EstabelecimentoIds} Errors={@Errors}",
                    CurrentUserId.Value,
                    userId,
                    request.Email,
                    request.TipoUsuario,
                    request.EmpresaId,
                    request.EstabelecimentoIds,
                    ex.Errors);
                return ValidationErrorResponse(ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao atualizar usuario {TargetUserId} para UserId={UserId}", userId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao atualizar usuario."));
            }
        }

        [HttpPatch("{userId:int}/status")]
        public async Task<IActionResult> AtualizarStatus(int userId, [FromBody] AtualizarStatusUsuarioRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Usuarios", "editar"), ("Usuarios", "desativar"), ("Usuarios", "deletar"), ("Configuracoes", "editar"), ("Configuracoes", "deletar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                await _service.AtualizarStatusUsuarioAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    userId,
                    request.Status);
                return Ok(ApiResponse<object>.Ok(new { userId, status = request.Status }));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.Message));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao atualizar status do usuario {TargetUserId} para UserId={UserId}", userId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao atualizar status do usuario."));
            }
        }

        [HttpDelete("{userId:int}")]
        public async Task<IActionResult> Remover(int userId)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Usuarios", "deletar"), ("Usuarios", "excluir"), ("Configuracoes", "deletar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                await _service.RemoverUsuarioAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    userId);
                return Ok(ApiResponse<object>.Ok(new { userId }));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.Message));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao remover usuario {TargetUserId} para UserId={UserId}", userId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao remover usuario."));
            }
        }

        [HttpGet("{userId:int}/whatsapp/vinculo")]
        [ProducesResponseType(typeof(ApiResponse<VinculoWhatsappView>), StatusCodes.Status200OK)]
        public Task<IActionResult> ObterVinculoWhatsapp(int userId) =>
            ExecutarWhatsappAsync(userId, escrita: false, () => _identidadeWhatsapp.ObterAsync(userId));

        /// <summary>Envia um codigo novo ao telefone gravado do usuario. Nunca devolve o codigo.</summary>
        [HttpPost("{userId:int}/whatsapp/verificacao")]
        [ProducesResponseType(typeof(ApiResponse<VinculoWhatsappView>), StatusCodes.Status200OK)]
        public Task<IActionResult> IniciarVerificacaoWhatsapp(int userId) =>
            ExecutarWhatsappAsync(userId, escrita: true, () => _identidadeWhatsapp.IniciarVerificacaoAsync(userId, CurrentUserId!.Value));

        /// <summary>So o proprio usuario: prova que recebeu o codigo no WhatsApp dele.</summary>
        [HttpPost("{userId:int}/whatsapp/confirmacao")]
        [ProducesResponseType(typeof(ApiResponse<VinculoWhatsappView>), StatusCodes.Status200OK)]
        public Task<IActionResult> ConfirmarWhatsapp(int userId, [FromBody] ConfirmarWhatsappRequest? request) =>
            ExecutarWhatsappAsync(userId, escrita: true, () => _identidadeWhatsapp.ConfirmarAsync(userId, CurrentUserId!.Value, request?.Codigo));

        [HttpPost("{userId:int}/whatsapp/revogacao")]
        [ProducesResponseType(typeof(ApiResponse<VinculoWhatsappView>), StatusCodes.Status200OK)]
        public Task<IActionResult> RevogarWhatsapp(int userId) =>
            ExecutarWhatsappAsync(userId, escrita: true, () => _identidadeWhatsapp.RevogarAsync(userId, CurrentUserId!.Value, MotivoRevogacaoWhatsapp.Manual));

        /// <summary>
        /// O proprio usuario sempre pode; outro usuario exige a permissao de usuarios e o alvo no escopo (abaixo do nivel do ator).
        /// Erros: 401 sem login, 403 fora do escopo, 404 usuario, 409 conflito/telefone, 422 codigo/telefone, 429 limite, 503 envio.
        /// </summary>
        private async Task<IActionResult> ExecutarWhatsappAsync(int userId, bool escrita, Func<Task<VinculoWhatsappView>> acao)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            var proprio = CurrentUserId.Value == userId;
            if (!proprio && !(escrita
                    ? HasAnyPermission(("Usuarios", "editar"), ("Configuracoes", "editar"))
                    : HasAnyPermission(("Usuarios", "visualizar"), ("Configuracoes", "visualizar"))))
            {
                return ForbiddenResponse();
            }

            try
            {
                await _escopoWhatsapp.GarantirAcessoAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    userId,
                    escrita);
                return Ok(ApiResponse<VinculoWhatsappView>.Ok(await acao()));
            }
            catch (IdentidadeWhatsappException ex)
            {
                if (ex.TenteNovamenteEm.HasValue)
                {
                    var segundos = Math.Max(1, (int)Math.Ceiling((ex.TenteNovamenteEm.Value - DateTime.UtcNow).TotalSeconds));
                    Response.Headers["Retry-After"] = segundos.ToString();
                }
                return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message, ex.Codigo, ex.TenteNovamenteEm.HasValue ? new { tenteNovamenteEm = ex.TenteNovamenteEm } : null));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.Message));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no WhatsApp do usuario {TargetUserId} para UserId={UserId}", userId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao processar o WhatsApp do usuario."));
            }
        }

        [HttpGet("motoboys/{motoboyId:int}/perfil")]
        [ProducesResponseType(typeof(ApiResponse<MotoboyPerfilDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ObterPerfilMotoboy(int motoboyId)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Usuarios", "visualizar"), ("Configuracoes", "visualizar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.ObterPerfilMotoboyAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    motoboyId);
                return Ok(ApiResponse<MotoboyPerfilDto>.Ok(response));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.Message));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao obter perfil do motoboy {MotoboyId} para UserId={UserId}", motoboyId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao obter perfil do motoboy."));
            }
        }

        [HttpPut("motoboys/{motoboyId:int}/perfil")]
        [ProducesResponseType(typeof(ApiResponse<MotoboyPerfilDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> AtualizarPerfilMotoboy(int motoboyId, [FromBody] AtualizarMotoboyPerfilRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Usuarios", "editar"), ("Configuracoes", "editar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.AtualizarPerfilMotoboyAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    motoboyId,
                    request);
                return Ok(ApiResponse<MotoboyPerfilDto>.Ok(response));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.Message));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao atualizar perfil do motoboy {MotoboyId} para UserId={UserId}", motoboyId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao atualizar perfil do motoboy."));
            }
        }
    }
}
