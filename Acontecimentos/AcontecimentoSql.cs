using System.Text;
using System.Text.Json;
using Dapper;
using Npgsql;

namespace APIBack.Acontecimentos;

/// <summary>SQL do livro de acontecimentos (Dapper). So insere e le: o banco recusa UPDATE/DELETE nessas tabelas.</summary>
internal static class AcontecimentoSql
{
    private sealed class AcontecimentoRow
    {
        public Guid Id { get; set; }
        public string Tipo { get; set; } = "";
        public string Modulo { get; set; } = "";
        public DateTimeOffset DataFato { get; set; }
        public DateTimeOffset RegistradoEm { get; set; }
        public DateOnly MesReferencia { get; set; }
        public int? ResponsavelId { get; set; }
        public string? ResponsavelNome { get; set; }
        public string? OrigemTipo { get; set; }
        public string? OrigemId { get; set; }
        public string? DocumentoChave { get; set; }
        public string Descricao { get; set; } = "";
        public string Dados { get; set; } = "{}";
        public Guid? CorrigeId { get; set; }
        public string? Correcao { get; set; }
        public string? Motivo { get; set; }
        public decimal? ValorAnterior { get; set; }
        public decimal? ValorNovo { get; set; }
        public string HashConteudo { get; set; } = "";
    }

    private sealed class LancamentoRow
    {
        public Guid Id { get; set; }
        public Guid AcontecimentoId { get; set; }
        public short Linha { get; set; }
        public Guid? ContaId { get; set; }
        public string Natureza { get; set; } = "";
        public string Sentido { get; set; } = "";
        public decimal Valor { get; set; }
        public string Status { get; set; } = "";
        public string StatusRegistro { get; set; } = "";
        public DateOnly MesReferencia { get; set; }
        public DateOnly? DataVencimento { get; set; }
        public DateOnly? DataPagamento { get; set; }
        public short Parcela { get; set; }
        public short Parcelas { get; set; }
        public DateOnly? FaturaMes { get; set; }
        public string? Categoria { get; set; }
        public string? Finalidade { get; set; }
        public string? Descricao { get; set; }
        public Guid? CorrigeLancamentoId { get; set; }
        public decimal Liquidado { get; set; }
    }

    private sealed class MovimentoRow
    {
        public Guid Id { get; set; }
        public Guid AcontecimentoId { get; set; }
        public short Linha { get; set; }
        public Guid ItemId { get; set; }
        public string ItemNome { get; set; } = "";
        public decimal Quantidade { get; set; }
        public string Unidade { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string? Motivo { get; set; }
        public DateOnly MesReferencia { get; set; }
        public int ConfirmadoPor { get; set; }
        public DateTimeOffset ConfirmadoEm { get; set; }
        public Guid? CorrigeMovimentoId { get; set; }
    }

    private sealed class LiquidacaoRow
    {
        public Guid Id { get; set; }
        public Guid AcontecimentoId { get; set; }
        public Guid LancamentoId { get; set; }
        public Guid ContaId { get; set; }
        public decimal Valor { get; set; }
        public DateOnly DataPagamento { get; set; }
        public Guid? CorrigeLiquidacaoId { get; set; }
    }

    private sealed class ContaRow
    {
        public Guid Id { get; set; }
        public string Tipo { get; set; } = "";
        public string? Subtipo { get; set; }
        public string Nome { get; set; } = "";
        public short? DiaFechamento { get; set; }
        public short? DiaVencimento { get; set; }
        public bool Ativo { get; set; }
        public decimal Saldo { get; set; }
    }

    private const string LancamentoColunas = @"s.id, s.acontecimento_id, s.linha, s.conta_id, s.natureza, s.sentido, s.valor, s.status,
        s.status_registro, s.mes_referencia, s.data_vencimento, s.data_pagamento, s.parcela, s.parcelas, s.fatura_mes,
        s.categoria, s.finalidade, s.descricao, s.corrige_lancamento_id, s.liquidado";

    // ------------------------------------------------------------------ escrita

