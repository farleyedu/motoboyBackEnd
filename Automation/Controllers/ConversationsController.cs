// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento.Chat;
using APIBack.Attributes;
using APIBack.Automation.Dtos;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Services;
using APIBack.Extensions;
using APIBack.Service;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Automation.Controllers
{
    [ApiController]
    [Route("conversas")]
    public class ConversationsController : ControllerBase
    {
        private const int DefaultPageSize = 50;
        private const int MaxPageSize = 200;
        private readonly IConversationRepository _conversationRepository;
        private readonly ConversationManagementService _managementService;
        private readonly ConversaAnexoService _anexoService;
        private readonly ChatConversaService? _chat;

        /// <summary>Folga do ?desde=: o que mudou um pouco antes do último relógio devolvido também volta (relógio e commit não andam juntos).</summary>
        internal static readonly TimeSpan FolgaDoDesde = TimeSpan.FromSeconds(5);

        public ConversationsController(
            IConversationRepository conversationRepository,
            ConversationManagementService managementService,
            ConversaAnexoService anexoService,
            ChatConversaService? chat = null)
        {
            _conversationRepository = conversationRepository;
            _managementService = managementService;
            _anexoService = anexoService;
            _chat = chat;
        }

        [HttpGet]
        [RequirePermission("WhatsApp", "visualizar")]
        public async Task<IActionResult> ListarConversas([FromQuery] string? estado, [FromQuery] int? responsavel, [FromQuery] bool incluirArquivadas = false,
            [FromQuery] DateTime? desde = null)
        {
            var estabelecimentoId = HttpContext.GetEstabelecimentoId();
            if (!estabelecimentoId.HasValue)
            {
                return BadRequest(new { success = false, error = "Selecione um estabelecimento para listar conversas." });
            }

            // O relógio é lido antes da consulta: o próximo ?desde= nunca pula o que mudou durante ela.
            var agora = DateTime.UtcNow;
            DateTime? desdeComFolga = desde.HasValue ? DesdeComFolga(desde.Value) : null;
            var conversas = await _conversationRepository.ListarFilaAsync(estado, responsavel, incluirArquivadas, estabelecimentoId.Value, desdeComFolga);
            Response.Headers["X-Servidor-Agora"] = agora.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            return Ok(conversas);
        }

        internal static DateTime DesdeComFolga(DateTime desde)
        {
            var utc = desde.Kind switch
            {
                DateTimeKind.Utc => desde,
                DateTimeKind.Local => desde.ToUniversalTime(),
                _ => DateTime.SpecifyKind(desde, DateTimeKind.Utc),
            };
            var piso = DateTime.SpecifyKind(DateTime.MinValue.AddDays(1), DateTimeKind.Utc);
            return utc - piso <= FolgaDoDesde ? piso : utc - FolgaDoDesde;
        }

        [HttpGet("agentes")]
        [RequirePermission("WhatsApp", "visualizar")]
        public async Task<IActionResult> ListarAgentes()
        {
            var estabelecimentoId = HttpContext.GetEstabelecimentoId();
            if (!estabelecimentoId.HasValue)
            {
                return BadRequest(new { success = false, error = "Selecione um estabelecimento para listar agentes." });
            }

            var agentes = await _managementService.ListarAgentesAsync(estabelecimentoId.Value, HttpContext.GetUserId(),
                HttpContext.IsSuperAdmin() || HttpContext.TemPermissao("WhatsApp", "assumir_conversa"));
            return Ok(agentes);
        }

        [HttpPost]
        [RequirePermission("WhatsApp", "enviar_mensagem")]
        public async Task<IActionResult> CriarConversa([FromBody] CreateConversationRequest request)
        {
            var estabelecimentoId = RequireEstabelecimento();
            if (request == null || request.ClienteId == Guid.Empty)
            {
                return BadRequest(new { success = false, error = "Informe um cliente valido." });
            }

            var conversationId = await _conversationRepository.CriarNovaConversaAsync(request.ClienteId, estabelecimentoId);
            return conversationId.HasValue
                ? Ok(new CreateConversationResponse { ConversationId = conversationId.Value, ClientId = request.ClienteId })
                : NotFound(new { success = false, error = "Cliente nao encontrado neste estabelecimento." });
        }

        [HttpGet("{id:guid}/mensagens")]
        [RequirePermission("WhatsApp", "visualizar")]
        public async Task<IActionResult> ObterMensagens(Guid id, [FromQuery] DateTime? before = null, [FromQuery] int pageSize = DefaultPageSize)
        {
            var estabelecimentoId = HttpContext.GetEstabelecimentoId();
            if (!estabelecimentoId.HasValue)
            {
                return BadRequest(new { success = false, error = "Selecione um estabelecimento para consultar mensagens." });
            }

            pageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

            // Garante UTC — ASP.NET pode parsear o query param como Unspecified dependendo do formato
            var beforeUtc = before.HasValue
                ? DateTime.SpecifyKind(before.Value, DateTimeKind.Utc)
                : (DateTime?)null;

            var historico = await _conversationRepository.ObterHistoricoConversaAsync(id, beforeUtc, pageSize, estabelecimentoId.Value);
            return historico == null ? NotFound(new { success = false, error = "Conversa nao encontrada." }) : Ok(historico);
        }

        [HttpGet("{id:guid}/mensagens/busca")]
        [RequirePermission("WhatsApp", "visualizar")]
        public async Task<IActionResult> BuscarMensagens(Guid id, [FromQuery] string? q, [FromQuery] string? before)
        {
            var loja = HttpContext.GetEstabelecimentoId();
            if (!loja.HasValue) return BadRequest(new { success = false, error = "Selecione um estabelecimento para buscar mensagens." });
            if (_chat == null) return ChatIndisponivel();
            try
            {
                return Ok(await _chat.BuscarAsync(loja.Value, id, q, before));
            }
            catch (DeliveryDomainException ex)
            {
                return Erro(ex);
            }
        }

        [HttpGet("{id:guid}/mensagens/{mid:guid}/midia")]
        [RequirePermission("WhatsApp", "visualizar")]
        public Task<IActionResult> AbrirMidia(Guid id, Guid mid, CancellationToken cancellationToken)
            => ServirArquivoAsync(loja => _chat!.MidiaAsync(loja, id, mid, cancellationToken));

        [HttpGet("{id:guid}/anexos/{arquivoId:guid}")]
        [RequirePermission("WhatsApp", "visualizar")]
        public Task<IActionResult> AbrirAnexo(Guid id, Guid arquivoId, CancellationToken cancellationToken)
            => ServirArquivoAsync(loja => _chat!.AnexoAsync(loja, id, arquivoId, cancellationToken));

        [HttpPut("{id:guid}/mensagens/{mid:guid}/reacao")]
        [RequirePermission("WhatsApp", "enviar_mensagem")]
        public async Task<IActionResult> ReagirMensagem(Guid id, Guid mid, [FromBody] ReactConversationMessageRequest? request)
            => await ExecuteManagementAsync(() => _managementService.ReactAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), mid, request?.Emoji));

        /// <summary>
        /// Mídia e anexo de cliente: nunca em cache compartilhado, nunca "adivinhado" pelo navegador, sem script (CSP sandbox).
        /// Abre na aba só imagem, áudio, vídeo e PDF; o resto é sempre download.
        /// </summary>
        private async Task<IActionResult> ServirArquivoAsync(Func<Guid, Task<ArquivoParaTela>> abrir)
        {
            var loja = HttpContext.GetEstabelecimentoId();
            if (!loja.HasValue) return BadRequest(new { success = false, error = "Selecione um estabelecimento para abrir o arquivo." });
            if (_chat == null) return ChatIndisponivel();

            Response.Headers.CacheControl = "private, no-store";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Content-Security-Policy"] = "sandbox";
            try
            {
                var arquivo = await abrir(loja.Value);
                var nome = string.IsNullOrWhiteSpace(arquivo.Nome) ? "arquivo" + ArquivoAssinatura.Extensao(arquivo.Mime) : arquivo.Nome!;
                var disposicao = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue(arquivo.NoNavegador ? "inline" : "attachment");
                disposicao.SetHttpFileName(nome);
                Response.Headers.ContentDisposition = disposicao.ToString();
                return File(arquivo.Conteudo, arquivo.NoNavegador ? arquivo.Mime : "application/octet-stream", enableRangeProcessing: true);
            }
            catch (MidiaIndisponivelException ex)
            {
                return StatusCode(StatusCodes.Status410Gone, new { success = false, disponivel = false, error = ex.Message, code = "MIDIA_INDISPONIVEL" });
            }
            catch (DeliveryDomainException ex)
            {
                return Erro(ex);
            }
        }

        private IActionResult ChatIndisponivel() =>
            StatusCode(StatusCodes.Status503ServiceUnavailable, new { success = false, error = "O chat novo ainda nao esta disponivel.", code = "MIGRATION_PENDING" });

        private IActionResult Erro(DeliveryDomainException ex) =>
            StatusCode(ex.StatusCode, new { success = false, error = ex.Message, code = ex.Code, details = ex.Details });

        /// <summary>Cabeçalho Idempotency-Key (o serviço valida tamanho e caracteres).</summary>
        private string? ChaveDeEnvio() => Request.Headers.TryGetValue("Idempotency-Key", out var valor) ? valor.ToString() : null;

        [HttpPost("{id:guid}/assign")]
        [RequirePermission("WhatsApp", "assumir_conversa")]
        public async Task<IActionResult> AtribuirConversa(Guid id, [FromBody] AssignConversationRequest request)
            => await ExecuteManagementAsync(() => _managementService.AssignAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), request));

        [HttpPost("{id:guid}/back-to-bot")]
        [RequirePermission("WhatsApp", "devolver_robo")]
        public async Task<IActionResult> VoltarParaBot(Guid id)
            => await ExecuteManagementAsync(() => _managementService.BackToBotAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome()));

        [HttpPatch("{id:guid}/status")]
        [RequirePermission("WhatsApp", "assumir_conversa")]
        public async Task<IActionResult> AtualizarStatus(Guid id, [FromBody] UpdateConversationStatusRequest request)
            => await ExecuteManagementAsync(() => _managementService.UpdateStatusAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), request));

        [HttpPost("{id:guid}/close")]
        [RequirePermission("WhatsApp", "encerrar")]
        public async Task<IActionResult> FecharConversa(Guid id, [FromBody] CloseConversationRequest request)
            => await ExecuteManagementAsync(() => _managementService.CloseAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), request));

        [HttpPost("{id:guid}/reopen")]
        [RequirePermission("WhatsApp", "reabrir")]
        public async Task<IActionResult> ReabrirConversa(Guid id, [FromBody] ReopenConversationRequest request)
            => await ExecuteManagementAsync(() => _managementService.ReopenAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), request));

        [HttpPost("{id:guid}/read")]
        [RequirePermission("WhatsApp", "visualizar")]
        public async Task<IActionResult> MarcarComoLida(Guid id)
            => await ExecuteManagementAsync(() => _managementService.MarkAsReadAsync(id, RequireEstabelecimento()));

        [HttpPost("{id:guid}/mensagens")]
        [RequirePermission("WhatsApp", "enviar_mensagem")]
        public async Task<IActionResult> EnviarMensagem(Guid id, [FromBody] SendConversationMessageRequest request)
            => await ExecuteManagementAsync(() => _managementService.SendMessageAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), request, ChaveDeEnvio()));

        /// <summary>Templates aprovados pela Meta que esta conversa pode enviar (inclui quantidade de variaveis).</summary>
        [HttpGet("{id:guid}/templates")]
        [RequirePermission("WhatsApp", "enviar_mensagem")]
        public async Task<IActionResult> ListarTemplates(Guid id)
            => await ExecuteManagementAsync(() => _managementService.ListarTemplatesAsync(id, RequireEstabelecimento()));

        /// <summary>Envia um template aprovado (unica modalidade fora da janela de 24 h; tambem vale dentro dela).</summary>
        [HttpPost("{id:guid}/mensagens/template")]
        [RequirePermission("WhatsApp", "enviar_mensagem")]
        public async Task<IActionResult> EnviarTemplate(Guid id, [FromBody] SendConversationTemplateRequest request)
            => await ExecuteManagementAsync(() => _managementService.SendTemplateAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), request, ChaveDeEnvio()));

        [HttpPost("{id:guid}/mensagens/midia")]
        [RequirePermission("WhatsApp", "enviar_mensagem")]
        public async Task<IActionResult> EnviarMidia(Guid id, [FromBody] SendConversationMediaRequest request)
            => await ExecuteManagementAsync(() => _managementService.SendMediaAsync(id, RequireEstabelecimento(), HttpContext.GetUserId(), HttpContext.GetUserNome(), request, ChaveDeEnvio()));

        [HttpPost("{id:guid}/anexos")]
        [RequirePermission("WhatsApp", "enviar_mensagem")]
        public async Task<IActionResult> UploadAnexo(Guid id, IFormFile file, [FromQuery] string? tipo, CancellationToken cancellationToken)
        {
            try
            {
                var resultado = await _anexoService.SalvarAsync(id, file, cancellationToken, RequireEstabelecimento(), HttpContext.GetUserId(),
                    audio: string.Equals(tipo, "audio", StringComparison.OrdinalIgnoreCase));
                return Ok(resultado);
            }
            catch (ConversationManagementException ex)
            {
                return StatusCode(ex.StatusCode, new { success = false, error = ex.Message, code = ex.Code, details = ex.Details });
            }
        }

        [HttpPost("{id:guid}/archive")]
        [RequirePermission("WhatsApp", "arquivar")]
        public async Task<IActionResult> ArquivarConversa(Guid id)
        {
            var estabelecimentoId = RequireEstabelecimento();
            var detalhes = await _conversationRepository.ArquivarConversaAsync(id, estabelecimentoId);
            return detalhes == null ? NotFound(new { success = false, error = "Conversa nao encontrada." }) : Ok(detalhes);
        }

        private Guid RequireEstabelecimento()
        {
            var estabelecimentoId = HttpContext.GetEstabelecimentoId();
            if (!estabelecimentoId.HasValue)
            {
                throw new ConversationManagementException(422, "Selecione um estabelecimento para continuar.");
            }

            return estabelecimentoId.Value;
        }

        private async Task<IActionResult> ExecuteManagementAsync<T>(Func<Task<T>> action)
        {
            try
            {
                return Ok(await action());
            }
            catch (ConversationManagementException ex)
            {
                return StatusCode(ex.StatusCode, new { success = false, error = ex.Message, code = ex.Code, details = ex.Details });
            }
            catch (DeliveryDomainException ex)
            {
                return Erro(ex);
            }
        }
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================
