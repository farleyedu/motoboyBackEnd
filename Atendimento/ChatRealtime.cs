using System;
using System.Threading.Tasks;
using APIBack.Atendimento.Chat;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Models;
using APIBack.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace APIBack.Atendimento
{
    /// <summary>
    /// Eventos de chat em tempo real (SignalR, mesmo hub do delivery). Vao para um grupo proprio por estabelecimento, so
    /// com quem tem permissao de WhatsApp/chat: quem so enxerga o delivery nao recebe o texto das conversas.
    /// </summary>
    public static class ChatRealtimeEvents
    {
        /// <summary>Chegou ou foi enviada uma mensagem na conversa.</summary>
        public const string MessageCreated = "chat.message.created";
        /// <summary>Recibo da Meta: a mensagem enviada foi entregue, lida ou falhou.</summary>
        public const string MessageStatus = "chat.message.status";
        /// <summary>A conversa mudou (assumida, devolvida ao bot, fechada, reaberta, lida...).</summary>
        public const string ConversationUpdated = "chat.conversation.updated";
        /// <summary>
        /// Cobranca Pix do chat mudou (criada, enviada, paga, expirada, cancelada, reembolsada). Mesmo grupo, mas publicada SO pela outbox de
        /// pagamentos (PagamentoOutboxPublisher, depois do commit), nunca por este publisher nem pelo PipelineDeMensagem. Payload em CONTRATOS.md §6.
        /// </summary>
        public const string ChargeUpdated = "cobrancaAtualizada";

        public static string Group(Guid estabelecimentoId) => $"chat:{estabelecimentoId:N}";
    }

    public interface IChatRealtimePublisher
    {
        Task MensagemCriadaAsync(Message mensagem);
        Task StatusDaMensagemAsync(Guid idConversa, Guid? idMensagem, string? idProvedor, string status, string? erro);
        Task ConversaAtualizadaAsync(Guid idConversa, Guid idEstabelecimento, string motivo);
    }

    /// <summary>Melhor esforco: uma falha aqui nunca derruba o recebimento nem o envio; a tela tem a consulta periodica como reserva.</summary>
    public sealed class ChatRealtimePublisher : IChatRealtimePublisher
    {
        private readonly IHubContext<DeliveryHub> _hub;
        private readonly IConversationRepository _conversas;
        private readonly ILogger<ChatRealtimePublisher> _logger;
        private readonly IFilaDoChat? _fila;

        public ChatRealtimePublisher(IHubContext<DeliveryHub> hub, IConversationRepository conversas, ILogger<ChatRealtimePublisher> logger,
            IFilaDoChat? fila = null)
        {
            _hub = hub;
            _conversas = conversas;
            _logger = logger;
            _fila = fila;
        }

        public async Task MensagemCriadaAsync(Message mensagem)
        {
            var entrada = mensagem.Direcao == DirecaoMensagem.Entrada;
            var midia = mensagem.Midia;
            await PublicarAsync(mensagem.IdConversa, null, ChatRealtimeEvents.MessageCreated, (loja, resumo) => new
            {
                conversationId = mensagem.IdConversa,
                estabelecimentoId = loja,
                messageId = mensagem.Id,
                providerId = string.IsNullOrWhiteSpace(mensagem.IdProvedor) ? mensagem.IdMensagemWa : mensagem.IdProvedor,
                direction = entrada ? "in" : "out",
                type = mensagem.Tipo,
                // Evento em tempo real do painel: o código de acesso do cliente (?c=…) nunca sai daqui (#109).
                text = Cortar(APIBack.Service.ClienteLinkCardapioRules.MascararCodigo(MidiaRecebida.TextoLegivel(mensagem.Conteudo)) ?? string.Empty, 4000),
                createdBy = mensagem.CriadaPor,
                createdAt = DateTime.SpecifyKind(mensagem.DataHora, DateTimeKind.Utc),
                status = mensagem.Status,
                autor = mensagem.AutorTipo ?? AutorDaMensagem.Inferir(entrada, mensagem.CriadaPor),
                midia = midia == null || !TiposDeMidia.TemArquivo(midia.Tipo) || mensagem.Id == Guid.Empty ? null : new MidiaDto
                {
                    Tipo = midia.Tipo, Url = DetalhesDasMensagens.UrlDaMidia(mensagem.IdConversa, mensagem.Id), Mime = midia.Mime, Nome = midia.Nome,
                    Bytes = midia.Bytes, DuracaoSegundos = midia.DuracaoSegundos, Disponivel = SituacoesDeMidia.Disponivel(midia.Situacao),
                },
                legenda = midia?.Legenda,
                local = midia?.Tipo == TiposDeMidia.Local ? MidiaRecebida.Local(midia.Dados) : null,
                contato = midia?.Tipo == TiposDeMidia.Contato ? MidiaRecebida.Contato(midia.Dados) : null,
                aguardandoDesde = resumo?.AguardandoDesde,
                pedidoAtivo = resumo?.PedidoAtivo,
                pedidosAtivos = resumo?.PedidosAtivos,
                dono = Dono(resumo),
                envio = Envio(resumo)
            }, comResumo: true);
        }

        public Task StatusDaMensagemAsync(Guid idConversa, Guid? idMensagem, string? idProvedor, string status, string? erro) =>
            PublicarAsync(idConversa, null, ChatRealtimeEvents.MessageStatus, (loja, _) => new
            {
                conversationId = idConversa,
                estabelecimentoId = loja,
                messageId = idMensagem,
                providerId = idProvedor,
                status,
                error = erro
            });

        public Task ConversaAtualizadaAsync(Guid idConversa, Guid idEstabelecimento, string motivo) =>
            PublicarAsync(idConversa, idEstabelecimento, ChatRealtimeEvents.ConversationUpdated,
                (loja, resumo) => ConversaAtualizadaPayload(idConversa, loja, motivo, resumo), comResumo: true);

        /// <summary>Payload de <c>chat.conversation.updated</c>; o mesmo que a outbox do delivery usa quando o pedido da conversa muda.</summary>
        public static object ConversaAtualizadaPayload(Guid idConversa, Guid loja, string motivo, ResumoDaFila? resumo) => new
        {
            conversationId = idConversa,
            estabelecimentoId = loja,
            reason = motivo,
            estado = resumo?.Estado,
            aguardandoDesde = resumo?.AguardandoDesde,
            pedidoAtivo = resumo?.PedidoAtivo,
            pedidosAtivos = resumo?.PedidosAtivos,
            dono = Dono(resumo),
            envio = Envio(resumo)
        };

        /// <summary>
        /// Disponibilidade de envio (mesma regra do controle da conversa): modo livre/somente_template/bloqueado, janela aberta e quando expira.
        /// Nulo = o resumo nao veio: a tela consulta o controle da conversa.
        /// </summary>
        private static object? Envio(ResumoDaFila? resumo)
        {
            if (resumo == null) return null;
            var j = APIBack.Automation.Services.JanelaWhatsApp.Calcular(resumo.Estado, resumo.IdAgenteAtribuido.HasValue, resumo.UltimaEntrada, resumo.JanelaFim, false, DateTime.UtcNow);
            return new
            {
                modo = j.ModoEnvio,
                janelaAberta = j.JanelaAberta,
                janelaExpiraEm = j.JanelaExpiraEm.HasValue ? DateTime.SpecifyKind(j.JanelaExpiraEm.Value, DateTimeKind.Utc) : (DateTime?)null,
                clienteNuncaEscreveu = j.ClienteNuncaEscreveu,
                motivoBloqueio = j.MotivoBloqueio
            };
        }

        /// <summary>Quem atende agora (nulo = ninguem, ou o resumo nao veio: a tela consulta a lista).</summary>
        private static object? Dono(ResumoDaFila? resumo) =>
            resumo?.IdAgenteAtribuido is int idAgente ? new { idAgente, usuarioId = resumo.AgenteUsuarioId, nome = resumo.AgenteNome } : null;

        private async Task PublicarAsync(Guid idConversa, Guid? lojaConhecida, string evento, Func<Guid, ResumoDaFila?, object> payload, bool comResumo = false)
        {
            try
            {
                var loja = lojaConhecida ?? (await _conversas.ObterPorIdAsync(idConversa))?.IdEstabelecimento;
                if (loja == null || loja == Guid.Empty)
                {
                    _logger.LogWarning("[chat.rt] ev=sem_loja conversa={Conversa} evento={Evento}", idConversa, evento);
                    return;
                }

                // Resumo da fila (espera, pedido, dono), so da conversa desta loja; falhou, o evento sai sem ele.
                var resumo = comResumo && _fila != null ? await ResumoAsync(idConversa, loja.Value) : null;
                await _hub.Clients.Group(ChatRealtimeEvents.Group(loja.Value)).SendAsync(evento, payload(loja.Value, resumo));
                _logger.LogDebug("[chat.rt] ev=publicado evento={Evento} conversa={Conversa} loja={Loja}", evento, idConversa, loja);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[chat.rt] ev=erro evento={Evento} conversa={Conversa}", evento, idConversa);
            }
        }

        private async Task<ResumoDaFila?> ResumoAsync(Guid idConversa, Guid loja)
        {
            try { return await _fila!.ResumoAsync(idConversa, loja); }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[chat.rt] ev=sem_resumo conversa={Conversa}", idConversa);
                return null;
            }
        }

        private static string Cortar(string? texto, int max) =>
            string.IsNullOrEmpty(texto) ? string.Empty : texto.Length <= max ? texto : texto[..max];
    }
}
