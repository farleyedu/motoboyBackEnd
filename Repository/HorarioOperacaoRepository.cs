using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Dias;
using APIBack.DTOs.Delivery;
using APIBack.DTOs.Configuracoes;
using APIBack.Repository.Interface;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Repository
{
    public sealed class HorarioOperacaoRepository : IHorarioOperacaoRepository
    {
        private readonly NpgsqlDataSource _dataSource;
        private readonly TimeProvider _clock;

        public HorarioOperacaoRepository(NpgsqlDataSource dataSource, TimeProvider? clock = null)
        {
            _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
            _clock = clock ?? TimeProvider.System;
        }

        private static async Task<bool> TabelasExistemAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction = null, CancellationToken cancellationToken = default) =>
            await SondaDeEsquema.TabelasAsync(connection, transaction, cancellationToken, "estabelecimento_horario", "estabelecimento_horario_especial");

        /// <summary>Fuso da loja (estabelecimentos.timezone_iana). Coluna ausente ou vazia: o alternativo, ou America/Sao_Paulo.</summary>
        private static async Task<string> LerFusoAsync(NpgsqlConnection connection, Guid id, string? alternativo,
            NpgsqlTransaction? transaction = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var tz = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                    "SELECT timezone_iana FROM estabelecimentos WHERE id = @Id;", new { Id = id }, transaction, cancellationToken: cancellationToken));
                if (!string.IsNullOrWhiteSpace(tz)) return tz.Trim();
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedColumn && transaction == null)
            {
                // Ambiente anterior ao fuso por loja: vale o alternativo.
            }
            return string.IsNullOrWhiteSpace(alternativo) ? "America/Sao_Paulo" : alternativo.Trim();
        }

        /// <summary>Grade semanal e excecoes (de ontem ate daqui a 8 dias) no modelo da regra unica.</summary>
        private static Task<HorarioSemana> LerSemanaAsync(NpgsqlConnection connection, Guid id, DateOnly hoje,
            NpgsqlTransaction? transaction = null, CancellationToken cancellationToken = default) =>
            LerSemanaAsync(connection, id, hoje.AddDays(-1), hoje.AddDays(8), transaction, cancellationToken);

        /// <summary>Grade semanal e as excecoes entre <paramref name="de"/> e <paramref name="ate"/> (inclusive).</summary>
        private static async Task<HorarioSemana> LerSemanaAsync(NpgsqlConnection connection, Guid id, DateOnly de, DateOnly ate,
            NpgsqlTransaction? transaction = null, CancellationToken cancellationToken = default)
        {
            await using var leitura = await connection.QueryMultipleAsync(new CommandDefinition(SqlSemana,
                new { Id = id, De = de, Ate = ate }, transaction, cancellationToken: cancellationToken));
            return await MontarSemanaAsync(leitura);
        }

        private const string SqlSemana = @"
