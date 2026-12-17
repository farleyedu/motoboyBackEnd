using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Repository;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Turnos;

/// <summary>
/// Foto do turno que vale agora. <see cref="Turno"/> nulo = loja fechada há tempo bastante para a próxima abertura começar
/// um turno novo: o que sair até lá conta nele. Gastos e reservados são ids canônicos de motoboy e nunca se repetem.
/// </summary>
public sealed record SituacaoDoTurno(
    DateTimeOffset Agora, bool Aberta, DateTimeOffset? FechadaDesde, TurnoEntrega? Turno, int Total,
    IReadOnlySet<int> Gastos, IReadOnlySet<int> Reservados, PreviaDeAbertura Previa)
{
    public bool Esgotado => Gastos.Count >= Total;
    /// <summary>Quem já tem crédito (gasto ou reservado) pode receber; os outros precisam de um crédito livre.</summary>
    public bool PodeReceber(int motoboyId) =>
        Gastos.Contains(motoboyId) || Reservados.Contains(motoboyId) || Gastos.Count + Reservados.Count < Total;
}

/// <summary>
/// Turnos de entrega no banco. Toda leitura ou escrita passa por <see cref="SincronizarAsync"/>, que serializa a loja com
/// um lock consultivo até o fim da transação: quem chama deve pedi-lo depois das travas de linha que precisar, nunca antes.
/// As tabelas não têm chave estrangeira para estabelecimentos de propósito (a checagem travaria a linha da loja).
/// Sem a migração 20261212_01 nada é limitado.
/// </summary>
public static class TurnoEntregaStore
{
    private sealed class LojaRow
    {
        public string? Fuso { get; set; }
        public int Contratados { get; set; }
    }

    private sealed class EstadoRow
    {
        public DateTime AvaliadoEm { get; set; }
        public bool Aberta { get; set; }
        public DateTime? FechadaDesde { get; set; }
        public long? TurnoId { get; set; }
    }

    private sealed class TurnoRow
    {
        public long Id { get; set; }
        public DateTime IniciadoEm { get; set; }
        public string Dia { get; set; } = string.Empty;
        public int NumeroNoDia { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public static Task<bool> SchemaProntoAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, CancellationToken ct = default) =>
        SondaDeEsquema.TabelasAsync(connection, transaction, ct, "delivery_turno_entrega", "delivery_turno_estado", "delivery_turno_credito").AsTask();

