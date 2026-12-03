// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace APIBack.Automation.Dtos
{
    public class ConversationListItemDto
    {
        public Guid Id { get; set; }
        public Guid IdCliente { get; set; }
        public Guid IdConversaOperacional { get; set; }
        public Guid IdConversaGrupo { get; set; }
        public string? ClienteNome { get; set; }
        public string? ClienteNumero { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int? IdAgenteAtribuido { get; set; }
        public string? AgenteNome { get; set; }
        public int QtdNaoLidas { get; set; }
        public DateTime? DataPrimeiraMensagem { get; set; }
        public DateTime? DataUltimaMensagem { get; set; }
        public DateTime DataCriacao { get; set; }
        public DateTime DataAtualizacao { get; set; }
        public DateTime? DataFechamento { get; set; }
        public string? UltimaMensagemConteudo { get; set; }
        public DateTime? UltimaMensagemData { get; set; }
        public string? UltimaMensagemCriadaPor { get; set; }

        // ---- Chat novo (CONTRATO §4.1). Opcionais: servidor antigo nao manda, a tela esconde a peca. ----
        /// <summary>Primeira mensagem do cliente ainda sem resposta humana (so em atendimento humano); null se a loja ja respondeu.</summary>
        public DateTime? AguardandoDesde { get; set; }
        public DateTime? JanelaExpiraEm { get; set; }
        /// <summary>whatsapp_window_expired, sem_mensagem_do_cliente, whatsapp_desconectado ou null.</summary>
        public string? MotivoBloqueio { get; set; }
        public string? UltimaMensagemTipo { get; set; }
        public bool TemFalha { get; set; }
        public APIBack.Atendimento.Chat.PedidoAtivoDto? PedidoAtivo { get; set; }
        public int PedidosAtivos { get; set; }
        /// <summary>Usuario (usuario.id) de quem atende; <see cref="IdAgenteAtribuido"/> e agentes.id. Compare o usuario logado com ESTE.</summary>
        public int? AgenteUsuarioId { get; set; }
        /// <summary>A janela de 24 h do WhatsApp esta aberta (texto livre e midia permitidos).</summary>
        public bool JanelaAberta { get; set; }
        /// <summary>O cliente nunca escreveu neste numero: nao ha janela.</summary>
        public bool ClienteNuncaEscreveu { get; set; }
        /// <summary>livre, somente_template ou bloqueado: o que o servidor aceita enviar agora.</summary>
        public string ModoEnvio { get; set; } = "bloqueado";
    }

    public class ConversationDetailsDto
    {
        public Guid Id { get; set; }
        public Guid IdCliente { get; set; }
        public Guid IdConversaOperacional { get; set; }
        public Guid IdConversaGrupo { get; set; }
        public string? ClienteNome { get; set; }
        public string? ClienteNumero { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int? IdAgenteAtribuido { get; set; }
        /// <summary>usuario.id de quem atende (IdAgenteAtribuido e agentes.id).</summary>
        public int? AgenteUsuarioId { get; set; }
        public string? AgenteNome { get; set; }
        public int QtdNaoLidas { get; set; }
        public DateTime? DataPrimeiraMensagem { get; set; }
        public DateTime? DataUltimaMensagem { get; set; }
        public DateTime DataCriacao { get; set; }
        public DateTime DataAtualizacao { get; set; }
        public DateTime? DataFechamento { get; set; }
        public int? FechadoPorId { get; set; }
        public string? MotivoFechamento { get; set; }
    }

    public class ConversationMessageItemDto
    {
        public Guid Id { get; set; }
        public string CriadaPor { get; set; } = string.Empty;
        public string Conteudo { get; set; } = string.Empty;
        public string Tipo { get; set; } = "texto";
        public string Status { get; set; } = string.Empty;
        public DateTime? DataEnvio { get; set; }
        public DateTime DataCriacao { get; set; }

        // ---- Chat novo (CONTRATO §4.2). Opcionais. ----
        /// <summary>cliente, humano, robo, sistema ou motoboy.</summary>
        public string? Autor { get; set; }
        public APIBack.Atendimento.Chat.MidiaDto? Midia { get; set; }
        public string? Legenda { get; set; }
        public APIBack.Atendimento.Chat.LocalDto? Local { get; set; }
        public APIBack.Atendimento.Chat.ContatoDto? Contato { get; set; }
        public APIBack.Atendimento.Chat.CitadaDto? Citada { get; set; }
        public IReadOnlyList<APIBack.Atendimento.Chat.ReacaoDto>? Reacoes { get; set; }
        public DateTime? EntregueEm { get; set; }
        public DateTime? LidaEm { get; set; }
        /// <summary>Motivo da falha de envio.</summary>
        public string? Erro { get; set; }

        [JsonIgnore] public Guid IdConversa { get; set; }
        [JsonIgnore] public string? Direcao { get; set; }
        [JsonIgnore] public string? IdProvedor { get; set; }
        [JsonIgnore] public string? CodigoErro { get; set; }
        [JsonIgnore] public string? AutorTipo { get; set; }
        [JsonIgnore] public Guid? RespostaA { get; set; }
        [JsonIgnore] public string? RespostaProvedor { get; set; }
    }

    public class ConversationHistoryDto
    {
        public ConversationDetailsDto Conversa { get; set; } = new ConversationDetailsDto();
        public ConversationControlDto? Controle { get; set; }
        public IReadOnlyList<ConversationEventDto> Eventos { get; set; } = Array.Empty<ConversationEventDto>();
        public IReadOnlyList<ConversationMessageItemDto> Mensagens { get; set; } = Array.Empty<ConversationMessageItemDto>();
        public bool HasMore { get; set; }
        public string? Cursor { get; set; }
        /// <summary>Acontecimentos da conversa e dos pedidos do cliente dentro da janela desta pagina (CONTRATO §4.2).</summary>
        public IReadOnlyList<APIBack.Atendimento.Chat.MarcoDto>? Marcos { get; set; }
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================

