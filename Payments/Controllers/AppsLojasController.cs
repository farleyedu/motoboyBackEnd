using System;
using System.Linq;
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
    /// <summary>
    /// A mesma chave de servidor, mais a loja do endereco: ela precisa ter sido liberada pela Gestao. A loja do proprio sistema segue nas portas
    /// dela (<c>api/apps/pagamentos</c>), e a de outro sistema nunca entra por aqui. Loja parada entra (consultar, devolver); quem vende confere na hora.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class LojaDosAppsAttribute : Attribute, IAsyncAuthorizationFilter
    {
        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            new ChaveDosAppsAttribute().OnAuthorization(context);
            if (context.Result != null) return;
            var servicos = context.HttpContext.RequestServices;
            var atual = servicos.GetRequiredService<AppSistemaAtual>();
            var apps = servicos.GetRequiredService<IOptions<AppsPagamentosOptions>>().Value;
            var achou = Guid.TryParse(context.RouteData.Values["loja"]?.ToString(), out var id);
            if (achou && ReferenceEquals(atual.Sistema, apps.DasLojas) && apps.Ligados.All(s => s.IdEstabelecimento != id))
                atual.Loja = await servicos.GetRequiredService<ILojasZippyClickService>().ObterAsync(id, context.HttpContext.RequestAborted);
            if (atual.Loja == null)
                context.Result = new ObjectResult(ApiResponse<object>.Fail("Esta loja ainda não foi liberada para vender produtos.", PagamentoCodigos.LojaNaoLiberada)) { StatusCode = 403 };
        }
    }

    /// <summary>Cobranca das outras lojas ZippyClick, cada uma na conta do Mercado Pago dela. Assinatura nova pede o modulo Assinaturas; ver e cancelar, nao.</summary>
    [ApiController]
    [AllowAnonymous]
    [LojaDosApps]
    [Route("api/apps/lojas/{loja:guid}/pagamentos")]
    public sealed class AppsLojasPagamentosController(IAppsPagamentosService apps, ILogger<AppsLojasPagamentosController> logger) : PagamentoControllerBase
    {
        [HttpGet("conta")]
        public Task<IActionResult> Conta() => Executar(() => apps.ContaAsync(HttpContext.RequestAborted), logger);

        [HttpPost("cobrancas")]
        public Task<IActionResult> Cobrar([FromBody] AppsCobrarRequest body) => Executar(() => apps.CobrarAsync(body, HttpContext.RequestAborted), logger);

        [HttpGet("cobrancas/{referencia:guid}")]
        public Task<IActionResult> Cobranca(Guid referencia) => Executar(() => apps.CobrancaAsync(referencia, HttpContext.RequestAborted), logger);

        [HttpPost("cobrancas/{referencia:guid}/devolver")]
        public Task<IActionResult> Devolver(Guid referencia, [FromBody] AppsDevolverRequest body) =>
            Executar(() => apps.DevolverAsync(referencia, body, HttpContext.RequestAborted), logger);

        [HttpGet("cobrancas")]
        public Task<IActionResult> Mudancas([FromQuery] DateTimeOffset desde) =>
            Executar(() => apps.MudancasAsync(desde.UtcDateTime, HttpContext.RequestAborted), logger);

        [HttpPost("mensalidades")]
        public Task<IActionResult> Assinar([FromBody] AppsMensalRequest body) => Executar(() => apps.AssinarAsync(body, HttpContext.RequestAborted), logger);

        [HttpGet("mensalidades/{referencia:guid}")]
        public Task<IActionResult> Mensal(Guid referencia, [FromQuery] string? id) =>
            Executar(() => apps.MensalAsync(referencia, id, HttpContext.RequestAborted), logger);

        [HttpDelete("mensalidades/{referencia:guid}")]
        public Task<IActionResult> CancelarMensal(Guid referencia, [FromQuery] string? id) =>
            Executar(() => apps.CancelarMensalAsync(referencia, id, HttpContext.RequestAborted), logger);
    }

    /// <summary>Aviso da compra das outras lojas, com o nome delas na mensagem.</summary>
    [ApiController]
    [AllowAnonymous]
    [LojaDosApps]
    [Route("api/apps/lojas/{loja:guid}/mensagens")]
    public sealed class AppsLojasMensagensController(IAppsMensagensService mensagens, ILogger<AppsLojasMensagensController> logger) : PagamentoControllerBase
    {
        [HttpPost("compra")]
        public Task<IActionResult> Compra([FromBody] AppsAvisoCompraRequest body) => Executar(() => mensagens.AvisarCompraAsync(body, HttpContext.RequestAborted), logger);

        [HttpGet("compra")]
        public Task<IActionResult> Avisos([FromQuery] DateTimeOffset desde) => Executar(() => mensagens.AvisosAsync(desde.UtcDateTime, HttpContext.RequestAborted), logger);
    }
}
