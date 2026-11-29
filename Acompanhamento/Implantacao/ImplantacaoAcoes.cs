using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.DTOs.Gestao;
using APIBack.Model.Delivery;
using APIBack.Service;
using APIBack.Service.Interface;
using Microsoft.Extensions.Configuration;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>Liga a implantacao aos servicos que ja existem. A equipe Zippy age como super admin.</summary>
    public sealed class ImplantacaoAcoes : IImplantacaoAcoes
    {
        private readonly IGestaoService _gestao;
        private readonly IAcessoService _acesso;
        private readonly IPedidoCoreService _pedidos;
        private readonly IPedidoQueueService _fila;
        private readonly ISituacaoComercialService _situacao;
        private readonly IConfiguration _configuration;

        public ImplantacaoAcoes(IGestaoService gestao, IAcessoService acesso, IPedidoCoreService pedidos, IPedidoQueueService fila,
            ISituacaoComercialService situacao, IConfiguration configuration)
        {
            _gestao = gestao;
            _acesso = acesso;
            _pedidos = pedidos;
            _fila = fila;
            _situacao = situacao;
            _configuration = configuration;
        }

        public Task<AcessoLinkDto> CriarUsuarioAsync(Guid estabelecimentoId, string nome, string email, string telefone, string tipo, int actorUserId, CancellationToken ct) =>
            _gestao.CriarResponsavelAsync(actorUserId, null, null, null, null, true, estabelecimentoId,
                new ResponsavelRequest { Nome = nome, Email = email, Telefone = telefone, Tipo = tipo });

        public Task<AcessoLinkDto> GerarLinkAsync(Guid estabelecimentoId, int usuarioId, int actorUserId, CancellationToken ct) =>
            _acesso.GerarLinkAsync(estabelecimentoId, usuarioId, actorUserId, ct);

        /// <summary>Endereco do painel para montar o link do convite; nulo quando nao configurado.</summary>
        public string? BaseDoPainel
        {
            get
            {
                var url = _configuration["App:BaseUrl"]?.Trim().TrimEnd('/');
                return url != null && url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? url : null;
            }
        }

        public async Task<int> CriarPedidoTesteAsync(Guid estabelecimentoId, int actorUserId, Guid testeId, DadosLojaPedido loja, string telefone, CancellationToken ct)
        {
            // Origem simulador: fica fora dos relatorios, do caixa, da impressao e das vagas de motoboy, e nao gera cobranca.
            // O pedido vai para o endereco da propria loja.
            var pedido = await _pedidos.CreateAsync(estabelecimentoId, actorUserId, new CreatePedidoRequest
            {
                Origem = PedidoOrigem.Simulador,
                OrigemRef = $"implantacao:{testeId:N}",
                NomeCliente = "Pedido de teste",
                TelefoneCliente = telefone,
                Rua = loja.Rua, Numero = loja.Numero, Bairro = loja.Bairro, Cidade = loja.Cidade, Estado = loja.Uf,
                Latitude = loja.Latitude, Longitude = loja.Longitude,
                Itens = new List<PedidoItemRequest> { new() { Nome = "Item de teste", Quantidade = 1, PrecoUnitario = 1m } },
                Observacoes = "PEDIDO DE TESTE: não preparar nem cobrar.",
                TipoPagamento = "dinheiro",
                RastreioOptIn = true
            }, null, autoAtribuir: false);
            return pedido.Id;
        }

        public Task SaiuAsync(Guid estabelecimentoId, int actorUserId, int pedidoId) =>
            _fila.MarcarSaiuManualAsync(estabelecimentoId, actorUserId, pedidoId, "Teste");

        public Task EntregueAsync(Guid estabelecimentoId, int actorUserId, int pedidoId) =>
            _fila.MarcarEntregueManualAsync(estabelecimentoId, actorUserId, pedidoId);

        public Task MudarPlanoAsync(Guid estabelecimentoId, string plano, string motivo, int actorUserId, CancellationToken ct) =>
            _situacao.AplicarAsync(estabelecimentoId, new AcaoSituacaoRequest("ativar", motivo, plano, null), actorUserId, ct);
    }
}
