using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Desfazer um recebimento em dinheiro: a linha que desfaz aponta a que desfez (nunca vira "Devolução" no painel).</summary>
public partial class DeliverySyncDatabaseTests
{
    private static System.Collections.Generic.IReadOnlyList<LinhaFita> Fita(CaixaDoDia? d) => d!.FitaDoDia ?? d.Fita;

    private static string Resumo(System.Collections.Generic.IEnumerable<LinhaFita> fita) =>
        string.Join(" | ", fita.Select(l => $"{l.Tipo} {l.Valor} ped={l.PedidoId} dest={l.Destino} anula={l.Anula} corrige={l.CorrigeVendaId} estornada={l.Estornada} id={l.Id[^8..]}"));

    [DeliveryDatabaseFact]
    public async Task Desfazer_recebimento_em_dinheiro_aponta_a_linha_desfeita()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await PrepararPedidosDoExtrato(db, hoje);

        // A) Pedido a receber, recebido em dinheiro no Caixa.
        await P5Venda(livro, db, 24, ModalidadeVenda.Retirada);
        await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("dr-r24", hoje, 24, FormaCaixa.Dinheiro, 64m), default);
        var antes = Fita(await caixa.CarregarDia(db.StoreId, hoje, default));
        var recebido = antes.Single(l => l.Tipo == "venda" && l.PedidoId == 24);
        await caixa.EstornarMovimento(db.StoreId, 7, P5Gerente, Guid.Parse(recebido.Id.Split(':')[0]), new EstornarMovimentoRequest("dr-x24", "lançado errado"), default);
        var depoisA = Fita(await caixa.CarregarDia(db.StoreId, hoje, default)).Where(l => l.PedidoId == 24).ToList();
        var canc = depoisA.Where(l => l.Tipo == "canc").ToList();
        Assert.True(canc.Count == 1 && canc[0].CorrigeVendaId == recebido.Id, "A) " + Resumo(depoisA));

        // O Vendas (extrato) não mostra devolução: o pedido volta a ficar a receber e o dinheiro some do Vendido.
        var extrato = (await caixa.Extrato(db.StoreId, hoje, default))!;
        var v24 = extrato.Vendas.Single(v => v.PedidoId == 24);
        Assert.True(v24.Partes.All(p => p.Tipo != "devolucao") && v24.Situacao == "a_receber", $"A) extrato: {v24.Situacao} {string.Join(",", v24.Partes.Select(p => p.Tipo + p.Valor))}");

        // B) Pedido recebido em partes (dinheiro + Pix): desfazer a parte em dinheiro.
        await P5Venda(livro, db, 26, ModalidadeVenda.Retirada);
        await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("dr-r26", hoje, 26, null, 0m,
            new[] { new ParteDoRecebimento("din", 15m, null), new ParteDoRecebimento("pix", 25m, null) }), default);
        var fitaB = Fita(await caixa.CarregarDia(db.StoreId, hoje, default)).Where(l => l.PedidoId == 26).ToList();
        var alvo = fitaB.Single(l => l.Tipo == "venda" && l.Forma == "din");
        await caixa.EstornarMovimento(db.StoreId, 7, P5Gerente, Guid.Parse(alvo.Id.Split(':')[0]), new EstornarMovimentoRequest("dr-y26", "lançado errado"), default);
        var depoisB = Fita(await caixa.CarregarDia(db.StoreId, hoje, default)).Where(l => l.PedidoId == 26).ToList();
        Assert.True(depoisB.Any(l => l.Tipo == "canc") && depoisB.Where(l => l.Tipo == "canc").All(l => l.CorrigeVendaId == alvo.Id), $"B) antes: {Resumo(fitaB)} || depois: {Resumo(depoisB)}");
    }
}
