using System;

namespace APIBack.Automation.Services
{
    /// <summary>
    /// Disponibilidade de envio pelo WhatsApp, separada do estado operacional e do responsavel da conversa.
    /// A janela de 24 h conta da ultima mensagem RECEBIDA do cliente (relogio do servidor); mensagem da loja, assumir ou
    /// transferir nao renovam. Dentro dela vale texto livre e midia; fora, so template aprovado da Meta. Nunca encerra o atendimento.
    /// </summary>
    public static class JanelaWhatsApp
    {
        public const string Livre = "livre";
        public const string SomenteTemplate = "somente_template";
        public const string Bloqueado = "bloqueado";

        public const string CodigoJanelaExpirada = "whatsapp_window_expired";
        public const string CodigoNuncaEscreveu = "sem_mensagem_do_cliente";
        public const string CodigoSemResponsavel = "sem_responsavel";
        public const string CodigoEncerrada = "conversa_encerrada";
        public const string CodigoDesconectado = "whatsapp_desconectado";

        public sealed record Resultado(string ModoEnvio, bool JanelaAberta, DateTime? JanelaExpiraEm, bool ClienteNuncaEscreveu, string? MotivoBloqueio);

        public static Resultado Calcular(string status, bool temResponsavel, DateTime? ultimaEntrada, DateTime? janelaFim, bool canalIndisponivel, DateTime agoraUtc)
        {
            var nuncaEscreveu = !ultimaEntrada.HasValue && !janelaFim.HasValue;
            var aberta = !nuncaEscreveu && janelaFim.HasValue && janelaFim.Value > agoraUtc;
            var encerrada = status is "encerrada_manual" or "encerrada_inatividade";
            var humano = status is "em_andamento" or "aguardando_cliente" or "aguardando_interno";

            string? motivo = null;
            string modo;
            if (encerrada) { modo = Bloqueado; motivo = CodigoEncerrada; }
            else if (canalIndisponivel) { modo = Bloqueado; motivo = CodigoDesconectado; }
            else if (!humano) { modo = Bloqueado; motivo = nuncaEscreveu ? CodigoNuncaEscreveu : aberta ? null : CodigoJanelaExpirada; }
            else if (!temResponsavel) { modo = Bloqueado; motivo = CodigoSemResponsavel; }
            else if (aberta) modo = Livre;
            else { modo = SomenteTemplate; motivo = nuncaEscreveu ? CodigoNuncaEscreveu : CodigoJanelaExpirada; }

            return new Resultado(modo, aberta, janelaFim, nuncaEscreveu, motivo);
        }
    }
}
