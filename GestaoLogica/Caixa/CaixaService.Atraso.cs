using System.Text.Json;
using APIBack.Acontecimentos;
using APIBack.Security;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Caixa esquecido aberto, prorrogação e regularização (migração 20261224_01). Um Caixa aberto de expediente anterior é "atrasado" (regras em
/// <see cref="CaixaAtrasoRegras"/>): o servidor recusa venda e movimento novos (<c>CAIXA_ATRASADO</c>), nada é fechado sozinho e nenhum
/// movimento muda de dia em silêncio; conferir, receber pendências, acertar motoboy e fechar continuam, com a loja aberta ou fechada.
/// </summary>
public sealed partial class CaixaService
{
    /// <summary>Um Caixa aberto e o que se sabe do seu expediente agora (hora local da loja).</summary>
    private sealed record AtrasoAvaliado(DiaRow Row, TimeZoneInfo Fuso, DateTime AgoraLocal, DateTime AtrasadoDesdeLocal, DateTime FimPrevistoLocal,
        DateTime? ProrrogadoAteLocal, bool Atrasado);

    private sealed class ProrrogacaoRow
    {
        public Guid Id { get; set; }
        public DateTime Dia { get; set; }
        public DateTime Ate { get; set; }
        public DateTime? FimPrevisto { get; set; }
        public int AutorizadoPor { get; set; }
        public string? AutorizadoPorNome { get; set; }
        public DateTime AutorizadoEm { get; set; }
        public string Motivo { get; set; } = "";
    }

    private const string ColunasProrrogacao = @"p.id, p.dia, p.ate, p.fim_previsto, p.autorizado_por,
       (SELECT u.nome::text FROM usuario u WHERE u.id = p.autorizado_por) AS autorizado_por_nome, p.autorizado_em, p.motivo";

    private static DateTimeOffset LocalParaUtc(DateTime local, TimeZoneInfo fuso)
    {
        var u = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // Hora que não existe (salto do horário de verão): vale a seguinte, nunca um chute para trás.
        if (fuso.IsInvalidTime(u)) u = u.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(u, fuso), TimeSpan.Zero);
    }

    private static DateTime UtcParaLocal(DateTime utc, TimeZoneInfo fuso) =>
        TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), fuso).DateTime;

    private static async Task<bool> TemTabela(NpgsqlConnection c, string tabela) =>
        await c.ExecuteScalarAsync<bool>("SELECT to_regclass(@tabela) IS NOT NULL", new { tabela });

    private async Task<ProrrogacaoRow?> ProrrogacaoDoDia(NpgsqlConnection c, Guid loja, DateTime dia)
    {
        if (!await TemTabela(c, "gestao_caixa_prorrogacoes")) return null;
        return await c.QueryFirstOrDefaultAsync<ProrrogacaoRow>($@"SELECT {ColunasProrrogacao} FROM gestao_caixa_prorrogacoes p
 WHERE p.estabelecimento_id = @loja AND p.dia = @dia AND p.revogada_em IS NULL ORDER BY p.ate DESC LIMIT 1", new { loja, dia });
    }

    /// <summary>O Caixa aberto da loja (o mais antigo, se houver mais de um) e se ele já passou do expediente. Nulo = nenhum Caixa aberto.</summary>
    private async Task<AtrasoAvaliado?> AvaliarAtraso(NpgsqlConnection c, Guid loja, CancellationToken ct)
    {
        var row = await c.QueryFirstOrDefaultAsync<DiaRow>($@"SELECT {ColunasDia} FROM gestao_caixa_dias
 WHERE estabelecimento_id = @loja AND fechado_em IS NULL ORDER BY dia LIMIT 1", new { loja });
        if (row is null) return null;
        var dia = DateOnly.FromDateTime(row.Dia);
        var fuso = await livro.Fuso(loja, ct);
        var agoraLocal = TimeZoneInfo.ConvertTime(_relogio.GetUtcNow(), fuso).DateTime;
        var virada = (await LerConfig(c, loja)).Virada;
        var semana = horarios is null ? null : await horarios.ObterSemanaAsync(loja, dia.AddDays(-1), dia.AddDays(9));
        var prorrogacao = await ProrrogacaoDoDia(c, loja, row.Dia);
        DateTime? prorrogadoAte = prorrogacao is null ? null : UtcParaLocal(prorrogacao.Ate, fuso);
        var desde = CaixaAtrasoRegras.AtrasadoDesdeLocal(semana, dia, virada, prorrogadoAte);
        return new AtrasoAvaliado(row, fuso, agoraLocal, desde, CaixaAtrasoRegras.FimPrevistoLocal(semana, dia, virada), prorrogadoAte,
            CaixaAtrasoRegras.Atrasado(agoraLocal, desde));
    }

    private static GestaoException ErroAtrasado(DateOnly dia) => new(CaixaAtrasoRegras.CaixaAtrasado,
        $"O caixa de {dia:dd/MM} é de um expediente que já passou. Confira e feche esse caixa antes de vender ou movimentar.", 409);

    /// <summary>Recusa (409 CAIXA_ATRASADO) venda e movimento novos num Caixa de expediente anterior. Conferir, receber, acertar e fechar não passam por aqui.</summary>
    public async Task ExigirNaoAtrasado(Guid loja, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        if (await AvaliarAtraso(c, loja, ct) is { Atrasado: true } a) throw ErroAtrasado(DateOnly.FromDateTime(a.Row.Dia));
    }

    /// <summary>O dia operacional pelo relógio (expediente em andamento, ou a virada fora dele), igual ao <c>Expediente.DiaOperacional</c> da loja.</summary>
    private async Task<DateOnly> DiaOperacionalAgora(NpgsqlConnection c, Guid loja, CancellationToken ct)
    {
        var virada = (await LerConfig(c, loja)).Virada;
        var fuso = await livro.Fuso(loja, ct);
        var agora = _relogio.GetUtcNow();
        if (horarios is not null)
        {
            var local = TimeZoneInfo.ConvertTime(agora, fuso).DateTime;
            var hoje = DateOnly.FromDateTime(local);
            if (await horarios.ObterSemanaAsync(loja, hoje.AddDays(-1), hoje.AddDays(8)) is { } semana)
                return ExpedienteRegras.DiaOperacional(semana, local, virada);
        }
        return AcontecimentoRegras.DiaLocal(agora - virada, fuso);
    }

    /// <summary>
    /// Auditoria do horário do lançamento: lançar depois da meia-noite ou depois da virada fica marcado no próprio acontecimento (o
    /// movimento continua no dia do Caixa; nada muda de dia em silêncio).
    /// </summary>
    private async Task<object> AuditoriaDoHorario(NpgsqlConnection c, Guid loja, DateOnly diaDoCaixa, CancellationToken ct)
    {
        var fuso = await livro.Fuso(loja, ct);
        var local = TimeZoneInfo.ConvertTime(_relogio.GetUtcNow(), fuso).DateTime;
        var calendario = DateOnly.FromDateTime(local);
        var virada = (await LerConfig(c, loja)).Virada;
        string? momento = calendario <= diaDoCaixa ? null : local.TimeOfDay >= virada ? "depois_da_virada" : "madrugada";
        return new { diaCalendario = calendario, diaOperacional = diaDoCaixa, momento };
    }

    // ---------------------------------------------------------------- leitura para o front (Operacao)

    private async Task<CaixaAtrasadoDto> MontarAtrasado(NpgsqlConnection c, Guid loja, AtrasoAvaliado a, CancellationToken ct)
    {
        var dia = DateOnly.FromDateTime(a.Row.Dia);
        var contas = await ContasDoCaixa(c, loja, null, ct);
        var contaMaquininha = await ContaRecebivel(c, null, loja, "maquininha") is not null;
        var pendentes = await PendentesPorMovimento(c, loja, dia);
        var desde = LocalParaUtc(a.AtrasadoDesdeLocal, a.Fuso);
        var agora = _relogio.GetUtcNow();
        var motoboys = await MotoboysDoDia(loja, dia, ct);
        return new CaixaAtrasadoDto(dia, Utc(a.Row.AbertoEm), desde, (int)Math.Max(0, (agora - desde).TotalMinutes),
            (int)Math.Max(0, (agora - Utc(a.Row.AbertoEm)).TotalMinutes), a.Row.AbertoPor, a.Row.AbertoPorNome,
            a.Row.EnvioEm is null ? "aberto" : "aguardando", await Saldo(loja, contas.Gaveta, ct),
            (await PedidosEmAbertoQuery.Carregar(c, loja, contaMaquininha, ct)).Count, (await AReceberNoCaixa(loja, ct)).Count,
            motoboys.Count(m => m.Pendentes.Count > 0 || m.EmRota.Count > 0), pendentes.Total,
            (await DiaOperacionalAgora(c, loja, ct)).ToString("yyyy-MM-dd"));
    }

    private static ProrrogacaoDoCaixa? ParaDto(ProrrogacaoRow? p, TimeZoneInfo fuso) => p is null ? null : new ProrrogacaoDoCaixa(p.Id,
        DateOnly.FromDateTime(p.Dia), Utc(p.Ate), p.FimPrevisto is { } f ? Utc(f) : Utc(p.Ate), p.AutorizadoPor, p.AutorizadoPorNome, Utc(p.AutorizadoEm), p.Motivo);

    /// <summary>O que quem chamou pode fazer agora. Permissão, estado da loja e do Caixa já considerados: o front só mostra o que vier verdadeiro.</summary>
    private static AcoesDoCaixa MontarAcoes(GestaoPapeis.Acesso acesso, string situacao, bool atrasado, DateOnly dia, bool lojaAberta, bool haPendencia)
    {
        var lanca = acesso.Papel is not null && acesso.PodeLancar;
        var aberto = situacao == "aberto";
        var prorroga = acesso.Papel == GestaoPapeis.Gerente && aberto && !atrasado;
        string? bloqueio = situacao switch
        {
            "aguardando" => "O fechamento espera a aprovação do gerente: ele decide antes de abrir outro caixa.",
            "aberto" => atrasado ? $"Feche o caixa de {dia:dd/MM} antes de abrir o de hoje." : "O caixa já está aberto.",
            _ when haPendencia => "Há fechamento esperando o gerente aprovar. Só depois abre outro caixa.",
            _ when !lojaAberta => "A loja está fechada. Abra a loja antes de abrir o caixa.",
            _ => null,
        };
        var livre = bloqueio is null && lanca;
        return new AcoesDoCaixa(Conferir: lanca && aberto, Fechar: lanca && aberto, Regularizar: lanca && aberto && atrasado, Prorrogar: prorroga,
            AbrirNovoExpediente: livre && situacao == "sem_caixa", NovoTurno: livre && situacao == "fechado", Reabrir: livre && situacao == "fechado",
            MotivoBloqueio: bloqueio);
    }

    // ---------------------------------------------------------------- prorrogação

    /// <summary>
    /// Prorroga o expediente do Caixa aberto até <c>Ate</c> (hora local). Só o gerente, com justificativa e prazo (no máximo
    /// <see cref="CaixaAtrasoRegras.PrazoMaximoAposOFim"/> depois do fim previsto). Caixa que já atrasou, fechado ou esperando o gerente não prorroga.
    /// Repetir o mesmo pedido devolve a prorrogação que já vale.
    /// </summary>
    public async Task<ProrrogacaoDoCaixa> Prorrogar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, ProrrogarCaixaRequest req, CancellationToken ct)
    {
        if (acesso.Papel != GestaoPapeis.Gerente) throw new GestaoException("SEM_PERMISSAO", "Só o gerente autoriza a prorrogação do expediente.", 403);
        if (!DateTime.TryParseExact(req.Ate?.Trim(), "yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var ateLocal))
            throw new GestaoException(CaixaAtrasoRegras.ProrrogacaoInvalida, "Informe até quando vai o expediente (AAAA-MM-DDTHH:mm).", 422);
        var motivo = req.Motivo?.Trim();
        await using var c = await dataSource.OpenConnectionAsync(ct);
        if (!await TemTabela(c, "gestao_caixa_prorrogacoes"))
            throw new GestaoException("MIGRACAO_PENDENTE", "A prorrogação do caixa ainda não está disponível neste banco (migração 20261224_01).", 503);
        await using var tx = await c.BeginTransactionAsync(ct);
        await c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@chave, 0))", new { chave = $"caixa:{loja}" }, tx);
        var a = await AvaliarAtraso(c, loja, ct) ?? throw new GestaoException("SEM_CAIXA", "Não há caixa aberto para prorrogar.", 409);
        var dia = DateOnly.FromDateTime(a.Row.Dia);
        if (dia != req.Dia) throw new GestaoException("DIA_PASSADO", $"O caixa aberto é o de {dia:dd/MM}: a prorrogação vale para ele.", 409);
        if (a.Row.EnvioEm is not null)
            throw new GestaoException(CaixaAtrasoRegras.ProrrogacaoNaoPermitida, "O fechamento já foi enviado ao gerente: não dá para prorrogar.", 409);

        var ateUtc = LocalParaUtc(ateLocal, a.Fuso);
        // Reenvio do mesmo pedido (outro aparelho, refresh, reconexão): devolve o que já vale, sem somar outra autorização.
        var atual = await ProrrogacaoDoDia(c, loja, a.Row.Dia);
        if (atual is not null && Math.Abs((Utc(atual.Ate) - ateUtc).TotalSeconds) < 60 && string.Equals(atual.Motivo, Cortar(motivo ?? "", 300), StringComparison.Ordinal))
            return ParaDto(atual, a.Fuso)!;

        if (CaixaAtrasoRegras.ValidarProrrogacao(a.AgoraLocal, a.AtrasadoDesdeLocal, a.FimPrevistoLocal, a.ProrrogadoAteLocal, ateLocal, motivo) is { } erro)
            throw new GestaoException(erro.Codigo, erro.Mensagem, erro.Status);

        var id = Guid.NewGuid();
        await c.ExecuteAsync(@"
INSERT INTO gestao_caixa_prorrogacoes (id, estabelecimento_id, dia, ate, motivo, autorizado_por, autorizado_em, fim_previsto)
VALUES (@id, @loja, @dia, @ate, @motivo, @usuario, @agora, @fimPrevisto)", new
        {
            id, loja, dia = a.Row.Dia, ate = ateUtc.UtcDateTime, motivo = Cortar(motivo!, 300), usuario, agora = _relogio.GetUtcNow().UtcDateTime,
            fimPrevisto = LocalParaUtc(a.FimPrevistoLocal, a.Fuso).UtcDateTime,
        }, tx);
        await GestaoTempoReal.AvisarNoCommit(c, tx, loja, Guid.NewGuid(), GestaoTempoReal.Caixa);
        await tx.CommitAsync(ct);
        return ParaDto(await ProrrogacaoDoDia(c, loja, a.Row.Dia), a.Fuso)!;
    }

    // ---------------------------------------------------------------- regularização

    /// <summary>
    /// Fecha com conferência o Caixa de expediente anterior: a mesma contagem às cegas, justificativa de diferença e aprovação do gerente do
    /// fechamento normal, mais o motivo do atraso na auditoria. Nada é fechado sem a contagem e nada muda de dia.
    /// </summary>
    public async Task<CaixaDoDia> Regularizar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, RegularizarCaixaRequest req, CancellationToken ct)
    {
        if (!acesso.PodeLancar) throw new GestaoException("SEM_PERMISSAO", "Você não pode fechar o caixa.", 403);
        var motivo = req.MotivoAtraso?.Trim();
        if (motivo is null || motivo.Length < 3) throw Invalido("Diga por que o caixa ficou aberto (mínimo de 3 letras).");
        await using (var c = await dataSource.OpenConnectionAsync(ct))
        {
            if (await AvaliarAtraso(c, loja, ct) is not { Atrasado: true } a || DateOnly.FromDateTime(a.Row.Dia) != req.Dia)
                throw new GestaoException(CaixaAtrasoRegras.CaixaNaoAtrasado, "Este caixa não está atrasado: feche pelo fechamento normal.", 409);
        }
        return await FecharMarcandoAtraso(loja, usuario, acesso,
            new FecharCaixaRequest(req.Dia, req.Contagem, req.Maquininha, req.Justificativa, req.Fica, req.ContagemId, req.Digital), motivo, ct);
    }

    public Task<CaixaDoDia> Fechar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, FecharCaixaRequest req, CancellationToken ct) =>
        FecharMarcandoAtraso(loja, usuario, acesso, req, null, ct);

    /// <summary>Fecha pelo caminho normal e, se o Caixa estava atrasado, grava desde quando e quem regularizou (auditoria).</summary>
    private async Task<CaixaDoDia> FecharMarcandoAtraso(Guid loja, int usuario, GestaoPapeis.Acesso acesso, FecharCaixaRequest req, string? motivoAtraso,
        CancellationToken ct)
    {
        DateTimeOffset? desde = null;
        await using (var c = await dataSource.OpenConnectionAsync(ct))
            if (await AvaliarAtraso(c, loja, ct) is { Atrasado: true } a && DateOnly.FromDateTime(a.Row.Dia) == req.Dia)
                desde = LocalParaUtc(a.AtrasadoDesdeLocal, a.Fuso);
        var resultado = await FecharDia(loja, usuario, acesso, req, ct);
        if (desde is { } d)
        {
            await using var c = await dataSource.OpenConnectionAsync(ct);
            // Antes da migração a auditoria ainda não tem onde ficar; o fechamento já está feito e não pode falhar por isso.
            if (await c.ExecuteScalarAsync<bool>(@"SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema()
   AND table_name = 'gestao_caixa_dias' AND column_name = 'atrasado_regularizado_em')"))
                await c.ExecuteAsync(@"
UPDATE gestao_caixa_dias SET atrasado_desde = @desde, atrasado_motivo = COALESCE(@motivo, atrasado_motivo),
       atrasado_regularizado_por = @usuario, atrasado_regularizado_em = now()
 WHERE estabelecimento_id = @loja AND dia = @dia AND atrasado_regularizado_em IS NULL",
                    new { loja, dia = req.Dia.ToDateTime(TimeOnly.MinValue), desde = d.UtcDateTime, motivo = motivoAtraso is null ? null : Cortar(motivoAtraso, 300), usuario });
        }
        return resultado;
    }
}
