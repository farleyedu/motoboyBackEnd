using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.Repository;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// Achado 47 (17/12/2026): "Criar rota" mostrava erro com a rota gravada. POST /api/v2/delivery/rotas/atribuir levava de 6 a 15 s porque
/// fazia uma centena de idas ao banco em série, e o painel desistia em 10 s. Aqui a fila, a remuneração e o turno são os de verdade.
/// </summary>
public partial class DeliverySyncDatabaseTests
{
    /// <summary>Loja aberta o dia todo com motoboys 1 e 2 online, remuneração por distância e quatro pedidos pendentes (31 a 34).</summary>
    private static async Task<Database> RotaDatabase()
    {
        var db = await WorkDatabase();
        Dapper.SqlMapper.AddTypeHandler(new APIBack.Infrastructure.DateOnlyTypeHandler());
        await AplicarTurnos(db);
        await db.Execute("""
UPDATE estabelecimento_horario SET abre_as = '00:00', fecha_as = '23:59';
ALTER TABLE pedido ADD COLUMN IF NOT EXISTS origem text, ADD COLUMN IF NOT EXISTS modalidade text;
ALTER TABLE delivery_route_stops ADD COLUMN assigned_by_user_id int, ADD COLUMN transfer_request_id bigint, ADD COLUMN removed_at_utc timestamptz,
 ADD COLUMN canceled_at_utc timestamptz, ADD COLUMN cancel_reason text, ADD COLUMN refused_at_utc timestamptz, ADD COLUMN refusal_reason text;
DELETE FROM delivery_route_stops; DELETE FROM pedido;
CREATE SEQUENCE parada_seq START 100; ALTER TABLE delivery_route_stops ALTER COLUMN id SET DEFAULT nextval('parada_seq');
CREATE UNIQUE INDEX rota_posicao ON delivery_route_stops(motoboy_id, estabelecimento_id, position) WHERE stop_status IN ('assigned', 'en_route');
INSERT INTO motoboy(id, nome, canonical_motoboy_id, is_simulated, id_usuario) VALUES(2, 'Segundo', 2, false, 8);
INSERT INTO motoboy_estabelecimento VALUES(2, @StoreId, true, false);
INSERT INTO motoboy_active_sessions(session_id, session_epoch, motoboy_id, id_usuario, id_estabelecimento, origin, started_at_utc, last_heartbeat_at_utc, expires_at_utc, version)
 VALUES(gen_random_uuid(), 1, 2, 8, @StoreId, 'mobile', NOW(), NOW(), NOW() + INTERVAL '1 hour', 1);
INSERT INTO pedido(id, id_estabelecimento, status_pedido, nome_cliente, value, status_pagamento, distancia_km)
 SELECT n, @StoreId, 1, 'Cliente ' || n, '50.00', 'a_receber', 2 FROM generate_series(31, 34) n;
""", new { db.StoreId });
        var padrao = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", "20261026_01_remuneracao_padrao.sql"));
        await db.Execute(padrao);
        await WorkPlan(db);
        return db;
    }

    [DeliveryDatabaseFact]
    public async Task Atribuir_rota_cabe_em_poucas_idas_ao_banco()
    {
        await using var db = await RotaDatabase();
        var fila = new PedidoQueueRepository(db.Source);
        await fila.AssignRouteAsync(db.StoreId, 9, 2, new[] { 34 }); // aquece as sondas de esquema, como o servidor já de pé

        var (rota, idas, ms) = await ContarIdas(() => fila.AssignRouteAsync(db.StoreId, 9, 1, new[] { 31, 32 }));
        AnotarIdas("atribuir rota (2 pedidos)", idas, ms);
        Assert.Equal(new[] { 31, 32 }, rota.Offer!.Stops.Select(s => s.PedidoId));
        Assert.All(rota.Offer.Stops, s => Assert.Equal(5m, s.Earnings!.Amount));
        Assert.Equal(new[] { 1, 2 }, rota.Offer.Stops.Select(s => s.Position));

        // Antes do achado 47: 95 idas para dois pedidos (a ~90 ms cada). Pedido a mais na rota não pode voltar a custar idas.
        Assert.True(idas <= 16, $"atribuir rota fez {idas} idas ao banco");
    }

