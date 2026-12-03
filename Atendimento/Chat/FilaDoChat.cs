using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Integrations.Ifood.Orders;
using APIBack.Model.Enum;
using APIBack.Payments.Chat;
using APIBack.Repository;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Atendimento.Chat;

/// <summary>Espera e pedido de cada conversa, para a fila. A lista inteira sai em duas consultas (conversas e pedidos abertos), sem N+1.</summary>
public static class FilaDoChat
{
    private const string Quando = "COALESCE(m.data_criacao, m.data_envio)";

    /// <summary>Junte a uma consulta sobre <c>conversas c</c>; devolve <c>esp.AguardandoDesde</c>. É <see cref="EsperaRegras"/> em SQL.</summary>
    public const string JuntarEspera = $@"
  LEFT JOIN LATERAL (
      SELECT CASE
               WHEN hum.em IS NULL AND c.humano_desde IS NOT NULL AND c.humano_origem = 'transferida' THEN c.humano_desde
               ELSE (SELECT {Quando} FROM mensagens m
                      WHERE m.id_conversa = c.id AND m.direcao = 'entrada'
                        AND {Quando} >= COALESCE(date_trunc('second', hum.em), date_trunc('second', ant.em), '-infinity'::timestamptz)
                      ORDER BY {Quando} LIMIT 1)
             END AS AguardandoDesde
        FROM (SELECT (SELECT {Quando} FROM mensagens m
                       WHERE m.id_conversa = c.id AND m.direcao = 'saida' AND m.status IS DISTINCT FROM 'falhou'
                         AND {Quando} >= COALESCE(c.humano_desde, '-infinity'::timestamptz)
                         AND chat_autor(m.autor_tipo, 'saida', m.criada_por) = 'humano'
                       ORDER BY {Quando} DESC LIMIT 1) AS em) hum
        CROSS JOIN LATERAL (SELECT CASE WHEN hum.em IS NULL AND c.humano_desde IS NOT NULL AND c.humano_origem IS DISTINCT FROM 'transferida' THEN
                     (SELECT {Quando} FROM mensagens m
                       WHERE m.id_conversa = c.id AND m.direcao = 'saida' AND m.status IS DISTINCT FROM 'falhou' AND {Quando} < c.humano_desde
                       ORDER BY {Quando} DESC LIMIT 1) END AS em) ant
       WHERE chat_status_humano(c.status_atendimento, c.estado::text, c.id_agente_atribuido IS NOT NULL)
  ) esp ON TRUE";

    /// <summary>A última mensagem que saiu não chegou: <c>fal.TemFalha</c>.</summary>
    public const string JuntarFalha = $@"
  LEFT JOIN LATERAL (
      SELECT (m.status = 'falhou') AS TemFalha FROM mensagens m
       WHERE m.id_conversa = c.id AND m.direcao = 'saida'
       ORDER BY {Quando} DESC LIMIT 1
  ) fal ON TRUE";

    private sealed class PedidoRow
    {
        public int Id { get; set; }
        public int Status { get; set; }
        public Guid? ConversaId { get; set; }
        public Guid? ClienteId { get; set; }
        public string? Telefone { get; set; }
        public string? Origem { get; set; }
        public string? Modalidade { get; set; }
        public decimal? Total { get; set; }
        public string? StatusPagamento { get; set; }
        public int? MotoboyId { get; set; }
        public DateTimeOffset? ProntoEm { get; set; }
    }

    /// <summary>Pedidos abertos da loja, já com etapa, prontos para casar com as conversas em memória.</summary>
    public sealed class PedidosAbertos
    {
        private readonly ILookup<Guid, PedidoAtivoDto> _porConversa, _porCliente;
        private readonly ILookup<string, PedidoAtivoDto> _porTelefone;

        internal PedidosAbertos(IEnumerable<(PedidoAtivoDto Pedido, Guid? Conversa, Guid? Cliente, string? Telefone)> linhas)
        {
            var lista = linhas.ToList();
            _porConversa = lista.Where(l => l.Conversa.HasValue).ToLookup(l => l.Conversa!.Value, l => l.Pedido);
            _porCliente = lista.Where(l => l.Cliente.HasValue).ToLookup(l => l.Cliente!.Value, l => l.Pedido);
            // O telefone só vale para pedido sem cliente gravado (antigo): o resto já tem dono certo.
            _porTelefone = lista.Where(l => !l.Cliente.HasValue && l.Telefone != null).ToLookup(l => l.Telefone!, l => l.Pedido);
        }

