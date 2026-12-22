using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.DTOs.Cardapio;
using APIBack.DTOs.Common;
using APIBack.Service;
using APIBack.Service.Endereco;
using APIBack.Service.Interface;
using APIBack.Payments.MercadoPago;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace APIBack.Controllers
{
    [ApiController]
    [Route("api/cardapio/web")]
    [AllowAnonymous]
    public class PublicCardapioController : ApiControllerBase
    {
        private readonly ICardapioPublicService _service;
        private readonly ICardapioPedidoWebService _pedidosWeb;
        private readonly ICardapioPagamentoService? _pagamentos;
        private readonly IMemoryCache _cache;
        private readonly IEnderecoService? _enderecos;

        // Cada busca de endereco custa uma chamada ao Google: sem este teto, qualquer script poderia gastar a cota.
        private const int MaximoDeBuscasPorJanela = 40;
        private static readonly TimeSpan JanelaDeBuscas = TimeSpan.FromMinutes(10);

        // Só permite o prefill na janela de 1h; o teto evita varreduras de números.
        private const int MaximoDeIdentificacoesPorJanela = 30;
        private static readonly TimeSpan JanelaDeIdentificacoes = TimeSpan.FromMinutes(10);

        public PublicCardapioController(ICardapioPublicService service, ICardapioPedidoWebService pedidosWeb, IMemoryCache cache,
            ICardapioPagamentoService? pagamentos = null, IEnderecoService? enderecos = null)
        {
            _enderecos = enderecos;
            _service = service;
            _pedidosWeb = pedidosWeb;
            _pagamentos = pagamentos;
            _cache = cache;
        }

        /// <summary>Verdadeiro quando este cliente ainda pode buscar endereco.</summary>
        private bool PodeBuscarEndereco() =>
            LimitePublicoDoCardapio.Permitir(HttpContext, _cache, "busca-endereco", MaximoDeBuscasPorJanela, JanelaDeBuscas);

        [HttpPost("localizar-endereco")]
        public async Task<IActionResult> LocalizarEndereco([FromBody] LocalizarCardapioEnderecoRequest? request)
        {
            if (request == null) return BadRequestErrorResponse("Corpo da requisicao e obrigatorio.");
            if (!PodeBuscarEndereco()) return StatusCode(429, ApiResponse<object>.Fail("Muitas buscas de endereco. Tente de novo em alguns minutos."));

            try
            {
                return Ok(ApiResponse<CardapioLocalizacaoDto>.Ok(await _service.LocalizarEnderecoAsync(request)));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        /// <summary>
        /// CEP -> rua, bairro, cidade e UF (servico canonico, com cache). Substitui a chamada direta do navegador ao ViaCEP.
        /// Status: ENCONTRADO, NAO_ENCONTRADO, CEP_INVALIDO, INDISPONIVEL (HTTP 200); 429 quando passa do limite.
        /// </summary>
        [HttpGet("cep/{cep}")]
        public async Task<IActionResult> ConsultarCep(string cep, System.Threading.CancellationToken ct)
        {
            if (_enderecos == null) return StatusCode(503, ApiResponse<object>.Fail("Busca de CEP indisponivel.", "INDISPONIVEL"));
            if (!PodeBuscarCep()) return StatusCode(429, ApiResponse<object>.Fail("Muitas buscas de CEP. Tente de novo em alguns minutos."));
            return Ok(ApiResponse<CepResultado>.Ok(await _enderecos.ConsultarCepAsync(cep, ct)));
        }

        /// <summary>CEP e gratuito e vem do cache: o teto e maior que o da busca no mapa, so para barrar varredura.</summary>
        private bool PodeBuscarCep() =>
            LimitePublicoDoCardapio.Permitir(HttpContext, _cache, "busca-cep", 120, JanelaDeBuscas);

        [HttpPost("endereco-do-ponto")]
        public async Task<IActionResult> EnderecoDoPonto([FromBody] CardapioEnderecoDoPontoRequest? request)
        {
            if (request == null) return BadRequestErrorResponse("Corpo da requisicao e obrigatorio.");
            if (!PodeBuscarEndereco()) return StatusCode(429, ApiResponse<object>.Fail("Muitas buscas de endereco. Tente de novo em alguns minutos."));

            try
            {
                return Ok(ApiResponse<CardapioEnderecoDoPontoDto>.Ok(await _service.ObterEnderecoDoPontoAsync(request)));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        /// <summary>
        /// Prefill do checkout: so devolve nome/endereco com a sessao do cliente (cabecalho X-Cliente-Sessao, aberta pelo
        /// link do WhatsApp). O telefone digitado nao identifica mais ninguem (P36). Sem sessao: "nao identificado".
        /// </summary>
        [HttpGet("cliente")]
        public async Task<IActionResult> IdentificarCliente(
            [FromQuery] Guid? estabelecimentoId = null,
            [FromQuery] string? estabelecimentoSlug = null)
        {
            if (!LimitePublicoDoCardapio.Permitir(HttpContext, _cache, "identificar-cliente", MaximoDeIdentificacoesPorJanela, JanelaDeIdentificacoes))
            {
                return StatusCode(429, ApiResponse<object>.Fail("Muitas tentativas. Tente de novo em alguns minutos."));
            }

            try
            {
                var response = await _service.IdentificarClienteAsync(estabelecimentoId, estabelecimentoSlug, Request.Headers["X-Cliente-Sessao"].FirstOrDefault());
                return Ok(ApiResponse<CardapioClienteIdentificadoDto>.Ok(response));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        [HttpGet("catalogo")]
        public async Task<IActionResult> ObterCatalogo(
            [FromQuery] Guid? estabelecimentoId = null,
            [FromQuery] string? estabelecimentoSlug = null,
            [FromQuery] string? busca = null)
        {
            try
            {
                var response = await _service.ObterCatalogoAsync(estabelecimentoId, estabelecimentoSlug, busca);
                return Ok(ApiResponse<CardapioPublicoCatalogoDto>.Ok(response));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        [HttpGet("produtos/{slug}")]
        public async Task<IActionResult> ObterProduto(
            string slug,
            [FromQuery] Guid? estabelecimentoId = null,
            [FromQuery] string? estabelecimentoSlug = null)
        {
            try
            {
                var response = await _service.ObterProdutoAsync(estabelecimentoId, estabelecimentoSlug, slug);
                return response == null
                    ? NotFoundErrorResponse("Produto nao encontrado.")
                    : Ok(ApiResponse<CardapioPublicoProdutoDto>.Ok(response));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        [HttpPost("cotacao")]
        public async Task<IActionResult> CalcularCotacao([FromBody] CalcularCardapioPedidoPublicoRequest? request)
        {
            if (request == null)
            {
                return BadRequestErrorResponse("Corpo da requisicao e obrigatorio.");
            }

            try
            {
                var response = await _service.CalcularCotacaoAsync(request);
                return Ok(ApiResponse<CardapioCotacaoDto>.Ok(response));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        [HttpPost("pedidos")]
        public async Task<IActionResult> CriarPedido([FromBody] CriarCardapioPedidoPublicoRequest? request)
        {
            if (request == null)
            {
                return BadRequestErrorResponse("Corpo da requisicao e obrigatorio.");
            }

            try
            {
                var response = await _service.CriarPedidoAsync(request);
                return Created(string.Empty, ApiResponse<CardapioPedidoPublicoCriadoDto>.Ok(response));
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return ConflictErrorResponse(ex.Message);
            }
            catch (DeliveryDomainException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
        }

        /// <summary>Acompanhamento do pedido pela tela do cardapio. O id (GUID) e o segredo de quem fez o pedido.</summary>
        [HttpGet("pedidos/{id:guid}/status")]
        public async Task<IActionResult> ObterStatusPedido(Guid id)
        {
            try
            {
                var response = await _pedidosWeb.ObterStatusAsync(id);
                return response == null
                    ? NotFoundErrorResponse("Pedido nao encontrado.")
                    : Ok(ApiResponse<CardapioPedidoPublicoStatusDto>.Ok(response));
            }
            catch (DeliveryDomainException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        /// <summary>Codigo novo para quem deixou o anterior vencer (o codigo vale poucos minutos).</summary>
        [HttpPost("pedidos/{id:guid}/novo-codigo")]
        public async Task<IActionResult> GerarNovoCodigo(Guid id)
        {
            if (!LimitePublicoDoCardapio.Permitir(HttpContext, _cache, "novo-codigo", 10, TimeSpan.FromMinutes(10)))
            {
                return StatusCode(429, ApiResponse<object>.Fail("Muitas tentativas. Tente de novo em alguns minutos."));
            }
            try
            {
                var response = await _pedidosWeb.GerarNovoCodigoAsync(id);
                return Ok(ApiResponse<CardapioConfirmacaoDto>.Ok(response));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return ConflictErrorResponse(ex.Message);
            }
            catch (DeliveryDomainException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
        }

        /// <summary>
        /// O cliente desiste antes do aceite. Nao pago: so a intencao de pagamento e cancelada. Pago: o valor volta integralmente
        /// (automatico). Depois do aceite: 409, o cliente fala com a loja. Id + codigo do pedido.
        /// </summary>
        [HttpPost("pedidos/{id:guid}/cancelar")]
        public async Task<IActionResult> CancelarPedido(Guid id, [FromBody] CancelarPedidoPublicoRequest? request)
        {
            if (_pagamentos == null) return StatusCode(503, ApiResponse<object>.Fail("Cancelamento indisponivel.", PagamentoCodigos.NaoConfigurado));
            try
            {
                await _pagamentos.CancelarPeloClienteAsync(id, request?.Codigo, request?.Motivo, HttpContext.RequestAborted);
                var status = await _pedidosWeb.ObterStatusAsync(id);
                return status == null ? NotFoundErrorResponse("Pedido nao encontrado.") : Ok(ApiResponse<CardapioPedidoPublicoStatusDto>.Ok(status));
            }
            catch (PagamentoException ex)
            {
                return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message, ex.Codigo, ex.Detalhes));
            }
            catch (DeliveryDomainException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
        }

        [HttpPost("pedidos/{id:guid}/trocar-telefone")]
        public async Task<IActionResult> TrocarTelefone(Guid id, [FromBody] TrocarTelefonePedidoPublicoRequest? request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Telefone))
            {
                return BadRequestErrorResponse("Informe o WhatsApp do pedido.");
            }
            if (string.IsNullOrWhiteSpace(request.Codigo))
            {
                return BadRequestErrorResponse("Informe o codigo do pedido.");
            }
            if (!LimitePublicoDoCardapio.Permitir(HttpContext, _cache, "trocar-telefone", 10, TimeSpan.FromMinutes(10)))
            {
                return StatusCode(429, ApiResponse<object>.Fail("Muitas tentativas. Tente de novo em alguns minutos."));
            }

            try
            {
                var response = await _pedidosWeb.TrocarTelefoneAsync(id, request.Telefone, request.Codigo);
                return Ok(ApiResponse<CardapioConfirmacaoDto>.Ok(response));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFoundErrorResponse(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return ConflictErrorResponse(ex.Message);
            }
            catch (DeliveryDomainException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
        }
    }
}