    [DeliveryDatabaseFact]
    public async Task Atribuir_rota_grava_paradas_versoes_e_um_evento_por_pedido_para_a_loja_e_para_o_aparelho()
    {
        await using var db = await RotaDatabase();
        var antes = await db.Scalar<long>("SELECT version FROM delivery_motoboy_route WHERE motoboy_id = 1");
        var rota = await new PedidoQueueRepository(db.Source).AssignRouteAsync(db.StoreId, 9, 1, new[] { 33, 31 });

        Assert.Equal(antes + 2, rota.Version);
        Assert.Equal(new[] { 33, 31 }, rota.Offer!.Stops.Select(s => s.PedidoId));
        Assert.Equal("33:8,31:8", await db.Scalar<string>("SELECT string_agg(id || ':' || status_pedido, ',' ORDER BY id DESC) FROM pedido WHERE motoboy_responsavel = 1"));
        Assert.Equal(1, await db.Scalar<int>("SELECT COUNT(DISTINCT offer_id)::int FROM delivery_route_stops WHERE offered_at_utc IS NOT NULL AND assigned_by_user_id = 9"));
        // Um evento por pedido, com a versão subindo, para a loja e para o aparelho do motoboy.
        Assert.Equal($"33:{antes + 1},33:{antes + 1},31:{antes + 2},31:{antes + 2}", await db.Scalar<string>(
            "SELECT string_agg((payload->>'pedidoId') || ':' || aggregate_version, ',' ORDER BY aggregate_version) FROM delivery_realtime_outbox WHERE payload->>'action' = 'offered'"));
        Assert.Equal(2, await db.Scalar<int>("SELECT COUNT(DISTINCT target_group)::int FROM delivery_realtime_outbox"));
    }

    [DeliveryDatabaseFact]
    public async Task Atribuir_rota_repetida_nao_muda_nada_e_rota_com_pedido_impedido_nao_grava_nenhum()
    {
        await using var db = await RotaDatabase();
        var fila = new PedidoQueueRepository(db.Source);
        var primeira = await fila.AssignRouteAsync(db.StoreId, 9, 1, new[] { 31, 32 });
        var repetida = await fila.AssignRouteAsync(db.StoreId, 9, 1, new[] { 31, 32 });
        Assert.Equal(primeira.Version, repetida.Version);
        Assert.Equal(primeira.Offer!.OfferId, repetida.Offer!.OfferId);

        var ocupado = await Assert.ThrowsAsync<DeliveryDomainException>(() => fila.AssignRouteAsync(db.StoreId, 9, 1, new[] { 33 }));
        Assert.Equal("MOTOBOY_HAS_PENDING_OFFER", ocupado.Code);

        await db.Execute("UPDATE pedido SET modalidade = 'retirada' WHERE id = 34");
        var retirada = await Assert.ThrowsAsync<DeliveryDomainException>(() => fila.AssignRouteAsync(db.StoreId, 9, 2, new[] { 33, 34 }));
        Assert.Equal("PEDIDO_RETIRADA", retirada.Code); Assert.StartsWith("Pedido 34: ", retirada.Message);
        Assert.Equal("PEDIDO_NOT_FOUND", (await Assert.ThrowsAsync<DeliveryDomainException>(() => fila.AssignRouteAsync(db.StoreId, 9, 2, new[] { 33, 999 }))).Code);
        await db.Execute("UPDATE pedido SET modalidade = NULL, distancia_km = NULL WHERE id = 34; ");
        await new MotoboyWorkService(db.Source).SavePlan(db.StoreId, 2, 9, new() { OperationId = Guid.NewGuid(), Mode = "distance", Rate = 1m }, default);
        Assert.Equal("RIDER_DISTANCE_MISSING", (await Assert.ThrowsAsync<DeliveryDomainException>(() => fila.AssignRouteAsync(db.StoreId, 9, 2, new[] { 33, 34 }))).Code);
        Assert.Equal(0, await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_route_stops WHERE motoboy_id = 2"));
        Assert.Equal(1, await db.Scalar<int>("SELECT status_pedido FROM pedido WHERE id = 33"));
    }

    [DeliveryDatabaseFact]
    public async Task Atribuir_rota_tira_o_pedido_da_fila_do_outro_motoboy()
    {
        await using var db = await RotaDatabase();
        var fila = new PedidoQueueRepository(db.Source);
        await fila.AssignRouteAsync(db.StoreId, 9, 2, new[] { 31, 32 });
        var movida = await fila.AssignRouteAsync(db.StoreId, 9, 1, new[] { 31, 33 });

        Assert.Equal(new[] { 31, 33 }, movida.Offer!.Stops.Select(s => s.PedidoId));
        var doOutro = await fila.GetQueueAsync(db.StoreId, 2);
        Assert.Equal(32, Assert.Single(doOutro.Offer!.Stops).PedidoId);
        Assert.Equal(1, doOutro.Offer.Stops[0].Position);
        Assert.Equal(1, await db.Scalar<int>("SELECT COUNT(*)::int FROM delivery_realtime_outbox WHERE payload->>'action' = 'removed' AND motoboy_id = 2 AND target_group LIKE '%est%'"));
    }
}
