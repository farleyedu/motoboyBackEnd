namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Com o que o resumo do expediente compara o dia: as vendas (hora e valor) dos dias anteriores, numa chamada. Antes a tela lia o dia
/// inteiro de cada um, um por vez. Só leitura.
/// </summary>
public interface IComparativoDoCaixa
{
    /// <summary>
    /// O mesmo dia da semana passada, se teve venda; senão os últimos dias com venda, até 7, dos 14 anteriores. Vazio = nada com que comparar.
    /// </summary>
    Task<ComparativoDoDia> Comparativo(Guid loja, DateOnly dia, CancellationToken ct);
}

/// <param name="Dias">Do mais recente ao mais antigo, só dias com venda.</param>
public sealed record ComparativoDoDia(DateOnly Dia, IReadOnlyList<DiaComparado> Dias);
public sealed record DiaComparado(DateOnly Dia, IReadOnlyList<VendaComparada> Vendas);
public sealed record VendaComparada(DateTimeOffset Em, decimal Valor);
