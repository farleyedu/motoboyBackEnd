using Dapper;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>Dias com que o expediente é comparado (ver <see cref="IComparativoDoCaixa"/>): uma leitura do livro para todos eles.</summary>
public sealed partial class CaixaService : IComparativoDoCaixa
{
    private const int DiasDoComparativo = 14, DiasDaMedia = 7;

    public async Task<ComparativoDoDia> Comparativo(Guid loja, DateOnly dia, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var fusoTarefa = livro.Fuso(loja, ct);
        var contasTarefa = livro.Contas(loja, ct);
        // Caixa que nunca fechou não tem fim: a janela dele engoliria os dias seguintes.
        var dias = (await c.QueryAsync<DiaRow>(new CommandDefinition($@"SELECT {ColunasDia} FROM gestao_caixa_dias
 WHERE estabelecimento_id = @loja AND fechado_em IS NOT NULL AND dia >= CAST(@de AS date) AND dia < CAST(@dia AS date) ORDER BY dia DESC",
            new { loja, de = dia.AddDays(-DiasDoComparativo).ToDateTime(TimeOnly.MinValue), dia = dia.ToDateTime(TimeOnly.MinValue) }, cancellationToken: ct))).ToList();
        var fuso = await fusoTarefa;
        var gaveta = (await ContasDoCaixa(c, loja, null, ct)).Gaveta;

        async Task<List<DiaComparado>> Vendas(IReadOnlyList<DiaRow> quais)
        {
            if (quais.Count == 0) return new();
            var janelas = quais.Select(d => (d.Dia, Janela: JanelaDoCaixa(d, fuso, diaTodo: true))).ToList();
            var lido = await LerLivroDaFita(loja, fuso, contasTarefa, janelas.Min(j => j.Janela.Inicio), janelas.Max(j => j.Janela.Fim), ct);
            // A mesma fita do resumo de cada dia: o "Vendido" comparado é o que aquele fechamento mostrou.
            return janelas.Select(j => new DiaComparado(DateOnly.FromDateTime(j.Dia), Fita(loja, lido, gaveta, j.Janela.Inicio, j.Janela.Fim)
                .Where(l => l.Tipo == "venda").Select(l => new VendaComparada(lido.PorId[Guid.Parse(l.Id.Split(':')[0])].DataFato, l.Valor)).ToList()))
                .Where(d => d.Vendas.Count > 0).ToList();
        }

        var semana = await Vendas(dias.Where(d => DateOnly.FromDateTime(d.Dia) == dia.AddDays(-7)).ToList());
        return new ComparativoDoDia(dia, semana.Count > 0 ? semana : (await Vendas(dias)).Take(DiasDaMedia).ToList());
    }
}
