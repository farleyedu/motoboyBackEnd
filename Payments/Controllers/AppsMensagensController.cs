using System;
using System.Threading.Tasks;
using APIBack.Payments.Apps;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace APIBack.Payments.Controllers
{
    /// <summary>Avisos por WhatsApp dos sistemas do dono, de servidor para servidor. Mesma chave da porta de pagamentos.</summary>
    [ApiController]
    [AllowAnonymous]
    [ChaveDosApps]
    [Route("api/apps/mensagens")]
    public sealed class AppsMensagensController : PagamentoControllerBase
    {
        private readonly IAppsMensagensService _mensagens;
        private readonly ILogger<AppsMensagensController> _logger;

        public AppsMensagensController(IAppsMensagensService mensagens, ILogger<AppsMensagensController> logger)
        {
            _mensagens = mensagens;
            _logger = logger;
        }

        [HttpPost("compra")]
        public Task<IActionResult> Compra([FromBody] AppsAvisoCompraRequest body) => Executar(() => _mensagens.AvisarCompraAsync(body, HttpContext.RequestAborted), _logger);

        /// <summary>O aviso esta ligado para esta loja e o que mudou nos envios dela desde a ultima pergunta.</summary>
        [HttpGet("compra")]
        public Task<IActionResult> Avisos([FromQuery] DateTimeOffset desde) => Executar(() => _mensagens.AvisosAsync(desde.UtcDateTime, HttpContext.RequestAborted), _logger);
    }
}