SELECT dia_semana, fechado, abre_as, fecha_as FROM estabelecimento_horario WHERE estabelecimento_id = @Id;
SELECT data, fechado, abre_as, fecha_as FROM estabelecimento_horario_especial
 WHERE estabelecimento_id = @Id AND data BETWEEN @De AND @Ate;";

        /// <summary>As duas leituras de <see cref="SqlSemana"/>. Fora de <paramref name="de"/> a <paramref name="ate"/>, a excecao nao entra.</summary>
        private static async Task<HorarioSemana> MontarSemanaAsync(SqlMapper.GridReader leitura, DateOnly? de = null, DateOnly? ate = null)
        {
            var linhas = (await leitura.ReadAsync<(int Dia, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>()).ToList();
            var especiais = (await leitura.ReadAsync<(DateOnly Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>())
                .Where(r => (de is null || r.Data >= de) && (ate is null || r.Data <= ate));
            return new HorarioSemana
            {
                TemSemanal = linhas.Count > 0,
                // Nosso indice 0 = segunda; DayOfWeek 0 = domingo.
                Semanal = linhas.ToDictionary(r => (DayOfWeek)((r.Dia + 1) % 7), r => new HorarioDia(r.Fechado, r.Abre, r.Fecha)),
                Especiais = especiais.ToDictionary(r => r.Data, r => new HorarioDia(r.Fechado, r.Abre, r.Fecha))
            };
        }

        public async Task<bool> EstaAbertoAgoraAsync(Guid estabelecimentoId, DateTimeOffset agoraUtc, string? timezoneIana = null) =>
            (await AvaliarAberturaAsync(estabelecimentoId, agoraUtc, timezoneIana)).Dentro;

        public async Task<AberturaLoja> AvaliarAberturaAsync(Guid estabelecimentoId, DateTimeOffset agoraUtc, string? timezoneIana = null)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            // Sem as tabelas de horario nao ha horario cadastrado: fechada (nunca "aberta por padrao").
            if (!await TabelasExistemAsync(connection) || !await SondaDeEsquema.ColunaAsync(connection, null, "estabelecimentos", "timezone_iana"))
            {
                var semGrade = await LerFusoAsync(connection, estabelecimentoId, timezoneIana);
                if (!await TabelasExistemAsync(connection)) return new AberturaLoja(false, HorarioRegras.SemHorario, null, semGrade);
                var localLegado = HorarioRegras.ParaHorarioLocal(agoraUtc.UtcDateTime, semGrade);
                return Abertura(await LerSemanaAsync(connection, estabelecimentoId, DateOnly.FromDateTime(localLegado)), localLegado, semGrade);
            }
            // Fuso e grade numa ida so: as excecoes vem com um dia de folga e o recorte e feito com o fuso ja conhecido.
            var utc = DateOnly.FromDateTime(agoraUtc.UtcDateTime);
            await using var leitura = await connection.QueryMultipleAsync("SELECT timezone_iana FROM estabelecimentos WHERE id = @Id;" + SqlSemana,
                new { Id = estabelecimentoId, De = utc.AddDays(-2), Ate = utc.AddDays(9) });
            var fuso = Fuso(await leitura.ReadFirstOrDefaultAsync<string?>(), timezoneIana);
            var local = HorarioRegras.ParaHorarioLocal(agoraUtc.UtcDateTime, fuso);
            var hoje = DateOnly.FromDateTime(local);
            return Abertura(await MontarSemanaAsync(leitura, hoje.AddDays(-1), hoje.AddDays(8)), local, fuso);
        }

        private static string Fuso(string? gravado, string? alternativo) =>
            !string.IsNullOrWhiteSpace(gravado) ? gravado.Trim() : string.IsNullOrWhiteSpace(alternativo) ? "America/Sao_Paulo" : alternativo.Trim();

        private static AberturaLoja Abertura(HorarioSemana semana, DateTime local, string fuso)
        {
            var abertura = HorarioRegras.Avaliar(semana, local);
            return new AberturaLoja(abertura.Dentro, abertura.Motivo, abertura.ProximaAberturaTexto, fuso);
        }

        public async Task<StoreOperationDto> ObterEstadoAsync(Guid estabelecimentoId, CancellationToken cancellationToken = default)
        {
            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            return await LerEstadoAsync(connection, estabelecimentoId, null, cancellationToken);
        }

        public async Task<HorarioSemana?> ObterSemanaAsync(Guid estabelecimentoId, DateOnly de, DateOnly ate)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            return await TabelasExistemAsync(connection) ? await LerSemanaAsync(connection, estabelecimentoId, de, ate) : null;
        }

        private Task<StoreOperationDto> LerEstadoAsync(NpgsqlConnection connection, Guid id, NpgsqlTransaction? transaction, CancellationToken cancellationToken) =>
            LerEstadoAsync(connection, id, _clock.GetUtcNow(), transaction, cancellationToken);

        /// <summary>
        /// Estado oficial da loja num instante. Estatico para os modulos que ja tem a conexao (Mesas, Caixa) usarem a MESMA regra
        /// de "loja aberta" e o mesmo expediente efetivo, sem repetir consulta nem criar outra regra.
        /// </summary>
        public static async Task<StoreOperationDto> LerEstadoAsync(NpgsqlConnection connection, Guid id, DateTimeOffset now, NpgsqlTransaction? transaction,
            CancellationToken cancellationToken)
        {
            var (aceita, fuso, semana, virada, personalizada, prorrogadoAte) = await LerBaseDoEstadoAsync(connection, id, now, transaction, cancellationToken);
            var local = HorarioRegras.ParaHorarioLocal(now.UtcDateTime, fuso);
            var state = new StoreOperationDto
            {
                EstabelecimentoId = id, AceitaPedidos = aceita, AgoraUtc = now, Timezone = fuso,
                DataLocal = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), HoraLocal = local.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
            };
            var (exibido, dataExibida) = DiaExibido(semana, local);
            state.Origem = exibido == null ? "sem_horario" : semana!.Especiais.ContainsKey(dataExibida) ? "especial" : "semanal";
            state.AbreAs = exibido?.Abre?.ToString(@"hh\:mm");
            state.FechaAs = exibido?.Fecha?.ToString(@"hh\:mm");

            var abertura = HorarioRegras.Avaliar(semana, local);
            state.DentroDoHorario = abertura.Dentro;
            state.AbertoAgora = state.AceitaPedidos && state.DentroDoHorario;
            state.ProximaAbertura = abertura.ProximaAberturaTexto;
            state.PodeFechar = state.AbertoAgora;
            // Fechada: diz por que e como resolver (o servico de operacao refina "podeAbrir" com a situacao comercial e a prontidao).
            state.MotivoFechada = state.AbertoAgora ? null : !abertura.Dentro ? abertura.Motivo : HorarioRegras.Pausada;
            state.PodeAbrir = !state.AbertoAgora;
            if (state.MotivoFechada != null)
            {
                var erro = ErrosOperacionais.Obter(state.MotivoFechada switch
                {
                    HorarioRegras.SemHorario => ErrosOperacionais.LojaSemHorario,
                    HorarioRegras.ForaHorario => ErrosOperacionais.LojaForaHorario,
                    _ => ErrosOperacionais.StoreNotAccepting
                });
                state.ComoResolver = erro.ComoResolver;
                state.Correcao = erro.Correcao;
            }
            state.Expediente = MontarExpediente(semana, local, fuso, virada, personalizada, prorrogadoAte, state.Origem);
            return state;
        }

        /// <summary>
        /// Tudo o que o estado precisa do banco. Com as migracoes aplicadas (o normal), uma ida so; faltando alguma tabela, le parte por parte.
        /// </summary>
        private static async Task<(bool Aceita, string Fuso, HorarioSemana? Semana, TimeSpan Virada, bool Personalizada, DateTime? ProrrogadoAte)> LerBaseDoEstadoAsync(
            NpgsqlConnection connection, Guid id, DateTimeOffset now, NpgsqlTransaction? transaction, CancellationToken cancellationToken)
        {
            static DeliveryDomainException SemLoja() => new(404, "ESTABELECIMENTO_NOT_FOUND", "Estabelecimento não encontrado.");
            if (await SondaDeEsquema.TabelasAsync(connection, transaction, cancellationToken, "estabelecimento_horario", "estabelecimento_horario_especial",
                    "gestao_caixa_config", "gestao_caixa_prorrogacoes")
                && await SondaDeEsquema.ColunaAsync(connection, transaction, "estabelecimentos", "timezone_iana", cancellationToken))
            {
                var utc = DateOnly.FromDateTime(now.UtcDateTime);
                await using var r = await connection.QueryMultipleAsync(new CommandDefinition(
                    "SELECT COALESCE(aceita_pedidos, TRUE), timezone_iana FROM estabelecimentos WHERE id = @Id;" + SqlSemana + SqlVirada + SqlProrrogacao,
                    new { Id = id, De = utc.AddDays(-2), Ate = utc.AddDays(9), Agora = now.UtcDateTime }, transaction, cancellationToken: cancellationToken));
                var loja = (await r.ReadAsync<(bool Aceita, string? Fuso)>()).ToList();
                if (loja.Count == 0) throw SemLoja();
                var tz = Fuso(loja[0].Fuso, null);
                var hoje = DateOnly.FromDateTime(HorarioRegras.ParaHorarioLocal(now.UtcDateTime, tz));
                var grade = await MontarSemanaAsync(r, hoje.AddDays(-1), hoje.AddDays(8));
                var gravada = await r.ReadFirstOrDefaultAsync<TimeSpan?>() ?? ViradaOperacional.Padrao;
                var ate = await r.ReadFirstOrDefaultAsync<DateTime?>();
                return (loja[0].Aceita, tz, grade, gravada, !ViradaOperacional.EhOpcao(gravada), ParaLocal(ate, tz));
            }
            var aceita = await connection.QuerySingleOrDefaultAsync<bool?>(new CommandDefinition(
                "SELECT COALESCE(aceita_pedidos, TRUE) FROM estabelecimentos WHERE id = @Id;", new { Id = id }, transaction, cancellationToken: cancellationToken));
            if (!aceita.HasValue) throw SemLoja();
            var fuso = await LerFusoAsync(connection, id, null, transaction, cancellationToken);
            HorarioSemana? semana = null;
            if (await TabelasExistemAsync(connection, transaction, cancellationToken))
                semana = await LerSemanaAsync(connection, id, DateOnly.FromDateTime(HorarioRegras.ParaHorarioLocal(now.UtcDateTime, fuso)), transaction, cancellationToken);
            var (virada, personalizada) = await LerViradaAsync(connection, id, transaction, cancellationToken);
            return (aceita.Value, fuso, semana, virada, personalizada, await LerProrrogacaoAsync(connection, id, now, fuso, transaction, cancellationToken));
        }

        private const string SqlVirada = "\nSELECT virada_do_dia FROM gestao_caixa_config WHERE estabelecimento_id = @Id;";
        private const string SqlProrrogacao = @"