    public static Task TravarChave(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, string chave) =>
        c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@K, 0));", new { K = TravaDaChave(loja, chave) }, tx);

    /// <summary>A trava da chave, para quem a pede no mesmo comando das leituras.</summary>
    public static string TravaDaChave(Guid loja, string chave) => $"gestao:{loja}:{chave}";

    public static Task TravarAlvo(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, Guid id) =>
        c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@K, 0));", new { K = $"gestao-alvo:{loja}:{id}" }, tx);

    public static async Task<string?> Fuso(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja) =>
        await c.ExecuteScalarAsync<string?>("SELECT timezone_iana FROM estabelecimentos WHERE id = @loja;", new { loja }, tx);

    public static async Task<Dictionary<Guid, ContaInfo>> ContasInfo(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja)
    {
        var rows = await c.QueryAsync<ContaRow>(
            "SELECT id, tipo, subtipo, nome, dia_fechamento, dia_vencimento, ativo FROM gestao_contas WHERE estabelecimento_id = @loja;",
            new { loja }, tx);
        return rows.ToDictionary(r => r.Id, r => new ContaInfo(r.Id, r.Tipo, r.DiaFechamento, r.DiaVencimento, r.Ativo));
    }

    public static async Task<HashSet<DateOnly>> MesesFechados(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja) =>
        (await c.QueryAsync<DateOnly>("SELECT mes FROM gestao_meses_fechados WHERE estabelecimento_id = @loja ORDER BY mes;",
            new { loja }, tx)).ToHashSet();

    /// <summary>Monta os INSERTs do acontecimento e das linhas dele num texto só: gravar custa uma ida ao banco, não uma por linha.</summary>
    private static void EscreverInserts(StringBuilder sql, DynamicParameters a, Guid loja, Guid id, AcontecimentoPlano p)
    {
        a.Add("loja", loja); a.Add("id", id); a.Add("responsavel", p.ResponsavelId);
        a.Add("tipo", p.Tipo); a.Add("modulo", p.Modulo); a.Add("dataFato", p.DataFato.ToUniversalTime()); a.Add("mesReferencia", p.MesReferencia);
        a.Add("origemTipo", p.OrigemTipo); a.Add("origemId", p.OrigemId); a.Add("documentoChave", p.DocumentoChave); a.Add("descricao", p.Descricao);
        a.Add("dados", p.DadosJson); a.Add("corrigeId", p.CorrigeId); a.Add("correcao", p.Correcao); a.Add("motivo", p.Motivo);
        a.Add("valorAnterior", p.ValorAnterior); a.Add("valorNovo", p.ValorNovo); a.Add("chave", p.Chave); a.Add("hash", p.Hash);
        sql.Append(@"
INSERT INTO gestao_acontecimentos (id, estabelecimento_id, tipo, modulo, data_fato, mes_referencia, responsavel_id, origem_tipo,
    origem_id, documento_chave, descricao, dados, corrige_id, correcao, motivo, valor_anterior, valor_novo, chave_idempotencia,
    hash_conteudo)
VALUES (@id, @loja, @tipo, @modulo, @dataFato, @mesReferencia, @responsavel, @origemTipo, @origemId, @documentoChave, @descricao,
    CAST(@dados AS jsonb), @corrigeId, @correcao, @motivo, @valorAnterior, @valorNovo, @chave, @hash);");
        var n = 0;
        foreach (var l in p.Lancamentos)
            Linha("gestao_lancamentos", ("linha", (short)l.Linha), ("conta_id", l.ContaId), ("natureza", l.Natureza), ("sentido", l.Sentido),
                ("valor", l.Valor), ("status", l.Status), ("mes_referencia", l.MesReferencia), ("data_vencimento", l.DataVencimento),
                ("data_pagamento", l.DataPagamento), ("parcela", (short)l.Parcela), ("parcelas", (short)l.Parcelas), ("fatura_mes", l.FaturaMes),
                ("categoria", l.Categoria), ("finalidade", l.Finalidade), ("descricao", l.Descricao), ("corrige_lancamento_id", l.CorrigeLancamentoId));
        foreach (var m in p.Movimentos)
            Linha("gestao_movimentos_estoque", ("linha", (short)m.Linha), ("item_id", m.ItemId), ("item_nome", m.ItemNome),
                ("quantidade", m.Quantidade), ("unidade", m.Unidade), ("tipo", m.Tipo), ("motivo", m.Motivo), ("mes_referencia", m.MesReferencia),
                ("confirmado_por", p.ResponsavelId), ("confirmado_em", Agora), ("corrige_movimento_id", m.CorrigeMovimentoId));
        foreach (var q in p.Liquidacoes)
            Linha("gestao_liquidacoes", ("lancamento_id", q.LancamentoId), ("conta_id", q.ContaId), ("valor", q.Valor),
                ("data_pagamento", q.DataPagamento), ("corrige_liquidacao_id", q.CorrigeLiquidacaoId));

        // Colunas e tabelas vêm só daqui de cima; todo valor vai por parâmetro.
        void Linha(string tabela, params (string Coluna, object? Valor)[] campos)
        {
            n++;
            a.Add($"n{n}_id", Guid.NewGuid());
            foreach (var (coluna, valor) in campos) if (!ReferenceEquals(valor, Agora)) a.Add($"n{n}_{coluna}", valor);
            sql.Append("\nINSERT INTO ").Append(tabela).Append(" (id, estabelecimento_id, acontecimento_id, ")
                .AppendJoin(", ", campos.Select(x => x.Coluna)).Append(") VALUES (@n").Append(n).Append("_id, @loja, @id, ")
                .AppendJoin(", ", campos.Select(x => ReferenceEquals(x.Valor, Agora) ? "now()" : $"@n{n}_{x.Coluna}")).Append(");");
        }
    }

    private static readonly object Agora = new();

    /// <summary>
    /// Grava o acontecimento dentro de um SAVEPOINT, avisa no commit (quando pedido) e já devolve como ficou: uma ida ao banco só.
    /// Com <paramref name="depois"/> (fechamento de mês) a gravação dele entra antes do RELEASE, na mesma proteção.
    /// </summary>
    public static async Task<AcontecimentoDto> Gravar(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, AcontecimentoPlano p, bool avisarNoCommit,
        Func<Guid, Task>? depois)
    {
        var id = Guid.NewGuid();
        var sql = new StringBuilder("SAVEPOINT gestao_escrita;");
        var a = new DynamicParameters();
        EscreverInserts(sql, a, loja, id, p);
        if (depois != null)
        {
            await c.ExecuteAsync(sql.ToString(), a, tx);
            await depois(id);
            sql.Clear();
        }
        a.Add("ids", new[] { id });
        // Transação de outro módulo: o PostgreSQL só entrega o aviso no commit dela (rollback descarta). O RELEASE vem antes das leituras.
        if (avisarNoCommit)
        {
            var (canal, payload) = GestaoTempoReal.AvisoDoAcontecimento(loja, id);
            a.Add("canal", canal); a.Add("payload", payload);
            sql.Append("\nSELECT pg_notify(@canal, @payload)::text;");
        }
        sql.Append("\nRELEASE SAVEPOINT gestao_escrita;\n").Append(LinhasPorId).Append(DetalhesPorId);
        await using var r = await c.QueryMultipleAsync(sql.ToString(), a, tx);
        if (avisarNoCommit) await r.ReadAsync<string>();
        return (await Montar((await r.ReadAsync<AcontecimentoRow>()).ToList(), r)).Single();
    }

    /// <summary>O que toda escrita do livro precisa saber antes de planejar, lido depois das travas numa ida só.</summary>
    public sealed record Preparo((Guid Id, string Hash)? Existente, Dictionary<Guid, ContaInfo> Contas, HashSet<DateOnly> MesesFechados,
        AcontecimentoAtual? Alvo, List<LancamentoAtual> Lancamentos, List<MovimentoAtual> Movimentos, List<LiquidacaoAtual> Liquidacoes);

    /// <summary>
    /// Trava a chave (e o alvo, no estorno ou na liquidação) e lê o estado. Cada instrução roda na ordem e enxerga o que foi gravado até ela
    /// (READ COMMITTED): as leituras vêm sempre depois das travas, como quando eram comandos separados.
    /// </summary>
    public static async Task<Preparo> Preparar(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, string? chave, Guid? estornar = null, Guid? liquidar = null)
    {
        var sql = new StringBuilder(@"
SELECT pg_advisory_xact_lock(hashtextextended(@travaChave, 0))::text WHERE @chave::text IS NOT NULL;
SELECT id, hash_conteudo FROM gestao_acontecimentos WHERE estabelecimento_id = @loja AND chave_idempotencia = @chave;
SELECT id, tipo, subtipo, nome, dia_fechamento, dia_vencimento, ativo FROM gestao_contas WHERE estabelecimento_id = @loja;
SELECT mes FROM gestao_meses_fechados WHERE estabelecimento_id = @loja;");
        if (estornar is not null)
            sql.Append("SELECT pg_advisory_xact_lock(hashtextextended(@travaAlvo || @acontecimento::uuid::text, 0))::text;").Append(SqlAtual)
                .Append(SqlLancamentosAtuais).Append(SqlMovimentosAtuais).Append(SqlLiquidacoesAtuais);
        else if (liquidar is not null)
            sql.Append(@"SELECT pg_advisory_xact_lock(hashtextextended(@travaAlvo || l.acontecimento_id::text, 0))::text FROM gestao_lancamentos l
 WHERE l.estabelecimento_id = @loja AND l.id = @lancamento;").Append(SqlAtualDoLancamento).Append(SqlLancamentoECorrecoes);
        await using var r = await c.QueryMultipleAsync(sql.ToString(), new
        {
            loja, chave, travaChave = $"gestao:{loja}:{chave}", travaAlvo = $"gestao-alvo:{loja}:", acontecimento = estornar, lancamento = liquidar,
            movimento = (Guid?)null,
        }, tx);
        await r.ReadAsync<string>();
        var existente = (await r.ReadAsync<(Guid, string)>()).Select(x => ((Guid, string)?)x).SingleOrDefault();
        var contas = (await r.ReadAsync<ContaRow>()).ToDictionary(k => k.Id, k => new ContaInfo(k.Id, k.Tipo, k.DiaFechamento, k.DiaVencimento, k.Ativo));
        var meses = (await r.ReadAsync<DateOnly>()).ToHashSet();
        AcontecimentoAtual? alvo = null;
        List<LancamentoAtual> lancs = new(); List<MovimentoAtual> movs = new(); List<LiquidacaoAtual> liqs = new();
        if (estornar is not null || liquidar is not null)
        {
            await r.ReadAsync<string>();
            alvo = (await r.ReadAsync<(Guid, string, string, string?, DateOnly, bool)>()).Select(Atual).SingleOrDefault();
            lancs = (await r.ReadAsync<LancamentoRow>()).Select(Atual).ToList();
        }
        if (estornar is not null)
        {
            movs = (await r.ReadAsync<MovimentoRow>()).Select(Atual).ToList();
            liqs = (await r.ReadAsync<LiquidacaoRow>()).Select(Atual).ToList();
        }
        return new Preparo(existente, contas, meses, alvo, lancs, movs, liqs);
    }

    public static Task RegistrarFechamento(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, DateOnly mes, Guid acontecimento,
        int responsavel) =>
        c.ExecuteAsync(@"INSERT INTO gestao_meses_fechados (estabelecimento_id, mes, acontecimento_id, fechado_por)
VALUES (@loja, @mes, @acontecimento, @responsavel);", new { loja, mes, acontecimento, responsavel }, tx);

    public static async Task<Guid> InserirConta(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, int? responsavel,
        string chave, string tipo, string? subtipo, string nome, int? fechamento, int? vencimento)
    {
        var existente = await c.QuerySingleOrDefaultAsync<Guid?>(
            "SELECT id FROM gestao_contas WHERE estabelecimento_id = @loja AND chave_idempotencia = @chave;", new { loja, chave }, tx);
        if (existente is { } id) return id;
        id = Guid.NewGuid();
        await c.ExecuteAsync(@"INSERT INTO gestao_contas (id, estabelecimento_id, tipo, subtipo, nome, dia_fechamento, dia_vencimento,
    chave_idempotencia, criado_por) VALUES (@id, @loja, @tipo, @subtipo, @nome, @fechamento, @vencimento, @chave, @responsavel);",
            new { id, loja, tipo, subtipo, nome, fechamento = (short?)fechamento, vencimento = (short?)vencimento, chave, responsavel }, tx);
        return id;
    }

    // ------------------------------------------------------------------ estado para correcoes

    private const string CamposAtual = @"
SELECT a.id, a.tipo, a.modulo, a.correcao, a.mes_referencia,
       EXISTS (SELECT 1 FROM gestao_acontecimentos e WHERE e.estabelecimento_id = a.estabelecimento_id
               AND e.corrige_id = a.id AND e.correcao = 'estorno')
  FROM gestao_acontecimentos a WHERE a.estabelecimento_id = @loja AND a.id = ";
    private const string SqlAtual = CamposAtual + "@acontecimento;";
    private const string SqlAtualDoLancamento = CamposAtual +
        "(SELECT l.acontecimento_id FROM gestao_lancamentos l WHERE l.estabelecimento_id = @loja AND l.id = @lancamento);";
    private const string SqlLancamentosAtuais = $@"
SELECT {LancamentoColunas} FROM gestao_lancamentos_situacao s
 WHERE s.estabelecimento_id = @loja AND (s.acontecimento_id = @acontecimento OR s.corrige_lancamento_id IN
       (SELECT o.id FROM gestao_lancamentos o WHERE o.estabelecimento_id = @loja AND o.acontecimento_id = @acontecimento));";
    private const string SqlLancamentoECorrecoes = $@"
SELECT {LancamentoColunas} FROM gestao_lancamentos_situacao s
 WHERE s.estabelecimento_id = @loja AND (s.id = @lancamento OR s.corrige_lancamento_id = @lancamento);";
    private const string SqlMovimentosAtuais = @"
SELECT m.* FROM gestao_movimentos_estoque m
 WHERE m.estabelecimento_id = @loja AND (
       (@acontecimento::uuid IS NOT NULL AND (m.acontecimento_id = @acontecimento OR m.corrige_movimento_id IN
           (SELECT o.id FROM gestao_movimentos_estoque o WHERE o.estabelecimento_id = @loja AND o.acontecimento_id = @acontecimento)))
    OR (@movimento::uuid IS NOT NULL AND (m.id = @movimento OR m.corrige_movimento_id = @movimento)));";
    private const string SqlLiquidacoesAtuais = @"
SELECT q.* FROM gestao_liquidacoes q
 WHERE q.estabelecimento_id = @loja AND (q.acontecimento_id = @acontecimento OR q.corrige_liquidacao_id IN
       (SELECT o.id FROM gestao_liquidacoes o WHERE o.estabelecimento_id = @loja AND o.acontecimento_id = @acontecimento));";

    public static async Task<AcontecimentoAtual?> Atual(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, Guid id) =>
        (await c.QueryAsync<(Guid, string, string, string?, DateOnly, bool)>(SqlAtual, new { loja, acontecimento = id }, tx))
        .Select(Atual).SingleOrDefault();

    public static async Task<List<LancamentoAtual>> LancamentoECorrecoes(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja,
        Guid lancamento) =>
        (await c.QueryAsync<LancamentoRow>(SqlLancamentoECorrecoes, new { loja, lancamento }, tx)).Select(Atual).ToList();

    public static async Task<List<MovimentoAtual>> MovimentosAtuais(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja,
        Guid? acontecimento, Guid? movimento) =>
        (await c.QueryAsync<MovimentoRow>(SqlMovimentosAtuais, new { loja, acontecimento, movimento }, tx)).Select(Atual).ToList();

    private static AcontecimentoAtual Atual((Guid, string, string, string?, DateOnly, bool) r) =>
        new(r.Item1, r.Item2, r.Item3, r.Item4, r.Item5, r.Item6);

    private static MovimentoAtual Atual(MovimentoRow m) => new(m.Id, m.AcontecimentoId, m.Linha, m.ItemId, m.ItemNome, m.Quantidade,
        m.Unidade, m.Tipo, m.MesReferencia, m.CorrigeMovimentoId);

    private static LiquidacaoAtual Atual(LiquidacaoRow q) => new(q.Id, q.AcontecimentoId, q.LancamentoId, q.ContaId, q.Valor,
        q.DataPagamento, q.CorrigeLiquidacaoId);

    private static LancamentoAtual Atual(LancamentoRow r) => new(r.Id, r.AcontecimentoId, r.Linha, r.ContaId, r.Natureza,
        r.Sentido, r.Valor, r.StatusRegistro, r.Status, r.MesReferencia, r.DataVencimento, r.Parcela, r.Parcelas, r.FaturaMes,
        r.Categoria, r.Finalidade, r.Descricao, r.CorrigeLancamentoId, r.Liquidado);

    // ------------------------------------------------------------------ leitura

    public static async Task<List<AcontecimentoDto>> Acontecimentos(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja,
        IReadOnlyCollection<Guid>? ids, PeriodoFiltro? f, string? fuso)
    {
        // Pelos ids: tudo numa ida. Pelo filtro: primeiro as linhas, depois os detalhes delas (a lista com limite não pode mudar no meio).
        if (ids is not null && f is null)
        {
            if (ids.Count == 0) return new();
            await using var m = await c.QueryMultipleAsync(LinhasPorId + DetalhesPorId, new { loja, ids = ids.Distinct().ToArray() }, tx);
            return await Montar((await m.ReadAsync<AcontecimentoRow>()).ToList(), m);
        }
        var rows = (await c.QueryAsync<AcontecimentoRow>(ColunasDaLinha + @"
   AND (@ids::uuid[] IS NULL OR a.id = ANY(@ids))
   AND (@mes::date IS NULL OR a.mes_referencia = @mes
        OR EXISTS (SELECT 1 FROM gestao_lancamentos l WHERE l.estabelecimento_id = a.estabelecimento_id
                   AND l.acontecimento_id = a.id AND l.mes_referencia = @mes))
   AND (@dia::date IS NULL OR (a.data_fato AT TIME ZONE @fuso)::date BETWEEN @dia AND coalesce(@ate::date, @dia))
   AND (@modulo::text IS NULL OR a.modulo = @modulo)
   AND (@tipo::text IS NULL OR a.tipo = @tipo)
   AND (@origemTipo::text IS NULL OR a.origem_tipo = @origemTipo)
   AND (@origemId::text IS NULL OR a.origem_id = @origemId)
   AND (@de::timestamptz IS NULL OR a.data_fato >= @de)
   AND (@ateEm::timestamptz IS NULL OR a.data_fato <= @ateEm)
 ORDER BY a.data_fato DESC, a.registrado_em DESC, a.id DESC
 LIMIT @limite OFFSET @deslocamento;",
            new
            {
                loja, ids = ids?.ToArray(), mes = f?.Mes, dia = f?.Dia, ate = f?.Ate, fuso = fuso ?? "America/Sao_Paulo", modulo = f?.Modulo,
                tipo = f?.Tipo, origemTipo = f?.OrigemTipo, origemId = f?.OrigemId, limite = Math.Clamp(f?.Limite ?? 200, 1, 500),
                de = f?.De, ateEm = f?.AteEm, deslocamento = Math.Max(f?.Deslocamento ?? 0, 0)
            }, tx)).ToList();
        if (rows.Count == 0) return new();
        await using var d = await c.QueryMultipleAsync(DetalhesPorId, new { loja, ids = rows.Select(r => r.Id).ToArray() }, tx);
        return await Montar(rows, d);
    }

    private const string ColunasDaLinha = @"
SELECT a.id, a.tipo, a.modulo, a.data_fato, a.registrado_em, a.mes_referencia, a.responsavel_id, u.nome::text AS responsavel_nome,
       a.origem_tipo, a.origem_id, a.documento_chave, a.descricao, a.dados::text AS dados, a.corrige_id, a.correcao, a.motivo,
       a.valor_anterior, a.valor_novo, a.hash_conteudo
  FROM gestao_acontecimentos a
  LEFT JOIN usuario u ON u.id = a.responsavel_id
 WHERE a.estabelecimento_id = @loja";
    private const string LinhasPorId = ColunasDaLinha + " AND a.id = ANY(@ids) ORDER BY a.data_fato DESC, a.registrado_em DESC, a.id DESC;";
    private const string DetalhesPorId = $@"
SELECT {LancamentoColunas} FROM gestao_lancamentos_situacao s
 WHERE s.estabelecimento_id = @loja AND s.acontecimento_id = ANY(@ids) ORDER BY s.linha;
SELECT * FROM gestao_movimentos_estoque WHERE estabelecimento_id = @loja AND acontecimento_id = ANY(@ids) ORDER BY linha;
SELECT * FROM gestao_liquidacoes WHERE estabelecimento_id = @loja AND acontecimento_id = ANY(@ids);
SELECT corrige_id, id FROM gestao_acontecimentos WHERE estabelecimento_id = @loja AND corrige_id = ANY(@ids) ORDER BY registrado_em;";

    /// <summary>Junta as linhas aos detalhes de <see cref="DetalhesPorId"/> (lançamentos, movimentos, liquidações e correções, nesta ordem).</summary>
    private static async Task<List<AcontecimentoDto>> Montar(List<AcontecimentoRow> rows, SqlMapper.GridReader d)
    {
        var lancs = (await d.ReadAsync<LancamentoRow>()).ToLookup(l => l.AcontecimentoId);
        var movs = (await d.ReadAsync<MovimentoRow>()).ToLookup(m => m.AcontecimentoId);
        var liqs = (await d.ReadAsync<LiquidacaoRow>()).ToLookup(q => q.AcontecimentoId);
        var correcoes = (await d.ReadAsync<(Guid CorrigeId, Guid Id)>()).ToLookup(x => x.CorrigeId, x => x.Id);
        return rows.Select(r => new AcontecimentoDto(r.Id, r.Tipo, r.Modulo, r.DataFato, r.RegistradoEm, r.MesReferencia,
            r.ResponsavelId, r.ResponsavelNome, r.OrigemTipo == null ? null : new OrigemRef { Tipo = r.OrigemTipo, Id = r.OrigemId },
            r.DocumentoChave, r.Descricao, JsonDocument.Parse(r.Dados).RootElement.Clone(), r.CorrigeId, r.Correcao, r.Motivo,
            r.ValorAnterior, r.ValorNovo, correcoes[r.Id].ToList(), lancs[r.Id].Select(Dto).ToList(),
            movs[r.Id].Select(Dto).ToList(), liqs[r.Id].Select(Dto).ToList())).ToList();
    }

    public static async Task<List<LancamentoDto>> Lancamentos(NpgsqlConnection c, Guid loja, PeriodoFiltro f, string? fuso) =>
        (await c.QueryAsync<LancamentoRow>($@"
SELECT {LancamentoColunas} FROM gestao_lancamentos_situacao s
  JOIN gestao_acontecimentos a ON a.estabelecimento_id = s.estabelecimento_id AND a.id = s.acontecimento_id
 WHERE s.estabelecimento_id = @loja
   AND (@mes::date IS NULL OR s.mes_referencia = @mes OR date_trunc('month', s.data_vencimento)::date = @mes
        OR date_trunc('month', s.data_pagamento)::date = @mes)
   AND (@dia::date IS NULL OR s.data_pagamento BETWEEN @dia AND coalesce(@ate::date, @dia)
        OR s.data_vencimento BETWEEN @dia AND coalesce(@ate::date, @dia)
        OR (a.data_fato AT TIME ZONE @fuso)::date BETWEEN @dia AND coalesce(@ate::date, @dia))
   AND (@conta::uuid IS NULL OR s.conta_id = @conta OR s.conta_pagamento_id = @conta)
   AND (@status::text IS NULL OR s.status = @status)
   AND (@modulo::text IS NULL OR a.modulo = @modulo)
 ORDER BY coalesce(s.data_pagamento, s.data_vencimento, (a.data_fato AT TIME ZONE @fuso)::date) DESC, s.linha
 LIMIT @limite;",
            new
            {
                loja, mes = f.Mes, dia = f.Dia, ate = f.Ate, fuso = fuso ?? "America/Sao_Paulo", conta = f.ContaId, status = f.Status,
                modulo = f.Modulo, limite = Math.Clamp(f.Limite, 1, 1000)
            })).Select(Dto).ToList();

    public static async Task<List<MovimentoDto>> Movimentos(NpgsqlConnection c, Guid loja, PeriodoFiltro f, string? fuso) =>
        (await c.QueryAsync<MovimentoRow>(@"
SELECT m.* FROM gestao_movimentos_estoque m
 WHERE m.estabelecimento_id = @loja
   AND (@mes::date IS NULL OR m.mes_referencia = @mes)
   AND (@dia::date IS NULL OR (m.confirmado_em AT TIME ZONE @fuso)::date BETWEEN @dia AND coalesce(@ate::date, @dia))
   AND (@item::uuid IS NULL OR m.item_id = @item)
 ORDER BY m.confirmado_em DESC, m.linha LIMIT @limite;",
            new { loja, mes = f.Mes, dia = f.Dia, ate = f.Ate, fuso = fuso ?? "America/Sao_Paulo", item = f.ItemId, limite = Math.Clamp(f.Limite, 1, 1000) }))
        .Select(Dto).ToList();

    /// <summary>Saldo de cada conta = lancamentos ja pagos/recebidos nela + liquidacoes que entraram/sairam dela.</summary>
    public static async Task<List<ContaDto>> Contas(NpgsqlConnection c, Guid loja) =>
        (await c.QueryAsync<ContaRow>(@"
SELECT k.id, k.tipo, k.subtipo, k.nome, k.dia_fechamento, k.dia_vencimento, k.ativo,
       coalesce((SELECT sum(CASE l.sentido WHEN 'entrada' THEN l.valor ELSE -l.valor END) FROM gestao_lancamentos l
                  WHERE l.estabelecimento_id = k.estabelecimento_id AND l.conta_id = k.id AND l.status IN ('pago', 'recebido')), 0)
     + coalesce((SELECT sum(CASE l.sentido WHEN 'entrada' THEN q.valor ELSE -q.valor END) FROM gestao_liquidacoes q
                   JOIN gestao_lancamentos l ON l.estabelecimento_id = q.estabelecimento_id AND l.id = q.lancamento_id
                  WHERE q.estabelecimento_id = k.estabelecimento_id AND q.conta_id = k.id), 0)
     - CASE WHEN k.tipo = 'cartao_empresa' THEN coalesce((SELECT sum(s.valor) FROM gestao_lancamentos_situacao s
                  WHERE s.estabelecimento_id = k.estabelecimento_id AND s.conta_id = k.id AND s.status = 'a_pagar'), 0) ELSE 0 END
       AS saldo
  FROM gestao_contas k WHERE k.estabelecimento_id = @loja ORDER BY k.tipo, k.nome;", new { loja }))
        .Select(r => new ContaDto(r.Id, r.Tipo, r.Subtipo, r.Nome, r.DiaFechamento, r.DiaVencimento, r.Ativo, r.Saldo)).ToList();

    private static LancamentoDto Dto(LancamentoRow r) => new(r.Id, r.AcontecimentoId, r.Linha, r.ContaId, r.Natureza, r.Sentido,
        r.Valor, r.Status, r.StatusRegistro, r.MesReferencia, r.DataVencimento, r.DataPagamento, r.Parcela, r.Parcelas, r.FaturaMes,
        r.Categoria, r.Finalidade, r.Descricao, r.CorrigeLancamentoId, Natureza.ForaDaOperacao(r.Natureza));

    private static MovimentoDto Dto(MovimentoRow r) => new(r.Id, r.AcontecimentoId, r.Linha, r.ItemId, r.ItemNome, r.Quantidade,
        r.Unidade, r.Tipo, r.Motivo, r.MesReferencia, r.ConfirmadoPor, r.ConfirmadoEm, r.CorrigeMovimentoId);

    private static LiquidacaoDto Dto(LiquidacaoRow r) => new(r.Id, r.AcontecimentoId, r.LancamentoId, r.ContaId, r.Valor,
        r.DataPagamento, r.CorrigeLiquidacaoId);

    /// <summary>
    /// Despesas ainda a pagar com vencimento até <paramref name="ate"/>, de qualquer mês (inclui as atrasadas há meses), mais as
    /// correções que apontam para elas (para o valor líquido). Integração 6B: "vencendo em breve" sem limite de um mês.
    /// </summary>
    public static async Task<List<LancamentoDto>> DespesasEmAberto(NpgsqlConnection c, Guid loja, DateOnly ate) =>
        (await c.QueryAsync<LancamentoRow>($@"
WITH abertos AS (
    SELECT s.id FROM gestao_lancamentos_situacao s
     WHERE s.estabelecimento_id = @loja AND s.natureza = 'despesa' AND s.status = 'a_pagar'
       AND s.corrige_lancamento_id IS NULL AND s.data_vencimento <= @ate)
SELECT {LancamentoColunas} FROM gestao_lancamentos_situacao s
 WHERE s.estabelecimento_id = @loja AND (s.id IN (SELECT id FROM abertos) OR s.corrige_lancamento_id IN (SELECT id FROM abertos))
 ORDER BY s.data_vencimento NULLS LAST, s.linha
 LIMIT 1000;", new { loja, ate })).Select(Dto).ToList();
}
