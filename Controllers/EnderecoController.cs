using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.DTOs.Common;
using APIBack.Extensions;
using APIBack.Service;
using APIBack.Service.Endereco;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>
    /// Rotas canonicas de endereco e localizacao (Chat B). Todo formulario do painel usa estas rotas: CEP, endereco -> ponto,
    /// ponto -> endereco e cobertura/cotacao da loja ativa. Resultado esperado (achou, nao achou, aproximado, mapa fora do ar)
    /// volta sempre com HTTP 200 e <c>data.status</c> com um codigo estavel; HTTP de erro so para requisicao malformada ou sem login.
    /// A rota antiga <c>GET /api/localizacao?endereco=</c> continua respondendo (ver LocalizacaoController).
    /// </summary>
    [Route("api/endereco")]
    [ApiController]
    public sealed class EnderecoController : ControllerBase
    {
        private readonly IEnderecoService _service;

        public EnderecoController(IEnderecoService service) => _service = service;

        // Buscar endereco e basico (como a rota antiga): basta estar logado, com qualquer plano ou fase.

        /// <summary>CEP -> rua, bairro, cidade e UF. Status: ENCONTRADO, NAO_ENCONTRADO, CEP_INVALIDO, INDISPONIVEL.</summary>
        [HttpGet("cep/{cep}")]
        [APIBack.Attributes.Authorize]
        public async Task<IActionResult> ConsultarCep(string cep, CancellationToken ct) =>
            Ok(ApiResponse<CepResultado>.Ok(await _service.ConsultarCepAsync(cep, ct)));

        /// <summary>So confere e normaliza os campos (sem rede nem custo). <c>modo</c>: entrega (padrao) ou retirada.</summary>
        [HttpPost("validar")]
        [APIBack.Attributes.Authorize]
        public IActionResult Validar([FromBody] EnderecoDto? endereco, [FromQuery] string? modo)
        {
            if (endereco == null) return BadRequest(ApiResponse<object>.Fail("Corpo da requisicao obrigatorio.", "INVALID_REQUEST"));
            var m = string.Equals(modo, "retirada", StringComparison.OrdinalIgnoreCase) ? ModoEndereco.Retirada : ModoEndereco.Entrega;
            var r = EnderecoRules.Normalizar(endereco, m);
            return Ok(ApiResponse<object>.Ok(new { ok = r.Ok, erros = r.Erros, endereco = r.Endereco }));
        }

        public sealed class ResolverEnderecoRequest
        {
            public EnderecoDto? Endereco { get; set; }
            /// <summary>Cliente dono do cadastro: se ele ja tem este endereco salvo com ponto confirmado, o ponto e reaproveitado.</summary>
            public Guid? ClienteId { get; set; }
            /// <summary>Quando o Google nao acha ou esta fora, aceita o ponto aproximado do OpenStreetMap (sempre aproximado). Padrao: sim.</summary>
            public bool? PermitirAproximado { get; set; }
        }

        /// <summary>
        /// Endereco -> ponto. Status: ENCONTRADO (exato), APROXIMADO (confirmar no mapa), NAO_ENCONTRADO, INDISPONIVEL,
        /// CONFIGURACAO, QUOTA, ENDERECO_INCOMPLETO. Se o corpo ja traz um ponto confirmado (origemPonto), ele e reaproveitado sem consulta.
        /// </summary>
        [HttpPost("resolver")]
        [APIBack.Attributes.Authorize]
        public async Task<IActionResult> Resolver([FromBody] ResolverEnderecoRequest? request)
        {
            if (request?.Endereco == null) return BadRequest(ApiResponse<object>.Fail("Informe o endereco.", "INVALID_REQUEST"));

            var validacao = EnderecoRules.Normalizar(request.Endereco, ModoEndereco.Retirada);
            if (validacao.Erros.Count > 0)
                return UnprocessableEntity(ApiResponse<object>.Fail(validacao.Erros.Values.First(), "ENDERECO_INVALIDO", new { erros = validacao.Erros }));

            var loja = HttpContext.GetEstabelecimentoId() ?? Guid.Empty;
            var r = await _service.ResolverAsync(loja, request.Endereco, request.ClienteId, request.PermitirAproximado ?? true);
            return Ok(ApiResponse<object>.Ok(new
            {
                status = r.Status, mensagem = r.Mensagem, endereco = r.Endereco, exato = r.Exato, temPonto = r.TemPonto,
                consultouProvedor = r.ConsultouProvedor, provedor = r.Provedor
            }));
        }

        public sealed class PontoRequest
        {
            public double? Latitude { get; set; }
            public double? Longitude { get; set; }
        }

        /// <summary>Ponto -> endereco ("usar minha localizacao", pino arrastado). Status: ENCONTRADO, NAO_ENCONTRADO, COORDENADA_INVALIDA, INDISPONIVEL, CONFIGURACAO, QUOTA.</summary>
        [HttpPost("reversa")]
        [APIBack.Attributes.Authorize]
        public async Task<IActionResult> Reversa([FromBody] PontoRequest? request) =>
            Ok(ApiResponse<ReversoResultado>.Ok(await _service.ReversoAsync(request?.Latitude, request?.Longitude)));

        public sealed class CoberturaRequest
        {
            public double? Latitude { get; set; }
            public double? Longitude { get; set; }
            /// <summary>entrega (padrao) ou retirada. Retirada/balcao nunca exige cobertura.</summary>
            public string? Modalidade { get; set; }
            /// <summary>Subtotal dos itens, para o frete gratis acima de um valor.</summary>
            public decimal? Subtotal { get; set; }
        }

        /// <summary>
        /// Cobertura e cotacao do ponto para a loja ativa (a do login): distancia, raio, zona, taxa e frete gratis.
        /// Codigos: DENTRO_DA_AREA, FORA_DO_RAIO, FORA_DAS_ZONAS, NAO_SE_APLICA, SEM_PONTO, LOJA_SEM_COORDENADA, COBERTURA_NAO_CONFIGURADA.
        /// </summary>
        [HttpPost("cobertura")]
        [APIBack.Attributes.Authorize]
        public async Task<IActionResult> Cobertura([FromBody] CoberturaRequest? request)
        {
            var loja = HttpContext.GetEstabelecimentoId() ?? Guid.Empty;
            if (loja == Guid.Empty)
                return Unauthorized(ApiResponse<object>.Fail("Escolha a loja para calcular a entrega.", "UNAUTHENTICATED"));

            request ??= new CoberturaRequest();
            var erroPar = CoordenadaRules.ValidarPar(request.Latitude, request.Longitude);
            if (erroPar != null)
                return UnprocessableEntity(ApiResponse<object>.Fail(erroPar, "COORDENADA_INVALIDA"));

            var entrega = !string.Equals(request.Modalidade?.Trim(), "retirada", StringComparison.OrdinalIgnoreCase)
                          && !string.Equals(request.Modalidade?.Trim(), "balcao", StringComparison.OrdinalIgnoreCase);
            try
            {
                var r = await _service.CoberturaAsync(loja, request.Latitude, request.Longitude, entrega, request.Subtotal ?? 0m);
                var c = r.Cobertura;
                return Ok(ApiResponse<object>.Ok(new
                {
                    codigo = c.Codigo, mensagem = r.Mensagem, cobre = c.Cobre, fora = c.Fora, taxaCalculada = c.TaxaCalculada,
                    distanciaKm = c.DistanciaKm is { } d ? Math.Round(d, 2) : (double?)null,
                    raioKm = c.RaioKm, zona = c.Zona, taxaEntrega = c.TaxaEntrega, freteGratis = c.FreteGratis
                }));
            }
            catch (DeliveryDomainException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
        }
    }
}
