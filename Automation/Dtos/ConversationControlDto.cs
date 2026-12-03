using System;

namespace APIBack.Automation.Dtos
{
    public class ConversationControlDto
    {
        public Guid ConversationId { get; set; }
        public Guid ClientId { get; set; }
        public Guid ConversationGroupId { get; set; }
        public string Status { get; set; } = "com_bot";
        public bool CanBotReply { get; set; }
        /// <summary>Texto livre e midia permitidos agora (atendimento humano com responsavel e janela aberta).</summary>
        public bool CanManualReply { get; set; }
        /// <summary>Pode enviar template aprovado (dentro ou fora da janela, em atendimento humano com responsavel).</summary>
        public bool CanSendTemplate { get; set; }
        /// <summary>livre, somente_template ou bloqueado. Vem do servidor: a tela nao calcula.</summary>
        public string SendMode { get; set; } = "bloqueado";
        /// <summary>Janela de 24 h aberta: contada da ultima mensagem do cliente (relogio do servidor).</summary>
        public bool WindowOpen { get; set; }
        public DateTime? WindowExpiresAt { get; set; }
        /// <summary>O cliente nunca escreveu: nao ha janela, so template.</summary>
        public bool CustomerNeverWrote { get; set; }
        public string? SendBlockReasonCode { get; set; }
        /// <summary>agentes.id do responsavel.</summary>
        public int? AssignedAgentId { get; set; }
        /// <summary>usuario.id do responsavel: compare com o usuario logado.</summary>
        public int? AssignedUserId { get; set; }
        public string? AssignedAgentName { get; set; }
        public DateTime? LastInteractionAt { get; set; }
        /// <summary>Obsoleto: a janela nao encerra mais a conversa. Sempre nulo; use WindowExpiresAt.</summary>
        public DateTime? AutoCloseAt { get; set; }
        public int UnreadCount { get; set; }
    }
}
