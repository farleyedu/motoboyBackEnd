using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Saude;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Acompanhamento.Dias
{
    public sealed record DiasOperacaoDto(Guid LojaId, string Timezone, DateOnly De, DateOnly Ate, int ToleranciaMinutos, DateOnly? RegistroDesde,
        ResumoDiasDto Resumo, IReadOnlyList<DiaOperacaoDto> Dias);

    /// <summary>
    /// Le horario, aberturas, pedidos e falhas da loja e monta os dias com <see cref="DiaOperacaoRegras"/>. Usado pelo endpoint de dias
    /// e pelo fim do teste. Tabelas ausentes (migracao pendente) viram "sem dado": sem horario = folga, sem aberturas = estimado.
    /// </summary>
    public static class DiasOperacaoSql
    {
        private const string Numerico = @"'^-?[0-9]+(\.[0-9]+)?$'";

        public static async Task<DiasOperacaoDto> MontarAsync(NpgsqlConnection cx, Guid lojaId, DateOnly de, DateOnly ate, DateTimeOffset agora, CancellationToken ct)
        {
            if (ate < de) throw new SaudeException(422, "PERIODO_INVALIDO", "A data final vem antes da inicial.");
            if (ate.DayNumber - de.DayNumber + 1 > DiaOperacaoRegras.MaximoDias)
                throw new SaudeException(422, "PERIODO_INVALIDO", $"Escolha no máximo {DiaOperacaoRegras.MaximoDias} dias.");
            var fuso = await FusoAsync(cx, lojaId, ct) ?? throw new SaudeException(404, "LOJA_NAO_ENCONTRADA", "Loja não encontrada.");
            var agoraLocal = HorarioRegras.ParaHorarioLocal(agora.UtcDateTime, fuso);
            var hoje = DateOnly.FromDateTime(agoraLocal);
            if (ate > hoje) ate = hoje;
            if (de > ate) de = ate;

            var semana = await SemanaAsync(cx, lojaId, de, ate, ct);
            var (aberturas, registroDesde) = await AberturasAsync(cx, lojaId, de, ate, fuso, ct);
            var pedidos = await PedidosAsync(cx, lojaId, de, ate, ct);
            var falhas = await FalhasAsync(cx, lojaId, de, ate, fuso, ct);

            var dias = new List<DiaOperacaoDto>();
            for (var d = de; d <= ate; d = d.AddDays(1))
            {
                pedidos.TryGetValue(d, out var p);
                aberturas.TryGetValue(d, out var a);
                var estimado = registroDesde is not { } r || d < r;
                dias.Add(DiaOperacaoRegras.Avaliar(new EntradaDia(d, HorarioRegras.DiaEfetivo(semana, d), estimado ? null : a, p.Pedidos, p.Vendas, estimado),
                    falhas, agoraLocal));
            }
            return new DiasOperacaoDto(lojaId, fuso, de, ate, DiaOperacaoRegras.ToleranciaPadraoMinutos, registroDesde, DiaOperacaoRegras.Resumir(dias), dias);
        }

        private static Task<bool> ExisteAsync(NpgsqlConnection cx, string tabela, CancellationToken ct) =>
            cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT to_regclass(@T) IS NOT NULL;", new { T = tabela }, cancellationToken: ct));

        /// <summary>Fuso da loja; nulo = loja inexistente.</summary>
        private static async Task<string?> FusoAsync(NpgsqlConnection cx, Guid lojaId, CancellationToken ct)
        {
            try
            {
                // Sem linha = null; loja sem fuso = texto vazio.
                var tz = await cx.ExecuteScalarAsync<string?>(new CommandDefinition(
                    "SELECT COALESCE(timezone_iana, '') FROM estabelecimentos WHERE id = @Id;", new { Id = lojaId }, cancellationToken: ct));
                if (tz == null) return null;
                return string.IsNullOrWhiteSpace(tz) ? "America/Sao_Paulo" : tz.Trim();
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedColumn)
            {
                var existe = await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM estabelecimentos WHERE id = @Id);", new { Id = lojaId }, cancellationToken: ct));
                return existe ? "America/Sao_Paulo" : null;
            }
        }

        /// <summary>Grade semanal atual e as excecoes do periodo (a excecao guarda o historico por data).</summary>
        private static async Task<HorarioSemana?> SemanaAsync(NpgsqlConnection cx, Guid lojaId, DateOnly de, DateOnly ate, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, "estabelecimento_horario", ct) || !await ExisteAsync(cx, "estabelecimento_horario_especial", ct)) return null;
            var semanal = (await cx.QueryAsync<(int Dia, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>(new CommandDefinition(
                "SELECT dia_semana, fechado, abre_as, fecha_as FROM estabelecimento_horario WHERE estabelecimento_id = @Id;", new { Id = lojaId }, cancellationToken: ct))).ToList();
            var especiais = await cx.QueryAsync<(DateOnly Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>(new CommandDefinition(@"
SELECT data, fechado, abre_as, fecha_as FROM estabelecimento_horario_especial
 WHERE estabelecimento_id = @Id AND data BETWEEN @De AND @Ate;", new { Id = lojaId, De = de, Ate = ate }, cancellationToken: ct));
            return new HorarioSemana
            {
                TemSemanal = semanal.Count > 0,
                // Nosso indice 0 = segunda; DayOfWeek 0 = domingo.
                Semanal = semanal.ToDictionary(r => (DayOfWeek)((r.Dia + 1) % 7), r => new HorarioDia(r.Fechado, r.Abre, r.Fecha)),
                Especiais = especiais.ToDictionary(r => r.Data, r => new HorarioDia(r.Fechado, r.Abre, r.Fecha))
            };
        }

        /// <summary>Aberturas do periodo e o primeiro dia registrado (de qualquer loja): antes dele, os dias sao estimados.</summary>
        private static async Task<(Dictionary<DateOnly, AberturaDoDia>, DateOnly?)> AberturasAsync(NpgsqlConnection cx, Guid lojaId, DateOnly de, DateOnly ate,
            string fuso, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, "loja_abertura", ct)) return (new(), null);
            var desde = await cx.ExecuteScalarAsync<DateOnly?>(new CommandDefinition("SELECT MIN(data_local) FROM loja_abertura;", cancellationToken: ct));
            var linhas = await cx.QueryAsync<(DateOnly Dia, DateTime Em, TimeSpan? Previsto, string? Nome, string Origem)>(new CommandDefinition(@"
SELECT a.data_local, a.aberta_em, a.inicio_previsto, u.nome::text, a.origem
  FROM loja_abertura a LEFT JOIN usuario u ON u.id = a.usuario_id
 WHERE a.estabelecimento_id = @Id AND a.data_local BETWEEN @De AND @Ate;", new { Id = lojaId, De = de, Ate = ate }, cancellationToken: ct));
            var mapa = linhas.ToDictionary(l => l.Dia, l => new AberturaDoDia(
                HorarioRegras.ParaHorarioLocal(DateTime.SpecifyKind(l.Em, DateTimeKind.Utc), fuso), l.Previsto, l.Nome, l.Origem));
            return (mapa, desde);
        }

        /// <summary>Pedidos e vendas por dia (mesma conta da carteira: sem simulador nem cancelados).</summary>
        private static async Task<Dictionary<DateOnly, (int Pedidos, decimal Vendas)>> PedidosAsync(NpgsqlConnection cx, Guid lojaId, DateOnly de, DateOnly ate, CancellationToken ct)
        {
            var linhas = await cx.QueryAsync<(string Dia, int Pedidos, decimal Vendas)>(new CommandDefinition($@"
SELECT LEFT(p.data_pedido::text, 10) AS dia, COUNT(*)::int,
       COALESCE(SUM(CASE WHEN p.value::text ~ {Numerico} THEN p.value::text::NUMERIC END), 0)
  FROM pedido p
 WHERE p.id_estabelecimento = @Loja AND LEFT(p.data_pedido::text, 10) BETWEEN @De AND @Ate
   AND COALESCE(p.origem, '') <> 'simulador' AND COALESCE(p.status_pedido, 1) NOT IN (4, 6)
 GROUP BY 1;", new { Loja = lojaId, De = de.ToString("yyyy-MM-dd"), Ate = ate.ToString("yyyy-MM-dd") }, cancellationToken: ct));
            var mapa = new Dictionary<DateOnly, (int, decimal)>();
            foreach (var l in linhas)
                if (DateOnly.TryParse(l.Dia, out var d)) mapa[d] = (l.Pedidos, l.Vendas);
            return mapa;
        }

        /// <summary>Falhas da Zippy (executor "zippy") que tocaram o periodo, em hora local. Sem a tabela, nenhuma.</summary>
        private static async Task<IReadOnlyList<FalhaZippyLocal>> FalhasAsync(NpgsqlConnection cx, Guid lojaId, DateOnly de, DateOnly ate, string fuso, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, "acompanhamento_falha", ct)) return Array.Empty<FalhaZippyLocal>();
            // Margem de um dia nas pontas: o turno pode virar a meia-noite e o fuso desloca o dia.
            var linhas = await cx.QueryAsync<(DateTime Inicio, DateTime? Fim)>(new CommandDefinition(@"
SELECT inicio, fim FROM acompanhamento_falha
 WHERE loja_id = @Loja AND executor = 'zippy' AND inicio <= @Ate AND (fim IS NULL OR fim >= @De);",
                new { Loja = lojaId, De = DateTime.SpecifyKind(de.AddDays(-1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc),
                    Ate = DateTime.SpecifyKind(ate.AddDays(2).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) }, cancellationToken: ct));
            DateTime L(DateTime d) => HorarioRegras.ParaHorarioLocal(DateTime.SpecifyKind(d, DateTimeKind.Utc), fuso);
            return linhas.Select(l => new FalhaZippyLocal(L(l.Inicio), l.Fim is { } f ? L(f) : null)).ToList();
        }
    }
}
