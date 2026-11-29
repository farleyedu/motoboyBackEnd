using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Fases;
using APIBack.Controllers;
using APIBack.DTOs.Common;
using APIBack.Service;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>
    /// Ficha da loja em implantacao (so a equipe Zippy: super admin). {id} aceita o id do acompanhamento, da oportunidade ou da loja.
    /// Erros: 401, 403, 404, 409 concorrencia, 422 regra (MIGRACAO_PENDENTE quando faltam tabelas).
    /// </summary>
    [ApiController]
    [Route("api/acompanhamento/lojas/{id:guid}")]
    public sealed class ImplantacaoController : CrmControllerBase
    {
        private readonly IImplantacaoService _service;
        private readonly ILogger<ImplantacaoController> _logger;

        public ImplantacaoController(IImplantacaoService service, ILogger<ImplantacaoController> logger)
        {
            _service = service;
            _logger = logger;
        }

        [HttpGet("implantacao")]
        public Task<IActionResult> Obter(Guid id) => Executar(ct => _service.ObterAsync(id, ct));

        [HttpPost("criar-loja")]
        public Task<IActionResult> CriarLoja(Guid id, [FromBody] CriarLojaRequest? request) =>
            Executar(ct => _service.CriarLojaAsync(id, request ?? new CriarLojaRequest(), CurrentUserId!.Value, ct));

        [HttpPost("criar-usuario-dono")]
        public Task<IActionResult> CriarUsuarioDono(Guid id, [FromBody] CriarUsuarioDonoRequest? request) =>
            Executar(ct => _service.CriarUsuarioDonoAsync(id, request ?? new CriarUsuarioDonoRequest(), CurrentUserId!.Value, ct));

        [HttpPost("reenviar-convite")]
        public Task<IActionResult> ReenviarConvite(Guid id,
            [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReenviarConviteRequest? request) =>
            Executar(ct => _service.ReenviarConviteAsync(id, request, CurrentUserId!.Value, ct));

        [HttpGet("pedido-teste")]
        public Task<IActionResult> PedidoTeste(Guid id) => Executar(ct => _service.PedidoTesteAsync(id, ct));

        [HttpPost("pedido-teste")]
        public Task<IActionResult> CriarPedidoTeste(Guid id,
            [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] CriarPedidoTesteRequest? request) =>
            Executar(ct => _service.CriarPedidoTesteAsync(id, request, CurrentUserId!.Value, ct));

        [HttpPost("pedido-teste/etapa")]
        public Task<IActionResult> AvancarPedidoTeste(Guid id, [FromBody] EtapaPedidoTesteRequest? request) =>
            Executar(ct => _service.AvancarPedidoTesteAsync(id, request ?? new EtapaPedidoTesteRequest(), CurrentUserId!.Value, ct));

        [HttpDelete("pedido-teste")]
        public Task<IActionResult> CancelarPedidoTeste(Guid id) => Executar(async ct =>
        {
            await _service.CancelarPedidoTesteAsync(id, CurrentUserId!.Value, ct);
            return new { cancelado = true };
        });

        [HttpPut("caminho")]
        public Task<IActionResult> Caminho(Guid id, [FromBody] CaminhoRequest? request) =>
            Executar(ct => _service.DefinirCaminhoAsync(id, request ?? new CaminhoRequest(), CurrentUserId!.Value, ct));

        [HttpPost("implantacao/pausa")]
        public Task<IActionResult> Pausar(Guid id, [FromBody] PausaImplantacaoRequest? request) =>
            Executar(ct => _service.PausarAsync(id, request ?? new PausaImplantacaoRequest(), CurrentUserId!.Value, ct));

        [HttpDelete("implantacao/pausa")]
        public Task<IActionResult> Retomar(Guid id) => Executar(ct => _service.RetomarAsync(id, CurrentUserId!.Value, ct));

        [HttpPost("plano")]
        public Task<IActionResult> Plano(Guid id, [FromBody] MudarPlanoRequest? request) => Executar(async ct =>
            new { mudou = await _service.MudarPlanoAsync(id, request ?? new MudarPlanoRequest(), CurrentUserId!.Value, ct) });

        [HttpPost("desconto")]
        public Task<IActionResult> Desconto(Guid id, [FromBody] DescontoRequest? request) => Executar(ct =>
        {
            request ??= new DescontoRequest();
            if (string.IsNullOrWhiteSpace(request.ChaveIdempotencia) && Request.Headers.TryGetValue("Idempotency-Key", out var chave))
                request.ChaveIdempotencia = chave.ToString();
            return _service.DarDescontoAsync(id, request, CurrentUserId!.Value, ct);
        });

        private async Task<IActionResult> Executar<T>(Func<CancellationToken, Task<T>> acao)
        {
            var access = EnsureCrmAccess();
            if (access != null) return access;
            Response.Headers.CacheControl = "no-store";
            try
            {
                return Ok(ApiResponse<T>.Ok(await acao(HttpContext.RequestAborted)));
            }
            catch (AcompanhamentoException ex) { return Falha(ex.Status, ex.Message, ex.Code, ex.Details); }
            catch (SituacaoComercialException ex) { return Falha(ex.Status, ex.Message, ex.Code, ex.Details); }
            catch (DeliveryDomainException ex) { return Falha(ex.StatusCode, ex.Message, ex.Code, ex.Details); }
            catch (AcessoException ex) { return Falha(ex.Status, ex.Message, ex.Code); }
            catch (RequestValidationException ex) { return Falha(422, ex.Message, "DADOS_INVALIDOS", ex.Errors); }
            catch (KeyNotFoundException ex) { return Falha(404, ex.Message, CodigosAcompanhamento.NaoEncontrado); }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn)
            {
                _logger.LogWarning("[acompanhamento.implantacao] ev=migracao_pendente erro={E}", ex.MessageText);
                return Falha(422, "Faltam migracoes do acompanhamento neste banco.", "MIGRACAO_PENDENTE");
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.DeadlockDetected
                                                   or PostgresErrorCodes.SerializationFailure)
            {
                return Falha(409, "Outra mudança nesta loja aconteceu ao mesmo tempo. Atualize e tente de novo.", CodigosAcompanhamento.FaseMudou);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "[acompanhamento.implantacao] ev=erro");
                return Falha(StatusCodes.Status500InternalServerError, "Erro na implantação da loja.", "INTERNAL_ERROR");
            }
        }

        private IActionResult Falha(int status, string mensagem, string codigo, object? detalhes = null) =>
            StatusCode(status, ApiResponse<object>.Fail(mensagem, codigo, detalhes));
    }
}