SELECT max(ate) FROM gestao_caixa_prorrogacoes
 WHERE estabelecimento_id = @Id AND revogada_em IS NULL AND ate > @Agora
   AND EXISTS (SELECT 1 FROM gestao_caixa_dias d WHERE d.estabelecimento_id = gestao_caixa_prorrogacoes.estabelecimento_id
                  AND d.dia = gestao_caixa_prorrogacoes.dia AND d.fechado_em IS NULL);";

        private static DateTime? ParaLocal(DateTime? utc, string fuso) =>
            utc is { } valor ? HorarioRegras.ParaHorarioLocal(DateTime.SpecifyKind(valor, DateTimeKind.Utc), fuso) : null;

        /// <summary>O dia cujo horario vale agora: o de ontem enquanto ele atravessa a meia-noite, senao o de hoje.</summary>
        private static (HorarioDia? Dia, DateOnly Data) DiaExibido(HorarioSemana? semana, DateTime local)
        {
            var data = DateOnly.FromDateTime(local);
            var ontem = HorarioRegras.DiaEfetivo(semana, data.AddDays(-1));
            return ontem is { Aberto: true } && ontem.Fecha < ontem.Abre && local.TimeOfDay < ontem.Fecha
                ? (ontem, data.AddDays(-1))
                : (HorarioRegras.DiaEfetivo(semana, data), data);
        }

        /// <summary>
        /// Aberta ou fechada de varias lojas numa leitura so (lista da Gestao), com a mesma regra de <see cref="LerEstadoAsync(NpgsqlConnection, Guid, DateTimeOffset, NpgsqlTransaction?, CancellationToken)"/>.
        /// </summary>
        public static async Task<IReadOnlyDictionary<Guid, FuncionamentoDto>> FuncionamentoDasLojasAsync(NpgsqlConnection connection, Guid[] ids,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            // to_jsonb: ambiente anterior as colunas de fuso ou de "aceita pedidos" cai no padrao em vez de quebrar a lista.
            var lojas = (await connection.QueryAsync<(Guid Id, bool Aceita, string? Fuso)>(new CommandDefinition(@"
SELECT e.id, COALESCE((to_jsonb(e)->>'aceita_pedidos')::boolean, TRUE), to_jsonb(e)->>'timezone_iana'
  FROM estabelecimentos e WHERE e.id = ANY(@Ids);", new { Ids = ids }, cancellationToken: cancellationToken))).ToList();
            var semanal = new List<(Guid Loja, int Dia, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>();
            var especiais = new List<(Guid Loja, DateOnly Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha)>();
            if (await TabelasExistemAsync(connection, null, cancellationToken))
            {
                semanal.AddRange(await connection.QueryAsync<(Guid, int, bool, TimeSpan?, TimeSpan?)>(new CommandDefinition(
                    "SELECT estabelecimento_id, dia_semana, fechado, abre_as, fecha_as FROM estabelecimento_horario WHERE estabelecimento_id = ANY(@Ids);",
                    new { Ids = ids }, cancellationToken: cancellationToken)));
                var hoje = DateOnly.FromDateTime(now.UtcDateTime);
                // Folga de um dia para cada lado por causa do fuso de cada loja.
                especiais.AddRange(await connection.QueryAsync<(Guid, DateOnly, bool, TimeSpan?, TimeSpan?)>(new CommandDefinition(
                    @"SELECT estabelecimento_id, data, fechado, abre_as, fecha_as FROM estabelecimento_horario_especial
 WHERE estabelecimento_id = ANY(@Ids) AND data BETWEEN @De AND @Ate;",
                    new { Ids = ids, De = hoje.AddDays(-2), Ate = hoje.AddDays(9) }, cancellationToken: cancellationToken)));
            }
            var porSemana = semanal.ToLookup(r => r.Loja);
            var porData = especiais.ToLookup(r => r.Loja);
            return lojas.ToDictionary(l => l.Id, l =>
            {
                var semana = new HorarioSemana
                {
                    TemSemanal = porSemana[l.Id].Any(),
                    // Nosso indice 0 = segunda; DayOfWeek 0 = domingo.
                    Semanal = porSemana[l.Id].ToDictionary(r => (DayOfWeek)((r.Dia + 1) % 7), r => new HorarioDia(r.Fechado, r.Abre, r.Fecha)),
                    Especiais = porData[l.Id].ToDictionary(r => r.Data, r => new HorarioDia(r.Fechado, r.Abre, r.Fecha))
                };
                var local = HorarioRegras.ParaHorarioLocal(now.UtcDateTime, string.IsNullOrWhiteSpace(l.Fuso) ? "America/Sao_Paulo" : l.Fuso.Trim());
                var abertura = HorarioRegras.Avaliar(semana, local);
                var aberta = l.Aceita && abertura.Dentro;
                return new FuncionamentoDto(aberta, aberta ? DiaExibido(semana, local).Dia?.Fecha?.ToString(@"hh\:mm") : null,
                    aberta ? null : !abertura.Dentro ? abertura.Motivo : HorarioRegras.Pausada, aberta ? null : abertura.ProximaAberturaTexto);
            });
        }

        /// <summary>Virada do dia operacional (gestao_caixa_config.virada_do_dia). Sem a tabela ou sem linha: o padrao de 05:00.</summary>
        private static async Task<(TimeSpan Virada, bool Personalizada)> LerViradaAsync(NpgsqlConnection connection, Guid id,
            NpgsqlTransaction? transaction, CancellationToken cancellationToken)
        {
            if (!await SondaDeEsquema.TabelaAsync(connection, transaction, "gestao_caixa_config", cancellationToken))
                return (ViradaOperacional.Padrao, false);
            var gravada = await connection.QuerySingleOrDefaultAsync<TimeSpan?>(new CommandDefinition(
                SqlVirada, new { Id = id }, transaction, cancellationToken: cancellationToken));
            var virada = gravada ?? ViradaOperacional.Padrao;
            return (virada, !ViradaOperacional.EhOpcao(virada));
        }

        /// <summary>Prorrogacao do Caixa ainda valendo (a mais longa), em hora local da loja. Sem a tabela: nenhuma.</summary>
        private static async Task<DateTime?> LerProrrogacaoAsync(NpgsqlConnection connection, Guid id, DateTimeOffset now, string fuso,
            NpgsqlTransaction? transaction, CancellationToken cancellationToken)
        {
            if (!await SondaDeEsquema.TabelaAsync(connection, transaction, "gestao_caixa_prorrogacoes", cancellationToken))
                return null;
            return ParaLocal(await connection.ExecuteScalarAsync<DateTime?>(new CommandDefinition(SqlProrrogacao,
                new { Id = id, Agora = now.UtcDateTime }, transaction, cancellationToken: cancellationToken)), fuso);
        }

        private static ExpedienteEfetivoDto MontarExpediente(HorarioSemana? semana, DateTime local, string fuso, TimeSpan virada, bool personalizada,
            DateTime? prorrogadoAteLocal, string origem)
        {
            static string Dia(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            static string Hora(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
            var calculado = ExpedienteRegras.Calcular(semana, local, virada);
            var proximaVirada = local.Date + virada;
            if (proximaVirada <= local) proximaVirada = proximaVirada.AddDays(1);
            var dto = new ExpedienteEfetivoDto
            {
                Timezone = fuso, DiaOperacional = Dia(calculado.DiaOperacional), Virada = ViradaOperacional.Texto(virada),
                ViradaPersonalizada = personalizada, EmAndamento = calculado.Atual != null, Origem = origem,
                ProximoInicioLocal = calculado.Proximo is { } p ? Hora(p.InicioLocal) : null, ProximaViradaLocal = Hora(proximaVirada),
                ProrrogadoAteLocal = prorrogadoAteLocal is { } pr && pr > local ? Hora(pr) : null
            };
            if (calculado.Atual is { } atual)
            {
                dto.Dia = Dia(atual.Data);
                dto.InicioLocal = Hora(atual.InicioLocal);
                dto.FimPrevistoLocal = Hora(atual.FimLocal);
                dto.FimEfetivoLocal = Hora(ExpedienteRegras.FimEfetivo(atual, dto.ProrrogadoAteLocal is null ? null : prorrogadoAteLocal));
            }
            return dto;
        }

        public static bool HorarioAbertoEm(TimeSpan? abreHoje, TimeSpan? fechaHoje, bool fechadoHoje,
            TimeSpan? abreOntem, TimeSpan? fechaOntem, bool fechadoOntem, TimeSpan hora) =>
            HorarioRegras.AbertoEm(new HorarioDia(fechadoHoje, abreHoje, fechaHoje), new HorarioDia(fechadoOntem, abreOntem, fechaOntem), hora);

        public async Task<StoreOperationDto> AbrirHojeAsync(Guid estabelecimentoId, int actorUserId, OpenStoreTodayRequest request, CancellationToken cancellationToken = default)
        {
            if (request.EstabelecimentoId != estabelecimentoId)
                throw new DeliveryDomainException(409, "ESTABLISHMENT_CHANGED", "A loja selecionada mudou. Reabra o modal e tente novamente.");
            await AvaliarTurnoAsync(estabelecimentoId, cancellationToken);
            var estado = await AbrirAsync(estabelecimentoId, actorUserId, request, cancellationToken);
            await AvaliarTurnoAsync(estabelecimentoId, cancellationToken);
            return estado;
        }

        /// <summary>
        /// Turno de entrega: avaliado antes de mudar o horário (o passado fica como estava) e depois (abrir ou fechar vale
        /// na hora). Nunca impede a loja de abrir ou fechar; o serviço periódico repete a avaliação.
        /// </summary>
        private async Task AvaliarTurnoAsync(Guid estabelecimentoId, CancellationToken cancellationToken = default)
        {
            try
            {
                await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await APIBack.Turnos.TurnoEntregaStore.SincronizarAsync(connection, transaction, estabelecimentoId, _clock, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (NpgsqlException)
            {
                // O horário vale mais que o turno: a próxima consulta reconstrói a partir da última avaliação.
            }
        }

        private async Task<StoreOperationDto> AbrirAsync(Guid estabelecimentoId, int actorUserId, OpenStoreTodayRequest request, CancellationToken cancellationToken)
        {
            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            // Serializa duas aberturas da mesma loja. Um segundo clique não troca o horário que acabou de ser confirmado.
            await connection.ExecuteAsync(new CommandDefinition("SELECT id FROM estabelecimentos WHERE id = @Id FOR UPDATE;", new { Id = estabelecimentoId }, transaction, cancellationToken: cancellationToken));
            var state = await LerEstadoAsync(connection, estabelecimentoId, transaction, cancellationToken);
            var local = HorarioRegras.ParaHorarioLocal(state.AgoraUtc.UtcDateTime, state.Timezone);
            if (request.DataLocal != state.DataLocal)
                throw new DeliveryDomainException(409, "DAY_CHANGED", "O dia mudou. Atualize o horário de fechamento para hoje.");
            if (!TimeOnly.TryParseExact(request.FechaAs, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var close) || close.ToTimeSpan() == local.TimeOfDay)
                throw new DeliveryDomainException(422, "INVALID_CLOSING_TIME", "Escolha um horário de fechamento diferente de agora.");
            if (state.AbertoAgora)
            {
                await transaction.CommitAsync(cancellationToken);
                return state;
            }
            if (!await TabelasExistemAsync(connection, transaction, cancellationToken))
                throw new DeliveryDomainException(503, "MIGRATION_PENDING", "Os horários de funcionamento ainda não foram habilitados neste ambiente.");
            // Registra antes de reescrever o dia: o início previsto (para o atraso) é o horário de antes do clique.
            await RegistrarAberturaAsync(connection, transaction, estabelecimentoId, actorUserId, OrigensAbertura.AbrirLoja, state.AgoraUtc, state.Timezone, cancellationToken);
            // Reutiliza a exceção por data; a grade semanal permanece intacta.
            await connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO estabelecimento_horario_especial(estabelecimento_id, data, fechado, abre_as, fecha_as, motivo)
VALUES(@Id, @Data, FALSE, @Abre, @Fecha, @Motivo)
ON CONFLICT(estabelecimento_id, data) DO UPDATE SET fechado = FALSE, abre_as = EXCLUDED.abre_as, fecha_as = EXCLUDED.fecha_as, motivo = EXCLUDED.motivo;
UPDATE estabelecimentos SET aceita_pedidos = TRUE, data_atualizacao = NOW() WHERE id = @Id;", new
            {
                Id = estabelecimentoId, Data = DateOnly.FromDateTime(local), Abre = new TimeSpan(local.Hour, local.Minute, 0), Fecha = close.ToTimeSpan(),
                Motivo = $"Abertura pelo painel (usuário {actorUserId})"
            }, transaction, cancellationToken: cancellationToken));
            var result = await LerEstadoAsync(connection, estabelecimentoId, transaction, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        public async Task RegistrarAberturaPorPedidoAsync(Guid estabelecimentoId, int actorUserId, CancellationToken cancellationToken = default)
        {
            if (actorUserId <= 0) return;
            try
            {
                await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
                var fuso = await LerFusoAsync(connection, estabelecimentoId, null, null, cancellationToken);
                await RegistrarAberturaAsync(connection, null, estabelecimentoId, actorUserId, OrigensAbertura.Pedido, _clock.GetUtcNow(), fuso, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Registro de abertura e informativo (ficha da loja): nunca derruba a acao sobre o pedido.
            }
        }

        /// <summary>Uma linha por loja e dia de operacao; a primeira abertura vence. Sem a tabela (migracao pendente), nao faz nada.</summary>
        private static async Task RegistrarAberturaAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid id, int usuarioId, string origem,
            DateTimeOffset agoraUtc, string fuso, CancellationToken cancellationToken)
        {
            if (!await SondaDeEsquema.TabelaAsync(connection, transaction, "loja_abertura", cancellationToken))
                return;
            var local = HorarioRegras.ParaHorarioLocal(agoraUtc.UtcDateTime, fuso);
            HorarioSemana? semana = await TabelasExistemAsync(connection, transaction, cancellationToken)
                ? await LerSemanaAsync(connection, id, DateOnly.FromDateTime(local), transaction, cancellationToken)
                : null;
            var dia = DiaOperacaoRegras.DiaOperacional(semana, local);
            var previsto = HorarioRegras.DiaEfetivo(semana, dia) is { Aberto: true } h ? h.Abre : null;
            await connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO loja_abertura(estabelecimento_id, data_local, aberta_em, usuario_id, origem, inicio_previsto)
VALUES(@Id, @Dia, @Em, @Usuario, @Origem, @Previsto)
ON CONFLICT (estabelecimento_id, data_local) DO NOTHING;",
                new { Id = id, Dia = dia, Em = agoraUtc.UtcDateTime, Usuario = usuarioId > 0 ? usuarioId : (int?)null, Origem = origem, Previsto = previsto },
                transaction, cancellationToken: cancellationToken));
        }

        public async Task<StoreOperationDto> FecharAgoraAsync(Guid estabelecimentoId, int actorUserId, CancellationToken cancellationToken = default)
        {
            await AvaliarTurnoAsync(estabelecimentoId, cancellationToken);
            var estado = await FecharAsync(estabelecimentoId, actorUserId, cancellationToken);
            await AvaliarTurnoAsync(estabelecimentoId, cancellationToken);
            return estado;
        }

        private async Task<StoreOperationDto> FecharAsync(Guid estabelecimentoId, int actorUserId, CancellationToken cancellationToken)
        {
            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            // Mesma trava da abertura: abrir e fechar da mesma loja nunca se cruzam.
            await connection.ExecuteAsync(new CommandDefinition("SELECT id FROM estabelecimentos WHERE id = @Id FOR UPDATE;", new { Id = estabelecimentoId }, transaction, cancellationToken: cancellationToken));
            var state = await LerEstadoAsync(connection, estabelecimentoId, transaction, cancellationToken);
            if (!state.DentroDoHorario)
            {
                // Ja fechada pelo horario: fechar de novo nao muda nada.
                await transaction.CommitAsync(cancellationToken);
                return state;
            }
            if (!await TabelasExistemAsync(connection, transaction, cancellationToken))
                throw new DeliveryDomainException(503, "MIGRATION_PENDING", "Os horários de funcionamento ainda não foram habilitados neste ambiente.");

            var local = HorarioRegras.ParaHorarioLocal(state.AgoraUtc.UtcDateTime, state.Timezone);
            var semana = await LerSemanaAsync(connection, estabelecimentoId, DateOnly.FromDateTime(local), transaction, cancellationToken);
            var plano = HorarioRegras.PlanejarFechamento(semana, local);
            if (plano != null)
            {
                await connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO estabelecimento_horario_especial(estabelecimento_id, data, fechado, abre_as, fecha_as, motivo)
VALUES(@Id, @Data, @Fechado, @Abre, @Fecha, @Motivo)
ON CONFLICT(estabelecimento_id, data) DO UPDATE SET fechado = EXCLUDED.fechado, abre_as = EXCLUDED.abre_as, fecha_as = EXCLUDED.fecha_as, motivo = EXCLUDED.motivo;",
                    new { Id = estabelecimentoId, plano.Data, plano.Fechado, plano.Abre, plano.Fecha, Motivo = $"Fechamento pelo painel (usuário {actorUserId})" },
                    transaction, cancellationToken: cancellationToken));
            }
            var result = await LerEstadoAsync(connection, estabelecimentoId, transaction, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        public async Task<TimeSpan?> ObterHoraFechamentoAsync(Guid estabelecimentoId, DateOnly dia)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            if (!await TabelasExistemAsync(connection)) return null;

            var especial = await connection.QuerySingleOrDefaultAsync<HorarioRow>(@"
SELECT fechado AS Fechado, abre_as AS Abre, fecha_as AS Fecha
  FROM estabelecimento_horario_especial
 WHERE estabelecimento_id = @Id AND data = @Data;", new { Id = estabelecimentoId, Data = dia });
            if (especial != null) return especial.Fechado ? null : especial.Fecha;

            var diaSemana = ((int)dia.DayOfWeek + 6) % 7; // .NET: 0=domingo -> nosso indice 0=segunda
            var semanal = await connection.QuerySingleOrDefaultAsync<HorarioRow>(@"
SELECT fechado AS Fechado, abre_as AS Abre, fecha_as AS Fecha
  FROM estabelecimento_horario
 WHERE estabelecimento_id = @Id AND dia_semana = @Dia;", new { Id = estabelecimentoId, Dia = diaSemana });
            return semanal == null || semanal.Fechado ? null : semanal.Fecha;
        }

        public async Task<IReadOnlyList<HorarioEspecialDto>> ListarEspeciaisAsync(Guid estabelecimentoId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            var rows = await connection.QueryAsync<(long Id, DateOnly Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha, string? Motivo)>(@"
SELECT id, data, fechado, abre_as, fecha_as, motivo FROM estabelecimento_horario_especial
 WHERE estabelecimento_id = @Id ORDER BY data;", new { Id = estabelecimentoId });
            return rows.Select(r => new HorarioEspecialDto
            {
                Id = r.Id,
                Data = r.Data.ToString("yyyy-MM-dd"),
                Fechado = r.Fechado,
                AbreAs = r.Abre?.ToString(@"hh\:mm"),
                FechaAs = r.Fecha?.ToString(@"hh\:mm"),
                Motivo = r.Motivo
            }).ToList();
        }

        public async Task<HorarioEspecialDto> SalvarEspecialAsync(Guid estabelecimentoId, SalvarHorarioEspecialRequest request)
        {
            if (!DateOnly.TryParse(request.Data, out var data))
            {
                throw new DeliveryDomainException(422, "INVALID_REQUEST", "Data invalida (use AAAA-MM-DD).");
            }
            TimeSpan? abre = null, fecha = null;
            if (!request.Fechado)
            {
                if (!TimeSpan.TryParse(request.AbreAs, out var abreValue) || !TimeSpan.TryParse(request.FechaAs, out var fechaValue) || fechaValue == abreValue)
                {
                    throw new DeliveryDomainException(422, "INVALID_REQUEST", "Informe abertura e fechamento em horários diferentes.");
                }
                abre = abreValue;
                fecha = fechaValue;
            }

            await AvaliarTurnoAsync(estabelecimentoId);
            await using var connection = await _dataSource.OpenConnectionAsync();
            var row = await connection.QuerySingleAsync<(long Id, DateOnly Data, bool Fechado, TimeSpan? Abre, TimeSpan? Fecha, string? Motivo)>(@"
INSERT INTO estabelecimento_horario_especial (estabelecimento_id, data, fechado, abre_as, fecha_as, motivo)
VALUES (@EstabelecimentoId, @Data, @Fechado, @Abre, @Fecha, @Motivo)
ON CONFLICT (estabelecimento_id, data) DO UPDATE SET
    fechado = EXCLUDED.fechado, abre_as = EXCLUDED.abre_as, fecha_as = EXCLUDED.fecha_as, motivo = EXCLUDED.motivo
RETURNING id, data, fechado, abre_as, fecha_as, motivo;", new
            {
                EstabelecimentoId = estabelecimentoId,
                Data = data,
                request.Fechado,
                Abre = abre,
                Fecha = fecha,
                Motivo = string.IsNullOrWhiteSpace(request.Motivo) ? null : request.Motivo!.Trim()
            });
            await AvaliarTurnoAsync(estabelecimentoId);
            return new HorarioEspecialDto
            {
                Id = row.Id,
                Data = row.Data.ToString("yyyy-MM-dd"),
                Fechado = row.Fechado,
                AbreAs = row.Abre?.ToString(@"hh\:mm"),
                FechaAs = row.Fecha?.ToString(@"hh\:mm"),
                Motivo = row.Motivo
            };
        }

        public async Task<bool> ExcluirEspecialAsync(Guid estabelecimentoId, long id)
        {
            await AvaliarTurnoAsync(estabelecimentoId);
            await using var connection = await _dataSource.OpenConnectionAsync();
            var affected = await connection.ExecuteAsync(
                "DELETE FROM estabelecimento_horario_especial WHERE id = @Id AND estabelecimento_id = @EstabelecimentoId;",
                new { Id = id, EstabelecimentoId = estabelecimentoId });
            if (affected > 0) await AvaliarTurnoAsync(estabelecimentoId);
            return affected > 0;
        }

        private sealed class HorarioRow
        {
            public string? Origem { get; set; }
            public bool Fechado { get; set; }
            public TimeSpan? Abre { get; set; }
            public TimeSpan? Fecha { get; set; }
        }
    }
}