    /// <summary>Traz os turnos da loja até agora, grava o que mudou e devolve a situação. Nulo = sem migração ou loja inexistente.</summary>
    public static async Task<SituacaoDoTurno?> SincronizarAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid estabelecimentoId, TimeProvider clock, CancellationToken ct = default)
    {
        if (!await SchemaProntoAsync(connection, transaction, ct)) return null;
        // Ordem fixa para não travar em círculo: primeiro a linha da loja (a mesma trava que uma chave estrangeira pediria
        // depois), só então o lock do turno.
        await connection.ExecuteAsync(new CommandDefinition(
            "SELECT 1 FROM estabelecimentos WHERE id = @Id FOR KEY SHARE; SELECT pg_advisory_xact_lock(hashtextextended(@Chave, 0));",
            new { Id = estabelecimentoId, Chave = "turno-entrega:" + estabelecimentoId }, transaction, cancellationToken: ct));
        // O relógio é lido depois da trava: quem esperou na fila nunca volta no tempo.
        var agora = clock.GetUtcNow().ToUniversalTime();

        // Tudo o que a conta precisa vem numa ida só (o banco fica longe do servidor). Feriados e turnos por dia são lidos com folga e
        // cortados aqui, porque o ponto de partida depende do estado salvo, que chega na mesma leitura.
        var comHorario = await SondaDeEsquema.TabelasAsync(connection, transaction, ct, "estabelecimento_horario", "estabelecimento_horario_especial");
        var limite = DateOnly.FromDateTime(agora.UtcDateTime - TurnoEntregaRegras.ReconstrucaoMaxima).AddDays(-4);
        LojaRow? loja;
        EstadoRow? salvo;
        TurnoRow? turnoSalvo;
        List<(string Dia, int Quantidade)> dias;
        List<(int Dia, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)> semanal = new();
        List<(string Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)> especiais = new();
        await using (var leitura = await connection.QueryMultipleAsync(new CommandDefinition(
            "SELECT to_jsonb(e)->>'timezone_iana' AS Fuso, " + MotoboyLimites.SqlContratados + @" AS Contratados FROM estabelecimentos e WHERE e.id = @Id;
SELECT avaliado_em AS AvaliadoEm, aberta AS Aberta, fechada_desde AS FechadaDesde, turno_id AS TurnoId
  FROM delivery_turno_estado WHERE estabelecimento_id = @Id;
SELECT t.id AS Id, t.iniciado_em AS IniciadoEm, t.dia_local::text AS Dia, t.numero_no_dia AS NumeroNoDia, t.motivo AS Motivo
  FROM delivery_turno_entrega t JOIN delivery_turno_estado s ON s.turno_id = t.id WHERE s.estabelecimento_id = @Id;
SELECT dia_local::text AS Dia, COUNT(*)::int AS Quantidade FROM delivery_turno_entrega
 WHERE estabelecimento_id = @Id AND dia_local >= @Limite::date GROUP BY dia_local;" + (comHorario ? @"
SELECT dia_semana::int, fechado, abre_as, fecha_as FROM estabelecimento_horario WHERE estabelecimento_id = @Id;
SELECT data::text, fechado, abre_as, fecha_as FROM estabelecimento_horario_especial
 WHERE estabelecimento_id = @Id AND data BETWEEN @Limite::date AND @Ate::date;" : string.Empty),
            new { Id = estabelecimentoId, Limite = Texto(limite), Ate = Texto(DateOnly.FromDateTime(agora.UtcDateTime).AddDays(3)) },
            transaction, cancellationToken: ct)))
        {
            loja = await leitura.ReadSingleOrDefaultAsync<LojaRow>();
            salvo = await leitura.ReadSingleOrDefaultAsync<EstadoRow>();
            turnoSalvo = await leitura.ReadSingleOrDefaultAsync<TurnoRow>();
            dias = (await leitura.ReadAsync<(string Dia, int Quantidade)>()).ToList();
            if (comHorario)
            {
                semanal = (await leitura.ReadAsync<(int Dia, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>()).ToList();
                especiais = (await leitura.ReadAsync<(string Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>()).ToList();
            }
        }
        if (loja == null) return null;
        var fuso = HorarioRegras.ResolverFuso(loja.Fuso);

        var desde = salvo == null ? agora - TurnoEntregaRegras.DuracaoMaximaAberta : Utc(salvo.AvaliadoEm);
        if (agora - desde > TurnoEntregaRegras.ReconstrucaoMaxima) desde = agora - TurnoEntregaRegras.ReconstrucaoMaxima;
        var semana = comHorario
            ? MontarHorario(semanal, especiais, DataLocal(desde, fuso).AddDays(-2), DataLocal(agora, fuso).AddDays(2))
            : null;
        var periodos = TurnoEntregaRegras.PeriodosAbertos(semana, fuso, desde, agora);

        var primeiroDia = TurnoEntregaRegras.DiaDoTurno(desde, fuso).AddDays(-1);
        var porDia = dias.Select(r => (Dia: Data(r.Dia), r.Quantidade)).Where(r => r.Dia >= primeiroDia).ToDictionary(r => r.Dia, r => r.Quantidade);

        EstadoDosTurnos estado;
        if (salvo == null)
        {
            // Primeira avaliação: se a loja abriu há menos de 24 h, o turno conta dessa abertura; senão, de agora.
            var atual = periodos.Where(i => i.Inicio <= agora && agora < i.Fim).Select(i => (DateTimeOffset?)i.Inicio).FirstOrDefault();
            var inicio = atual.HasValue && atual.Value > desde ? atual.Value : agora;
            estado = new EstadoDosTurnos(inicio, false, null, null, porDia);
        }
        else
        {
            estado = new EstadoDosTurnos(desde, salvo.Aberta, salvo.FechadaDesde.HasValue ? Utc(salvo.FechadaDesde.Value) : null,
                turnoSalvo == null ? null : ParaTurno(turnoSalvo), porDia);
        }

        var avanco = TurnoEntregaRegras.Avancar(estado, periodos, agora, fuso);
        var turno = avanco.Estado.Turno;
        long? primeiroNovo = null;
        foreach (var novo in avanco.Novos)
        {
            var id = await connection.ExecuteScalarAsync<long>(new CommandDefinition(@"
INSERT INTO delivery_turno_entrega (estabelecimento_id, iniciado_em, dia_local, numero_no_dia, motivo, total)
VALUES (@Id, @Inicio, @Dia::date, @Numero, @Motivo, @Total)
ON CONFLICT (estabelecimento_id, iniciado_em) DO UPDATE SET motivo = EXCLUDED.motivo
RETURNING id;",
                new { Id = estabelecimentoId, Inicio = novo.IniciadoEm, Dia = Texto(novo.Dia), Numero = novo.NumeroNoDia, novo.Motivo, Total = loja.Contratados },
                transaction, cancellationToken: ct));
            primeiroNovo ??= id;
            if (ReferenceEquals(novo, turno)) turno = novo with { Id = id };
        }

        // O que saiu com a loja fechada passa a contar no turno que a abertura começou (ou continuou).
        if (avanco.HouveAbertura && turno != null)
            await connection.ExecuteAsync(new CommandDefinition(@"
UPDATE delivery_turno_credito c SET turno_id = @Turno
 WHERE c.estabelecimento_id = @Id AND c.turno_id IS NULL
   AND NOT EXISTS (SELECT 1 FROM delivery_turno_credito o WHERE o.turno_id = @Turno AND o.motoboy_id = c.motoboy_id);
DELETE FROM delivery_turno_credito WHERE estabelecimento_id = @Id AND turno_id IS NULL;",
                new { Id = estabelecimentoId, Turno = primeiroNovo ?? turno.Id }, transaction, cancellationToken: ct));

        var final = avanco.Estado with { Turno = turno };
        var previa = TurnoEntregaRegras.Previa(final, agora, fuso);
        var vigente = final.Aberta || !previa.NovoTurno ? turno : null;
        var comParadas = await SondaDeEsquema.TabelaAsync(connection, transaction, "delivery_route_stops", ct);

        // Grava o estado e lê gastos e reservados na mesma ida.
        // O total nunca diminui no meio do turno: redução, extra vencido ou retirado valem no próximo.
        int? totalDoTurno;
        HashSet<int> gastos;
        var reservados = new HashSet<int>();
        await using (var leitura = await connection.QueryMultipleAsync(new CommandDefinition(@"
UPDATE delivery_turno_entrega SET total = GREATEST(total, @Total) WHERE id = @Turno RETURNING total;
INSERT INTO delivery_turno_estado (estabelecimento_id, turno_id, avaliado_em, aberta, fechada_desde)
VALUES (@Id, @Turno, @Avaliado, @Aberta, @Fechada)
ON CONFLICT (estabelecimento_id) DO UPDATE SET turno_id = EXCLUDED.turno_id, avaliado_em = EXCLUDED.avaliado_em,
       aberta = EXCLUDED.aberta, fechada_desde = EXCLUDED.fechada_desde;
" + (vigente == null
                ? "SELECT motoboy_id FROM delivery_turno_credito WHERE estabelecimento_id = @Id AND turno_id IS NULL;"
                : "SELECT motoboy_id FROM delivery_turno_credito WHERE turno_id = @Vigente;") + (comParadas ? SqlReservados : string.Empty),
            new
            {
                Id = estabelecimentoId, Turno = turno?.Id, Vigente = vigente?.Id, Total = loja.Contratados,
                Avaliado = avanco.Estado.AvaliadoEm, Aberta = avanco.Estado.Aberta, Fechada = avanco.Estado.FechadaDesde
            }, transaction, cancellationToken: ct)))
        {
            totalDoTurno = await leitura.ReadSingleOrDefaultAsync<int?>();
            gastos = (await leitura.ReadAsync<int>()).ToHashSet();
            if (comParadas) reservados = (await leitura.ReadAsync<int>()).ToHashSet();
        }
        var total = vigente == null ? loja.Contratados : totalDoTurno ?? loja.Contratados;
        reservados.ExceptWith(gastos);

        return new SituacaoDoTurno(agora, final.Aberta, final.FechadaDesde, vigente, total, gastos, reservados, previa);
    }

    /// <summary>
    /// Reservado = motoboy com pedido que ainda não saiu (sem coleta, ou oferta sem resposta). Pedido tirado dele antes
    /// de sair some daqui sozinho; o que já saiu foi gasto (ou pertence a um turno anterior). Simulador e teste não contam.
    /// </summary>
    private const string SqlReservados = @"
SELECT DISTINCT COALESCE(m.canonical_motoboy_id, m.id)
  FROM delivery_route_stops s
  JOIN motoboy m ON m.id = s.motoboy_id
  JOIN pedido p ON p.id = s.pedido_id
 WHERE s.estabelecimento_id = @Id AND s.stop_status IN ('assigned', 'en_route')
   AND (s.picked_up_at_utc IS NULL OR to_jsonb(s)->>'offered_at_utc' IS NOT NULL)
   AND COALESCE(to_jsonb(p)->>'origem', '') NOT IN ('simulador', 'teste');";

    /// <summary>Marca o crédito do motoboy como gasto no turno vigente (uma vez por motoboy).</summary>
    public static Task GravarGastoAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId,
        SituacaoDoTurno situacao, int motoboyId, int pedidoId, CancellationToken ct = default) =>
        connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO delivery_turno_credito (estabelecimento_id, turno_id, motoboy_id, pedido_id, gasto_em)
VALUES (@Id, @Turno, @Motoboy, @Pedido, @Agora)
ON CONFLICT DO NOTHING;",
            new { Id = estabelecimentoId, Turno = situacao.Turno?.Id, Motoboy = motoboyId, Pedido = pedidoId, situacao.Agora },
            transaction, cancellationToken: ct));

    public static Task<int> CanonicoAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, int motoboyId, CancellationToken ct = default) =>
        connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COALESCE((SELECT COALESCE(canonical_motoboy_id, id) FROM motoboy WHERE id = @MotoboyId), @MotoboyId);",
            new { MotoboyId = motoboyId }, transaction, cancellationToken: ct));

    private static HorarioSemana MontarHorario(List<(int Dia, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)> semanal,
        List<(string Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)> especiais, DateOnly de, DateOnly ate) => new()
    {
        TemSemanal = semanal.Count > 0,
        // No banco 0 = segunda; DayOfWeek 0 = domingo.
        Semanal = semanal.ToDictionary(r => (DayOfWeek)((r.Dia + 1) % 7), r => new HorarioDia(r.Fechado, r.Abre, r.Fecha)),
        Especiais = especiais.Select(r => (Dia: Data(r.Data), Horario: new HorarioDia(r.Fechado, r.Abre, r.Fecha)))
            .Where(r => r.Dia >= de && r.Dia <= ate).ToDictionary(r => r.Dia, r => r.Horario)
    };

    private static TurnoEntrega ParaTurno(TurnoRow row) => new(row.Id, Utc(row.IniciadoEm), Data(row.Dia), row.NumeroNoDia, row.Motivo);
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    private static DateOnly DataLocal(DateTimeOffset instante, TimeZoneInfo fuso) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, fuso).DateTime);
    private static string Texto(DateOnly data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly Data(string texto) => DateOnly.ParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
