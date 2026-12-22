using System;
using System.Collections.Generic;

namespace APIBack.DTOs.Delivery
{
    public class PedidoResumoDto
    {
        public int Id { get; set; }
        /// <summary>rascunho, pendente, atribuido, em_rota, concluido ou cancelado.</summary>
        public string Status { get; set; } = "pendente";
        public string Origem { get; set; } = "atendente";
        /// <summary>retirada ou delivery; nulo = desconhecida (pedido antigo). iFood: vale o tipo na identidade externa.</summary>
        public string? Modalidade { get; set; }
        public IfoodPedidoIdentityDto? IdentidadeExterna { get; set; }
        public string? NomeCliente { get; set; }
        public string? TelefoneCliente { get; set; }
        public string? Bairro { get; set; }
        public string? EnderecoEntrega { get; set; }
        public decimal? Total { get; set; }
        public decimal? Subtotal { get; set; }
        public decimal? TaxaEntrega { get; set; }
        public string? FormaPagamento { get; set; }
        public DateTime? CriadoEm { get; set; }
        public int? MotoboyId { get; set; }
        public string? MotoboyNome { get; set; }
        public int QuantidadeItens { get; set; }
        /// <summary>Produtos diferentes (QuantidadeItens conta unidades). Nulo quando nao se sabe (iFood).</summary>
        public int? ItensDiferentes { get; set; }
        public Guid? ConversaId { get; set; }
        /// <summary>Produto de maior preco unitario do pedido, usado como capa no historico.</summary>
        public string? CapaItemNome { get; set; }
        public string? CapaImagemUrl { get; set; }
    }

    public class PedidoAdicionalDto
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public bool AtencaoMotoboy { get; set; }
        public Guid? Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public decimal Preco { get; set; }
        public int Quantidade { get; set; } = 1;
    }

    public class PedidoItemDto
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public bool AtencaoMotoboy { get; set; }
        public string? ItemId { get; set; }
        public Guid? ProdutoId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public int Quantidade { get; set; } = 1;
        public decimal? PrecoUnitario { get; set; }
        public string? Observacao { get; set; }
        public List<PedidoAdicionalDto> Adicionais { get; set; } = new();
        public decimal? Total { get; set; }
        public string? ImagemUrl { get; set; }
    }

    public class PedidoDetalheDto : PedidoResumoDto
    {
        public APIBack.Integrations.Ifood.Orders.IfoodImportedOrder? PedidoIfood { get; set; }
        public IReadOnlyList<IfoodDisputeSummaryDto> DisputasIfood { get; set; } = Array.Empty<IfoodDisputeSummaryDto>();
        public string? Rua { get; set; }
        public string? Numero { get; set; }
        public string? Cidade { get; set; }
        public string? Estado { get; set; }
        public string? Cep { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Observacoes { get; set; }
        public decimal? Troco { get; set; }
        public string? StatusPagamento { get; set; }
        public DateTime? PrevisaoEntrega { get; set; }
        public string? CodigoEntrega { get; set; }
        /// <summary>Nome do cliente no cadastro (o pedido guarda o nome que veio nele). Diferente = o painel avisa.</summary>
        public string? NomeNoCadastro { get; set; }
        public List<PedidoItemDto> Itens { get; set; } = new();
        /// <summary>Chat novo: quando a loja marcou pronto (pedido próprio); nulo sem marca ou sem a migração 20261221_01.</summary>
        public DateTimeOffset? ProntoEm { get; set; }
        /// <summary>Chat novo: versão para PATCH …/endereco (muda com endereço, taxa, valor, status ou motoboy).</summary>
        public string? Versao { get; set; }
    }

    public class PedidoListaDto
    {
        public List<PedidoResumoDto> Itens { get; set; } = new();
        public int Total { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    /// <summary>Filtros brutos da lista (como chegam na query string).</summary>
    public class PedidoFiltroRequest
    {
        /// <summary>Lista separada por virgula: rascunho,pendente,atribuido,em_rota,concluido,cancelado.</summary>
        public string? Status { get; set; }
        /// <summary>Lista separada por virgula: atendente,cardapio_web,ifood,ia_whatsapp,simulador.</summary>
        public string? Origem { get; set; }
        public string? Modalidade { get; set; }
        public string? Preparo { get; set; }
        /// <summary>AAAA-MM-DD (inclusive).</summary>
        public string? De { get; set; }
        /// <summary>AAAA-MM-DD (inclusive).</summary>
        public string? Ate { get; set; }
        /// <summary>AAAA-MM-DD: pedidos do dia operacional (expediente), inclusive os feitos depois da meia-noite. Combina com os demais filtros; ignora De/Ate.</summary>
        public string? DiaOperacional { get; set; }
        /// <summary>Numero do pedido, nome, telefone, endereco ou bairro.</summary>
        public string? Busca { get; set; }
        /// <summary>Pedidos da conversa: ligados a ela ou feitos pelo telefone do cliente dela (Fase 5).</summary>
        public string? ConversaId { get; set; }
        /// <summary>Historico real do cliente: ligados a ele ou feitos pelo telefone do cadastro (Fase 3c).</summary>
        public string? ClienteId { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 30;
    }
}
