using System;

namespace APIBack.Automation.Dtos
{
    public class ConversaAnexoResponseDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string? ContentType { get; set; }
        public long Tamanho { get; set; }
        /// <summary>imagem, audio, video ou arquivo.</summary>
        public string? Tipo { get; set; }
    }

    public class SendConversationMediaRequest
    {
        public string Url { get; set; } = string.Empty;
        public string Nome { get; set; } = string.Empty;
        public string? ContentType { get; set; }
        public string? Legenda { get; set; }
        /// <summary>"audio" envia como audio de voz (precisa ter sido enviado com tipo=audio no upload). Nulo = pelo tipo do arquivo.</summary>
        public string? Tipo { get; set; }
        /// <summary>Id devolvido pelo upload (POST /anexos). Com ele a URL nao e necessaria.</summary>
        public Guid? ArquivoId { get; set; }
        /// <summary>Mensagem citada (responder).</summary>
        public Guid? RespostaA { get; set; }
    }
}
