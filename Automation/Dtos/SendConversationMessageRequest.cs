namespace APIBack.Automation.Dtos
{
    public class SendConversationMessageRequest
    {
        public string Mensagem { get; set; } = string.Empty;
        /// <summary>Mensagem citada (responder). Precisa ter o id do WhatsApp.</summary>
        public System.Guid? RespostaA { get; set; }
    }
}
