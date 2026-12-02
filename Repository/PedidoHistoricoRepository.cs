using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.Repository.Interface;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Repository
{
    public sealed class PedidoHistoricoRepository : IPedidoHistoricoRepository
    {
        private readonly NpgsqlDataSource _dataSource;

        public PedidoHistoricoRepository(NpgsqlDataSource dataSource)
        {
            _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
        }

        public async Task<ImpactoOperacionalDto> ObterImpactoOperacionalAsync(Guid estabelecimentoId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();

            var tempo = await connection.QuerySingleAsync<TempoRow>(@"
SELECT
    COUNT(*) FILTER (WHERE completed_at_utc >= NOW() - INTERVAL '7 days') AS QtdAtual,
    AVG(EXTRACT(EPOCH FROM (completed_at_utc - assigned_at_utc)) / 60.0)
        FILTER (WHERE completed_at_utc >= NOW() - INTERVAL '7 days') AS MediaAtual,
    AVG(EXTRACT(EPOCH FROM (completed_at_utc - assigned_at_utc)) / 60.0)
        FILTER (WHERE completed_at_utc >= NOW() - INTERVAL '14 days' AND completed_at_utc < NOW() - INTERVAL '7 days') AS MediaAnterior
  FROM delivery_route_stops
 WHERE estabelecimento_id = @Id AND stop_status = 'completed' AND completed_at_utc >= NOW() - INTERVAL '14 days';",
                new { Id = estabelecimentoId });

            decimal? custoMedio = null;
            if (await PedidoColumnTypes.HasCoreSchemaAsync(connection, null))
            {
                custoMedio = await connection.ExecuteScalarAsync<decimal?>(@"
SELECT AVG(p.taxa_entrega) FROM pedido p
  JOIN delivery_route_stops s ON s.pedido_id = p.id
 WHERE s.estabelecimento_id = @Id AND s.stop_status = 'completed' AND s.completed_at_utc >= NOW() - INTERVAL '7 days'
   AND p.taxa_entrega IS NOT NULL;", new { Id = estabelecimentoId });
            }

            const int amostraMinima = 5;
            return new ImpactoOperacionalDto
            {
                EntregasConcluidas7Dias = tempo.QtdAtual,
                AmostraSuficiente = tempo.QtdAtual >= amostraMinima,
                TempoMedioMinutos = tempo.QtdAtual >= amostraMinima ? tempo.MediaAtual : null,
                TempoMedioMinutosSemanaAnterior = tempo.MediaAnterior,
                CustoMedioEntrega = tempo.QtdAtual >= amostraMinima ? custoMedio : null,
            };
        }

        private sealed class TempoRow
        {
            public int QtdAtual { get; set; }
            public double? MediaAtual { get; set; }
            public double? MediaAnterior { get; set; }
        }

        public async Task<PedidoHistoricoDto?> GetAsync(Guid estabelecimentoId, int pedidoId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            return (await LerVariosAsync(connection, estabelecimentoId, new[] { pedidoId })).FirstOrDefault();
        }

        /// <summary>
        /// Historico de varios pedidos da loja em quatro consultas (nao uma por pedido). Alem das paradas e transferencias, junta o que o
        /// chat novo grava em pedido_evento (pronto, endereco trocado, cancelado sem motoboy) e a saida/entrega manual.
        /// </summary>
        public static async Task<IReadOnlyList<PedidoHistoricoDto>> LerVariosAsync(NpgsqlConnection connection, Guid estabelecimentoId, int[] pedidoIds)
        {
            if (pedidoIds.Length == 0) return Array.Empty<PedidoHistoricoDto>();
            var args = new { EstabelecimentoId = estabelecimentoId, PedidoIds = pedidoIds };

            // Coluna legada de data: lida como texto e convertida com seguranca em C#.
            var pedidos = (await connection.QueryAsync<PedidoCreatedRow>(
                "SELECT p.id AS Id, p.data_pedido::text AS DataPedidoRaw, p.horario_pedido::text AS HorarioPedidoRaw, " +
                "(to_jsonb(p)->>'entrega_manual_saiu_utc')::timestamptz AS SaiuManualUtc, (to_jsonb(p)->>'entrega_manual_entregue_utc')::timestamptz AS EntregueManualUtc, " +
                "to_jsonb(p)->>'entregador_nome' AS Entregador " +
                "FROM pedido p WHERE p.id = ANY(@PedidoIds) AND p.id_estabelecimento = @EstabelecimentoId;",
                args)).ToList();
            if (pedidos.Count == 0) return Array.Empty<PedidoHistoricoDto>();

            var stops = (await connection.QueryAsync<PedidoHistoricoStopRow>(@"
SELECT s.pedido_id AS PedidoId,
       s.id AS Id,
       s.motoboy_id AS MotoboyId,
       m.nome::text AS MotoboyNome,
       s.stop_status AS StopStatus,
       s.assigned_at_utc AS AssignedAtUtc,
       s.started_at_utc AS StartedAtUtc,
       s.picked_up_at_utc AS PickedUpAtUtc,
       s.arrived_at_utc AS ArrivedAtUtc,
       s.completed_at_utc AS CompletedAtUtc,
       s.failed_at_utc AS FailedAtUtc,
       s.refused_at_utc AS RefusedAtUtc,
       s.removed_at_utc AS RemovedAtUtc,
       s.canceled_at_utc AS CanceledAtUtc,
       s.transferred_at_utc AS TransferredAtUtc,
       s.transfer_request_id AS TransferRequestId,
       s.failure_reason AS FailureReason,
       s.refusal_reason AS RefusalReason,
       s.cancel_reason AS CancelReason,
       s.completed_by AS CompletedBy
  FROM delivery_route_stops s
  LEFT JOIN motoboy m ON m.id = s.motoboy_id
 WHERE s.pedido_id = ANY(@PedidoIds)
   AND s.estabelecimento_id = @EstabelecimentoId
 ORDER BY s.assigned_at_utc, s.id;", args)).ToLookup(s => s.PedidoId);

            var transfers = (await connection.QueryAsync<PedidoHistoricoTransferRow>(@"
SELECT t.pedido_id AS PedidoId,
       t.id AS Id,
       t.from_motoboy_id AS FromMotoboyId,
       mf.nome::text AS FromMotoboyNome,
       t.to_motoboy_id AS ToMotoboyId,
       mt.nome::text AS ToMotoboyNome,
       t.status AS Status,
       t.requested_by AS RequestedBy,
       t.reason AS Reason,
       t.requested_at_utc AS RequestedAtUtc,
       t.decided_at_utc AS DecidedAtUtc,
       t.completed_at_utc AS CompletedAtUtc,
       t.decision_note AS DecisionNote
  FROM delivery_transfer_requests t
  LEFT JOIN motoboy mf ON mf.id = t.from_motoboy_id
  LEFT JOIN motoboy mt ON mt.id = t.to_motoboy_id
 WHERE t.pedido_id = ANY(@PedidoIds)
   AND t.estabelecimento_id = @EstabelecimentoId
 ORDER BY t.requested_at_utc, t.id;", args)).ToLookup(t => t.PedidoId);

            var extras = (await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('pedido_evento') IS NOT NULL")
                ? await connection.QueryAsync<PedidoHistoricoExtraRow>(@"
SELECT e.pedido_id AS PedidoId, e.tipo AS Tipo, e.em AS Em, e.motivo AS Motivo, e.detalhe AS Detalhe, u.nome AS AtorNome
  FROM pedido_evento e LEFT JOIN usuario u ON u.id = e.ator_usuario_id
 WHERE e.id_estabelecimento = @EstabelecimentoId AND e.pedido_id = ANY(@PedidoIds)
 ORDER BY e.em;", args)
                : Enumerable.Empty<PedidoHistoricoExtraRow>()).ToList();

            return pedidos.Select(pedido =>
            {
                var created = DeliveryRules.ParseStoredDateTime(pedido.HorarioPedidoRaw) ?? DeliveryRules.ParseStoredDateTime(pedido.DataPedidoRaw);
                var meus = extras.Where(e => e.PedidoId == pedido.Id).ToList();
                if (pedido.SaiuManualUtc.HasValue)
                    meus.Add(new PedidoHistoricoExtraRow { PedidoId = pedido.Id, Tipo = "entrega_iniciada", Em = pedido.SaiuManualUtc.Value, Detalhe = pedido.Entregador });
                if (pedido.EntregueManualUtc.HasValue)
                    meus.Add(new PedidoHistoricoExtraRow { PedidoId = pedido.Id, Tipo = "entregue", Em = pedido.EntregueManualUtc.Value });
                return PedidoHistoricoBuilder.Build(pedido.Id, ToOffset(created), stops[pedido.Id], transfers[pedido.Id], meus);
            }).ToList();
        }

        // Sem fuso na coluna legada = hora local do estabelecimento (mesma regra do map-state).
        internal static DateTimeOffset? ToOffset(DateTime? value)
        {
            if (!value.HasValue) return null;
            return value.Value.Kind == DateTimeKind.Utc
                ? new DateTimeOffset(value.Value)
                : OperationalDayWindow.LocalToUtc(value.Value);
        }

        private sealed class PedidoCreatedRow
        {
            public int Id { get; set; }
            public string? DataPedidoRaw { get; set; }
            public string? HorarioPedidoRaw { get; set; }
            public DateTimeOffset? SaiuManualUtc { get; set; }
            public DateTimeOffset? EntregueManualUtc { get; set; }
            public string? Entregador { get; set; }
        }
    }
}
