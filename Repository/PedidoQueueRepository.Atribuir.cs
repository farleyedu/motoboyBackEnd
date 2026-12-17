using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.Hubs;
using APIBack.Model.Delivery;
using APIBack.Model.Enum;
using APIBack.Service;
using APIBack.Turnos;
using Dapper;
using Npgsql;

namespace APIBack.Repository;

/// <summary>
/// Atribuir um pedido ou uma rota inteira ao motoboy. Tudo sai em lote: com o banco longe do servidor, cada ida custa perto de 90 ms, e
/// a versao pedido a pedido levava de 6 a 15 s por rota (o painel desistia em 10 s e mostrava erro com a rota ja gravada).
/// Regras: ou todos os pedidos entram ou nenhum; a ordem das travas e fila, loja, pedido, turno e remuneracao.
/// </summary>
public sealed partial class PedidoQueueRepository
{
    private sealed class PedidoDaRota
    {
        public int Id { get; set; }
        public int? StatusPedido { get; set; }
        public int? MotoboyResponsavel { get; set; }
        public string? Modalidade { get; set; }
        public string? Origem { get; set; }
        public string? DistanciaKm { get; set; }
    }

    private sealed class FilaDoMotoboy
    {
        public bool OutraOferta { get; set; }
        public int UltimaPosicao { get; set; }
        public int Canonico { get; set; }
    }

    private async Task<MotoboyQueueDto> AtribuirAsync(
        Guid estabelecimentoId, int actorUserId, int motoboyId, IReadOnlyList<int> pedidoIds, bool dizerOPedido)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // Toda atribuicao espera o aceite do motoboy; sem o esquema de oferta, para aqui.
        var offerId = (await NewOfferIdIfRequiredAsync(connection, transaction, estabelecimentoId))!.Value;
        var comIfood = await SondaDeEsquema.TabelaAsync(connection, transaction, "ifood_order_links");

        // Leitura sem trava so para descobrir quais filas travar (regra 1).
        var donosLidos = (await connection.QueryAsync<(int Id, int? Dono)>(
            "SELECT id AS Id, motoboy_responsavel AS Dono FROM pedido WHERE id = ANY(@Ids) AND id_estabelecimento = @EstabelecimentoId;",
            new { Ids = pedidoIds.ToArray(), EstabelecimentoId = estabelecimentoId }, transaction)).ToDictionary(p => p.Id, p => p.Dono);

        var estado = new Dictionary<int, PedidoDaRota>();
        var doIfood = new HashSet<int>();
        long versaoInicial = 0;
        string? situacao = null;
        if (donosLidos.Count > 0)
        {
            await using var leitura = await connection.QueryMultipleAsync(SqlTravarFilas + @"
SELECT situacao_comercial FROM estabelecimentos WHERE id = @EstabelecimentoId FOR UPDATE;
SELECT p.id AS Id, p.status_pedido AS StatusPedido, p.motoboy_responsavel AS MotoboyResponsavel,
       to_jsonb(p)->>'modalidade' AS Modalidade, to_jsonb(p)->>'origem' AS Origem, to_jsonb(p)->>'distancia_km' AS DistanciaKm
  FROM pedido p WHERE p.id = ANY(@Ids) AND p.id_estabelecimento = @EstabelecimentoId ORDER BY p.id FOR UPDATE;" +
                (comIfood ? " SELECT pedido_id FROM ifood_order_links WHERE pedido_id = ANY(@Ids) AND estabelecimento_id = @EstabelecimentoId;" : string.Empty),
                new
                {
                    Ids = pedidoIds.ToArray(),
                    Filas = donosLidos.Values.Where(d => d is > 0).Select(d => d!.Value).Append(motoboyId).Distinct().ToArray(),
                    EstabelecimentoId = estabelecimentoId
                }, transaction);
            versaoInicial = (await leitura.ReadAsync<(int Id, long Versao)>()).First(v => v.Id == motoboyId).Versao;
            situacao = await leitura.ReadSingleOrDefaultAsync<string?>();
            estado = (await leitura.ReadAsync<PedidoDaRota>()).ToDictionary(p => p.Id);
            if (comIfood) doIfood = (await leitura.ReadAsync<int>()).ToHashSet();
        }

