using System;
using System.Threading.Tasks;
using APIBack.DTOs.Common;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace APIBack.Payments.Controllers
{
    /// <summary>Exige a chave de servidor (header X-Apps-Chave). Sem configuracao a rota responde 404, como se nao existisse.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ChaveDosAppsAttribute : Attribute, IAuthorizationFilter
    {
        public const string Header = "X-Apps-Chave";

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            var apps = context.HttpContext.RequestServices.GetRequiredService<IOptions<AppsPagamentosOptions>>().Value;
            var sistema = apps.DaChave(context.HttpContext.Request.Headers[Header]);
            context.HttpContext.RequestServices.GetRequiredService<AppSistemaAtual>().Sistema = sistema;
            if (apps.Ligados.Count == 0) context.Result = new NotFoundResult();
            else if (sistema == null)
                context.Result = new UnauthorizedObjectResult(ApiResponse<object>.Fail("Chave inválida.", PagamentoCodigos.NaoAutenticado));
        }
    }

    /// <summary>
    /// Porta de servidor para servidor dos sistemas do dono: cada um conecta a propria conta Mercado Pago e cobra nela. Nunca e chamada pelo navegador e
    /// nunca devolve token do MP. A loja vem da chave usada, jamais do corpo da requisicao.
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [ChaveDosApps]
    [Route("api/apps/pagamentos")]
    public sealed class AppsPagamentosController : PagamentoControllerBase
    {
        private readonly IAppsPagamentosService _apps;
        private readonly ILogger<AppsPagamentosController> _logger;

        public AppsPagamentosController(IAppsPagamentosService apps, ILogger<AppsPagamentosController> logger)
        {
            _apps = apps;
            _logger = logger;
        }

        [HttpGet("conta")]
        public Task<IActionResult> Conta() => Executar(() => _apps.ContaAsync(HttpContext.RequestAborted), _logger);

        [HttpPost("conta/conectar")]
        public Task<IActionResult> Conectar() => Executar(() => _apps.ConectarAsync(HttpContext.RequestAborted), _logger);

        [HttpDelete("conta")]
        public Task<IActionResult> Desconectar() => Executar(() => _apps.DesconectarAsync(HttpContext.RequestAborted), _logger);

        [HttpPost("cobrancas")]
        public Task<IActionResult> Cobrar([FromBody] AppsCobrarRequest body) => Executar(() => _apps.CobrarAsync(body, HttpContext.RequestAborted), _logger);

        [HttpGet("cobrancas/{referencia:guid}")]
        public Task<IActionResult> Cobranca(Guid referencia) => Executar(() => _apps.CobrancaAsync(referencia, HttpContext.RequestAborted), _logger);

        [HttpPost("cobrancas/{referencia:guid}/devolver")]
        public Task<IActionResult> Devolver(Guid referencia, [FromBody] AppsDevolverRequest body) =>
            Executar(() => _apps.DevolverAsync(referencia, body, HttpContext.RequestAborted), _logger);

        [HttpGet("cobrancas")]
        public Task<IActionResult> Mudancas([FromQuery] DateTimeOffset desde) =>
            Executar(() => _apps.MudancasAsync(desde.UtcDateTime, HttpContext.RequestAborted), _logger);

        [HttpPost("mensalidades")]
        public Task<IActionResult> Assinar([FromBody] AppsMensalRequest body) => Executar(() => _apps.AssinarAsync(body, HttpContext.RequestAborted), _logger);

        [HttpGet("mensalidades/{referencia:guid}")]
        public Task<IActionResult> Mensal(Guid referencia, [FromQuery] string? id) =>
            Executar(() => _apps.MensalAsync(referencia, id, HttpContext.RequestAborted), _logger);

        [HttpDelete("mensalidades/{referencia:guid}")]
        public Task<IActionResult> CancelarMensal(Guid referencia, [FromQuery] string? id) =>
            Executar(() => _apps.CancelarMensalAsync(referencia, id, HttpContext.RequestAborted), _logger);
    }
}
