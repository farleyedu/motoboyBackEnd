using System.Text.Json;
using APIBack.DTOs.Gestao;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Repository;

/// <summary>Leituras do banco para a tela "App do motoboy" e gravação das anotações. Só leitura, exceto as duas tabelas app_motoboy_*.</summary>
public interface IAppMotoboyRepository
{
    Task<IReadOnlyDictionary<string, Anotacao>> LerManualAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EventoApp>> LerHistoricoAsync(CancellationToken ct = default);
    Task<IReadOnlyList<LinhaDeMotoboy>> LerMotoboysAsync(CancellationToken ct = default);
    Task<NumerosDaSaude> LerSaudeAsync(CancellationToken ct = default);
    Task GravarAsync(IReadOnlyList<MudancaManual> mudancas, int usuarioId, CancellationToken ct = default);
}

public sealed class AppMotoboyRepository(NpgsqlDataSource source) : IAppMotoboyRepository
{
    private const int DiasDaSaude = 7;
    private const int LimiteDoHistorico = 100;
    private const int LimiteDeTurnosCaidos = 10;

    private static DateTimeOffset Utc(DateTime t) => new(DateTime.SpecifyKind(t, DateTimeKind.Utc));
    private static DateTimeOffset? Utc(DateTime? t) => t is { } v ? Utc(v) : null;

    private sealed class LinhaManual { public string Chave { get; set; } = ""; public string Valor { get; set; } = ""; public DateTime Em { get; set; } public string? Quem { get; set; } }

    public async Task<IReadOnlyDictionary<string, Anotacao>> LerManualAsync(CancellationToken ct = default)
    {
        await using var cx = await source.OpenConnectionAsync(ct);
        var linhas = await cx.QueryAsync<LinhaManual>(new CommandDefinition(
            "SELECT chave, valor::text AS valor, atualizado_em AS em, quem FROM app_motoboy_manual", cancellationToken: ct));
        var saida = new Dictionary<string, Anotacao>(StringComparer.Ordinal);
        foreach (var l in linhas)
        {
            using var doc = JsonDocument.Parse(l.Valor);
            saida[l.Chave] = new Anotacao(doc.RootElement.Clone(), Utc(l.Em), l.Quem);
        }
        return saida;
    }

    private sealed class LinhaHistorico { public DateTime Data { get; set; } public string Titulo { get; set; } = ""; public string? Detalhe { get; set; } public string Tipo { get; set; } = ""; public string? Quem { get; set; } }

    public async Task<IReadOnlyList<EventoApp>> LerHistoricoAsync(CancellationToken ct = default)
    {
        await using var cx = await source.OpenConnectionAsync(ct);
        var linhas = await cx.QueryAsync<LinhaHistorico>(new CommandDefinition(
            "SELECT data, titulo, detalhe, tipo, quem FROM app_motoboy_historico ORDER BY data DESC, id DESC LIMIT @Limite",
            new { Limite = LimiteDoHistorico }, cancellationToken: ct));
        return linhas.Select(l => new EventoApp(Utc(l.Data), l.Titulo, l.Detalhe, l.Tipo, l.Quem)).ToList();
    }

    private sealed class LinhaMotoboy
    {
        public int Id { get; set; }
        public string Nome { get; set; } = "";
        public string? Avatar { get; set; }
        public string? Loja { get; set; }
        public bool TurnoAberto { get; set; }
        public bool Pausado { get; set; }
        public string? TipoDeAparelho { get; set; }
        public DateTime? UltimoContato { get; set; }
        public bool EmRota { get; set; }
        public DateTime? UltimoTurnoEm { get; set; }
    }

    // Motoboy de verdade: fora os simulados; um motoboy em várias lojas conta uma vez (canonical_motoboy_id).
    // Sessão de simulador não conta. Turno aberto = mesma regra do resto do servidor (sem fim, sem revogação, não vencido).
    private const string SessoesSql = """
mapa AS (
    SELECT m.id, COALESCE(m.canonical_motoboy_id, m.id) AS canon
      FROM motoboy m
     WHERE COALESCE(m.is_simulated, FALSE) = FALSE),
sess AS (
    SELECT mp.canon, s.session_id, s.id_estabelecimento, LOWER(COALESCE(s.device_type, '')) AS aparelho, s.paused_at_utc,
           (s.ended_at_utc IS NULL AND s.revoked_at IS NULL AND (s.expires_at_utc IS NULL OR s.expires_at_utc > NOW())) AS aberta,
           GREATEST(s.last_seen_at, s.last_heartbeat_at_utc, l.received_at_utc) AS contato,
           l.received_at_utc AS posicao,
           COALESCE(s.started_at_utc, s.created_at) AS inicio
      FROM motoboy_active_sessions s
      JOIN mapa mp ON mp.id = s.motoboy_id
      LEFT JOIN motoboy_location_current l ON l.session_id = s.session_id
     WHERE LOWER(COALESCE(s.origin, s.device_type, 'mobile')) <> 'simulator')
""";

