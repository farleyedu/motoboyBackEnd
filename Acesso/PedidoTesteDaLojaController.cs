using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Fases;
using APIBack.Acompanhamento.Implantacao;
using APIBack.Attributes;
using APIBack.Controllers;
using APIBack.DTOs.Common;
using APIBack.Service;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Acesso
{
    /// <summary>
    /// O mesmo pedido de teste da Gestão, feito pelo dono no passo a passo. A loja vem do token, nunca do pedido, e o aviso vai para o
    /// WhatsApp do cadastro (número informado na chamada não é aceito). Só vale durante a implantação.
    /// </summary>
    [ApiController]
    [Route("api/v2/comercial/pedido-teste")]
    [RequirePermission("Configuracoes", "editar")]
    public sealed class PedidoTesteDaLojaController(IImplantacaoService implantacao) : GestaoControllerBase
    {
        [HttpGet]
        public Task<IActionResult> Obter() => Fazer((loja, _, ct) => implantacao.PedidoTesteAsync(loja, ct));

        [HttpPost]
        public Task<IActionResult> Criar() => Fazer(async (loja, usuario, ct) => (PedidoTesteDto?)await implantacao.CriarPedidoTesteAsync(loja, null, usuario, ct));

        [HttpPost("etapa")]
        public Task<IActionResult> Avancar([FromBody] EtapaPedidoTesteRequest? request) =>
            Fazer(async (loja, usuario, ct) => (PedidoTesteDto?)await implantacao.AvancarPedidoTesteAsync(loja, request ?? new EtapaPedidoTesteRequest(), usuario, ct));

        private async Task<IActionResult> Fazer(Func<Guid, int, CancellationToken, Task<PedidoTesteDto?>> acao)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            // Super admin usa a ficha da loja, na Gestão.
            if (CurrentIsSuperAdmin) return ForbiddenResponse();
            if (!CurrentEstabelecimentoId.HasValue)
                return BadRequest(ApiResponse<object>.Fail("Selecione um estabelecimento.", "ESTABELECIMENTO_NAO_SELECIONADO"));
            Response.Headers.CacheControl = "no-store";
            try
            {
                return Ok(ApiResponse<PedidoTesteDto?>.Ok(await acao(CurrentEstabelecimentoId.Value, CurrentUserId.Value, HttpContext.RequestAborted)));
            }
            catch (AcompanhamentoException ex)
            {
                return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
            catch (SituacaoComercialException ex) { return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details)); }
            catch (DeliveryDomainException ex) { return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details)); }
            catch (RequestValidationException ex) { return StatusCode(422, ApiResponse<object>.Fail(ex.Message, "DADOS_INVALIDOS", ex.Errors)); }
        }
    }
}
