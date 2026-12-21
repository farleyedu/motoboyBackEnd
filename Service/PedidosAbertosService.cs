using System;
using System.Threading.Tasks;
using APIBack.DTOs.Atendimento;
using APIBack.Repository.Interface;
using Microsoft.Extensions.Logging;

namespace APIBack.Service
{
    public interface IPedidosAbertosService
    {
        /// <summary>A loja aceita pedido agora? Interruptor "aceitando pedidos" + horario de funcionamento (sem horario = fechada).</summary>
        Task<SituacaoPedidos> AvaliarAsync(Guid estabelecimentoId, bool aceitaPedidos);

        /// <summary>Horario de atendimento da loja (o mesmo que decide aberta/fechada); nulo se nao der para ler.</summary>
        Task<HorarioAtendimentoDto?> ObterHorarioAsync(Guid estabelecimentoId);
    }

    /// <summary>Uma unica leitura da regra de pedidos abertos, para o cardapio (vitrine, cotacao e pedido) nunca divergir.</summary>
    public sealed class PedidosAbertosService : IPedidosAbertosService
    {
        private readonly IAtendimentoRepository _atendimento;
        private readonly ILogger<PedidosAbertosService> _logger;
        private readonly TimeProvider _relogio;

        public PedidosAbertosService(
            IAtendimentoRepository atendimento,
            ILogger<PedidosAbertosService> logger,
            TimeProvider? relogio = null)
        {
            _atendimento = atendimento;
            _logger = logger;
            _relogio = relogio ?? TimeProvider.System;
        }

        public async Task<HorarioAtendimentoDto?> ObterHorarioAsync(Guid estabelecimentoId)
        {
            try
            {
                return (await _atendimento.GetConfigAsync(estabelecimentoId)).HorarioAtendimento;
            }
            catch (Exception ex)
            {
                // Sem conseguir ler o horario nao ha como afirmar que a loja esta aberta: fica fechada e o erro vai para o log.
                _logger.LogWarning(ex, "[cardapio] ev=sem_horario loja={Loja}", estabelecimentoId);
                return null;
            }
        }

        public async Task<SituacaoPedidos> AvaliarAsync(Guid estabelecimentoId, bool aceitaPedidos)
        {
            var horario = await ObterHorarioAsync(estabelecimentoId);

            // Cliente e IA: o horario SEMPRE vale. Fuso da loja (timezone_iana), nao o de Sao Paulo fixo.
            return PedidosAbertosRules.Avaliar(
                aceitaPedidos,
                horario,
                AtendimentoConfigRules.ParaHorarioLocal(_relogio.GetUtcNow().UtcDateTime, horario?.Timezone));
        }
    }
}