    public async Task<IReadOnlyList<LinhaDeMotoboy>> LerMotoboysAsync(CancellationToken ct = default)
    {
        await using var cx = await source.OpenConnectionAsync(ct);
        var linhas = await cx.QueryAsync<LinhaMotoboy>(new CommandDefinition($"""
WITH {SessoesSql},
vinculo AS (
    SELECT mp.canon, me.estabelecimento_id, me.created_at_utc
      FROM motoboy_estabelecimento me
      JOIN mapa mp ON mp.id = me.motoboy_id
     WHERE me.ativo = TRUE)
SELECT c.id AS id, c.nome AS nome, c.avatar AS avatar,
       COALESCE(
         (SELECT e.nome_fantasia FROM sess s JOIN estabelecimentos e ON e.id = s.id_estabelecimento
           WHERE s.canon = c.id AND s.aberta ORDER BY s.contato DESC NULLS LAST LIMIT 1),
         (SELECT e.nome_fantasia FROM vinculo v JOIN estabelecimentos e ON e.id = v.estabelecimento_id
           WHERE v.canon = c.id ORDER BY v.created_at_utc LIMIT 1)) AS loja,
       EXISTS (SELECT 1 FROM sess s WHERE s.canon = c.id AND s.aberta) AS turnoaberto,
       EXISTS (SELECT 1 FROM sess s WHERE s.canon = c.id AND s.aberta AND s.paused_at_utc IS NOT NULL) AS pausado,
       (SELECT NULLIF(s.aparelho, '') FROM sess s WHERE s.canon = c.id
         ORDER BY s.aberta DESC, s.contato DESC NULLS LAST LIMIT 1) AS tipodeaparelho,
       (SELECT MAX(s.contato) FROM sess s WHERE s.canon = c.id) AS ultimocontato,
       EXISTS (SELECT 1 FROM delivery_route_stops rs JOIN mapa mp ON mp.id = rs.motoboy_id
                WHERE mp.canon = c.id AND rs.stop_status = 'en_route') AS emrota,
       (SELECT MAX(s.inicio) FROM sess s WHERE s.canon = c.id) AS ultimoturnoem
  FROM motoboy c
 WHERE c.id IN (SELECT canon FROM mapa)
   AND (EXISTS (SELECT 1 FROM vinculo v WHERE v.canon = c.id) OR EXISTS (SELECT 1 FROM sess s WHERE s.canon = c.id))
 ORDER BY c.nome, c.id
""", cancellationToken: ct));
        return linhas.Select(l => new LinhaDeMotoboy
        {
            Id = l.Id, Nome = l.Nome, Avatar = l.Avatar, Loja = l.Loja, TurnoAberto = l.TurnoAberto, Pausado = l.Pausado,
            TipoDeAparelho = l.TipoDeAparelho, UltimoContato = Utc(l.UltimoContato), EmRota = l.EmRota, UltimoTurnoEm = Utc(l.UltimoTurnoEm),
        }).ToList();
    }

    private sealed class LinhaContagens { public int Motoboys { get; set; } public int Turnos { get; set; } }
    private sealed class LinhaCaido
    {
        public DateTime Data { get; set; } public string Motoboy { get; set; } = ""; public string Loja { get; set; } = "";
        public string Motivo { get; set; } = ""; public int Pedidos { get; set; } public string? Plataforma { get; set; }
    }
    private sealed class LinhaNotificacoes { public int Enviadas { get; set; } public int Falharam { get; set; } }
    private sealed class LinhaAberto { public string? Aparelho { get; set; } public DateTime? Posicao { get; set; } }

