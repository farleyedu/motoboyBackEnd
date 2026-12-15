using APIBack.Acontecimentos;
using APIBack.Repository;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// O que quase toda operação do Caixa pergunta antes de agir (que dia está em operação, se passou do expediente, configuração, contas),
/// lido de uma vez. Cada comando custa uma volta de rede até o banco; em série, essas perguntas sozinhas passavam de 2 segundos (prompt 30).
/// </summary>
public sealed partial class CaixaService
{
    private sealed class BaseDoCaixa
    {
        /// <summary>Caixas abertos, o dia pedido e os últimos dias, do mais antigo ao mais novo.</summary>
        public required IReadOnlyList<DiaRow> Dias { get; init; }
        public required ConfigDoCaixa Config { get; init; }
        public required TimeZoneInfo Fuso { get; init; }
        public required DateTime AgoraLocal { get; init; }
        /// <summary>Dia do relógio, descontado o expediente em andamento ou a virada.</summary>
        public required DateOnly DiaDoRelogio { get; init; }
        /// <summary>O Caixa aberto mais antigo e se ele já passou do expediente. Nulo = nenhum aberto.</summary>
        public AtrasoAvaliado? Atraso { get; init; }
        public ProrrogacaoRow? Prorrogacao { get; init; }

        public DateOnly Calendario => DateOnly.FromDateTime(AgoraLocal);
        public DiaRow? Aberto => Dias.LastOrDefault(d => d.FechadoEm is null);
        /// <summary>O "hoje" de todas as regras do caixa: ver <see cref="CaixaService.Hoje"/>.</summary>
        public DateOnly EmOperacao => Aberto is { } a ? DateOnly.FromDateTime(a.Dia) : DiaDoRelogio;
        public DiaRow? Do(DateOnly dia) => Dias.FirstOrDefault(d => DateOnly.FromDateTime(d.Dia) == dia);
    }

