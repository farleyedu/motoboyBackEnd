// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Dtos;
using APIBack.Automation.Helpers;
using APIBack.Automation.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace APIBack.Automation.Services
{
    /// <summary>
    /// Envio pela Cloud API da Meta. O token e o ID do numero vem do canal (um token por numero); os numeros da Zippy (origem
    /// zippy/central) sem token proprio usam o token global de configuracao, o do cliente (origem proprio) nunca. Cada envio deixa
    /// linhas [wa.out] no log; falha permanente (ID inexistente, token invalido) marca o canal como "erro".
    /// </summary>
    public class WhatsAppSender
    {
        private readonly IHttpClientFactory _httpFactory;
        private readonly IWhatsAppTokenProvider _tokenProvider;
        private readonly ICanalRepository _canais;
        private readonly ITokenProtector _tokenProtector;
        private readonly IMessageService _mensagens;
        private readonly IConfiguration _configuration;
        private readonly ILogger<WhatsAppSender> _logger;
        private readonly APIBack.Service.ISimulatedCustomerGuard _simulatedGuard;

        public WhatsAppSender(
            IHttpClientFactory httpFactory,
            IWhatsAppTokenProvider tokenProvider,
            ICanalRepository canais,
            ITokenProtector tokenProtector,
            IMessageService mensagens,
            IConfiguration configuration,
            ILogger<WhatsAppSender> logger,
            APIBack.Service.ISimulatedCustomerGuard simulatedGuard)
        {
            _simulatedGuard = simulatedGuard;
            _httpFactory = httpFactory;
            _tokenProvider = tokenProvider;
            _canais = canais;
            _tokenProtector = tokenProtector;
            _mensagens = mensagens;
            _configuration = configuration;
            _logger = logger;
        }

        /// <returns>O id da mensagem na Meta (wamid), ou null quando nada foi enviado (texto vazio, cliente de teste).</returns>
        public Task<string?> SendTextAsync(Guid idConversa, string phoneNumberId, string numeroDestino, string texto, string? displayPhone = null, Guid? idMensagem = null)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return Task.FromResult<string?>(null);
            }

            var payload = new
            {
                messaging_product = "whatsapp",
                to = TelefoneHelper.NormalizeBrazilianForWhatsappTo(numeroDestino),
                type = "text",
                text = new { body = texto }
            };

            return SendPayloadAsync(idConversa, phoneNumberId, payload, "text", idMensagem);
        }

        public Task<string?> SendImageAsync(Guid idConversa, string phoneNumberId, string numeroDestino, string imageUrl, string? displayPhone = null, Guid? idMensagem = null)
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                to = TelefoneHelper.NormalizeBrazilianForWhatsappTo(numeroDestino),
                type = "image",
                image = new { link = imageUrl }
            };

            return SendPayloadAsync(idConversa, phoneNumberId, payload, "image", idMensagem);
        }

        public Task<string?> SendDocumentAsync(Guid idConversa, string phoneNumberId, string numeroDestino, string documentUrl, string? filename, string? displayPhone = null, Guid? idMensagem = null)
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                to = TelefoneHelper.NormalizeBrazilianForWhatsappTo(numeroDestino),
                type = "document",
                document = new { link = documentUrl, filename = string.IsNullOrWhiteSpace(filename) ? null : filename }
            };

            return SendPayloadAsync(idConversa, phoneNumberId, payload, "document", idMensagem);
        }

        public Task<string?> SendReplyButtonsAsync(
            Guid idConversa,
            string phoneNumberId,
            string numeroDestino,
            string bodyText,
            IReadOnlyCollection<WhatsAppReplyButtonOption> options,
            string? displayPhone = null,
            Guid? idMensagem = null)
        {
            if (string.IsNullOrWhiteSpace(bodyText))
            {
                return Task.FromResult<string?>(null);
            }

            var buttons = (options ?? Array.Empty<WhatsAppReplyButtonOption>())
                .Where(option => option != null
                    && !string.IsNullOrWhiteSpace(option.Id)
                    && !string.IsNullOrWhiteSpace(option.Title))
                .Take(3)
                .Select(option => new
                {
                    type = "reply",
                    reply = new
                    {
                        id = option.Id.Trim(),
                        title = option.Title.Trim()
                    }
                })
                .ToArray();

            if (buttons.Length == 0)
            {
                return SendTextAsync(idConversa, phoneNumberId, numeroDestino, bodyText, displayPhone, idMensagem);
            }

            var payload = new
            {
                messaging_product = "whatsapp",
                to = TelefoneHelper.NormalizeBrazilianForWhatsappTo(numeroDestino),
                type = "interactive",
                interactive = new
                {
                    type = "button",
                    body = new { text = bodyText },
                    action = new { buttons }
                }
            };

            return SendPayloadAsync(idConversa, phoneNumberId, payload, "interactive", idMensagem);
        }

        /// <summary>
        /// Modelo aprovado da Meta (unico envio permitido fora da janela de 24 h). <paramref name="corpo"/> preenche {{1}}, {{2}}... do corpo;
        /// <paramref name="sufixoBotaoUrl"/> preenche o {{1}} do primeiro botao de URL. Uma tentativa so: repetir poderia duplicar a mensagem.
        /// <paramref name="marca"/> volta nos recibos desta mensagem: liga o recibo ao envio mesmo quando a resposta da Meta se perdeu.
        /// </summary>
        public Task<string?> SendTemplateAsync(Guid idConversa, string phoneNumberId, string numeroDestino, string nome, string idioma,
            IReadOnlyList<string> corpo, string? sufixoBotaoUrl, Guid? idMensagem = null, bool incertoSemResposta = false, string? marca = null)
        {
            var componentes = new List<object>();
            if (corpo.Count > 0)
                componentes.Add(new { type = "body", parameters = corpo.Select(t => new { type = "text", text = t }).ToArray() });
            if (!string.IsNullOrEmpty(sufixoBotaoUrl))
                componentes.Add(new { type = "button", sub_type = "url", index = "0", parameters = new[] { new { type = "text", text = sufixoBotaoUrl } } });

            var payload = new Dictionary<string, object>
            {
                ["messaging_product"] = "whatsapp",
                ["to"] = TelefoneHelper.NormalizeBrazilianForWhatsappTo(numeroDestino),
                ["type"] = "template",
                ["template"] = new { name = nome, language = new { code = idioma }, components = componentes }
            };
            if (marca != null) payload["biz_opaque_callback_data"] = marca;
            return SendPayloadAsync(idConversa, phoneNumberId, payload, "template", idMensagem, singleAttempt: true, incertoSemResposta: incertoSemResposta);
        }

        /// <summary>Erro da Meta que nao adianta repetir: ID do numero inexistente (100/33), token invalido (190) ou sem permissao (10, 200).</summary>
        internal static bool ErroPermanenteDoCanal(int? codigo, int? subcodigo) =>
            codigo is 190 or 10 or 200 || (codigo == 100 && subcodigo == 33);

        public async Task<string?> SendOperationalAsync(Guid conversationId, string phoneNumberId, string destination, string body, byte[]? media, string? contentType, Guid messageId, string? replyProviderId)
        {
            if (await _simulatedGuard.IsSimulatedConversationAsync(conversationId)) return null;
            var payload = new Dictionary<string, object?> { ["messaging_product"] = "whatsapp", ["to"] = TelefoneHelper.NormalizeBrazilianForWhatsappTo(destination) };
            var type = media == null ? "text" : contentType!.StartsWith("image/") ? "image" : "audio";
            payload["type"] = type;
            if (!string.IsNullOrWhiteSpace(replyProviderId)) payload["context"] = new { message_id = replyProviderId };
            if (media == null) payload["text"] = new { body };
            else
            {
                var canal = await _canais.ObterAtivoPorPhoneNumberIdAsync(phoneNumberId);
                var (token, _) = CanalToken.Resolver(canal, _tokenProtector, _tokenProvider);
                if (string.IsNullOrWhiteSpace(token)) throw new HttpRequestException("Token do WhatsApp nao configurado.");
                using var client = _httpFactory.CreateClient();
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",token);
                using var form = new MultipartFormDataContent();
                form.Add(new StringContent("whatsapp"),"messaging_product");
                form.Add(new StringContent(contentType!),"type");
                var bytes = new ByteArrayContent(media); bytes.Headers.ContentType = new MediaTypeHeaderValue(contentType!);
                form.Add(bytes,"file",type=="image"?"photo.jpg":"audio.m4a");
                var version = _configuration["WhatsApp:GraphApiVersion"] ?? "v23.0";
                using var response = await client.PostAsync($"https://graph.facebook.com/{version}/{phoneNumberId}/media",form);
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var id = json.RootElement.GetProperty("id").GetString();
                payload[type] = type=="image" ? new Dictionary<string,object?>{["id"]=id,["caption"]=body} : new Dictionary<string,object?>{["id"]=id};
            }
            return await SendPayloadAsync(conversationId,phoneNumberId,payload,type,messageId,singleAttempt:true);
        }

        public Task<string?> SendOperationalReactionAsync(Guid conversation,string phone,string destination,string providerId,string emoji) =>
            SendPayloadAsync(conversation,phone,new{messaging_product="whatsapp",to=TelefoneHelper.NormalizeBrazilianForWhatsappTo(destination),type="reaction",reaction=new{message_id=providerId,emoji}},"reaction",null,singleAttempt:true);

        internal static bool AllowedMediaUrl(Uri uri) => uri.Scheme=="https" && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo)
            && (uri.Host=="lookaside.fbsbx.com" || uri.Host.EndsWith(".fbcdn.net",StringComparison.OrdinalIgnoreCase) || uri.Host=="graph.facebook.com");
        public async Task<(byte[] Content,string Type)> DownloadOperationalMediaAsync(Guid est,string phone,string mediaId,CancellationToken ct)
        {
            try
            {
                var (bytes,_)=await BaixarMidiaAsync(est,phone,mediaId,10485760,ct);
                var type=APIBack.Service.CommunicationService.DetectType(bytes);
                if(type==null)throw new APIBack.Service.DeliveryDomainException(422,"CHAT_FILE_INVALID","Midia recebida em formato nao suportado.");
                return(bytes,type);
            }
            catch(MidiaGrandeException){throw new APIBack.Service.DeliveryDomainException(422,"CHAT_FILE_INVALID","Arquivo deve ter ate 10 MB.");}
            catch(MidiaVencidaException){throw new APIBack.Service.DeliveryDomainException(502,"CLIENT_MEDIA_UNAVAILABLE","Nao foi possivel abrir a midia no WhatsApp. Tente novamente.");}
        }

        /// <summary>A Meta nao tem mais a midia (o id venceu ou foi apagado). Tentar de novo nao adianta.</summary>
        public sealed class MidiaVencidaException(string mensagem) : Exception(mensagem);
        /// <summary>A midia passa do limite pedido.</summary>
        public sealed class MidiaGrandeException(long limite) : Exception($"Midia acima de {limite} bytes.");

        /// <summary>
        /// Baixa a midia recebida pelo id da Meta, so do numero desta loja. Devolve os bytes e o tipo que a Meta informou.
        /// <see cref="MidiaVencidaException"/> quando a Meta diz que ela nao existe mais; HttpRequestException quando vale tentar de novo.
        /// </summary>
        public async Task<(byte[] Conteudo,string? Mime)> BaixarMidiaAsync(Guid est,string phone,string mediaId,long limite,CancellationToken ct)
        {
            var canal=await _canais.ObterAtivoPorPhoneNumberIdAsync(phone);
            if(canal?.IdEstabelecimento!=est||!mediaId.All(char.IsAsciiDigit)||mediaId.Length is <1 or >100)
                throw new APIBack.Service.DeliveryDomainException(404,"CHAT_ATTACHMENT_INVALID","Anexo indisponivel nesta loja.");
            var (token,_)=CanalToken.Resolver(canal,_tokenProtector,_tokenProvider);
            if(string.IsNullOrWhiteSpace(token))throw new APIBack.Service.DeliveryDomainException(503,"CLIENT_MEDIA_UNAVAILABLE","WhatsApp da loja indisponivel.");
            using var client=_httpFactory.CreateClient("chat-media");
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",token);
            var version=_configuration["WhatsApp:GraphApiVersion"]??"v23.0";
            using var metadata=await client.GetAsync($"https://graph.facebook.com/{version}/{mediaId}?phone_number_id={Uri.EscapeDataString(phone)}",ct);
            if(metadata.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Gone)
                throw new MidiaVencidaException($"Meta respondeu {(int)metadata.StatusCode} para a midia.");
            metadata.EnsureSuccessStatusCode();
            using var json=JsonDocument.Parse(await metadata.Content.ReadAsStringAsync(ct));
            if(!json.RootElement.TryGetProperty("url",out var urlJson)||!Uri.TryCreate(urlJson.GetString(),UriKind.Absolute,out var url)||!AllowedMediaUrl(url))throw new HttpRequestException("URL de midia nao permitida.");
            if(json.RootElement.TryGetProperty("file_size",out var tamanho)&&tamanho.TryGetInt64(out var bytesInformados)&&bytesInformados>limite)throw new MidiaGrandeException(limite);
            var mime=json.RootElement.TryGetProperty("mime_type",out var m)&&m.ValueKind==JsonValueKind.String?m.GetString()?.Split(';')[0].Trim().ToLowerInvariant():null;
            using var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct);
            if(response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Gone)throw new MidiaVencidaException("Link da midia vencido.");
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentLength>limite)throw new MidiaGrandeException(limite);
            await using var stream=await response.Content.ReadAsStreamAsync(ct);using var buffer=new System.IO.MemoryStream();var chunk=new byte[8192];int count;
            while((count=await stream.ReadAsync(chunk,ct))>0){if(buffer.Length+count>limite)throw new MidiaGrandeException(limite);await buffer.WriteAsync(chunk.AsMemory(0,count),ct);}
            return(buffer.ToArray(),mime);
        }

        /// <summary>
        /// Envio feito por uma pessoa da loja (texto, foto, audio, video, documento), citando ou nao. Uma tentativa por vez:
        /// erro claro da Meta (4xx, ou 429/5xx com corpo de erro) e falha certa; sem resposta (tempo esgotado, 502/504 vazio) vira
        /// <see cref="EnvioIncertoException"/>, porque a mensagem pode ter chegado e reenviar duplicaria.
        /// </summary>
        public async Task<string?> EnviarDoAtendimentoAsync(Guid idConversa, string phoneNumberId, string numeroDestino, string tipo, string? texto,
            string? link, string? nomeArquivo, string? contexto, Guid idMensagem)
        {
            var payload = new Dictionary<string, object?>
            {
                ["messaging_product"] = "whatsapp",
                ["to"] = TelefoneHelper.NormalizeBrazilianForWhatsappTo(numeroDestino),
                ["type"] = tipo,
            };
            if (!string.IsNullOrWhiteSpace(contexto)) payload["context"] = new { message_id = contexto };
            payload[tipo] = tipo switch
            {
                "text" => new Dictionary<string, object?> { ["body"] = texto },
                "audio" => new Dictionary<string, object?> { ["link"] = link },
                "document" => new Dictionary<string, object?> { ["link"] = link, ["filename"] = string.IsNullOrWhiteSpace(nomeArquivo) ? null : nomeArquivo, ["caption"] = string.IsNullOrWhiteSpace(texto) ? null : texto },
                _ => new Dictionary<string, object?> { ["link"] = link, ["caption"] = string.IsNullOrWhiteSpace(texto) ? null : texto },
            };
            return await SendPayloadAsync(idConversa, phoneNumberId, payload, tipo, idMensagem, singleAttempt: true, incertoSemResposta: true);
        }

        /// <summary>A Meta nao respondeu: a mensagem pode ter saido. Ninguem reenvia sozinho.</summary>
        /// <summary>Chave em Exception.Data com o codigo de erro da Meta, quando ela recusou.</summary>
        public const string CodigoDaMeta = "meta_codigo";

        public sealed class EnvioIncertoException(string mensagem) : HttpRequestException(mensagem);

        private async Task<string?> SendPayloadAsync(Guid idConversa, string phoneNumberId, object payload, string payloadType, Guid? idMensagem, bool singleAttempt = false, bool incertoSemResposta = false)
        {
            // Cliente de teste (simulador): a conversa e gravada normalmente, mas nada sai para o WhatsApp de verdade.
            if (await _simulatedGuard.IsSimulatedConversationAsync(idConversa))
            {
                _logger.LogInformation("[wa.out] ev=suprimida motivo=cliente_de_teste conversa={Conversa} tipo={Tipo}", idConversa, payloadType);
                return null;
            }

            var canal = await _canais.ObterAtivoPorPhoneNumberIdAsync(new string((phoneNumberId ?? string.Empty).Where(char.IsDigit).ToArray()));
            // Numero zippy/central sem token proprio usa o token global (WhatsApp__AccessToken) de proposito; o proprio do cliente, nunca.
            var (token, origemToken) = CanalToken.Resolver(canal, _tokenProtector, _tokenProvider);

            if (string.IsNullOrWhiteSpace(token))
            {
                var semToken = "Nenhum token da Meta configurado para este numero.";
                _logger.LogError("[wa.out] ev=falhou motivo=sem_token conversa={Conversa} canal={Canal} phone_number_id={PhoneNumberId}", idConversa, canal?.Id, phoneNumberId);
                if (canal != null) await _canais.MarcarErroAsync(canal.Id, semToken, desativar: false);
                throw new HttpRequestException($"WhatsApp: {semToken}");
            }

            var client = _httpFactory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var graphVersion = _configuration["WhatsApp:GraphApiVersion"] ?? "v23.0";
            var endpoint = $"https://graph.facebook.com/{graphVersion}/{phoneNumberId}/messages";
            var json = JsonSerializer.Serialize(payload);

            var esperas = singleAttempt ? Array.Empty<TimeSpan>() : new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2) };
            string? ultimoCorpo = null;
            int? ultimoStatus = null;
            int? ultimoCodigo = null;
            int? ultimoSubcodigo = null;
            string? ultimaMensagem = null;

            for (var tentativa = 1; tentativa <= esperas.Length + 1; tentativa++)
            {
                var relogio = Stopwatch.StartNew();
                using var content = new StringContent(json, Encoding.UTF8, "application/json");

                try
                {
                    using var resposta = await client.PostAsync(endpoint, content);
                    var corpo = await resposta.Content.ReadAsStringAsync();
                    relogio.Stop();

                    if (resposta.IsSuccessStatusCode)
                    {
                        var wamid = ExtrairWamid(corpo);
                        _logger.LogInformation(
                            "[wa.out] ev=enviada conversa={Conversa} canal={Canal} wa={Wa} tipo={Tipo} tentativa={Tentativa} token={Token} ms={Ms}",
                            idConversa, canal?.Id, wamid, payloadType, tentativa, origemToken, relogio.ElapsedMilliseconds);

                        if (canal != null) await _canais.MarcarEnvioOkAsync(canal.Id);
                        if (idMensagem.HasValue && !string.IsNullOrWhiteSpace(wamid))
                        {
                            try { await _mensagens.VincularProvedorAsync(idMensagem.Value, wamid); }
                            catch (Exception ex) { _logger.LogWarning(ex, "[wa.out] ev=sem_vinculo conversa={Conversa} mensagem={Mensagem}", idConversa, idMensagem); }
                        }

                        return wamid;
                    }

                    ultimoStatus = (int)resposta.StatusCode;
                    ultimoCorpo = corpo;
                    (ultimoCodigo, ultimoSubcodigo, ultimaMensagem) = ExtrairErro(corpo);
                    // Gateway sem resposta da Meta (502/503/504 sem erro dela): nao da para saber se saiu.
                    if (incertoSemResposta && ultimoStatus >= 500 && ultimoCodigo == null)
                    {
                        _logger.LogWarning("[wa.out] ev=incerta conversa={Conversa} canal={Canal} http={Http}", idConversa, canal?.Id, ultimoStatus);
                        throw new EnvioIncertoException("O WhatsApp nao confirmou o envio. A mensagem pode ter chegado.");
                    }
                    _logger.LogWarning(
                        "[wa.out] ev=tentativa_falhou conversa={Conversa} canal={Canal} tentativa={Tentativa} http={Http} codigo={Codigo} subcodigo={Subcodigo} motivo=\"{Motivo}\" ms={Ms}",
                        idConversa, canal?.Id, tentativa, ultimoStatus, ultimoCodigo, ultimoSubcodigo, ultimaMensagem, relogio.ElapsedMilliseconds);

                    // 4xx (menos 429) e erro do pedido, nao do servidor: repetir nao muda nada.
                    if (ultimoStatus is >= 400 and < 500 and not 429) break;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // Sem conectar, nada saiu; depois de conectar (tempo esgotado no meio), pode ter saido.
                    if (incertoSemResposta && !(ex is HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError }))
                    {
                        _logger.LogWarning(ex, "[wa.out] ev=incerta conversa={Conversa} canal={Canal} motivo=sem_resposta", idConversa, canal?.Id);
                        throw new EnvioIncertoException("O WhatsApp nao respondeu. A mensagem pode ter chegado.");
                    }
                    ultimoCorpo = ex.Message;
                    _logger.LogWarning(ex, "[wa.out] ev=tentativa_falhou conversa={Conversa} canal={Canal} tentativa={Tentativa} motivo=rede", idConversa, canal?.Id, tentativa);
                }

                if (tentativa <= esperas.Length)
                {
                    await Task.Delay(esperas[tentativa - 1]);
                }
            }

            var motivo = ultimaMensagem ?? ultimoCorpo ?? "sem resposta";
            var permanente = ErroPermanenteDoCanal(ultimoCodigo, ultimoSubcodigo);
            _logger.LogError(
                "[wa.out] ev=falhou conversa={Conversa} canal={Canal} phone_number_id={PhoneNumberId} http={Http} codigo={Codigo} subcodigo={Subcodigo} permanente={Permanente} motivo=\"{Motivo}\"",
                idConversa, canal?.Id, phoneNumberId, ultimoStatus, ultimoCodigo, ultimoSubcodigo, permanente, motivo);

            if (canal != null) await _canais.MarcarErroAsync(canal.Id, $"{ultimoCodigo}/{ultimoSubcodigo}: {motivo}", desativar: permanente);

            throw new HttpRequestException($"WhatsApp API retornou erro {ultimoStatus}: {ultimoCorpo}") { Data = { [CodigoDaMeta] = ultimoCodigo } };
        }

        internal static string? ExtrairWamid(string corpo)
        {
            try
            {
                using var doc = JsonDocument.Parse(corpo);
                return doc.RootElement.TryGetProperty("messages", out var mensagens) && mensagens.ValueKind == JsonValueKind.Array && mensagens.GetArrayLength() > 0
                    ? mensagens[0].TryGetProperty("id", out var id) ? id.GetString() : null
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        internal static (int? Codigo, int? Subcodigo, string? Mensagem) ExtrairErro(string corpo)
        {
            try
            {
                using var doc = JsonDocument.Parse(corpo);
                if (!doc.RootElement.TryGetProperty("error", out var erro)) return (null, null, null);

                int? Inteiro(string nome) => erro.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
                var mensagem = erro.TryGetProperty("message", out var m) ? m.GetString() : null;
                return (Inteiro("code"), Inteiro("error_subcode"), mensagem);
            }
            catch (JsonException)
            {
                return (null, null, null);
            }
        }
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================
