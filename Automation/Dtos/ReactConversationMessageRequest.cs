namespace APIBack.Automation.Dtos
{
    /// <summary>Reação da loja numa mensagem. Vazio ou nulo tira a reação.</summary>
    public class ReactConversationMessageRequest
    {
        public string? Emoji { get; set; }
    }
}
