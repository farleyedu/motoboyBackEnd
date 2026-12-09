using System.Text.Json;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// P19 (decisão do dono, prompt 7): sem remuneração definida a entrega sai e o lançamento fica sem valor. O acerto só recusa
/// (422 SETTLEMENT_UNPRICED) quando a loja já tem regra por entrega ou por km, que "Aplicar a regra a pedidos antigos" consegue precificar.
/// </summary>
public partial class DeliverySyncDatabaseTests
{
    // Grava o lançamento como a conclusão da entrega grava (RecordDelivery), sem passar pela conclusão inteira: ela depende de um
    // cache de tabelas do processo que, na suíte completa, falha por fora deste teste (o mesmo de CompletionCommitsPaymentReceipt...).
    private static async Task EntregaSemRemuneracao(Database db)
    {
        await CaptureWork(db);
        await using(var c=await db.Source.OpenConnectionAsync())
        await using(var tx=await c.BeginTransactionAsync())
        { await MotoboyWorkService.RecordDelivery(c,tx,db.StoreId,1,1,23);await tx.CommitAsync(); }
        // Dinheiro do cliente conferido na conclusão (o que CompleteDeliveryAsync grava com o pagamento em dinheiro).
        await db.Execute("UPDATE delivery_rider_work_entries SET store_cash=66.90,cash_confirmed=TRUE");
    }

    [DeliveryDatabaseFact] public async Task SemRemuneracaoAEntregaSaiEOLancamentoFicaSemValor()
    {
        await using var db=await WorkDatabase();
        await EntregaSemRemuneracao(db);
        Assert.Equal(0,await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_rider_quotes"));
        Assert.Equal(1,await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_rider_work_entries WHERE amount IS NULL"));
        Assert.Equal(66.90m,await db.Scalar<decimal>("SELECT store_cash FROM delivery_rider_work_entries"));
    }

    [DeliveryDatabaseFact] public async Task SemRegraNenhumaOAcertoFechaComODinheiroDoClienteESemGanho()
    {
        await using var db=await WorkDatabase();await EntregaSemRemuneracao(db);
        var service=new MotoboyWorkService(db.Source);
        var id=await service.CreateSettlement(db.StoreId,1,9,Guid.NewGuid(),default);
        Assert.Equal(0m,await db.Scalar<decimal>($"SELECT earnings FROM delivery_rider_settlements WHERE id='{id}'"));
        Assert.Equal(66.90m,await db.Scalar<decimal>($"SELECT store_cash FROM delivery_rider_settlements WHERE id='{id}'"));
    }

    [DeliveryDatabaseFact] public async Task RegraPorPeriodoNaoTravaOAcertoDeEntregaSemValor()
    {
        await using var db=await WorkDatabase();await EntregaSemRemuneracao(db);
        await WorkPlan(db,"week",350m);
        var id=await new MotoboyWorkService(db.Source).CreateSettlement(db.StoreId,1,9,Guid.NewGuid(),default);
        Assert.Equal(1,await db.Scalar<int>($"SELECT COUNT(*)::int FROM delivery_rider_work_entries WHERE settlement_id='{id}'"));
    }

    [DeliveryDatabaseFact] public async Task ComRegraPorEntregaOAcertoRecusaAtePrecificarEAplicarPrecificaOLancamento()
    {
        await using var db=await WorkDatabase();await EntregaSemRemuneracao(db);
        await WorkPlan(db,"delivery",9.50m);
        var service=new MotoboyWorkService(db.Source);
        var erro=await Assert.ThrowsAsync<DeliveryDomainException>(()=>service.CreateSettlement(db.StoreId,1,9,Guid.NewGuid(),default));
        Assert.Equal(422,erro.StatusCode);Assert.Equal("SETTLEMENT_UNPRICED",erro.Code);
        Assert.Equal(0,await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_rider_settlements"));

        var aplicado=JsonSerializer.Serialize(await service.Backfill(db.StoreId,1,9,default));
        Assert.Contains("\"Inserted\":1",aplicado);Assert.Contains("\"TotalAmount\":9.5",aplicado);
        Assert.Equal(9.50m,await db.Scalar<decimal>("SELECT amount FROM delivery_rider_work_entries"));
        Assert.Equal(66.90m,await db.Scalar<decimal>("SELECT store_cash FROM delivery_rider_work_entries"));
        Assert.Equal(1,await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_rider_work_entries"));

        var id=await service.CreateSettlement(db.StoreId,1,9,Guid.NewGuid(),default);
        Assert.Equal(9.50m,await db.Scalar<decimal>($"SELECT earnings FROM delivery_rider_settlements WHERE id='{id}'"));
    }

    [DeliveryDatabaseFact] public async Task AplicarARegraNaoMexeEmLancamentoQueJaEntrouNumAcerto()
    {
        await using var db=await WorkDatabase();await EntregaSemRemuneracao(db);
        var service=new MotoboyWorkService(db.Source);
        await service.CreateSettlement(db.StoreId,1,9,Guid.NewGuid(),default);
        await WorkPlan(db,"distance",2.50m);
        var aplicado=JsonSerializer.Serialize(await service.Backfill(db.StoreId,1,9,default));
        Assert.Contains("\"Inserted\":0",aplicado);
        Assert.True(await db.Scalar<bool>("SELECT amount IS NULL FROM delivery_rider_work_entries"));
    }
}