        var novos = new List<PedidoDaRota>();
        var cotacoes = new Dictionary<int, string>();
        EligibilityRow? elegibilidade = null;
        FilaDoMotoboy? fila = null;
        RiderPayPlan? plano = null;
        var creditoConferido = false;
        foreach (var pedidoId in pedidoIds)
        {
            try
            {
                if (!donosLidos.TryGetValue(pedidoId, out var donoLido)) throw PedidoNaoEncontrado();
                ExigirLojaOperando(situacao);
                if (!estado.TryGetValue(pedidoId, out var pedido)) throw PedidoNaoEncontrado();
                if (!await PrepararParaAtribuirAsync(connection, transaction, estabelecimentoId, motoboyId, pedido, donoLido, doIfood.Contains(pedidoId)))
                    continue;

                if (elegibilidade == null || fila == null)
                {
                    (elegibilidade, fila) = await LerFilaDoMotoboyAsync(connection, transaction, estabelecimentoId, motoboyId);
                    ExigirElegivel(elegibilidade);
                    // Motoboy ocupado: ainda nao respondeu a uma rota enviada antes (outra oferta).
                    if (fila.OutraOferta) throw MotoboyComOfertaPendente();
                }
                // O credito e do motoboy, nao do pedido: conferido no primeiro que conta, vale para o resto da rota.
                if (!creditoConferido && pedido.Origem is not ("simulador" or "teste"))
                {
                    if (await TurnoEntregaStore.SincronizarAsync(connection, transaction, estabelecimentoId, TimeProvider.System) is { } turno)
                        ExigirCreditoLivre(turno, fila.Canonico);
                    creditoConferido = true;
                }
                if (novos.Count == 0) plano = await MotoboyWorkService.LockAndReadPlan(connection, transaction, estabelecimentoId, motoboyId);
                if (plano != null) cotacoes[pedidoId] = JsonSerializer.Serialize(MotoboyWorkService.QuoteOrThrow(plano, pedido.DistanciaKm));

                novos.Add(pedido);
                // A partir daqui o pedido e deste motoboy: repetido na lista, cai na idempotencia.
                pedido.StatusPedido = (int)StatusPedido.AguardandoMotoboy;
                pedido.MotoboyResponsavel = motoboyId;
            }
            catch (DeliveryDomainException ex) when (dizerOPedido)
            {
                // Diz qual pedido barrou a rota; nada foi gravado (a transacao nao confirma).
                throw new DeliveryDomainException(ex.StatusCode, ex.Code, $"Pedido {pedidoId}: {ex.Message}");
            }
        }

        if (novos.Count > 0)
            await GravarOfertaAsync(connection, transaction, estabelecimentoId, actorUserId, motoboyId, offerId,
                novos.Select(p => p.Id).ToArray(), cotacoes, fila!.UltimaPosicao, versaoInicial, elegibilidade!.SessionId);