        /// <summary>O mais urgente (na rua, pronto, preparo, recebido; em empate, o mais antigo) e quantos são.</summary>
        public (PedidoAtivoDto? Pedido, int Quantos) Da(Guid conversaId, Guid clienteId, string? telefone)
        {
            var chave = APIBack.Service.PhoneKey.From(telefone);
            var todos = _porConversa[conversaId].Concat(_porCliente[clienteId])
                .Concat(chave == null ? Enumerable.Empty<PedidoAtivoDto>() : _porTelefone[chave])
                .GroupBy(p => p.Id).Select(g => g.First())
                .OrderByDescending(p => p.Etapa).ThenBy(p => p.Id).ToList();
            return (todos.FirstOrDefault(), todos.Count);
        }
    }

    public static async Task<PedidosAbertos> AbertosAsync(NpgsqlConnection cx, Guid loja, Guid? conversa = null)
    {
        // to_jsonb: as colunas do núcleo de pedidos podem não existir num banco antigo, e a lista não pode cair por isso.
        var linhas = (await cx.QueryAsync<PedidoRow>($@"
SELECT p.id AS Id, COALESCE(p.status_pedido, 1) AS Status,
       (j.d->>'conversa_id')::uuid AS ConversaId, (j.d->>'cliente_id')::uuid AS ClienteId, p.telefone_cliente::text AS Telefone,
       j.d->>'origem' AS Origem, j.d->>'modalidade' AS Modalidade,
       CASE WHEN p.value::text ~ '^-?[0-9]+(\.[0-9]+)?$' THEN p.value::text::numeric END AS Total,
       p.status_pagamento::text AS StatusPagamento, p.motoboy_responsavel AS MotoboyId, (j.d->>'pronto_em')::timestamptz AS ProntoEm
  FROM pedido p CROSS JOIN LATERAL (SELECT to_jsonb(p) - 'items' AS d) j
 WHERE p.id_estabelecimento = @Loja AND COALESCE(p.status_pedido, 1) IN (1, 2, 5, 6, 8)
   AND (@Conversa::uuid IS NULL OR EXISTS (
        SELECT 1 FROM conversas c LEFT JOIN clientes cl ON cl.id = c.id_cliente
         WHERE c.id = @Conversa AND c.id_estabelecimento = @Loja
           AND (j.d->>'conversa_id' = c.id::text OR j.d->>'cliente_id' = c.id_cliente::text
                OR (j.d->>'cliente_id' IS NULL AND cl.telefone_e164 IS NOT NULL
                    AND RIGHT(regexp_replace(p.telefone_cliente::text, '[^0-9]', '', 'g'), 11) = RIGHT(regexp_replace(cl.telefone_e164, '[^0-9]', '', 'g'), 11)))));",
            new { Loja = loja, Conversa = conversa })).ToList();
        var ifood = linhas.Where(l => l.Origem == "ifood").Select(l => l.Id).ToArray();
        var identidades = ifood.Length == 0
            ? new Dictionary<int, APIBack.DTOs.Delivery.IfoodPedidoIdentityDto>()
            : await IfoodOrderReadModel.IdentitiesAsync(cx, loja, ifood);

        var abertos = new List<(PedidoAtivoDto, Guid?, Guid?, string?)>();
        foreach (var l in linhas)
        {
            var identidade = identidades.GetValueOrDefault(l.Id);
            var status = StatusPedidoExtensions.ToApiKey(l.Status);
            var etapa = EtapaDoPedido.Calcular(status, l.ProntoEm, identidade?.PreparationState, identidade?.RemoteStatus);
            if (etapa is null or EtapaDoPedido.Entregue) continue;
            abertos.Add((new PedidoAtivoDto
            {
                Id = l.Id, Etapa = etapa.Value, Status = status, Total = identidade?.OrderAmount ?? l.Total, MotoboyId = l.MotoboyId,
                Pago = identidade?.PendingAmount is { } falta ? falta <= 0 : CobrancaChatRegras.StatusPago(l.StatusPagamento),
                Modalidade = l.Modalidade, ProntoEm = l.ProntoEm,
            }, l.ConversaId, l.ClienteId, APIBack.Service.PhoneKey.From(l.Telefone)));
        }
        return new PedidosAbertos(abertos);
    }