    public async Task<NumerosDaSaude> LerSaudeAsync(CancellationToken ct = default)
    {
        await using var cx = await source.OpenConnectionAsync(ct);
        var p = new { Dias = DiasDaSaude, Limite = LimiteDeTurnosCaidos };

        var contagens = await cx.QuerySingleAsync<LinhaContagens>(new CommandDefinition($"""
WITH {SessoesSql}
SELECT COUNT(DISTINCT canon)::int AS motoboys, COUNT(*)::int AS turnos
  FROM sess
 WHERE inicio >= NOW() - make_interval(days => @Dias)
""", p, cancellationToken: ct));

        // Só turno que caiu deixando pedido na mão (incidente com pelo menos um item). Simulador fica de fora.
        var caidos = (await cx.QueryAsync<LinhaCaido>(new CommandDefinition("""
SELECT i.opened_at_utc AS data, m.nome AS motoboy, COALESCE(e.nome_fantasia, '') AS loja, i.end_reason AS motivo,
       (SELECT COUNT(*)::int FROM delivery_motoboy_disconnect_incident_items it WHERE it.incident_id = i.incident_id) AS pedidos,
       LOWER(i.client_platform) AS plataforma
  FROM delivery_motoboy_disconnect_incidents i
  JOIN motoboy m ON m.id = i.motoboy_id
  LEFT JOIN estabelecimentos e ON e.id = i.estabelecimento_id
 WHERE i.opened_at_utc >= NOW() - make_interval(days => @Dias)
   AND COALESCE(m.is_simulated, FALSE) = FALSE
   AND LOWER(COALESCE(i.client_platform, '')) <> 'simulator'
   AND EXISTS (SELECT 1 FROM delivery_motoboy_disconnect_incident_items it WHERE it.incident_id = i.incident_id)
 ORDER BY i.opened_at_utc DESC
""", p, cancellationToken: ct))).ToList();
        var totalCaidos = await cx.ExecuteScalarAsync<int>(new CommandDefinition("""
SELECT COUNT(*)::int
  FROM delivery_motoboy_disconnect_incidents i
  JOIN motoboy m ON m.id = i.motoboy_id
 WHERE i.opened_at_utc >= NOW() - make_interval(days => @Dias)
   AND COALESCE(m.is_simulated, FALSE) = FALSE
   AND LOWER(COALESCE(i.client_platform, '')) <> 'simulator'
   AND EXISTS (SELECT 1 FROM delivery_motoboy_disconnect_incident_items it WHERE it.incident_id = i.incident_id)
""", p, cancellationToken: ct));

        // Avisos: chat (delivery_chat_push_outbox) e oferta de corrida (delivery_offer_push_outbox) usam o mesmo envio.
        var notificacoes = await cx.QuerySingleAsync<LinhaNotificacoes>(new CommandDefinition("""
SELECT (COALESCE((SELECT COUNT(*) FROM delivery_chat_push_outbox WHERE state = 'sent' AND created_at_utc >= NOW() - make_interval(days => @Dias)), 0)
      + COALESCE((SELECT COUNT(*) FROM delivery_offer_push_outbox WHERE state IN ('sent', 'delivered') AND created_at_utc >= NOW() - make_interval(days => @Dias)), 0))::int AS enviadas,
       (COALESCE((SELECT COUNT(*) FROM delivery_chat_push_outbox WHERE state = 'failed' AND created_at_utc >= NOW() - make_interval(days => @Dias)), 0)
      + COALESCE((SELECT COUNT(*) FROM delivery_offer_push_outbox WHERE state = 'failed' AND created_at_utc >= NOW() - make_interval(days => @Dias)), 0))::int AS falharam
""", p, cancellationToken: ct));

        var abertos = (await cx.QueryAsync<LinhaAberto>(new CommandDefinition($"""
WITH {SessoesSql}
SELECT NULLIF(aparelho, '') AS aparelho, posicao FROM sess WHERE aberta
""", cancellationToken: ct))).ToList();

        return new NumerosDaSaude
        {
            Motoboys = contagens.Motoboys,
            Turnos = contagens.Turnos,
            CaidosComPedido = totalCaidos,
            UltimosCaidos = caidos.Take(LimiteDeTurnosCaidos).Select(c => new LinhaDeTurnoCaido
            {
                Data = Utc(c.Data), Motoboy = c.Motoboy, Loja = c.Loja, Motivo = c.Motivo, Pedidos = c.Pedidos,
                Plataforma = string.IsNullOrWhiteSpace(c.Plataforma) ? null : c.Plataforma,
            }).ToList(),
            Enviadas = notificacoes.Enviadas,
            Falharam = notificacoes.Falharam,
            TurnosAbertos = abertos.Select(a => new LinhaDeTurnoAberto { TipoDeAparelho = a.Aparelho, UltimaPosicao = Utc(a.Posicao) }).ToList(),
        };
    }

    public async Task GravarAsync(IReadOnlyList<MudancaManual> mudancas, int usuarioId, CancellationToken ct = default)
    {
        if (mudancas.Count == 0) return;
        await using var cx = await source.OpenConnectionAsync(ct);
        await using var tx = await cx.BeginTransactionAsync(ct);
        var quem = await cx.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT nome FROM usuario WHERE id = @usuarioId", new { usuarioId }, tx, cancellationToken: ct));
        foreach (var m in mudancas)
        {
            await cx.ExecuteAsync(new CommandDefinition("""
INSERT INTO app_motoboy_manual (chave, valor, atualizado_em, atualizado_por, quem)
VALUES (@Chave, CAST(@Valor AS jsonb), NOW(), @usuarioId, @quem)
ON CONFLICT (chave) DO UPDATE SET valor = EXCLUDED.valor, atualizado_em = NOW(), atualizado_por = EXCLUDED.atualizado_por, quem = EXCLUDED.quem
""", new { m.Chave, Valor = m.ValorJson, usuarioId, quem }, tx, cancellationToken: ct));
            await cx.ExecuteAsync(new CommandDefinition("""
INSERT INTO app_motoboy_historico (data, titulo, detalhe, tipo, quem, usuario_id)
VALUES (NOW(), @Titulo, @Detalhe, @Tipo, @quem, @usuarioId)
""", new { m.Titulo, m.Detalhe, m.Tipo, usuarioId, quem }, tx, cancellationToken: ct));
        }
        await tx.CommitAsync(ct);
    }
}
