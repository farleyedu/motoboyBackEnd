using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.Acontecimentos;
using APIBack.DTOs.Delivery;
using APIBack.GestaoLogica.Vendas;
using APIBack.Hubs;
using APIBack.Model.Enum;
using APIBack.Repository.Interface;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Repository
{
    /// <summary>
    /// Fila/rota de entrega por motoboy E estabelecimento.
    ///
    /// Regras de concorrencia (valem para todos os comandos, inclusive os das
    /// classes parciais de acoes do motoboy e transferencia):
    /// 1. Toda mutacao de fila trava primeiro o cabecalho da rota
    ///    (delivery_motoboy_route, por motoboy+estabelecimento) com FOR UPDATE; quando
    ///    envolve duas filas, trava na ordem crescente de motoboy_id (sem deadlock).
    /// 2. So depois trava pedido/parada e revalida o estado lido.
    /// 3. A versao do cabecalho sobe a cada mudanca e vai no evento de tempo real.
    /// </summary>
    public sealed partial class PedidoQueueRepository : IPedidoQueueRepository
    {
        private const string ActiveStatusesSql = "('assigned','en_route')";
        private const string NumericPattern = @"'^-?[0-9]+(\.[0-9]+)?$'";

        private const string StopColumns = @"
       s.id AS Id,
       s.estabelecimento_id AS EstabelecimentoId,
       s.motoboy_id AS MotoboyId,
       s.pedido_id AS PedidoId,
       s.position AS Position,
       s.stop_status AS StopStatus,
       s.assigned_at_utc AS AssignedAtUtc,
       s.started_at_utc AS StartedAtUtc,
       s.picked_up_at_utc AS PickedUpAtUtc,
       s.arrived_at_utc AS ArrivedAtUtc";

        private readonly NpgsqlDataSource _dataSource;
        private readonly Microsoft.Extensions.Options.IOptionsMonitor<APIBack.Integrations.Ifood.IfoodOptions>? _ifoodCompletionOptions;
        // Livro da Gestao: toda conclusao publica a venda na mesma transacao (6C1-A).
        private readonly IAcontecimentosService _livro;

        // Créditos do turno de entrega: depois de um gasto, tira do ar quem sobrou.
        private readonly APIBack.Turnos.ITurnoEntregaVarredura? _varredura;

        public PedidoQueueRepository(NpgsqlDataSource dataSource, Microsoft.Extensions.Options.IOptionsMonitor<APIBack.Integrations.Ifood.IfoodOptions>? ifoodCompletionOptions = null,
            IAcontecimentosService? livro = null, APIBack.Turnos.ITurnoEntregaVarredura? varredura = null)
        {
            _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
            _ifoodCompletionOptions = ifoodCompletionOptions;
            _livro = livro ?? LivroDaTransacao(dataSource);
            _varredura = varredura;
        }

        /// <summary>Livro so para publicar dentro da transacao do pedido (essa sobrecarga nao notifica assinantes).</summary>
        internal static IAcontecimentosService LivroDaTransacao(NpgsqlDataSource dataSource) =>
            new AcontecimentosService(dataSource, Array.Empty<IAcontecimentoAssinante>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AcontecimentosService>.Instance);

        private sealed class PedidoRow
        {
            public int Id { get; set; }
            public int? StatusPedido { get; set; }
            public int? MotoboyResponsavel { get; set; }
        }

        private sealed class EligibilityRow
        {
            public bool HasLink { get; set; }
            public Guid? SessionId { get; set; }
            public bool IsPaused { get; set; }
        }

        private sealed class StopRow
        {
            public long Id { get; set; }
            public Guid EstabelecimentoId { get; set; }
            public int MotoboyId { get; set; }
            public int PedidoId { get; set; }
            public int Position { get; set; }
            public string StopStatus { get; set; } = "assigned";
            public DateTimeOffset AssignedAtUtc { get; set; }
            public DateTimeOffset? StartedAtUtc { get; set; }
            public DateTimeOffset? PickedUpAtUtc { get; set; }
            public DateTimeOffset? ArrivedAtUtc { get; set; }
        }

        // =====================================================================
        // Comandos do atendente
        // =====================================================================

        public async Task<int?> FindSingleAvailableMotoboyAsync(Guid estabelecimentoId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            var ids = (await connection.QueryAsync<int>(@"
SELECT m.id
  FROM motoboy m
  JOIN motoboy_estabelecimento me ON me.motoboy_id = m.id AND me.estabelecimento_id = @Est AND me.ativo = TRUE
 WHERE EXISTS (SELECT 1 FROM motoboy_active_sessions s
                WHERE s.motoboy_id = m.id AND s.ended_at_utc IS NULL AND s.revoked_at IS NULL AND s.expires_at_utc > NOW() AND s.paused_at_utc IS NULL)
   AND NOT EXISTS (SELECT 1 FROM delivery_route_stops rs
                     WHERE rs.motoboy_id = m.id AND rs.stop_status IN ('assigned', 'en_route'))
 LIMIT 2;", new { Est = estabelecimentoId })).ToList();
            return ids.Count == 1 ? ids[0] : null;
        }

        public async Task<MotoboyQueueDto> AssignAsync(Guid estabelecimentoId, int actorUserId, int motoboyId, int pedidoId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var offerId = await NewOfferIdIfRequiredAsync(connection, transaction, estabelecimentoId);
            await AssignCoreAsync(connection, transaction, estabelecimentoId, actorUserId, motoboyId, pedidoId, offerId);
            var version = await GetVersionAsync(connection, transaction, estabelecimentoId, motoboyId);
            var snapshot = await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, version);
            await transaction.CommitAsync();
            return snapshot;
        }

        /// <summary>
        /// Atribui um pedido ao motoboy dentro da transacao de quem chama (sozinho ou em lote). Com
        /// <paramref name="offerId"/> a parada entra como oferta, esperando o aceite do motoboy.
        /// </summary>
        private async Task AssignCoreAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction,
            Guid estabelecimentoId, int actorUserId, int motoboyId, int pedidoId, Guid? offerId)
        {
            // Leitura sem trava so para descobrir quais filas travar (regra 1).
            var preview = await GetPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: false)
                ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido nao encontrado neste estabelecimento.");
            var previousOwner = preview.MotoboyResponsavel.HasValue && preview.MotoboyResponsavel != motoboyId
                ? preview.MotoboyResponsavel
                : null;
            await LockQueuesAsync(connection, transaction, estabelecimentoId, motoboyId, previousOwner);
            await EnsureStoreOperationalAsync(connection, transaction, estabelecimentoId);

            var pedido = await GetPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: true, allowIfoodRouting: true)
                ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido nao encontrado neste estabelecimento.");
            var currentStatus = StatusPedidoExtensions.FromDbValue(pedido.StatusPedido) ?? StatusPedido.Pendente;

            // A importação preserva Rascunho local; a elegibilidade remota já foi revalidada sob trava.
            if (currentStatus == StatusPedido.Rascunho && await HasIfoodRoutingAsync(connection, transaction) &&
                await connection.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM ifood_order_links WHERE pedido_id=@Pedido AND estabelecimento_id=@Store)", new { Pedido = pedidoId, Store = estabelecimentoId }, transaction))
                currentStatus = StatusPedido.Pendente;

            // Idempotencia: repetir a mesma atribuicao nao muda nada.
            if ((currentStatus == StatusPedido.Atribuido || currentStatus == StatusPedido.EmRota || currentStatus == StatusPedido.AguardandoMotoboy)
                && pedido.MotoboyResponsavel == motoboyId)
            {
                return;
            }

            // Retirada e entregue na loja: nao vai para motoboy (a modalidade foi gravada por quem criou o pedido; nula = desconhecida e passa).
            if (await PedidoColumnTypes.HasModalidadeAsync(connection, transaction) && await connection.ExecuteScalarAsync<string?>(
                    "SELECT modalidade FROM pedido WHERE id = @PedidoId AND id_estabelecimento = @EstabelecimentoId;",
                    new { PedidoId = pedidoId, EstabelecimentoId = estabelecimentoId }, transaction) == APIBack.Model.Delivery.PedidoModalidade.Retirada)
            {
                throw new DeliveryDomainException(409, "PEDIDO_RETIRADA",
                    "Pedido de retirada nao vai para motoboy: entregue ao cliente no balcao.");
            }

            if ((currentStatus == StatusPedido.Atribuido || currentStatus == StatusPedido.AguardandoMotoboy) && pedido.MotoboyResponsavel.HasValue)
            {
                // Pedido esperando a vez na fila de outro motoboy: o atendente pode move-lo.
                // (Pedido em rota com outro motoboy usa transferencia, que trata a entrega atual.)
                var oldMotoboyId = pedido.MotoboyResponsavel.Value;
                if (previousOwner != oldMotoboyId)
                {
                    throw new DeliveryDomainException(409, "QUEUE_CHANGED",
                        "A fila do pedido mudou durante a operacao. Recarregue e tente novamente.");
                }

                await connection.ExecuteAsync(
                    "UPDATE delivery_route_stops SET stop_status = 'removed', removed_at_utc = NOW(), updated_at_utc = NOW() " +
                    "WHERE pedido_id = @PedidoId AND estabelecimento_id = @EstabelecimentoId AND stop_status = 'assigned';",
                    new { PedidoId = pedidoId, EstabelecimentoId = estabelecimentoId }, transaction);
                await CancelPendingTransfersForPedidoAsync(connection, transaction, estabelecimentoId, pedidoId,
                    "Pedido movido pelo atendente para outro motoboy.");
                await RenumberActiveStopsAsync(connection, transaction, estabelecimentoId, oldMotoboyId);
                var oldVersion = await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, oldMotoboyId);
                var oldSession = await GetSessionIdAsync(connection, transaction, oldMotoboyId, estabelecimentoId);
                await EmitQueueEventAsync(connection, transaction, estabelecimentoId, oldMotoboyId, pedidoId, "removed", oldVersion, oldSession);
                currentStatus = StatusPedido.Pendente;
            }
            else if (currentStatus != StatusPedido.Pendente)
            {
                throw new DeliveryDomainException(409, "PEDIDO_NOT_ASSIGNABLE",
                    "Pedido em rota com outro motoboy nao pode ser reatribuido diretamente; use transferir, concluir ou cancelar.");
            }

            var eligibility = await EnsureEligibleAsync(connection, transaction, motoboyId, estabelecimentoId);
            // Motoboy ocupado: ainda nao respondeu a uma rota enviada antes (outra oferta).
            await EnsureNoOtherPendingOfferAsync(connection, transaction, estabelecimentoId, motoboyId, offerId);
            var version = await AppendStopAsync(connection, transaction, estabelecimentoId, motoboyId, pedidoId, actorUserId,
                pickedUpAtUtc: null, transferRequestId: null, offerId: offerId);
            await EmitQueueEventAsync(connection, transaction, estabelecimentoId, motoboyId, pedidoId, offerId.HasValue ? "offered" : "assigned", version, eligibility.SessionId);
        }

        public Task<MotoboyQueueDto> RemoveAsync(Guid estabelecimentoId, int actorUserId, int pedidoId) =>
            RemoveCoreAsync(estabelecimentoId, pedidoId, operatorRules: true);

        public Task<MotoboyQueueDto> RemoveForSimulatorAsync(Guid estabelecimentoId, int actorUserId, int pedidoId) =>
            RemoveCoreAsync(estabelecimentoId, pedidoId, operatorRules: false);

        /// <summary>
        /// Operador: devolve o pedido a pendente. Vale para parada atribuida e para a atual (em rota) enquanto nao foi coletada
        /// (a proxima assume); coletado nao volta para a fila (o pedido esta com o motoboy). Pedido iFood passa pela checagem de
        /// roteamento oficial e recebe um 409 com o motivo em vez da recusa seca do banco. O simulador mantem a regra antiga.
        /// </summary>
        private async Task<MotoboyQueueDto> RemoveCoreAsync(Guid estabelecimentoId, int pedidoId, bool operatorRules)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var preview = await GetActiveStopForPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: false)
                ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_IN_QUEUE", "Pedido nao esta na fila de nenhum motoboy.");
            var motoboyId = preview.MotoboyId;
            await LockQueuesAsync(connection, transaction, estabelecimentoId, motoboyId);
            if (operatorRules)
            {
                _ = await GetPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: true, allowIfoodRouting: true)
                    ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido nao encontrado neste estabelecimento.");
            }

            var stop = await GetActiveStopForPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: true);
            if (stop == null || stop.MotoboyId != motoboyId)
            {
                throw new DeliveryDomainException(409, "QUEUE_CHANGED", "A fila do pedido mudou. Recarregue e tente novamente.");
            }
            if (operatorRules && stop.PickedUpAtUtc.HasValue)
            {
                throw new DeliveryDomainException(409, "STOP_ALREADY_PICKED_UP",
                    "O pedido ja foi coletado pelo motoboy e nao pode voltar para a fila. Use transferir, concluir ou cancelar.");
            }
            if (!operatorRules && stop.StopStatus == "en_route")
            {
                throw new DeliveryDomainException(409, "STOP_NOT_REMOVABLE",
                    "A entrega atual (em rota) nao pode ser removida diretamente; use concluir, cancelar ou transferir.");
            }

            await connection.ExecuteAsync(
                "UPDATE delivery_route_stops SET stop_status = 'removed', removed_at_utc = NOW(), updated_at_utc = NOW() WHERE id = @Id;",
                new { stop.Id }, transaction);
            await ReturnPedidoToPendingAsync(connection, transaction, pedidoId);
            await CancelPendingTransfersForPedidoAsync(connection, transaction, estabelecimentoId, pedidoId,
                "Pedido removido da fila pelo atendente.");

            if (stop.StopStatus == "en_route")
            {
                // Era a entrega atual: promove a proxima, renumera e, se a rota esvaziou, segue o retorno a loja.
                var afterCurrent = await FinishStopRemovalAsync(connection, transaction, estabelecimentoId, motoboyId,
                    pedidoId, "removed", promoteNext: true);
                await transaction.CommitAsync();
                return afterCurrent;
            }

            await RenumberActiveStopsAsync(connection, transaction, estabelecimentoId, motoboyId);
            var version = await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, motoboyId);
            var sessionId = await GetSessionIdAsync(connection, transaction, motoboyId, estabelecimentoId);
            await EmitQueueEventAsync(connection, transaction, estabelecimentoId, motoboyId, pedidoId, "removed", version, sessionId);

            var snapshot = await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, version);
            await transaction.CommitAsync();
            return snapshot;
        }

        public async Task<MotoboyQueueDto> ReorderAsync(
            Guid estabelecimentoId, int actorUserId, int motoboyId, long expectedVersion, IReadOnlyList<int> pedidoIdsOrdenados)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var snapshot = await ReorderInternalAsync(connection, transaction, estabelecimentoId, motoboyId, expectedVersion, pedidoIdsOrdenados);
            await transaction.CommitAsync();
            return snapshot;
        }

        public async Task<MotoboyQueueDto> CompleteCurrentAsync(Guid estabelecimentoId, int actorUserId, int motoboyId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await LockQueuesAsync(connection, transaction, estabelecimentoId, motoboyId);
            var completed = await GetCurrentStopAsync(connection, transaction, estabelecimentoId, motoboyId, forUpdate: false);
            var snapshot = await CompleteCurrentInternalAsync(_livro, connection, transaction, estabelecimentoId, motoboyId,
                completedBy: "operator", providedCode: null, enforceCode: false, responsavelId: actorUserId);
            if (completed != null)
                await PublishOrderEventAsync(connection, transaction, estabelecimentoId, actorUserId, completed.PedidoId,
                    "operator_delivered", "operador_rota", "Entrega atual concluida pelo operador.", motoboyId);
            await transaction.CommitAsync();
            return snapshot;
        }

        public async Task<MotoboyQueueDto> ResumeAsync(Guid estabelecimentoId, int actorUserId, int motoboyId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var snapshot = await ResumeInternalAsync(connection, transaction, estabelecimentoId, motoboyId);
            await transaction.CommitAsync();
            return snapshot;
        }

        public async Task<MotoboyQueueDto> CancelAsync(Guid estabelecimentoId, int actorUserId, int pedidoId, string? motivo)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var preview = await GetPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: false)
                ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido nao encontrado neste estabelecimento.");
            var previewStop = await GetActiveStopForPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: false);
            var motoboyId = previewStop?.MotoboyId ?? preview.MotoboyResponsavel ?? 0;
            if (motoboyId > 0)
            {
                await LockQueuesAsync(connection, transaction, estabelecimentoId, motoboyId);
            }

            var pedido = await GetPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: true)
                ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido nao encontrado neste estabelecimento.");
            var currentStatus = StatusPedidoExtensions.FromDbValue(pedido.StatusPedido) ?? StatusPedido.Pendente;
            if (currentStatus == StatusPedido.Cancelado)
            {
                // Idempotente: cancelar de novo devolve a fila atual (ou vazia, sem motoboy).
                var idempotent = motoboyId > 0
                    ? await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId,
                        await GetVersionAsync(connection, transaction, estabelecimentoId, motoboyId))
                    : EmptyQueue(estabelecimentoId);
                await transaction.CommitAsync();
                return idempotent;
            }
            if (currentStatus == StatusPedido.Concluido)
            {
                throw new DeliveryDomainException(409, "CANNOT_CANCEL_COMPLETED", "Pedido ja foi concluido e nao pode ser cancelado.");
            }

            var stop = await GetActiveStopForPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, forUpdate: true);
            if (stop != null && stop.MotoboyId != motoboyId)
            {
                throw new DeliveryDomainException(409, "QUEUE_CHANGED", "A fila do pedido mudou. Recarregue e tente novamente.");
            }

            var wasEnRoute = stop?.StopStatus == "en_route";
            if (stop != null)
            {
                await connection.ExecuteAsync(
                    "UPDATE delivery_route_stops SET stop_status = 'canceled', canceled_at_utc = NOW(), cancel_reason = @Motivo, updated_at_utc = NOW() WHERE id = @Id;",
                    new { stop.Id, Motivo = motivo }, transaction);
            }

            await connection.ExecuteAsync(
                "UPDATE pedido SET status_pedido = @Cancelado WHERE id = @PedidoId;",
                new { Cancelado = (int)StatusPedido.Cancelado, PedidoId = pedidoId }, transaction);
            // Pago antes da entrega: cancelar devolve o adiantamento na mesma transação.
            await VendaDoPedido.DevolverAdiantamentoAsync(_livro, connection, transaction, estabelecimentoId, pedidoId, actorUserId, motivo);
            await CancelPendingTransfersForPedidoAsync(connection, transaction, estabelecimentoId, pedidoId, "Pedido cancelado.");

            if (stop == null)
            {
                // Sem parada não há linha em delivery_route_stops para o histórico: o cancelamento fica em pedido_evento (chat novo).
                if (await SondaDeEsquema.TabelaAsync(connection, transaction, "pedido_evento"))
                {
                    await connection.ExecuteAsync(@"
INSERT INTO pedido_evento (id, id_estabelecimento, pedido_id, tipo, ator_usuario_id, motivo)
VALUES (@Id, @Loja, @PedidoId, 'cancelado', @Ator, @Motivo);",
                        new { Id = Guid.NewGuid(), Loja = estabelecimentoId, PedidoId = pedidoId, Ator = actorUserId > 0 ? actorUserId : (int?)null, Motivo = motivo }, transaction);
                }
            }

            if (stop == null || motoboyId <= 0)
            {
                await transaction.CommitAsync();
                return EmptyQueue(estabelecimentoId);
            }

            var eligibility = await GetEligibilityAsync(connection, transaction, motoboyId, estabelecimentoId);
            if (wasEnRoute && eligibility.SessionId.HasValue)
            {
                await TryPromoteNextAsync(connection, transaction, estabelecimentoId, motoboyId);
            }
            await RenumberActiveStopsAsync(connection, transaction, estabelecimentoId, motoboyId);
            var version = await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, motoboyId);
            await EmitQueueEventAsync(connection, transaction, estabelecimentoId, motoboyId, pedidoId, "canceled", version, eligibility.SessionId);

            var snapshot = await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, version);
            await transaction.CommitAsync();
            return snapshot;
        }

        public async Task<MotoboyQueueDto> GetQueueAsync(Guid estabelecimentoId, int motoboyId, CancellationToken cancellationToken = default)
        {
            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
            var version = await GetVersionAsync(connection, transaction, estabelecimentoId, motoboyId, cancellationToken);
            var snapshot = await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, version, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return snapshot;
        }

        // =====================================================================
        // Operacoes internas compartilhadas
        // =====================================================================

        private async Task<MotoboyQueueDto> ReorderInternalAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction,
            Guid estabelecimentoId, int motoboyId, long expectedVersion, IReadOnlyList<int> pedidoIdsOrdenados)
        {
            var currentVersion = await LockQueuesAsync(connection, transaction, estabelecimentoId, motoboyId);
            if (currentVersion != expectedVersion)
            {
                throw new DeliveryDomainException(409, "QUEUE_VERSION_CONFLICT",
                    "A fila mudou desde a ultima leitura. Recarregue e tente novamente.",
                    new { currentVersion });
            }

            var activeStops = await GetActiveStopsAsync(connection, transaction, estabelecimentoId, motoboyId, forUpdate: true);
            var currentIds = activeStops.Select(s => s.PedidoId).ToHashSet();
            if (!currentIds.SetEquals(pedidoIdsOrdenados.ToHashSet()))
            {
                throw new DeliveryDomainException(422, "QUEUE_MISMATCH",
                    "A lista enviada nao corresponde exatamente aos pedidos ativos na fila deste motoboy.");
            }

            var currentStop = activeStops.FirstOrDefault(s => s.StopStatus == "en_route");
            if (currentStop != null && pedidoIdsOrdenados[0] != currentStop.PedidoId)
            {
                throw new DeliveryDomainException(422, "QUEUE_MISMATCH",
                    "O pedido em rota (entrega atual) precisa continuar na primeira posicao.");
            }

            // Pedidos travados sao ancoras: mantem a posicao que tem hoje na fila.
            var lockedIds = await GetLockedPedidoIdsAsync(connection, transaction, estabelecimentoId, motoboyId);
            RouteLockRules.ValidateReorder(
                activeStops.Select(s => new RouteSlot(s.PedidoId, lockedIds.Contains(s.PedidoId), s.StopStatus == "en_route")).ToList(),
                pedidoIdsOrdenados);

            await ApplyPositionsAsync(connection, transaction, estabelecimentoId, motoboyId, pedidoIdsOrdenados);

            var version = await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, motoboyId);
            var sessionId = await GetSessionIdAsync(connection, transaction, motoboyId, estabelecimentoId);
            await EmitQueueEventAsync(connection, transaction, estabelecimentoId, motoboyId, null, "reordered", version, sessionId);
            return await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, version);
        }

        private static async Task<MotoboyQueueDto> CompleteCurrentInternalAsync(IAcontecimentosService livro,
            NpgsqlConnection connection, NpgsqlTransaction transaction,
            Guid estabelecimentoId, int motoboyId, string completedBy, string? providedCode, bool enforceCode, bool officialCompletion = false, int? targetPedidoId = null,
            int? responsavelId = null, IReadOnlyList<DeliveryPaymentPart>? pagamentos = null)
        {
            await LockQueuesAsync(connection, transaction, estabelecimentoId, motoboyId);
            StopRow current;
            if (targetPedidoId.HasValue)
            {
                // Conclusao de uma parada especifica (operador): a entrega atual continua em andamento quando o alvo e outro pedido.
                var target = await GetActiveStopForPedidoAsync(connection, transaction, estabelecimentoId, targetPedidoId.Value, forUpdate: true)
                    ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_IN_QUEUE", "Pedido nao esta na fila de nenhum motoboy.");
                if (target.MotoboyId != motoboyId)
                    throw new DeliveryDomainException(409, "QUEUE_CHANGED", "A fila do pedido mudou. Recarregue e tente novamente.");
                if (target.StopStatus != "en_route" && await IsOfferPendingAsync(connection, transaction, target.Id))
                    throw new DeliveryDomainException(409, "OFFER_PENDING", "O motoboy ainda nao aceitou este pedido. Remova-o da fila ou espere a resposta.");
                current = target;
            }
            else
            {
                current = await GetCurrentStopAsync(connection, transaction, estabelecimentoId, motoboyId, forUpdate: true)
                    ?? throw new DeliveryDomainException(409, "NO_CURRENT_DELIVERY", "Este motoboy nao possui entrega atual em rota.");
            }
            var wasCurrent = current.StopStatus == "en_route";
            var bloqueadoEm = await connection.ExecuteScalarAsync<DateTimeOffset?>(
                "SELECT CASE WHEN situacao_comercial='bloqueado' THEN bloqueado_em END FROM estabelecimentos WHERE id=@Id FOR SHARE",
                new { Id = estabelecimentoId }, transaction);
            if (bloqueadoEm.HasValue && (!current.StartedAtUtc.HasValue || current.StartedAtUtc > bloqueadoEm))
                throw new DeliveryDomainException(403, "ESTABELECIMENTO_BLOQUEADO", "Somente entregas ja em rota podem ser concluidas.");

            if (officialCompletion)
                await connection.ExecuteScalarAsync<int>("SELECT id FROM pedido WHERE id=@Pedido AND id_estabelecimento=@Store FOR UPDATE", new { Pedido = current.PedidoId, Store = estabelecimentoId }, transaction);
            else
                await GetPedidoAsync(connection, transaction, estabelecimentoId, current.PedidoId, forUpdate: true);

            if (enforceCode)
            {
                var settings = await GetSettingsInternalAsync(connection, transaction, estabelecimentoId);
                if (settings.RequireDeliveryCode)
                {
                    var expected = await connection.ExecuteScalarAsync<string?>(
                        "SELECT codigo_entrega::text FROM pedido WHERE id = @PedidoId;",
                        new { current.PedidoId }, transaction);
                    if (DeliveryRules.HasDeliveryCode(expected) && string.IsNullOrWhiteSpace(providedCode))
                    {
                        throw new DeliveryDomainException(422, "DELIVERY_CODE_REQUIRED",
                            "Este estabelecimento exige o codigo de entrega informado pelo cliente.");
                    }
                    if (!DeliveryRules.DeliveryCodeMatches(expected, providedCode))
                    {
                        throw new DeliveryDomainException(422, "DELIVERY_CODE_INVALID", "Codigo de entrega incorreto.");
                    }
                }
            }

            await connection.ExecuteAsync(
                "UPDATE delivery_route_stops SET stop_status = 'completed', completed_at_utc = NOW(), completed_by = @CompletedBy, updated_at_utc = NOW() WHERE id = @Id;",
                new { current.Id, CompletedBy = completedBy }, transaction);
            await MotoboyWorkService.RecordDelivery(connection, transaction, estabelecimentoId, motoboyId, current.Id, current.PedidoId);
            // Com coleta marcada o crédito já foi gasto na saída; concluída sem ela, a entrega é a própria saída.
            if (!current.PickedUpAtUtc.HasValue)
                await GastarCreditoAsync(connection, transaction, estabelecimentoId, motoboyId, new[] { current.PedidoId },
                    emRotaDesde: current.StartedAtUtc ?? current.AssignedAtUtc);
            var entregaNow = await PedidoColumnTypes.LocalNowSqlAsync(connection, transaction, "horario_entrega");
            await connection.ExecuteAsync(
                $"UPDATE pedido SET status_pedido = @Concluido, horario_entrega = {entregaNow} WHERE id = @PedidoId;",
                new { Concluido = (int)StatusPedido.Concluido, current.PedidoId }, transaction);
            await CancelPendingTransfersForPedidoAsync(connection, transaction, estabelecimentoId, current.PedidoId, "Pedido entregue.");
            await VendaDoPedido.PublicarAsync(livro, connection, transaction, estabelecimentoId, current.PedidoId, responsavelId,
                ModalidadeVenda.Delivery, pagamentos, motoboyId: motoboyId);

            var eligibility = await GetEligibilityAsync(connection, transaction, motoboyId, estabelecimentoId);
            // So a entrega atual abre vaga para a proxima; concluir um pedido do meio da fila nao mexe em quem esta em rota.
            if (wasCurrent && eligibility.SessionId.HasValue)
            {
                await TryPromoteNextAsync(connection, transaction, estabelecimentoId, motoboyId);
            }
            await RenumberActiveStopsAsync(connection, transaction, estabelecimentoId, motoboyId);
            var entersReturn = await EnterReturningIfIdleAsync(connection, transaction, estabelecimentoId, motoboyId);

            var version = await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, motoboyId);
            await EmitQueueEventAsync(connection, transaction, estabelecimentoId, motoboyId, current.PedidoId,
                completedBy == "motoboy" ? "delivered" : "completed", version, eligibility.SessionId);
            if (entersReturn)
            {
                await EmitRouteStateEventAsync(connection, transaction, estabelecimentoId, motoboyId,
                    DeliveryRealtimeEvents.DeliveryRouteReturning, RouteStates.Returning, "delivery", version, eligibility.SessionId);
            }
            return await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, version);
        }

        private async Task<MotoboyQueueDto> ResumeInternalAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId)
        {
            var currentVersion = await LockQueuesAsync(connection, transaction, estabelecimentoId, motoboyId);
            var eligibility = await EnsureEligibleAsync(connection, transaction, motoboyId, estabelecimentoId, receivingNew: false);

            var hasCurrentHere = await GetCurrentStopAsync(connection, transaction, estabelecimentoId, motoboyId, forUpdate: false) != null;
            if (hasCurrentHere)
            {
                return await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, currentVersion);
            }

            await TryPromoteNextAsync(connection, transaction, estabelecimentoId, motoboyId);
            await RenumberActiveStopsAsync(connection, transaction, estabelecimentoId, motoboyId);
            var version = await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, motoboyId);
            await EmitQueueEventAsync(connection, transaction, estabelecimentoId, motoboyId, null, "resumed", version, eligibility.SessionId);
            return await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, version);
        }

        /// <summary>
        /// Coloca o pedido no fim da fila do motoboy. Vira entrega atual se o motoboy nao
        /// tem nenhuma em andamento (em qualquer estabelecimento: o indice garante uma
        /// entrega em rota por motoboy). A fila precisa estar travada por quem chama.
        /// </summary>
        private static async Task<long> AppendStopAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction,
            Guid estabelecimentoId, int motoboyId, int pedidoId, int? actorUserId,
            DateTimeOffset? pickedUpAtUtc, long? transferRequestId, Guid? offerId = null)
        {
            // Toda parada nova (atribuição, rota ou transferência) passa por aqui: é onde o crédito é reservado.
            await ExigirCreditoParaReceberAsync(connection, transaction, estabelecimentoId, motoboyId, pedidoId);
            var hasCurrent = await HasEnRouteAnywhereAsync(connection, transaction, motoboyId);
            var nextPosition = await connection.ExecuteScalarAsync<int>(
                "SELECT COALESCE(MAX(position), 0) + 1 FROM delivery_route_stops " +
                $"WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId AND stop_status IN {ActiveStatusesSql};",
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction);

            // Oferta: a parada espera o aceite do motoboy, entao nunca vira entrega atual aqui.
            var offered = offerId.HasValue;
            var waitForDispatch = await IfoodRoutingBlockAsync(connection, transaction, estabelecimentoId, pedidoId, true) != null;
            var stopStatus = hasCurrent || offered || waitForDispatch ? "assigned" : "en_route";
            var newPedidoStatus = offered ? StatusPedido.AguardandoMotoboy : stopStatus == "assigned" ? StatusPedido.Atribuido : StatusPedido.EmRota;

            var stopId = await connection.ExecuteScalarAsync<long>(@"
INSERT INTO delivery_route_stops
    (estabelecimento_id, motoboy_id, pedido_id, position, stop_status, assigned_by_user_id,
     assigned_at_utc, started_at_utc, picked_up_at_utc, transfer_request_id, updated_at_utc)
VALUES
    (@EstabelecimentoId, @MotoboyId, @PedidoId, @Position, @StopStatus, @ActorUserId,
     NOW(), CASE WHEN @StopStatus = 'en_route' THEN NOW() ELSE NULL END, @PickedUpAtUtc, @TransferRequestId, NOW())
RETURNING id;",
                new
                {
                    EstabelecimentoId = estabelecimentoId,
                    MotoboyId = motoboyId,
                    PedidoId = pedidoId,
                    Position = nextPosition,
                    StopStatus = stopStatus,
                    ActorUserId = actorUserId,
                    PickedUpAtUtc = pickedUpAtUtc,
                    TransferRequestId = transferRequestId
                }, transaction);

            await MotoboyWorkService.CaptureQuote(connection, transaction, estabelecimentoId, motoboyId, pedidoId, stopId);
            // Pedido já coletado que entra direto na fila: ele já está na rua com este motoboy.
            if (!offered && pickedUpAtUtc.HasValue)
                await GastarCreditoAsync(connection, transaction, estabelecimentoId, motoboyId, new[] { pedidoId });
            if (offered)
            {
                await connection.ExecuteAsync(
                    "UPDATE delivery_route_stops SET offer_id = @OfferId, offered_at_utc = NOW() WHERE id = @Id;",
                    new { OfferId = offerId, Id = stopId }, transaction);
            }

            await ClearReturningAsync(connection, transaction, estabelecimentoId, motoboyId);

            var saidaNow = await PedidoColumnTypes.LocalNowSqlAsync(connection, transaction, "horario_saida");
            await connection.ExecuteAsync(
                "UPDATE pedido SET status_pedido = @Status, motoboy_responsavel = @MotoboyId, " +
                $"horario_saida = CASE WHEN @StopStatus = 'en_route' THEN {saidaNow} ELSE NULL END " +
                "WHERE id = @PedidoId;",
                new { Status = (int)newPedidoStatus, MotoboyId = motoboyId, StopStatus = stopStatus, PedidoId = pedidoId },
                transaction);

            return await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, motoboyId);
        }

        internal static Task ReturnPedidoToPendingAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, int pedidoId) =>
            connection.ExecuteAsync(
                "UPDATE pedido SET status_pedido = @Pendente, motoboy_responsavel = NULL, horario_saida = NULL WHERE id = @PedidoId;",
                new { Pendente = (int)StatusPedido.Pendente, PedidoId = pedidoId }, transaction);

        // =====================================================================
        // Travas, leituras e numeracao
        // =====================================================================

        /// <summary>
        /// Garante e trava o cabecalho da(s) fila(s) em ordem crescente de motoboy_id.
        /// Devolve a versao da fila do primeiro motoboy informado.
        /// </summary>
        internal static async Task<long> LockQueuesAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId, int? otherMotoboyId = null)
        {
            var ids = new List<int> { motoboyId };
            if (otherMotoboyId.HasValue && otherMotoboyId.Value > 0 && otherMotoboyId.Value != motoboyId)
            {
                ids.Add(otherMotoboyId.Value);
            }

            long primaryVersion = 0;
            foreach (var id in ids.OrderBy(x => x))
            {
                await connection.ExecuteAsync(
                    "INSERT INTO delivery_motoboy_route (motoboy_id, estabelecimento_id, version, updated_at_utc) " +
                    "VALUES (@MotoboyId, @EstabelecimentoId, 0, NOW()) ON CONFLICT (motoboy_id, estabelecimento_id) DO NOTHING;",
                    new { MotoboyId = id, EstabelecimentoId = estabelecimentoId }, transaction);
                var version = await connection.ExecuteScalarAsync<long>(
                    "SELECT version FROM delivery_motoboy_route WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId FOR UPDATE;",
                    new { MotoboyId = id, EstabelecimentoId = estabelecimentoId }, transaction);
                if (id == motoboyId) primaryVersion = version;
            }
            return primaryVersion;
        }

        private static async Task<long> GetVersionAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId, CancellationToken cancellationToken = default) =>
            await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
                "SELECT version FROM delivery_motoboy_route WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId;",
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction, commandTimeout: 10, cancellationToken: cancellationToken)) ?? 0;

        internal static async Task<long> BumpRouteVersionAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId) =>
            await connection.ExecuteScalarAsync<long>(
                "UPDATE delivery_motoboy_route SET version = version + 1, updated_at_utc = NOW() " +
                "WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId RETURNING version;",
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction);

        private static async Task<PedidoRow?> GetPedidoAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int pedidoId, bool forUpdate, bool allowIfoodRouting = false)
        {
            // Com trava, o vinculo com o iFood vem no mesmo comando: cada ida ao banco custa a distancia ate ele.
            var comIfood = forUpdate && await SondaDeEsquema.TabelaAsync(connection, transaction, "ifood_order_links");
            PedidoRow? row;
            var doIfood = false;
            await using (var leitura = await connection.QueryMultipleAsync(
                "SELECT id AS Id, status_pedido AS StatusPedido, motoboy_responsavel AS MotoboyResponsavel " +
                "FROM pedido WHERE id = @PedidoId AND id_estabelecimento = @EstabelecimentoId" + (forUpdate ? " FOR UPDATE;" : ";") +
                (comIfood ? " SELECT EXISTS(SELECT 1 FROM ifood_order_links WHERE pedido_id=@PedidoId AND estabelecimento_id=@EstabelecimentoId);" : ""),
                new { PedidoId = pedidoId, EstabelecimentoId = estabelecimentoId }, transaction))
            {
                row = await leitura.ReadSingleOrDefaultAsync<PedidoRow?>();
                if (comIfood) doIfood = await leitura.ReadSingleAsync<bool>();
            }
            if (row != null && doIfood)
            {
                if (!allowIfoodRouting || !await HasIfoodRoutingAsync(connection, transaction))
                    throw new DeliveryDomainException(409, "IFOOD_ORDER_MANAGED_EXTERNALLY", "Este pedido deve ser operado pelos comandos oficiais do iFood.");
                await EnsureIfoodRoutingAsync(connection, transaction, estabelecimentoId, pedidoId, false);
            }
            return row;
        }

        private static Task<StopRow?> GetActiveStopForPedidoAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int pedidoId, bool forUpdate) =>
            connection.QuerySingleOrDefaultAsync<StopRow?>(
                $"SELECT {StopColumns} FROM delivery_route_stops s " +
                $"WHERE s.pedido_id = @PedidoId AND s.estabelecimento_id = @EstabelecimentoId AND s.stop_status IN {ActiveStatusesSql}" +
                (forUpdate ? " FOR UPDATE;" : ";"),
                new { PedidoId = pedidoId, EstabelecimentoId = estabelecimentoId }, transaction);

        private static Task<StopRow?> GetCurrentStopAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId, bool forUpdate) =>
            connection.QuerySingleOrDefaultAsync<StopRow?>(
                $"SELECT {StopColumns} FROM delivery_route_stops s " +
                "WHERE s.motoboy_id = @MotoboyId AND s.estabelecimento_id = @EstabelecimentoId AND s.stop_status = 'en_route'" +
                (forUpdate ? " FOR UPDATE;" : ";"),
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction);

        private static async Task<List<StopRow>> GetActiveStopsAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId, bool forUpdate) =>
            (await connection.QueryAsync<StopRow>(
                $"SELECT {StopColumns} FROM delivery_route_stops s " +
                $"WHERE s.motoboy_id = @MotoboyId AND s.estabelecimento_id = @EstabelecimentoId AND s.stop_status IN {ActiveStatusesSql} " +
                "ORDER BY s.position" + (forUpdate ? " FOR UPDATE;" : ";"),
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction)).ToList();

        /// <summary>Uma entrega em rota por motoboy vale entre estabelecimentos (e o indice unico).</summary>
        private static Task<bool> HasEnRouteAnywhereAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, int motoboyId) =>
            connection.ExecuteScalarAsync<bool>(
                "SELECT EXISTS(SELECT 1 FROM delivery_route_stops WHERE motoboy_id = @MotoboyId AND stop_status = 'en_route');",
                new { MotoboyId = motoboyId }, transaction);

        /// <summary>
        /// Renumera as paradas ativas (entrega atual primeiro, depois a ordem atual).
        /// Em duas fases: o indice unico de posicao e checado linha a linha, entao
        /// atribuir 1..n direto colidiria com posicoes que ainda nao foram movidas.
        /// </summary>
        internal static async Task RenumberActiveStopsAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId)
        {
            await ShiftPositionsOutOfRangeAsync(connection, transaction, estabelecimentoId, motoboyId);
            await connection.ExecuteAsync($@"
UPDATE delivery_route_stops s
   SET position = o.rn, updated_at_utc = NOW()
  FROM (
        SELECT id, ROW_NUMBER() OVER (ORDER BY (stop_status <> 'en_route'), position, id) AS rn
          FROM delivery_route_stops
         WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId AND stop_status IN {ActiveStatusesSql}
       ) o
 WHERE s.id = o.id;", new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction);
        }

        /// <summary>Aplica uma ordem explicita (reordenacao), tambem em duas fases.</summary>
        private static async Task ApplyPositionsAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction,
            Guid estabelecimentoId, int motoboyId, IReadOnlyList<int> pedidoIdsOrdenados)
        {
            await ShiftPositionsOutOfRangeAsync(connection, transaction, estabelecimentoId, motoboyId);
            await connection.ExecuteAsync($@"
UPDATE delivery_route_stops s
   SET position = v.pos::int, updated_at_utc = NOW()
  FROM UNNEST(@PedidoIds::int[]) WITH ORDINALITY AS v(pedido_id, pos)
 WHERE s.pedido_id = v.pedido_id
   AND s.motoboy_id = @MotoboyId
   AND s.estabelecimento_id = @EstabelecimentoId
   AND s.stop_status IN {ActiveStatusesSql};",
                new { PedidoIds = pedidoIdsOrdenados.ToArray(), MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId },
                transaction);
        }

        private static Task ShiftPositionsOutOfRangeAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId) =>
            connection.ExecuteAsync(
                "UPDATE delivery_route_stops SET position = position + 100000 " +
                $"WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId AND stop_status IN {ActiveStatusesSql};",
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction);

        /// <summary>
        /// Promove a proxima parada 'assigned' a entrega atual. Nao promove se o motoboy
        /// ja tem uma entrega em rota (inclusive em outro estabelecimento).
        /// </summary>
        private static async Task TryPromoteNextAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId)
        {
            var operando = await connection.ExecuteScalarAsync<bool>(
                "SELECT situacao_comercial IN ('teste','ativo') FROM estabelecimentos WHERE id=@Id FOR SHARE",
                new { Id = estabelecimentoId }, transaction);
            if (!operando) return;
            if (await HasEnRouteAnywhereAsync(connection, transaction, motoboyId)) return;

            // Parada oferecida ainda espera o aceite do motoboy: nao vira entrega atual.
            var notOffered = await PedidoColumnTypes.HasOfertaSchemaAsync(connection, transaction) ? "AND s.offered_at_utc IS NULL " : string.Empty;
            var next = await connection.QuerySingleOrDefaultAsync<StopRow?>(
                $"SELECT {StopColumns} FROM delivery_route_stops s " +
                $"WHERE s.motoboy_id = @MotoboyId AND s.estabelecimento_id = @EstabelecimentoId AND s.stop_status = 'assigned' {notOffered}" +
                "ORDER BY s.position LIMIT 1 FOR UPDATE;",
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction);
            if (next == null) return;

            // Não ultrapassa silenciosamente a primeira parada que ainda espera despacho oficial.
            if (await IfoodRoutingBlockAsync(connection, transaction, estabelecimentoId, next.PedidoId, true) != null) return;

            await connection.ExecuteAsync(
                "UPDATE delivery_route_stops SET stop_status = 'en_route', started_at_utc = NOW(), updated_at_utc = NOW() WHERE id = @Id;",
                new { next.Id }, transaction);
            var saidaNow = await PedidoColumnTypes.LocalNowSqlAsync(connection, transaction, "horario_saida");
            await connection.ExecuteAsync(
                $"UPDATE pedido SET status_pedido = @EmRota, horario_saida = {saidaNow} WHERE id = @PedidoId;",
                new { EmRota = (int)StatusPedido.EmRota, next.PedidoId }, transaction);
        }

        // =====================================================================
        // Elegibilidade
        // =====================================================================

        private static async Task EnsureStoreOperationalAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId)
        {
            var situacao = await connection.ExecuteScalarAsync<string?>(
                "SELECT situacao_comercial FROM estabelecimentos WHERE id=@Id FOR UPDATE",
                new { Id = estabelecimentoId }, transaction);
            if (situacao is SituacoesComerciais.Bloqueado or SituacoesComerciais.Implantacao)
                throw ErrosOperacionais.Excecao(
                    situacao == SituacoesComerciais.Bloqueado ? SituacaoComercialRules.CodigoBloqueado : SituacaoComercialRules.CodigoOperacaoNaoIniciada,
                    "A operacao desta loja nao esta disponivel.");
        }

        private static async Task<EligibilityRow> GetEligibilityAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, int motoboyId, Guid estabelecimentoId, CancellationToken cancellationToken = default)
        {
            var row = await connection.QuerySingleOrDefaultAsync<EligibilityRow>(new CommandDefinition(@"
SELECT
    EXISTS(
        SELECT 1 FROM motoboy alias
        JOIN motoboy canonical ON canonical.id = alias.canonical_motoboy_id
        JOIN motoboy_estabelecimento me ON me.motoboy_id = canonical.id
        WHERE alias.id = @MotoboyId AND me.estabelecimento_id = @EstabelecimentoId AND me.ativo = TRUE
    ) AS HasLink,
    (
        SELECT s.session_id
          FROM motoboy alias
          JOIN motoboy canonical ON canonical.id = alias.canonical_motoboy_id
          JOIN motoboy_active_sessions s ON s.motoboy_id = canonical.id
         WHERE alias.id = @MotoboyId
           AND s.id_estabelecimento = @EstabelecimentoId
           AND s.ended_at_utc IS NULL
           AND s.expires_at_utc > NOW()
         LIMIT 1
    ) AS SessionId,
    EXISTS (SELECT 1 FROM motoboy_active_sessions s JOIN motoboy alias ON s.motoboy_id = alias.canonical_motoboy_id
             WHERE alias.id = @MotoboyId AND s.id_estabelecimento = @EstabelecimentoId AND s.ended_at_utc IS NULL
               AND s.revoked_at IS NULL AND s.expires_at_utc > NOW() AND s.paused_at_utc IS NOT NULL) AS IsPaused;",
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction, commandTimeout: 10, cancellationToken: cancellationToken));
            return row ?? new EligibilityRow();
        }

        private static async Task<EligibilityRow> EnsureEligibleAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, int motoboyId, Guid estabelecimentoId, bool receivingNew = true)
        {
            var eligibility = await GetEligibilityAsync(connection, transaction, motoboyId, estabelecimentoId);
            if (receivingNew && eligibility.IsPaused) throw new DeliveryDomainException(409, "MOTOBOY_PAUSED", "Este motoboy pausou novos chamados.");
            if (!eligibility.HasLink)
            {
                throw new DeliveryDomainException(403, "LINK_FORBIDDEN", "Motoboy sem vinculo ativo com o estabelecimento.");
            }
            if (!eligibility.SessionId.HasValue)
            {
                throw new DeliveryDomainException(409, "MOTOBOY_NOT_ELIGIBLE", "Motoboy nao esta online neste estabelecimento.");
            }
            return eligibility;
        }

        private static async Task<Guid?> GetSessionIdAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, int motoboyId, Guid estabelecimentoId) =>
            (await GetEligibilityAsync(connection, transaction, motoboyId, estabelecimentoId)).SessionId;

        // =====================================================================
        // Snapshot da fila
        // =====================================================================

        private sealed class StopDetailRow
        {
            public long Id { get; set; }
            public int PedidoId { get; set; }
            public int Position { get; set; }
            public string StopStatus { get; set; } = "assigned";
            public DateTimeOffset AssignedAtUtc { get; set; }
            public DateTimeOffset? PickedUpAtUtc { get; set; }
            public DateTimeOffset? ArrivedAtUtc { get; set; }
            public string? NomeCliente { get; set; }
            public string? TelefoneCliente { get; set; }
            public string? EnderecoEntrega { get; set; }
            public string? Rua { get; set; }
            public string? Numero { get; set; }
            public string? Bairro { get; set; }
            public string? Cidade { get; set; }
            public string? Estado { get; set; }
            public string? Cep { get; set; }
            public double? Latitude { get; set; }
            public double? Longitude { get; set; }
            public string? Items { get; set; }
            public decimal? Value { get; set; }
            public string? TipoPagamento { get; set; }
            public string? StatusPagamento { get; set; }
            public decimal? Troco { get; set; }
            public string? Observacoes { get; set; }
            public string? PrevisaoEntregaRaw { get; set; }
            public string? DataPedidoRaw { get; set; }
            public bool HasDeliveryCode { get; set; }
            public bool Locked { get; set; }
            public Guid? OfferId { get; set; }
            public DateTimeOffset? OfferedAtUtc { get; set; }
        }

        private static async Task<MotoboyQueueDto> BuildSnapshotAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId, long version, CancellationToken cancellationToken = default)
        {
            var rules = await HasRouteRulesSchemaAsync(connection, transaction, cancellationToken);
            var offers = await PedidoColumnTypes.HasOfertaSchemaAsync(connection, transaction, cancellationToken);
            // Colunas legadas podem ser text/numeric/time: le como texto e converte com
            // seguranca, para um cadastro mal preenchido nao derrubar a fila inteira.
            var rows = (await connection.QueryAsync<StopDetailRow>(new CommandDefinition($@"
SELECT s.id AS Id, s.pedido_id AS PedidoId, s.position AS Position, s.stop_status AS StopStatus,
       s.assigned_at_utc AS AssignedAtUtc, s.picked_up_at_utc AS PickedUpAtUtc, s.arrived_at_utc AS ArrivedAtUtc,
       p.nome_cliente::text AS NomeCliente,
       p.telefone_cliente::text AS TelefoneCliente,
       p.endereco_entrega::text AS EnderecoEntrega,
       p.entrega_rua::text AS Rua,
       p.entrega_numero::text AS Numero,
       p.entrega_bairro::text AS Bairro,
       p.entrega_cidade::text AS Cidade,
       p.entrega_estado::text AS Estado,
       p.entrega_cep::text AS Cep,
       CASE WHEN p.latitude::text ~ {NumericPattern} THEN p.latitude::text::DOUBLE PRECISION END AS Latitude,
       CASE WHEN p.longitude::text ~ {NumericPattern} THEN p.longitude::text::DOUBLE PRECISION END AS Longitude,
       p.items::text AS Items,
       CASE WHEN p.value::text ~ {NumericPattern} THEN p.value::text::NUMERIC END AS Value,
       p.tipo_pagamento::text AS TipoPagamento,
       p.status_pagamento::text AS StatusPagamento,
       CASE WHEN p.troco::text ~ {NumericPattern} THEN p.troco::text::NUMERIC END AS Troco,
       p.observacoes::text AS Observacoes,
       p.previsao_entrega::text AS PrevisaoEntregaRaw,
       p.data_pedido::text AS DataPedidoRaw,
       (NULLIF(BTRIM(COALESCE(p.codigo_entrega::text, '')), '') IS NOT NULL) AS HasDeliveryCode,
       {(rules ? "s.locked" : "FALSE")} AS Locked,
       {(offers ? "s.offer_id" : "NULL::uuid")} AS OfferId,
       {(offers ? "s.offered_at_utc" : "NULL::timestamptz")} AS OfferedAtUtc
  FROM delivery_route_stops s
  JOIN pedido p ON p.id = s.pedido_id
 WHERE s.motoboy_id = @MotoboyId AND s.estabelecimento_id = @EstabelecimentoId AND s.stop_status IN {ActiveStatusesSql}
 ORDER BY s.position;",
                new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction, commandTimeout: 10, cancellationToken: cancellationToken))).ToList();

            var settings = await GetSettingsInternalAsync(connection, transaction, estabelecimentoId, cancellationToken);

            // Identidade e pedido oficial saem do mesmo passe em lote; pedido que a normalização recusa vira "desatualizado"
            // e fica sem versão oficial, em vez de derrubar a fila.
            var view = await APIBack.Integrations.Ifood.Orders.IfoodOrderReadModel.QueueViewsAsync(connection, estabelecimentoId, rows.Select(r => r.PedidoId).ToArray(), transaction);
            var identities = view.Identities;
            var officialOrders = view.Officials;

            var quotes = new Dictionary<long, RiderPayQuote>();
            if (await MotoboyWorkService.Available(connection, transaction, cancellationToken))
            {
                var values = await connection.QueryAsync<(long StopId, string Quote)>(new CommandDefinition(
                    "SELECT q.stop_id AS StopId,q.quote::text AS Quote FROM delivery_rider_quotes q JOIN delivery_route_stops s ON s.id=q.stop_id WHERE s.estabelecimento_id=@Store AND s.motoboy_id=@Rider AND s.stop_status IN ('assigned','en_route')",
                    new { Store=estabelecimentoId,Rider=motoboyId },transaction,cancellationToken:cancellationToken));
                foreach(var value in values) quotes[value.StopId]=JsonSerializer.Deserialize<RiderPayQuote>(value.Quote)!;
            }

            RouteStopDto Map(StopDetailRow row) => new()
            {
                Earnings = quotes.GetValueOrDefault(row.Id),
                PedidoId = row.PedidoId,
                Position = row.Position,
                Status = row.OfferedAtUtc.HasValue ? "offered" : row.StopStatus,
                AssignedAtUtc = row.AssignedAtUtc,
                PickedUpAtUtc = row.PickedUpAtUtc,
                ArrivedAtUtc = row.ArrivedAtUtc,
                Locked = row.Locked,
                Pedido = new DeliveryStopOrderDto
                {
                    Origem = identities.ContainsKey(row.PedidoId) ? "ifood" : null,
                    IdentidadeExterna = identities.GetValueOrDefault(row.PedidoId),
                    PedidoIfood = officialOrders.GetValueOrDefault(row.PedidoId),
                    Id = row.PedidoId,
                    NomeCliente = row.NomeCliente,
                    TelefoneCliente = row.TelefoneCliente,
                    EnderecoEntrega = row.EnderecoEntrega,
                    Rua = row.Rua,
                    Numero = row.Numero,
                    Bairro = row.Bairro,
                    Cidade = row.Cidade,
                    Estado = row.Estado,
                    Cep = row.Cep,
                    Latitude = row.Latitude,
                    Longitude = row.Longitude,
                    Items = row.Items,
                    Value = identities.TryGetValue(row.PedidoId, out var identity) ? identity.OrderAmount : row.Value,
                    TipoPagamento = row.TipoPagamento,
                    StatusPagamento = row.StatusPagamento,
                    Troco = row.Troco,
                    Observacoes = row.Observacoes,
                    PrevisaoEntrega = DeliveryRules.ParseStoredDateTime(
                        row.PrevisaoEntregaRaw, DeliveryRules.ParseStoredDateTime(row.DataPedidoRaw)),
                    RequerCodigoEntrega = !identities.ContainsKey(row.PedidoId) && settings.RequireDeliveryCode && row.HasDeliveryCode
                }
            };

            var current = rows.FirstOrDefault(r => r.StopStatus == "en_route");
            var offeredRows = rows.Where(r => r.OfferedAtUtc.HasValue).ToList();
            var offer = offeredRows.Count == 0
                ? null
                : OfertaRotaRules.BuildOffer(
                    offeredRows.Select(Map).ToList(), offeredRows[0].OfferId, offeredRows.Min(r => r.OfferedAtUtc),
                    (await ReadOfferSettingsAsync(connection, transaction, estabelecimentoId, cancellationToken)).Minutes);
            var routeState = await ReadRouteStateAsync(connection, transaction, estabelecimentoId, motoboyId, rules, cancellationToken);
            return new MotoboyQueueDto
            {
                Paused = (await GetEligibilityAsync(connection, transaction, motoboyId, estabelecimentoId, cancellationToken)).IsPaused,
                RouteState = routeState.State,
                ReturningSinceUtc = routeState.Since,
                MotoboyId = motoboyId,
                EstabelecimentoId = estabelecimentoId,
                Version = version,
                Current = current == null ? null : Map(current),
                Next = rows.Where(r => r.StopStatus == "assigned" && !r.OfferedAtUtc.HasValue).Select(Map).ToList(),
                Offer = offer,
                Politicas = settings.ToPolicies()
            };
        }

        private static MotoboyQueueDto EmptyQueue(Guid estabelecimentoId) =>
            new() { MotoboyId = 0, EstabelecimentoId = estabelecimentoId, Version = 0 };

        // =====================================================================
        // Eventos de tempo real (outbox)
        // =====================================================================

        internal static async Task EmitQueueEventAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid estabelecimentoId,
            int motoboyId,
            int? pedidoId,
            string action,
            long version,
            Guid? sessionId)
        {
            var payload = JsonSerializer.Serialize(new
            {
                schemaVersion = 2,
                eventId = Guid.NewGuid(),
                estabelecimentoId,
                motoboyId,
                pedidoId,
                action,
                version,
                occurredAtUtc = DateTimeOffset.UtcNow
            });

            await InsertOutboxAsync(connection, transaction, DeliveryRealtimeEvents.DeliveryQueueUpdated,
                estabelecimentoId, motoboyId, version, payload, sessionId.HasValue ? new[] { sessionId.Value } : Array.Empty<Guid>());
        }

        private static async Task InsertOutboxAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            string eventName,
            Guid estabelecimentoId,
            int? motoboyId,
            long aggregateVersion,
            string payload,
            IEnumerable<Guid> sessionIds)
        {
            var targets = new List<string> { DeliveryRealtimeEvents.EstablishmentGroup(estabelecimentoId) };
            targets.AddRange(sessionIds.Distinct().Select(DeliveryRealtimeEvents.SessionGroup));

            foreach (var target in targets)
            {
                await connection.ExecuteAsync(@"
INSERT INTO delivery_realtime_outbox (
    event_id, event_name, target_group, estabelecimento_id, motoboy_id,
    session_id, session_epoch, aggregate_version, payload, occurred_at_utc)
VALUES (
    @EventId, @EventName, @TargetGroup, @EstabelecimentoId, @MotoboyId,
    NULL, NULL, @AggregateVersion, @Payload::jsonb, NOW());",
                    new
                    {
                        EventId = Guid.NewGuid(),
                        EventName = eventName,
                        TargetGroup = target,
                        EstabelecimentoId = estabelecimentoId,
                        MotoboyId = motoboyId,
                        AggregateVersion = aggregateVersion,
                        Payload = payload
                    }, transaction);
            }
        }
    }
}