    /// <summary>Conversas cujo pedido mudou depois de <paramref name="desde"/> (pelos eventos de tempo real do delivery).</summary>
    public static async Task<int[]> PedidosMudadosAsync(NpgsqlConnection cx, Guid loja, DateTime desde)
    {
        if (!await cx.ExecuteScalarAsync<bool>("SELECT to_regclass('delivery_realtime_outbox') IS NOT NULL")) return Array.Empty<int>();
        return (await cx.QueryAsync<int>(@"
SELECT DISTINCT (payload->>'pedidoId')::int FROM delivery_realtime_outbox
 WHERE estabelecimento_id = @Loja AND occurred_at_utc > @Desde AND payload->>'pedidoId' ~ '^[0-9]{1,9}$';", new { Loja = loja, Desde = desde })).ToArray();
    }
}

public interface IFilaDoChat
{
    Task<ResumoDaFila?> ResumoAsync(Guid conversa, Guid loja);
    /// <summary>Conversas ligadas ao pedido (pela conversa, pelo cliente ou pelo telefone), da mais recente para a mais antiga.</summary>
    Task<IReadOnlyList<Guid>> ConversasDoPedidoAsync(Guid loja, int pedidoId);
}

public sealed class FilaDoChatRepositorio(NpgsqlDataSource source, ILogger<FilaDoChatRepositorio> logger) : IFilaDoChat
{
    private sealed class Linha
    {
        public Guid Id { get; set; }
        public Guid IdCliente { get; set; }
        public string? Telefone { get; set; }
        public string? StatusAtendimento { get; set; }
        public string? Estado { get; set; }
        public int? IdAgenteAtribuido { get; set; }
        public int? AgenteUsuarioId { get; set; }
        public string? AgenteNome { get; set; }
        public DateTime? AguardandoDesde { get; set; }
        public DateTime? JanelaFim { get; set; }
        public DateTime? UltimaEntrada { get; set; }
    }

    public async Task<ResumoDaFila?> ResumoAsync(Guid conversa, Guid loja)
    {
        try
        {
            await using var cx = await source.OpenConnectionAsync();
            var pronto = await ChatSchema.ProntoAsync(cx);
            var linha = await cx.QuerySingleOrDefaultAsync<Linha>($@"
SELECT c.id AS Id, c.id_cliente AS IdCliente, cl.telefone_e164 AS Telefone, c.status_atendimento AS StatusAtendimento, c.estado::text AS Estado,
       c.id_agente_atribuido AS IdAgenteAtribuido, a.usuarioid AS AgenteUsuarioId, u.nome AS AgenteNome,
       c.janela_24h_fim AS JanelaFim, c.data_ultima_entrada AS UltimaEntrada,
       {(pronto ? "esp.AguardandoDesde" : "NULL::timestamptz")} AS AguardandoDesde
  FROM conversas c
  LEFT JOIN clientes cl ON cl.id = c.id_cliente
  LEFT JOIN agentes a ON a.id = c.id_agente_atribuido
  LEFT JOIN usuario u ON u.id = a.usuarioid{(pronto ? FilaDoChat.JuntarEspera : string.Empty)}
 WHERE c.id = @Conversa AND c.id_estabelecimento = @Loja;", new { Conversa = conversa, Loja = loja });
            if (linha == null) return null;
            var (pedido, quantos) = (await FilaDoChat.AbertosAsync(cx, loja, conversa)).Da(linha.Id, linha.IdCliente, linha.Telefone);
            return new ResumoDaFila
            {
                Id = linha.Id,
                Estado = Automation.Infra.SqlConversationRepository.StatusCanonico(linha.StatusAtendimento, linha.Estado, linha.IdAgenteAtribuido.HasValue),
                IdAgenteAtribuido = linha.IdAgenteAtribuido, AgenteUsuarioId = linha.AgenteUsuarioId, AgenteNome = linha.AgenteNome,
                AguardandoDesde = linha.AguardandoDesde, PedidoAtivo = pedido, PedidosAtivos = quantos,
                JanelaFim = linha.JanelaFim, UltimaEntrada = linha.UltimaEntrada,
            };
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            // Enfeite do evento de tempo real: sem ele a tela consulta a lista.
            logger.LogWarning(ex, "[chat.rt] ev=sem_resumo conversa={Conversa}", conversa);
            return null;
        }
    }

    public async Task<IReadOnlyList<Guid>> ConversasDoPedidoAsync(Guid loja, int pedidoId)
    {
        await using var cx = await source.OpenConnectionAsync();
        return (await cx.QueryAsync<Guid>(@"
SELECT c.id FROM pedido p CROSS JOIN LATERAL (SELECT to_jsonb(p) - 'items' AS d) j
  JOIN conversas c ON c.id_estabelecimento = p.id_estabelecimento
  LEFT JOIN clientes cl ON cl.id = c.id_cliente
 WHERE p.id = @Pedido AND p.id_estabelecimento = @Loja AND c.estado::text <> 'arquivada'
   AND (c.id::text = j.d->>'conversa_id' OR c.id_cliente::text = j.d->>'cliente_id'
        OR (j.d->>'cliente_id' IS NULL AND cl.telefone_e164 IS NOT NULL
            AND RIGHT(regexp_replace(p.telefone_cliente::text, '[^0-9]', '', 'g'), 11) = RIGHT(regexp_replace(cl.telefone_e164, '[^0-9]', '', 'g'), 11)))
 ORDER BY c.data_ultima_mensagem DESC NULLS LAST LIMIT 3;", new { Pedido = pedidoId, Loja = loja })).ToList();
    }
}
