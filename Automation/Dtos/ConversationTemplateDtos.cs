using System;
using System.Collections.Generic;

namespace APIBack.Automation.Dtos
{
    /// <summary>Template aprovado pela Meta que a conversa pode enviar.</summary>
    public class ConversationTemplateDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Idioma { get; set; } = string.Empty;
        public string? Categoria { get; set; }
        public string? Cabecalho { get; set; }
        public string? Corpo { get; set; }
        public string? Rodape { get; set; }
        public IReadOnlyList<string> CorpoExemplos { get; set; } = Array.Empty<string>();
        /// <summary>Quantas variaveis {{1}}, {{2}}... o corpo tem: <c>variaveis</c> do envio precisa ter exatamente essa quantidade.</summary>
        public int QuantidadeVariaveis { get; set; }
        /// <summary>O primeiro botao de link tem parte variavel: envie <c>botaoUrlVariavel</c>.</summary>
        public bool BotaoUrlVariavel { get; set; }
        public string? BotaoUrlTexto { get; set; }
    }

    public class SendConversationTemplateRequest
    {
        public Guid TemplateId { get; set; }
        /// <summary>Alternativa ao id: nome tecnico (e idioma) do template.</summary>
        public string? Nome { get; set; }
        public string? Idioma { get; set; }
        /// <summary>Valores de {{1}}, {{2}}... do corpo, na ordem.</summary>
        public List<string>? Variaveis { get; set; }
        public string? BotaoUrlVariavel { get; set; }
    }
}
