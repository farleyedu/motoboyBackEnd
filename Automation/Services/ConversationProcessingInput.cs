// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System;
using APIBack.Automation.Dtos;

namespace APIBack.Automation.Services
{
    public record ConversationProcessingInput(
        WebhookMessageDto Mensagem,
        string Texto,
        string? PhoneNumberDisplay,
        string? PhoneNumberId,
        DateTime? DataMensagemUtc,
        WebhookChangeValueDto Valor,
        string? TextoInterpretado = null,
        Guid? IdEstabelecimento = null,
        Guid? IdCanal = null,
        // Chat novo: o que fica gravado na conversa (legenda ou "Foto", "Áudio"...), o metadado da midia e a mensagem citada.
        // O robo continua recebendo Texto, como sempre.
        string? TextoGravado = null,
        APIBack.Atendimento.Chat.MidiaRecebida? Midia = null,
        string? CitadaProvedor = null
    );
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================