        var snapshot = await BuildSnapshotAsync(connection, transaction, estabelecimentoId, motoboyId, versaoInicial + novos.Count);
        await transaction.CommitAsync();
        return snapshot;
    }

    private static DeliveryDomainException PedidoNaoEncontrado() =>
        new(404, "PEDIDO_NOT_FOUND", "Pedido nao encontrado neste estabelecimento.");

    /// <summary>
    /// Confere se o pedido pode ir para este motoboy e, se estava esperando na fila de outro, tira de la.
    /// Falso = ja e dele: repetir a mesma atribuicao nao muda nada.
    /// </summary>
    private static async Task<bool> PrepararParaAtribuirAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid estabelecimentoId, int motoboyId, PedidoDaRota pedido, int? donoLido, bool doIfood)
    {
        var status = StatusPedidoExtensions.FromDbValue(pedido.StatusPedido) ?? StatusPedido.Pendente;
        if (doIfood)
        {
            if (!await HasIfoodRoutingAsync(connection, transaction))
                throw new DeliveryDomainException(409, "IFOOD_ORDER_MANAGED_EXTERNALLY", "Este pedido deve ser operado pelos comandos oficiais do iFood.");
            await EnsureIfoodRoutingAsync(connection, transaction, estabelecimentoId, pedido.Id, false);
            // A importação preserva Rascunho local; a elegibilidade remota já foi revalidada sob trava.
            if (status == StatusPedido.Rascunho) status = StatusPedido.Pendente;
        }

        if (status is StatusPedido.Atribuido or StatusPedido.EmRota or StatusPedido.AguardandoMotoboy && pedido.MotoboyResponsavel == motoboyId)
            return false;

        // Retirada e entregue na loja: nao vai para motoboy (a modalidade foi gravada por quem criou o pedido; nula = desconhecida e passa).
        if (pedido.Modalidade == PedidoModalidade.Retirada)
            throw new DeliveryDomainException(409, "PEDIDO_RETIRADA",
                "Pedido de retirada nao vai para motoboy: entregue ao cliente no balcao.");

        if (status is StatusPedido.Atribuido or StatusPedido.AguardandoMotoboy && pedido.MotoboyResponsavel is { } outro)
        {
            // Pedido esperando a vez na fila de outro motoboy: o atendente pode move-lo.
            // (Pedido em rota com outro motoboy usa transferencia, que trata a entrega atual.)
            if (donoLido != outro)
                throw new DeliveryDomainException(409, "QUEUE_CHANGED",
                    "A fila do pedido mudou durante a operacao. Recarregue e tente novamente.");

            await connection.ExecuteAsync(
                "UPDATE delivery_route_stops SET stop_status = 'removed', removed_at_utc = NOW(), updated_at_utc = NOW() " +
                "WHERE pedido_id = @PedidoId AND estabelecimento_id = @EstabelecimentoId AND stop_status = 'assigned';",
                new { PedidoId = pedido.Id, EstabelecimentoId = estabelecimentoId }, transaction);
            await CancelPendingTransfersForPedidoAsync(connection, transaction, estabelecimentoId, pedido.Id,
                "Pedido movido pelo atendente para outro motoboy.");
            await RenumberActiveStopsAsync(connection, transaction, estabelecimentoId, outro);
            var versao = await BumpRouteVersionAsync(connection, transaction, estabelecimentoId, outro);
            var sessao = await GetSessionIdAsync(connection, transaction, outro, estabelecimentoId);
            await EmitQueueEventAsync(connection, transaction, estabelecimentoId, outro, pedido.Id, "removed", versao, sessao);
            return true;
        }

        if (status != StatusPedido.Pendente)
            throw new DeliveryDomainException(409, "PEDIDO_NOT_ASSIGNABLE",
                "Pedido em rota com outro motoboy nao pode ser reatribuido diretamente; use transferir, concluir ou cancelar.");
        return true;
    }

    private static async Task<(EligibilityRow Elegibilidade, FilaDoMotoboy Fila)> LerFilaDoMotoboyAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, int motoboyId)
    {
        await using var leitura = await connection.QueryMultipleAsync(SqlElegibilidade + $@"
SELECT COALESCE(BOOL_OR(stop_status = 'assigned' AND offered_at_utc IS NOT NULL), FALSE) AS OutraOferta,
       COALESCE(MAX(position), 0) AS UltimaPosicao,
       COALESCE((SELECT COALESCE(canonical_motoboy_id, id) FROM motoboy WHERE id = @MotoboyId), @MotoboyId) AS Canonico
  FROM delivery_route_stops
 WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId AND stop_status IN {ActiveStatusesSql};",
            new { MotoboyId = motoboyId, EstabelecimentoId = estabelecimentoId }, transaction);
        return (await leitura.ReadSingleOrDefaultAsync<EligibilityRow>() ?? new EligibilityRow(), await leitura.ReadSingleAsync<FilaDoMotoboy>());
    }

    /// <summary>Paradas, ganhos, pedidos, versao da fila e eventos numa ida so. A versao sobe uma vez por pedido, como sempre.</summary>
    private static async Task GravarOfertaAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid estabelecimentoId, int actorUserId, int motoboyId, Guid offerId, int[] ids, Dictionary<int, string> cotacoes,
        int ultimaPosicao, long versaoInicial, Guid? sessionId)
    {
        const string parada = @"
INSERT INTO delivery_route_stops
    (estabelecimento_id, motoboy_id, pedido_id, position, stop_status, assigned_by_user_id,
     assigned_at_utc, offer_id, offered_at_utc, updated_at_utc)
SELECT @EstabelecimentoId, @MotoboyId, v.pedido_id, @UltimaPosicao + v.ordem::int, 'assigned', @ActorUserId, NOW(), @OfferId, NOW(), NOW()
  FROM unnest(@Ids::int[]) WITH ORDINALITY AS v(pedido_id, ordem) ORDER BY v.ordem";
        var paradas = cotacoes.Count == 0
            ? parada + ";"
            : $@"
WITH novas AS ({parada} RETURNING id, pedido_id)
INSERT INTO delivery_rider_quotes (stop_id, quote)
SELECT n.id, q.quote::jsonb FROM novas n JOIN unnest(@CotacaoPedidos::int[], @Cotacoes::text[]) AS q(pedido_id, quote) ON q.pedido_id = n.pedido_id;";
        var retorno = await HasRouteRulesSchemaAsync(connection, transaction) ? ", route_state = 'idle', returning_since_utc = NULL" : string.Empty;

        var grupos = new List<string> { DeliveryRealtimeEvents.EstablishmentGroup(estabelecimentoId) };
        if (sessionId.HasValue) grupos.Add(DeliveryRealtimeEvents.SessionGroup(sessionId.Value));
        var eventos = ids.SelectMany((pedidoId, i) =>
        {
            var versao = versaoInicial + i + 1;
            var payload = QueueEventPayload(estabelecimentoId, motoboyId, pedidoId, "offered", versao);
            return grupos.Select(grupo => (Id: Guid.NewGuid(), Grupo: grupo, Versao: versao, Payload: payload));
        }).ToList();

        await connection.ExecuteAsync(paradas + $@"
UPDATE delivery_motoboy_route SET version = version + @Quantos, updated_at_utc = NOW(){retorno}
 WHERE motoboy_id = @MotoboyId AND estabelecimento_id = @EstabelecimentoId;
UPDATE pedido SET status_pedido = @Aguardando, motoboy_responsavel = @MotoboyId, horario_saida = NULL WHERE id = ANY(@Ids);
INSERT INTO delivery_realtime_outbox (
    event_id, event_name, target_group, estabelecimento_id, motoboy_id,
    session_id, session_epoch, aggregate_version, payload, occurred_at_utc)
SELECT v.event_id, @EventName, v.target_group, @EstabelecimentoId, @MotoboyId, NULL, NULL, v.versao, v.payload::jsonb, NOW()
  FROM unnest(@EventoIds::uuid[], @EventoGrupos::text[], @EventoVersoes::bigint[], @EventoPayloads::text[]) AS v(event_id, target_group, versao, payload);",
            new
            {
                EstabelecimentoId = estabelecimentoId,
                MotoboyId = motoboyId,
                ActorUserId = actorUserId,
                OfferId = offerId,
                Ids = ids,
                Quantos = ids.Length,
                UltimaPosicao = ultimaPosicao,
                CotacaoPedidos = cotacoes.Keys.ToArray(),
                Cotacoes = cotacoes.Values.ToArray(),
                Aguardando = (int)StatusPedido.AguardandoMotoboy,
                EventName = DeliveryRealtimeEvents.DeliveryQueueUpdated,
                EventoIds = eventos.Select(e => e.Id).ToArray(),
                EventoGrupos = eventos.Select(e => e.Grupo).ToArray(),
                EventoVersoes = eventos.Select(e => e.Versao).ToArray(),
                EventoPayloads = eventos.Select(e => e.Payload).ToArray()
            }, transaction);
    }
}
