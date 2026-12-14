using APIBack.Acontecimentos;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using APIBack.Security;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// Loja sem conta "maquininha" (maquininha própria não vinculada): receber Pix/débito/crédito responde 200, o cliente não volta a dever e a
/// conciliação fica pendente em "Maquininha a conciliar". Requer PostgreSQL (TEST_DELIVERY_DATABASE).
/// </summary>
public partial class DeliverySyncDatabaseTests
{
    private static decimal AConciliarSaldo(IReadOnlyList<ContaDto> contas) => contas.Single(k => k.Nome == "Maquininha a conciliar").Saldo;

    private static async Task<Database> SemMaquininha()
    {
        var db = await VendaDatabase();
        await db.Execute("UPDATE gestao_contas SET ativo = false WHERE subtipo = 'maquininha'", null);
        return db;
    }

    [DeliveryDatabaseFact] public Task SemContaMaquininha_antecipado_em_pix() => Antecipado(FormaCaixa.Pix);
    [DeliveryDatabaseFact] public Task SemContaMaquininha_antecipado_em_debito() => Antecipado(FormaCaixa.Debito);
    [DeliveryDatabaseFact] public Task SemContaMaquininha_antecipado_em_credito() => Antecipado(FormaCaixa.Credito);
    [DeliveryDatabaseFact] public Task SemContaMaquininha_recebimento_em_pix() => Recebimento(FormaCaixa.Pix, "Pix");
    [DeliveryDatabaseFact] public Task SemContaMaquininha_recebimento_em_debito() => Recebimento(FormaCaixa.Debito, "Débito");
    [DeliveryDatabaseFact] public Task SemContaMaquininha_recebimento_em_credito() => Recebimento(FormaCaixa.Credito, "Crédito");

    private static async Task Antecipado(string forma)
    {
        await using var db = await SemMaquininha();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await db.Execute("UPDATE pedido SET status_pedido = @s, status_pagamento = 'Pendente', motoboy_responsavel = NULL WHERE id = 24", new { s = (int)APIBack.Model.Enum.StatusPedido.Pendente });

        var dia = await caixa.ReceberAntecipado(db.StoreId, 7, operador, new RecebimentoAntecipadoRequest("sm-" + forma, hoje, 24, forma), default);

        Assert.False(dia.ContaMaquininha);
        var pedido = Assert.Single(dia.PedidosEmAberto, p => p.PedidoId == 24);
        Assert.Equal((PagamentoDoPedido.Pago, "pendente"), (pedido.Pagamento, pedido.Conciliacao));
        Assert.Equal(64m, AConciliarSaldo(await livro.Contas(db.StoreId, default)));
        Assert.DoesNotContain(await caixa.AReceberNoCaixa(db.StoreId, default), v => v.PedidoId == 24);

        // A conclusão fatura o adiantamento e o pedido continua fora de "A receber".
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Delivery);
            await tx.CommitAsync();
        }
        Assert.DoesNotContain(await caixa.AReceberNoCaixa(db.StoreId, default), v => v.PedidoId == 24);
    }

    /// <summary>
    /// Teste de 11/12 (fechar-maquininha-fisica): venda em Pix sem maquininha cadastrada vai para "Maquininha a conciliar", leva a
    /// pendência sem_conta_maquininha e ESTÁ no esperado digital. O aviso "ficaram sem conta e não estão no esperado" não pode contá-la.
    /// </summary>
    [DeliveryDatabaseFact]
    public async Task SemContaMaquininha_venda_a_conciliar_nao_gera_aviso_de_fora_do_esperado()
    {
        await using var db = await SemMaquininha();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        if (!(await caixa.CarregarDia(db.StoreId, hoje, default))!.Aberto)
            await caixa.Abrir(db.StoreId, 7, operador, new AbrirCaixaRequest(hoje, 50), default);
        await db.Execute("UPDATE pedido SET tipo_pagamento = 'Pix', status_pagamento = 'Pago', motoboy_responsavel = NULL WHERE id = 24", null);
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Delivery);
            await tx.CommitAsync();
        }
        Assert.Equal(1, await db.Scalar<int>(@"SELECT count(*)::int FROM gestao_acontecimentos WHERE tipo = 'venda'
   AND to_jsonb(dados) @> CAST('{""pendencias"":[""sem_conta_maquininha""]}' AS jsonb)"));

        var conferencia = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int>(), 0), default);

        Assert.Equal(64m, conferencia.Digital!["pix"].Esperado);
        Assert.DoesNotContain(conferencia.Avisos ?? Array.Empty<string>(), a => a.Contains("sem conta de maquininha"));
    }

    private static async Task Recebimento(string forma, string texto)
    {
        await using var db = await SemMaquininha();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        // Pedido concluído com a forma só combinada: o cliente ainda deve (nada confirmou o pagamento).
        await db.Execute("UPDATE pedido SET tipo_pagamento = @t, status_pagamento = 'Pendente' WHERE id = 24", new { t = texto });
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Delivery);
            await tx.CommitAsync();
        }
        Assert.Contains(await caixa.AReceberNoCaixa(db.StoreId, default), v => v.PedidoId == 24);

        var dia = await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("sr-" + forma, hoje, 24, forma, 0m), default);

        Assert.False(dia.ContaMaquininha);
        Assert.DoesNotContain(await caixa.AReceberNoCaixa(db.StoreId, default), v => v.PedidoId == 24);
        Assert.Equal(64m, AConciliarSaldo(await livro.Contas(db.StoreId, default)));
    }
}
