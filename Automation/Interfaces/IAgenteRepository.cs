// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System.Threading.Tasks;
using APIBack.Automation.Dtos;

namespace APIBack.Automation.Interfaces
{
    public interface IAgenteRepository
    {
        Task<long?> ObterTelegramChatIdPorAgenteIdAsync(int agenteId);
        Task<HandoverAgentDto?> ObterAgentePorIdAsync(int agenteId);
        Task<HandoverAgentDto?> ObterAgenteSuporteAsync();
        Task<HandoverAgentDto?> ObterAgentePorUsuarioIdAsync(int usuarioId);
        /// <summary>Agente de quem tem vinculo ativo com a loja (ou gere a empresa dela).</summary>
        Task<HandoverAgentDto?> ObterAgenteDaLojaAsync(int agenteId, Guid idEstabelecimento);
        /// <summary>Agentes da loja, mais o do proprio usuario logado.</summary>
        Task<IReadOnlyList<ConversationAgentDto>> ListarAgentesDaLojaAsync(Guid idEstabelecimento, int? usuarioLogadoId);
        /// <summary>Devolve o agente do usuario, criando na primeira vez. Seguro para chamadas simultaneas.</summary>
        Task<HandoverAgentDto?> GarantirAgenteAsync(int usuarioId);
        Task<int?> ObterUsuarioDoAgenteAsync(int agenteId) => Task.FromResult<int?>(null);
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================
