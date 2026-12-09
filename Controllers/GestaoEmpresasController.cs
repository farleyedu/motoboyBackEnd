using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.DTOs.Common;
using APIBack.DTOs.Gestao;
using APIBack.Service;
using APIBack.Service.Interface;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace APIBack.Controllers
{
    [ApiController]
    [Route("api/gestao/empresas")]
    public class GestaoEmpresasController : GestaoControllerBase
    {
        private readonly IGestaoService _service;
        private readonly ILogger<GestaoEmpresasController> _logger;

        public GestaoEmpresasController(IGestaoService service, ILogger<GestaoEmpresasController> logger)
        {
            _service = service;
            _logger = logger;
        }

        [HttpGet]
        [ProducesResponseType(typeof(ApiResponse<IReadOnlyCollection<GestaoEmpresaDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Listar()
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Empresas", "visualizar"), ("Configuracoes", "visualizar"), ("Usuarios", "visualizar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.ListarEmpresasAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin);
                return Ok(ApiResponse<IReadOnlyCollection<GestaoEmpresaDto>>.Ok(response));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao listar empresas de gestao para UserId={UserId}", CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao listar empresas."));
            }
        }

        [HttpPost]
        [ProducesResponseType(typeof(ApiResponse<GestaoEmpresaDto>), StatusCodes.Status201Created)]
        public async Task<IActionResult> Criar([FromBody] SalvarEmpresaRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Empresas", "criar"), ("Configuracoes", "criar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.CriarEmpresaAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    request);
                return StatusCode(StatusCodes.Status201Created, ApiResponse<GestaoEmpresaDto>.Ok(response));
            }
            catch (WhatsappException ex)
            {
                // Bloco whatsapp da loja inicial (zippy/central): codigo estavel + como resolver + campo, como na rota de loja.
                _logger.LogWarning("Falha de WhatsApp ao criar empresa. UserId={UserId} Codigo={Codigo}", CurrentUserId.Value, ex.Erro.Codigo);
                return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Erro.Mensagem, ex.Erro.Codigo, ex.Erro.Detalhes));
            }
            catch (RequestValidationException ex)
            {
                _logger.LogWarning(
                    "Validacao ao criar empresa de gestao falhou para UserId={UserId}. NomeFantasia={NomeFantasia} Errors={@Errors}",
                    CurrentUserId.Value,
                    request.NomeFantasia,
                    ex.Errors);
                return ValidationErrorResponse(ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (GestaoCriacaoException ex) when (ex.Duplicado)
            {
                _logger.LogWarning("Empresa duplicada ao criar. UserId={UserId} Etapa={Etapa} Constraint={Constraint}", CurrentUserId.Value, ex.Etapa, ex.Postgres?.ConstraintName);
                return Conflict(ApiResponse<object>.Fail(ex.MensagemDuplicado(), "EMPRESA_DUPLICADA", ex.Detalhes));
            }
            catch (Npgsql.PostgresException ex) when (ex.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation)
            {
                _logger.LogWarning("Empresa duplicada ao criar. UserId={UserId} Constraint={Constraint}", CurrentUserId.Value, ex.ConstraintName);
                return Conflict(ApiResponse<object>.Fail("Ja existe uma empresa com estes dados (CNPJ ou e-mail).", "EMPRESA_DUPLICADA"));
            }
            catch (GestaoCriacaoException ex)
            {
                // Nada foi gravado (uma transacao so): a etapa e o codigo do banco dizem o que corrigir.
                _logger.LogError(ex, "Erro ao criar empresa de gestao para UserId={UserId} Etapa={Etapa} SqlState={SqlState}", CurrentUserId.Value, ex.Etapa, ex.Postgres?.SqlState);
                return StatusCode(500, ApiResponse<object>.Fail(
                    $"Erro ao criar empresa (etapa {ex.Etapa}). Nada foi gravado.", "EMPRESA_CRIACAO_FALHOU", ex.Detalhes));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao criar empresa de gestao para UserId={UserId}", CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao criar empresa: " + ex.Message, "EMPRESA_CRIACAO_FALHOU",
                    new { etapa = "desconhecida", tipo = ex.GetType().Name }));
            }
        }

        [HttpPut("{empresaId:guid}")]
        [ProducesResponseType(typeof(ApiResponse<GestaoEmpresaDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Atualizar(Guid empresaId, [FromBody] SalvarEmpresaRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Empresas", "editar"), ("Configuracoes", "editar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.AtualizarEmpresaAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    empresaId,
                    request);
                return Ok(ApiResponse<GestaoEmpresaDto>.Ok(response));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(ApiResponse<object>.Fail(ex.Message));
            }
            catch (RequestValidationException ex)
            {
                _logger.LogWarning(
                    "Validacao ao atualizar empresa de gestao falhou para UserId={UserId} EmpresaId={EmpresaId}. NomeFantasia={NomeFantasia} Errors={@Errors}",
                    CurrentUserId.Value,
                    empresaId,
                    request.NomeFantasia,
                    ex.Errors);
                return ValidationErrorResponse(ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao atualizar empresa {EmpresaId} para UserId={UserId}", empresaId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao atualizar empresa."));
            }
        }

        [HttpPatch("{empresaId:guid}/status")]
        public async Task<IActionResult> AtualizarStatus(Guid empresaId, [FromBody] AtualizarStatusEmpresaRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Empresas", "desativar"), ("Empresas", "editar"), ("Configuracoes", "editar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                await _service.AtualizarStatusEmpresaAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    empresaId,
                    request.Ativa);
                return Ok(ApiResponse<object>.Ok(new { empresaId, ativa = request.Ativa }));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao atualizar status da empresa {EmpresaId} para UserId={UserId}", empresaId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao atualizar status da empresa."));
            }
        }

        [HttpPatch("{empresaId:guid}/pausa")]
        public async Task<IActionResult> AtualizarPausa(Guid empresaId, [FromBody] AtualizarPausaEmpresaRequest request)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Empresas", "desativar"), ("Empresas", "editar"), ("Configuracoes", "editar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                await _service.AtualizarPausaEmpresaAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    empresaId,
                    request.Pausada);
                return Ok(ApiResponse<object>.Ok(new { empresaId, pausada = request.Pausada }));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao atualizar pausa da empresa {EmpresaId} para UserId={UserId}", empresaId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao atualizar pausa da empresa."));
            }
        }

        [HttpGet("{empresaId:guid}/contatos-pausados")]
        [ProducesResponseType(typeof(ApiResponse<IReadOnlyCollection<GestaoContatoPausadoDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ListarContatosPausados(Guid empresaId)
        {
            if (!CurrentUserId.HasValue)
            {
                return UnauthorizedResponse();
            }

            if (!HasAnyPermission(("Empresas", "visualizar"), ("Configuracoes", "visualizar"), ("Usuarios", "visualizar")))
            {
                return ForbiddenResponse();
            }

            try
            {
                var response = await _service.ListarContatosPausadosAsync(
                    CurrentUserId.Value,
                    CurrentEmpresaId,
                    CurrentEstabelecimentoId,
                    CurrentCompanyRole,
                    CurrentEstablishmentRole,
                    CurrentIsSuperAdmin,
                    empresaId);
                return Ok(ApiResponse<IReadOnlyCollection<GestaoContatoPausadoDto>>.Ok(response));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao listar contatos pausados da empresa {EmpresaId} para UserId={UserId}", empresaId, CurrentUserId.Value);
                return StatusCode(500, ApiResponse<object>.Fail("Erro ao listar contatos pausados."));
            }
        }
    }
}
