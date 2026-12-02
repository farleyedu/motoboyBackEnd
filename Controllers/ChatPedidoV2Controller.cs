using System;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Atendimento.Chat;
using APIBack.Attributes;
using APIBack.DTOs.Common;
using APIBack.Extensions;
using APIBack.Repository;
using APIBack.Repository.Interface;
using APIBack.Service;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>
    /// Rotas do chat novo sobre o pedido e o cliente (zippy-admin/docs/chat-prototipo/prompts/CONTRATO.md §4.3). Loja sempre a do token.
    /// Nenhuma delas avisa o cliente: avisar retirada continua na rota de sempre.
    /// </summary>
    [ApiController]
    public sealed class ChatPedidoV2Controller : ControllerBase
    {
        private readonly IPedidoNoChat _pedidos;
        private readonly IRestaurantSettingsRepository _restaurante;
        private readonly IDeliveryZonaRepository _zonas;
        private readonly ResumoDoClienteRepositorio _resumo;

        public ChatPedidoV2Controller(IPedidoNoChat pedidos, IRestaurantSettingsRepository restaurante, IDeliveryZonaRepository zonas,
            ResumoDoClienteRepositorio resumo)
        {
            _pedidos = pedidos;
            _restaurante = restaurante;
            _zonas = zonas;
            _resumo = resumo;
        }

        /// <summary>Marca pronto (pedido próprio pendente, atribuído ou aguardando motoboy). Repetir não muda nada.</summary>
        [HttpPost("api/v2/delivery/pedidos/{pedidoId:int}/pronto")]
        [RequirePermission("Delivery", "editar_pedido")]
        public Task<IActionResult> MarcarPronto(int pedidoId) =>
            Executar((loja, ator) => _pedidos.MarcarProntoAsync(loja, ator, pedidoId));

        /// <summary>Desmarca pronto enquanto o pedido não saiu. Repetir não muda nada.</summary>
        [HttpDelete("api/v2/delivery/pedidos/{pedidoId:int}/pronto")]
        [RequirePermission("Delivery", "editar_pedido")]
        public Task<IActionResult> DesmarcarPronto(int pedidoId) =>
            Executar((loja, ator) => _pedidos.DesmarcarProntoAsync(loja, ator, pedidoId));

        /// <summary>
        /// Troca o endereço antes de sair. 409 FORA_DA_AREA (passa com aceitarForaDaArea), 409 TAXA_MUDA (passa com aceitarTaxa),
        /// 409 PEDIDO_MUDOU (versão do detalhe não bate). Pago ou com Pix aberto: grava o endereço e mantém taxa e total.
        /// </summary>
        [HttpPatch("api/v2/delivery/pedidos/{pedidoId:int}/endereco")]
        [RequirePermission("Delivery", "editar_pedido")]
        public Task<IActionResult> TrocarEndereco(int pedidoId, [FromBody] TrocaDeEnderecoRequest? request) =>
            Executar(async (loja, ator) =>
            {
                var restaurante = await _restaurante.GetAsync(loja)
                    ?? throw new DeliveryDomainException(409, ErrosOperacionais.LojaSemCoordenada, "Cadastre o endereço da loja antes.");
                var zonas = await _zonas.ListAtivasOrdenadasAsync(loja);
                return await _pedidos.TrocarEnderecoAsync(loja, ator, pedidoId, request ?? new TrocaDeEnderecoRequest(), restaurante, zonas);
            });

        /// <summary>Desde, pedidos, concluídos, gasto, média, favorito e último pedido do cliente nesta loja.</summary>
        [HttpGet("api/v2/clientes/{clienteId:guid}/resumo")]
        [RequirePermission("Delivery", "visualizar")]
        public Task<IActionResult> ResumoDoCliente(Guid clienteId) =>
            Executar(async (loja, _) => await _resumo.LerAsync(loja, clienteId)
                ?? throw new DeliveryDomainException(404, "CLIENTE_NAO_ENCONTRADO", "Cliente não encontrado."));

        private async Task<IActionResult> Executar<T>(Func<Guid, int, Task<T>> acao)
        {
            var ator = HttpContext.GetUserId() ?? 0;
            var loja = HttpContext.GetEstabelecimentoId() ?? Guid.Empty;
            if (ator <= 0 || loja == Guid.Empty)
                return Unauthorized(ApiResponse<object>.Fail("Contexto autenticado invalido.", "UNAUTHENTICATED"));
            Response.Headers.CacheControl = "no-store";
            try
            {
                return Ok(ApiResponse<T>.Ok(await acao(loja, ator)));
            }
            catch (DeliveryDomainException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code, ex.Details));
            }
        }
    }
}
