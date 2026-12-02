using System;
using System.Threading.Tasks;
using APIBack.Automation.Services;

namespace APIBack.Atendimento
{
    /// <summary>Grava a mensagem do cliente na conversa da loja (cria cliente e conversa quando preciso). Existe como interface para o pipeline ser testado sem banco.</summary>
    public interface IIngressoDeConversa
    {
        /// <returns>Nulo quando a mensagem e duplicada ou a empresa esta desativada.</returns>
        Task<ConversationIngressResult?> AcrescentarEntradaAsync(
            string idWa,
            string idMensagemWa,
            string conteudo,
            string displayPhoneNumber,
            string? phoneNumberId = null,
            DateTime? dataMensagemUtc = null,
            string? tipoOrigem = null,
            string? telefoneContato = null,
            Guid? idEstabelecimentoDoCanal = null,
            Guid? idCanal = null);

        /// <summary>Mesma gravacao, com midia e citacao (chat novo). Implementacao padrao so para fakes antigos: ignora os extras.</summary>
        Task<ConversationIngressResult?> AcrescentarEntradaAsync(EntradaDeConversa entrada) =>
            AcrescentarEntradaAsync(entrada.IdWa, entrada.IdMensagemWa, entrada.Conteudo, entrada.DisplayPhoneNumber, entrada.PhoneNumberId,
                entrada.DataMensagemUtc, entrada.TipoOrigem, entrada.TelefoneContato, entrada.IdEstabelecimentoDoCanal, entrada.IdCanal);
    }

    public sealed record EntradaDeConversa(
        string IdWa, string IdMensagemWa, string Conteudo, string DisplayPhoneNumber, string? PhoneNumberId, DateTime? DataMensagemUtc,
        string? TipoOrigem, string? TelefoneContato, Guid? IdEstabelecimentoDoCanal, Guid? IdCanal,
        APIBack.Atendimento.Chat.MidiaRecebida? Midia, string? CitadaProvedor)
    {
    }
}
