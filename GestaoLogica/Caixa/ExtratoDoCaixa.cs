using APIBack.DTOs.Delivery;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Extrato de vendas do dia: uma entrada por pedido, para a pessoa conferir antes ou depois de fechar. Só leitura. O dinheiro sai da mesma
/// fita do fechamento (as linhas <c>venda</c>, <c>adiant</c> e <c>canc</c>), então a soma é a do recibo por construção. Movimento de gaveta
/// (abertura, sangria, suprimento, pagamento e o estorno deles) fica fora.
/// </summary>
public interface IExtratoDoCaixa
{
    /// <summary>Nulo quando o dia ainda não chegou; dia sem caixa devolve o extrato vazio.</summary>
    Task<ExtratoDoDia?> Extrato(Guid loja, DateOnly dia, CancellationToken ct);
}

/// <param name="Turnos">Os turnos que já abriram no dia, em ordem. O último sem <c>FechadoEm</c> é o caixa aberto.</param>
/// <param name="Vendas">Em ordem de hora.</param>
public sealed record ExtratoDoDia(DateOnly Dia, IReadOnlyList<TurnoDoExtrato> Turnos, IReadOnlyList<VendaDoExtrato> Vendas);

public sealed record TurnoDoExtrato(int Turno, DateTimeOffset AbertoEm, DateTimeOffset? FechadoEm);

/// <summary><c>Situacao</c> de uma venda do extrato.</summary>
public static class SituacaoDoExtrato
{
    /// <summary>O dinheiro entrou e a venda conta no dia.</summary>
    public const string Recebido = "recebido";
    /// <summary>Falta receber tudo ou uma parte (<c>AReceber</c>).</summary>
    public const string AReceber = "a_receber";
    /// <summary>Pago antes da entrega: o dinheiro entrou, mas só vira venda quando o pedido for concluído.</summary>
    public const string Antecipado = "antecipado";
    /// <summary>Pedido pago fora do caixa (online, iFood) e ainda em operação: entra na conta quando for concluído (<c>EmAndamento</c>).</summary>
    public const string Andamento = "andamento";
    public const string Devolvido = "devolvido", DevolvidoEmParte = "devolvido_parte", Cancelado = "cancelado";
}

/// <param name="Id">Estável no dia: <c>p42</c> (pedido) ou o id do acontecimento do livro quando a linha não tem pedido.</param>
/// <param name="Em">Quando o dinheiro entrou; sem dinheiro ainda, quando a venda foi registrada. Nulo no pedido que ainda não tem nada no caixa.</param>
/// <param name="Canal">"Balcão", "WhatsApp", "iFood · entrega"…</param>
/// <param name="Partes">O que entrou e o que voltou, uma por forma e por momento. Só elas fazem a soma do dia.</param>
/// <param name="AReceber">Quanto falta receber. Não entra na soma.</param>
/// <param name="EmAndamento">Valor do pedido já pago fora do caixa e ainda não concluído. Não entra na soma.</param>
/// <param name="TrocoPara">Quanto o cliente entregou em dinheiro (ou pediu troco para).</param>
/// <param name="DeOutroDia">A venda é de outro dia e aqui só aparece a devolução dela.</param>
public sealed record VendaDoExtrato(string Id, int? PedidoId, string Numero, DateTimeOffset? Em, int Turno, string? Canal, string? Modalidade,
    string? Cliente, string Situacao, IReadOnlyList<ParteDoExtrato> Partes, decimal AReceber, decimal EmAndamento, string? FormaPrevista,
    bool ComMotoboy, string? LancadoPor, string? Descricao, decimal? ValorDoPedido, decimal? Subtotal, decimal? TaxaEntrega, decimal? Desconto,
    decimal? TrocoPara, string? Observacoes, bool DeOutroDia, IReadOnlyList<PedidoItemDto> Itens);

/// <param name="Tipo"><c>venda</c> (conta no Vendido), <c>antecipado</c> ou <c>devolucao</c> (valor negativo).</param>
/// <param name="Forma">din, pix, deb, cre, ifood ou outro. É a forma da linha da fita, já com a troca aprovada.</param>
/// <param name="Online">Pix ou cartão pago por link ou integração: não passa pela maquininha da loja.</param>
public sealed record ParteDoExtrato(string LinhaId, string Tipo, string Forma, decimal Valor, int Turno, DateTimeOffset Em, bool Online = false,
    bool ComMotoboy = false, string? FormaAnterior = null);
