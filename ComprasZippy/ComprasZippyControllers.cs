using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Controllers;
using APIBack.DTOs.Common;
using APIBack.Extensions;
using APIBack.Payments.Apps;
using APIBack.Payments.Controllers;
using APIBack.Payments.MercadoPago;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
// O [Authorize] e o da casa (le o token que o JwtAuthenticationMiddleware anexou). O do ASP.NET pede um esquema
// de autenticacao que este servidor nao registra e responde 500 em toda chamada.
using AuthorizeAttribute = APIBack.Attributes.AuthorizeAttribute;

namespace APIBack.ComprasZippy
{
    /// <summary>Só o servidor do ZippyClick, com a chave dele, vende a Zippy. A chave de outro sistema não cria loja na Gestão.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class SistemaDasComprasAttribute : Attribute, IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context)
        {
            new ChaveDosAppsAttribute().OnAuthorization(context);
            if (context.Result != null) return;
            var servicos = context.HttpContext.RequestServices;
            var sistema = servicos.GetRequiredService<AppSistemaAtual>().Sistema;
            if (sistema == null || !ReferenceEquals(sistema, servicos.GetRequiredService<IOptions<AppsPagamentosOptions>>().Value.DasLojas))
                context.Result = new NotFoundResult();
        }
    }

    /// <summary>Porta de servidor para servidor da venda da Zippy (combinado A). Nunca é chamada pelo navegador.</summary>
    [ApiController]
    [AllowAnonymous]
    [SistemaDasCompras]
    [Route("api/apps/compras-zippy")]
    public sealed class ComprasZippyController(ICompraZippyService compras, ICriacaoDeLoja lojas, ILogger<ComprasZippyController> logger) : PagamentoControllerBase
    {
        private CancellationToken Ct => HttpContext.RequestAborted;
        private Task<IActionResult> Fazer<T>(Func<Task<T>> acao)
        {
            Response.Headers.CacheControl = "no-store";
            return Executar(acao, logger);
        }

        [HttpGet("config")] public Task<IActionResult> Config() => Fazer(() => compras.ConfigAsync(Ct));
        [HttpPost] public Task<IActionResult> Iniciar([FromBody] CriarCompraZippyRequest body) => Fazer(() => compras.IniciarAsync(body, Ct));
        [HttpGet] public Task<IActionResult> Mudancas([FromQuery] DateTimeOffset desde) => Fazer(() => compras.MudancasAsync(desde, Ct));
        [HttpGet("{compra:guid}")] public Task<IActionResult> Situacao(Guid compra) => Fazer(() => compras.SituacaoAsync(compra, Ct));
        [HttpPut("{compra:guid}/contato")] public Task<IActionResult> Contato(Guid compra, [FromBody] ContatoCompraRequest body) => Fazer(() => compras.ContatoAsync(compra, body, Ct));
        [HttpPost("{compra:guid}/entrar")] public Task<IActionResult> Entrar(Guid compra) => Fazer(() => compras.EntrarAsync(compra, Ct));
        /// <summary>Quem comprou antes de o site criar loja cria a dele agora. Repetir devolve a mesma loja. Não cobra nada.</summary>
        [HttpPost("{compra:guid}/criar-loja")]
        public Task<IActionResult> CriarLoja(Guid compra, [FromBody] LojaDaCompraAntigaRequest body) => Fazer(() => lojas.CriarDemonstracaoAsync(
            new(body.Nome ?? "", body.Whatsapp ?? "", body.Email ?? "", new(compra, (body.Forma ?? "").Trim().ToLowerInvariant(), body.Ate)), Ct));
        [HttpPost("{compra:guid}/cartao")] public Task<IActionResult> Cartao(Guid compra, [FromBody] CartaoCompraRequest body) => Fazer(() => compras.CartaoAsync(compra, body, Ct));
        [HttpPost("{compra:guid}/cancelar")] public Task<IActionResult> Cancelar(Guid compra) => Fazer(() => compras.CancelarAsync(compra, Ct));
        [HttpPost("{compra:guid}/voltar")]
        public Task<IActionResult> Voltar(Guid compra, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] CartaoCompraRequest? body) =>
            Fazer(() => compras.VoltarAsync(compra, body, Ct));
        [HttpPost("{compra:guid}/devolver")] public Task<IActionResult> Devolver(Guid compra) => Fazer(() => compras.DevolverAsync(compra, Ct));
    }

    /// <summary>"Adicionar esta loja": a pessoa entra com a própria senha e aceita a loja que comprou com o e-mail dela.</summary>
    [ApiController]
    [Authorize]
    [Route("api/compras-zippy")]
    public sealed class ComprasZippyConfirmarController(ICompraZippyService compras, ILogger<ComprasZippyConfirmarController> logger) : PagamentoControllerBase
    {
        [HttpGet("a-confirmar")]
        public async Task<IActionResult> Listar() => HttpContext.GetUserId() is { } u
            ? await Executar(() => compras.LojasAConfirmarAsync(u, HttpContext.RequestAborted), logger)
            : Unauthorized(ApiResponse<object>.Fail("Entre na sua conta."));

        [HttpPost("{compra:guid}/confirmar")]
        public async Task<IActionResult> Confirmar(Guid compra) => HttpContext.GetUserId() is { } u
            ? await Executar(() => compras.ConfirmarAsync(compra, u, HttpContext.RequestAborted), logger)
            : Unauthorized(ApiResponse<object>.Fail("Entre na sua conta."));
    }

    [ApiController]
    [Authorize]
    [Route("api/gestao/compras-zippy")]
    public sealed class GestaoComprasZippyController(ICompraZippyService compras, PainelDaChave painel, ILogger<GestaoComprasZippyController> logger) : GestaoControllerBase
    {
        public sealed record ChaveBody(bool? Ligado);

        /// <summary>O liga/desliga das vendas da Zippy: só o dono (super admin) vê e muda. Em qualquer loja dele, porque o produto da Zippy fica na loja do sistema de vendas, não na central.</summary>
        [HttpGet("chave")]
        public Task<IActionResult> Chave() => DoDono(ct => painel.VerAsync(ct));

        [HttpPut("chave")]
        public Task<IActionResult> MudarChave([FromBody] ChaveBody body) => body.Ligado is not { } ligado
            ? Task.FromResult<IActionResult>(BadRequest(ApiResponse<object>.Fail("Diga se é para ligar ou desligar.")))
            : DoDono(async ct =>
            {
                var estado = await painel.MudarAsync(ligado, CurrentUserId!.Value, ct);
                logger.LogInformation("[compras] ev=chave ligado={Ligado} usuario={Usuario}", ligado, CurrentUserId);
                return estado;
            });

        private async Task<IActionResult> DoDono(Func<CancellationToken, Task<ChaveDasVendasDto>> acao)
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsSuperAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            try { return Ok(ApiResponse<object>.Ok(await acao(HttpContext.RequestAborted))); }
            catch (PagamentoException ex) { return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message)); }
        }

        [HttpGet("alertas")]
        public async Task<IActionResult> Alertas()
        {
            if (!CurrentUserId.HasValue) return UnauthorizedResponse();
            if (!CurrentIsPlatformAdmin) return ForbiddenResponse();
            Response.Headers.CacheControl = "no-store";
            return Ok(ApiResponse<object>.Ok(await compras.AlertasAsync(HttpContext.RequestAborted)));
        }
    }
}