    /// <summary>
    /// Lê a base numa ida (o fuso e o horário da loja andam junto, em outras conexões). Com <paramref name="travar"/>, a trava entra antes
    /// das leituras no mesmo comando: cada instrução enxerga o que foi gravado até ela, então as leituras já são de depois da trava. Nesse
    /// caso <paramref name="c"/> precisa estar numa transação, que segura a trava.
    /// </summary>
    private async Task<BaseDoCaixa> LerBase(NpgsqlConnection c, Guid loja, DateOnly? dia, CancellationToken ct, string? travar = null)
    {
        var agora = _relogio.GetUtcNow();
        var utc = DateOnly.FromDateTime(agora.UtcDateTime);
        var fusoTarefa = livro.Fuso(loja, ct);
        // O fuso ainda não é conhecido: a grade vem com folga dos dois lados, o bastante para hoje e para o caixa de ontem.
        DateOnly gradeDe = utc.AddDays(-3), gradeAte = utc.AddDays(10);
        var gradeTarefa = horarios is null ? Task.FromResult<HorarioSemana?>(null) : horarios.ObterSemanaAsync(loja, gradeDe, gradeAte);
        var temProrrogacao = await SondaDeEsquema.TabelaAsync(c, null, "gestao_caixa_prorrogacoes", ct);

        List<DiaRow> dias;
        ConfigDoCaixa config;
        ProrrogacaoRow? prorrogacao = null;
        await using (var r = await c.QueryMultipleAsync(new CommandDefinition(
            (travar is null ? "" : "SELECT pg_advisory_xact_lock(hashtextextended(@travar, 0))::text;\n") + $@"
SELECT {ColunasDia} FROM gestao_caixa_dias
 WHERE estabelecimento_id = @loja AND (fechado_em IS NULL OR dia = CAST(@dia AS date) OR dia >= CAST(@recente AS date)) ORDER BY dia;
{SqlConfig};
SELECT conta_gaveta_id, conta_cofre_id FROM gestao_caixas WHERE estabelecimento_id = @loja;"
            + (temProrrogacao ? $@"
SELECT {ColunasProrrogacao} FROM gestao_caixa_prorrogacoes p
 WHERE p.estabelecimento_id = @loja AND p.revogada_em IS NULL
   AND p.dia = (SELECT min(d.dia) FROM gestao_caixa_dias d WHERE d.estabelecimento_id = @loja AND d.fechado_em IS NULL)
 ORDER BY p.ate DESC LIMIT 1;" : ""),
            new { loja, travar, dia = dia?.ToDateTime(TimeOnly.MinValue), recente = utc.AddDays(-2).ToDateTime(TimeOnly.MinValue) }, cancellationToken: ct)))
        {
            if (travar is not null) await r.ReadAsync<string>();
            dias = (await r.ReadAsync<DiaRow>()).ToList();
            config = MontarConfig(await r.ReadSingleOrDefaultAsync<(decimal, bool, TimeSpan)?>());
            if (await r.ReadSingleOrDefaultAsync<(Guid Gaveta, Guid Cofre)?>() is { } k)
                lock (_contas) _contas[loja] = new Contas(k.Gaveta, k.Cofre);
            if (temProrrogacao) prorrogacao = await r.ReadFirstOrDefaultAsync<ProrrogacaoRow>();
        }

        var fuso = await fusoTarefa;
        var grade = await gradeTarefa;
        var local = TimeZoneInfo.ConvertTime(agora, fuso).DateTime;
        AtrasoAvaliado? atraso = null;
        if (dias.FirstOrDefault(d => d.FechadoEm is null) is { } antigo)
        {
            var doCaixa = DateOnly.FromDateTime(antigo.Dia);
            // Caixa esquecido há mais tempo: só ele precisa de outra leitura da grade.
            var semana = grade is not null && (doCaixa.AddDays(-1) < gradeDe || doCaixa.AddDays(9) > gradeAte)
                ? await horarios!.ObterSemanaAsync(loja, doCaixa.AddDays(-1), doCaixa.AddDays(9)) : grade;
            DateTime? ate = prorrogacao is null ? null : UtcParaLocal(prorrogacao.Ate, fuso);
            var desde = CaixaAtrasoRegras.AtrasadoDesdeLocal(semana, doCaixa, config.Virada, ate);
            atraso = new AtrasoAvaliado(antigo, fuso, local, desde, CaixaAtrasoRegras.FimPrevistoLocal(semana, doCaixa, config.Virada), ate,
                CaixaAtrasoRegras.Atrasado(local, desde));
        }
        return new BaseDoCaixa
        {
            Dias = dias, Config = config, Fuso = fuso, AgoraLocal = local, Atraso = atraso, Prorrogacao = prorrogacao,
            DiaDoRelogio = grade is null ? AcontecimentoRegras.DiaLocal(agora - config.Virada, fuso)
                : ExpedienteRegras.DiaOperacional(grade, local, config.Virada),
        };
    }

    /// <summary>Só o dia em operação recebe lançamento. Caixa de outro dia ainda aberto precisa fechar antes.</summary>
    private static DateOnly SoHoje(BaseDoCaixa b, DateOnly dia)
    {
        var hoje = b.EmOperacao;
        if (dia == hoje) return hoje;
        if (dia < hoje)
            throw new GestaoException("DIA_PASSADO", $"O dia em operação agora é {hoje:dd/MM}. Para corrigir {dia:dd/MM}, ajuste o fechamento.", 409);
        // Caixa esquecido aberto de um expediente anterior: código estável para o front levar a pessoa a conferir e fechar.
        RecusarAtrasado(b);
        throw Invalido($"O dia em operação ainda é {hoje:dd/MM}: feche o caixa dele antes de abrir {dia:dd/MM}.");
    }

    private static void RecusarAtrasado(BaseDoCaixa b)
    {
        if (b.Atraso is { Atrasado: true } a) throw ErroAtrasado(DateOnly.FromDateTime(a.Row.Dia));
    }

    private static DiaRow ExigirAberto(DiaRow? d)
    {
        if (d is null) throw new GestaoException("SEM_CAIXA", "Abra o caixa antes.", 409);
        if (d.FechadoEm is not null) throw new GestaoException("FECHADO", "O caixa de hoje já foi fechado.", 409);
        if (d.EnvioEm is not null)
            throw new GestaoException("AGUARDANDO_APROVACAO", "O fechamento do caixa espera a aprovação do gerente: nada entra até ele decidir.", 409);
        return d;
    }

    private async Task<DateOnly> SoHoje(Guid loja, DateOnly dia, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        return SoHoje(await LerBase(c, loja, dia, ct), dia);
    }

    public async Task ExigirVendaNova(Guid loja, DateOnly dia, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var b = await LerBase(c, loja, dia, ct);
        RecusarAtrasado(b);
        if (dia != b.EmOperacao) throw new GestaoException("CAMPO_INVALIDO", "O caixa registra só o dia de hoje.", 422);
        CaixaRegras.ExigirCaixaParaVender(b.Do(dia) is { FechadoEm: null, EnvioEm: null }, b.Do(dia) is { FechadoEm: null, EnvioEm: not null });
    }
}
