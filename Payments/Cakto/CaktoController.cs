using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace APIBack.Payments.Cakto
{
    public static class CaktoRegistro
    {
        public static IServiceCollection AddCakto(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<CaktoOptions>(configuration.GetSection(CaktoOptions.Secao));
            services.AddHttpClient(CaktoGateway.NomeHttpClient, (sp, client) =>
            {
                client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<CaktoOptions>>().Value.BaseUrl);
                client.Timeout = TimeSpan.FromSeconds(25);
            });
            services.AddSingleton<CaktoCache>();
            services.AddScoped<CaktoGateway>();
            return services;
        }
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ChaveDaCaktoAttribute : Attribute, IAuthorizationFilter
    {
        public const string Header = "X-Cakto-Chave";

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            var o = context.HttpContext.RequestServices.GetRequiredService<IOptions<CaktoOptions>>().Value;
            if (!o.Ligado) context.Result = new NotFoundResult();
            else if (!o.ChaveConfere(context.HttpContext.Request.Headers[Header]))
                context.Result = new UnauthorizedObjectResult(new { success = false, error = "Chave inválida.", code = "CAKTO_CHAVE" });
        }
    }

    /// <summary>Porta de servidor para servidor. O navegador nunca chama aqui, e o segredo da Cakto nunca sai daqui.</summary>
    [ApiController]
    [AllowAnonymous]
    [ChaveDaCakto]
    [Route("api/apps/cakto")]
    public sealed class CaktoController : ControllerBase
    {
        private readonly CaktoGateway _cakto;
        private readonly CaktoOptions _o;

        public CaktoController(CaktoGateway cakto, IOptions<CaktoOptions> o)
        {
            _cakto = cakto;
            _o = o.Value;
        }

        [HttpGet("config")]
        public IActionResult Config() => Ok(new { success = true, data = new { sdkClientId = _o.SdkClientId ?? string.Empty } });

        [HttpPost("cobrancas")]
        public Task<IActionResult> Cobrar([FromBody] CaktoCobrarRequest body) => Executar(() => _cakto.CobrarAsync(body, HttpContext.RequestAborted));

        [HttpGet("cobrancas/{id:guid}")]
        public Task<IActionResult> Consultar(Guid id) => Executar(() => _cakto.ConsultarAsync(id, HttpContext.RequestAborted));

        [HttpGet("cobrancas")]
        public Task<IActionResult> Procurar([FromQuery] Guid referencia, [FromQuery] string? oferta, [FromQuery] DateTimeOffset desde) =>
            Executar(() => _cakto.ProcurarAsync(referencia, oferta, desde, HttpContext.RequestAborted));

        private async Task<IActionResult> Executar(Func<Task<CaktoCobranca>> fazer)
        {
            try { return Ok(new { success = true, data = await fazer() }); }
            catch (CaktoException e) { return StatusCode(e.Http, new { success = false, error = e.Message, code = e.Codigo }); }
        }
    }
}
