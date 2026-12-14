using APIBack.Acontecimentos;
using System.Text.Json;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Conferência física + digital do fechamento (docs/caixa-fechamento/CONTRATO.md no zippy-admin). A contagem e o fechamento calculam o
/// esperado pela MESMA função (<see cref="CalcularConferencia"/>): a gaveta é o saldo do livro e as formas digitais saem da fita da janela
/// real do caixa. Toda contagem fica gravada (sequência, cega, substituída) e nunca é apagada.
/// </summary>
public sealed partial class CaixaService
{
    private sealed record ConferenciaAgora(decimal Esperado, IReadOnlyDictionary<string, FormaDigitalDaContagem> Digital, decimal IfoodOnline,
        IReadOnlyList<string> Avisos, IReadOnlyList<LinhaFita> Fita);

    /// <summary>Esperado da gaveta e esperado digital (por forma, com pedidos) agora, mais os avisos de saúde do caixa.</summary>
    private async Task<ConferenciaAgora> CalcularConferencia(NpgsqlConnection c, Guid loja, DateOnly hoje, DiaRow row, CancellationToken ct)
    {
        var contas = await ContasDoCaixa(c, loja, null, ct);
        var esperadoTarefa = Saldo(loja, contas.Gaveta, ct); // conexão própria: anda junto com a fita
        var (inicio, fim) = await JanelaDoCaixa(c, loja, row, ct);
        var fita = await Fita(loja, hoje, contas.Gaveta, ct, inicio: inicio, fim: fim);
        var (digital, ifoodOnline) = CaixaRegras.DigitalDaFita(fita);
        var avisos = await AvisosDoCaixa(c, loja, fita, inicio, fim);
        return new ConferenciaAgora(await esperadoTarefa, digital, ifoodOnline, avisos, fita);
    }

    /// <summary>
    /// Saúde do caixa para a tela avisar em vez de o pagamento sumir: falta a conta "Maquininha a conciliar" (migração não aplicada),
    /// vendas digitais que ficaram sem conta (pendência <c>sem_conta_maquininha</c>) e linhas digitais sem forma conhecida.
    /// </summary>
    private async Task<IReadOnlyList<string>> AvisosDoCaixa(NpgsqlConnection c, Guid loja, IReadOnlyList<LinhaFita> fita, DateTimeOffset? inicio, DateTimeOffset? fim)
    {
        var avisos = new List<string>();
        var semConta = await ContaRecebivel(c, null, loja, "maquininha") is null
            && await ContaRecebivel(c, null, loja, APIBack.GestaoLogica.Vendas.VendaDoPedido.SubtipoAConciliar) is null;
        if (semConta)
        {
            logger?.LogWarning("Caixa {Loja}: não existe conta de maquininha nem 'Maquininha a conciliar' (migração do Caixa não aplicada?).", loja);
            avisos.Add("A loja não tem a conta \"Maquininha a conciliar\": Pix e cartão pagos não entram na conferência. Aplique a migração do Caixa.");
        }
        // Diz quais vendas são (prompt 26, item 8): sem o número, o aviso parecia falso quando a única venda digital à vista estava certa.
        var vendasSemConta = inicio is null ? new List<string?>() : (await c.QueryAsync<string?>(@"
SELECT CASE WHEN a.origem_tipo = 'pedido' THEN a.origem_id END FROM gestao_acontecimentos a
 WHERE a.estabelecimento_id = @loja AND a.tipo = 'venda' AND a.corrige_id IS NULL AND a.data_fato >= @inicio AND a.data_fato <= @fim
   AND to_jsonb(a.dados) @> CAST('{""pendencias"":[""sem_conta_maquininha""]}' AS jsonb)
   -- Venda desfeita não falta no esperado: não avisa dela.
   AND NOT EXISTS (SELECT 1 FROM gestao_acontecimentos e WHERE e.estabelecimento_id = a.estabelecimento_id AND e.corrige_id = a.id AND e.correcao = 'estorno')
   -- A pendência também marca a venda que caiu em ""Maquininha a conciliar"" (essa está no esperado): só conta a que ficou sem conta.
   AND EXISTS (SELECT 1 FROM gestao_lancamentos l WHERE l.estabelecimento_id = a.estabelecimento_id AND l.acontecimento_id = a.id
                  AND l.natureza = 'receita' AND l.conta_id IS NULL AND l.descricao IN ('Pagamento: pix', 'Pagamento: deb', 'Pagamento: cre'))",
            new { loja, inicio, fim = fim ?? _relogio.GetUtcNow() })).ToList();
        if (vendasSemConta.Count > 0)
        {
            var numeros = vendasSemConta.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => $"#{n}").ToList();
            var quais = numeros.Count == 0 ? "" : $" ({(numeros.Count == 1 ? "pedido" : "pedidos")} {string.Join(", ", numeros.Take(5))}{(numeros.Count > 5 ? "…" : "")})";
            avisos.Add(vendasSemConta.Count == 1 ? $"1 venda em Pix/cartão{quais} ficou sem conta de maquininha e não está no esperado."
                : $"{vendasSemConta.Count} vendas em Pix/cartão{quais} ficaram sem conta de maquininha e não estão no esperado.");
        }
        var semForma = fita.Count(l => l.Pendencia is not null);
        if (semForma > 0)
            avisos.Add($"{semForma} linha(s) digital(is) sem forma conhecida ficaram fora da conferência.");
        return avisos;
    }

    /// <summary>Início do ciclo de contagem: abertura do caixa, ou a última devolução do gerente (começa um ciclo novo).</summary>
    private static DateTime InicioDoCiclo(DiaRow row) =>
        new[] { row.AbertoEm, row.CicloDesde ?? row.AbertoEm, row.DevolvidoEm ?? row.AbertoEm }.Max();

    private sealed record ContagemGravada(Guid Id, int Sequencia, bool Cega, decimal Contado, decimal Esperado, string? Digital);

    /// <summary>A última contagem de conferência não substituída do ciclo (a única que o fechamento aceita).</summary>
    private static Task<ContagemGravada?> UltimaDoCiclo(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, DateOnly dia) =>
        c.QuerySingleOrDefaultAsync<ContagemGravada?>(@"
SELECT k.id AS Id, k.sequencia AS Sequencia, k.cega AS Cega, k.contado AS Contado, k.esperado AS Esperado, k.digital::text AS Digital
  FROM gestao_caixa_contagens k
 WHERE k.estabelecimento_id = @loja AND k.dia = @dia AND k.etapa = 'conferencia' AND k.substituida_em IS NULL
   AND k.em >= (SELECT greatest(d.aberto_em, coalesce(d.ciclo_desde, d.aberto_em), coalesce(d.devolvido_em, d.aberto_em))
                  FROM gestao_caixa_dias d WHERE d.estabelecimento_id = k.estabelecimento_id AND d.dia = k.dia)
 ORDER BY k.em DESC, k.id DESC LIMIT 1", new { loja, dia = dia.ToDateTime(TimeOnly.MinValue) }, tx);

    /// <summary>
    /// As contagens do turno (desde a abertura ou o último desfazer), da mais antiga à mais nova, para o gerente e o histórico: a devolução
    /// não apaga nada. Contagem às cegas que não é a primeira vem depois de uma devolução, então a anterior foi a devolvida. O operador
    /// continua às cegas porque a contagem que vale e a sequência usam o ciclo desde a devolução (<see cref="UltimaDoCiclo"/>).
    /// </summary>
    private static async Task<IReadOnlyList<ContagemResumo>> ContagensDoCiclo(NpgsqlConnection c, Guid loja, DiaRow row)
    {
        var lista = (await c.QueryAsync<(int Sequencia, bool Cega, int Por, string? PorNome, DateTime Em, decimal Contado, decimal Esperado)>(@"
SELECT k.sequencia, k.cega, k.por, u.nome::text, k.em, k.contado, k.esperado
  FROM gestao_caixa_contagens k LEFT JOIN usuario u ON u.id = k.por
 WHERE k.estabelecimento_id = @loja AND k.dia = @dia AND k.etapa = 'conferencia' AND k.em >= @desde
 ORDER BY k.em, k.id", new { loja, dia = row.Dia, desde = new[] { row.AbertoEm, row.CicloDesde ?? row.AbertoEm }.Max() }))
            .Select(k => new ContagemResumo(k.Sequencia, k.Cega, k.Por, k.PorNome, Utc(k.Em), k.Contado, k.Esperado)).ToList();
        for (var i = 1; i < lista.Count; i++)
        {
            if (!lista[i].Cega) continue;
            var devolucao = row.DevolvidoEm is { } em && Utc(em) >= lista[i - 1].Em && Utc(em) <= lista[i].Em ? DevolucaoDe(row) : null;
            lista[i - 1] = lista[i - 1] with { Devolvida = true, Devolucao = devolucao };
        }
        return lista;
    }

    /// <summary>
    /// Grava uma contagem. <c>conferencia</c>: sequência = contagens do ciclo + 1, cega só a primeira, e a anterior recebe <c>substituida_em</c>.
    /// <c>fechamento</c>: é o registro do envio/fechamento e repete a sequência da contagem que ele usou (não substitui nada).
    /// </summary>
    private static async Task<(Guid Id, int Sequencia, bool Cega)> GravarContagem(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, DateOnly dia,
        int usuario, ContagemCaixa contagem, decimal contado, decimal esperado, string etapa,
        IReadOnlyDictionary<string, FormaDigitalDaContagem>? digital = null)
    {
        await using var propria = tx is null ? await c.BeginTransactionAsync() : null;
        var t = tx ?? propria!;
        // Duas contagens ao mesmo tempo (dois aparelhos): uma de cada vez por loja, senão a sequência se repete.
        await c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@chave, 0))", new { chave = $"caixa:{loja}" }, t);
        var diaDb = dia.ToDateTime(TimeOnly.MinValue);
        var desde = await c.ExecuteScalarAsync<DateTime?>(@"SELECT greatest(aberto_em, coalesce(ciclo_desde, aberto_em), coalesce(devolvido_em, aberto_em))
  FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND dia = @dia", new { loja, dia = diaDb }, t) ?? DateTime.UtcNow.AddYears(-1);
        int sequencia;
        bool cega;
        if (etapa == "conferencia")
        {
            // A sequência segue no turno inteiro (devolver ou desfazer não volta para a 1ª). Às cegas só a primeira do ciclo, e não
            // depois de desfazer o fechamento: quem desfez já viu o esperado. Depois de uma devolução o operador conta às cegas de novo.
            var marcos = await c.QuerySingleAsync<(DateTime AbertoEm, DateTime? CicloDesde, DateTime? DevolvidoEm)>(@"
SELECT aberto_em, ciclo_desde, devolvido_em FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND dia = @dia", new { loja, dia = diaDb }, t);
            var (noTurno, noCiclo) = await c.QuerySingleAsync<(int, int)>(@"SELECT
  count(*) FILTER (WHERE em >= @turno)::int, count(*) FILTER (WHERE em >= @desde)::int
  FROM gestao_caixa_contagens WHERE estabelecimento_id = @loja AND dia = @dia AND etapa = 'conferencia'",
                new { loja, dia = diaDb, desde, turno = marcos.AbertoEm }, t);
            sequencia = noTurno + 1;
            var desfeito = marcos.CicloDesde is { } ciclo && ciclo > marcos.AbertoEm && (marcos.DevolvidoEm is null || marcos.DevolvidoEm < ciclo);
            cega = noCiclo == 0 && !desfeito;
            await c.ExecuteAsync(@"UPDATE gestao_caixa_contagens SET substituida_em = now()
 WHERE estabelecimento_id = @loja AND dia = @dia AND etapa = 'conferencia' AND substituida_em IS NULL AND em >= @desde", new { loja, dia = diaDb, desde }, t);
        }
        else
        {
            var ultima = await c.QuerySingleOrDefaultAsync<(int Sequencia, bool Cega)?>(@"SELECT sequencia, cega FROM gestao_caixa_contagens
 WHERE estabelecimento_id = @loja AND dia = @dia AND etapa = 'conferencia' AND em >= @desde ORDER BY em DESC, id DESC LIMIT 1",
                new { loja, dia = diaDb, desde }, t);
            (sequencia, cega) = ultima ?? (1, true);
        }
        var id = Guid.NewGuid();
        await c.ExecuteAsync(@"
INSERT INTO gestao_caixa_contagens (id, estabelecimento_id, dia, por, em, notas, moedas, contado, esperado, etapa, sequencia, cega, digital)
VALUES (@id, @loja, @dia, @usuario, now(), CAST(@notas AS jsonb), @Moedas, @contado, @esperado, @etapa, @sequencia, @cega, CAST(@digital AS jsonb))", new
        {
            id, loja, dia = diaDb, usuario, notas = JsonSerializer.Serialize(contagem.Notas ?? new Dictionary<int, int>()), contagem.Moedas, contado,
            esperado, etapa, sequencia, cega,
            digital = digital is null ? null : JsonSerializer.Serialize(FormaCaixa.Maquininha.ToDictionary(f => f, f => digital[f].Esperado)),
        }, t);
        if (propria is not null) await propria.CommitAsync();
        return (id, sequencia, cega);
    }

    /// <summary>Resposta de contagem/ESPERADO_MUDOU: a gaveta e o digital no formato do CONTRATO.</summary>
    private static ConferenciaDaContagem Resposta(ConferenciaAgora conf, decimal contado, Guid? contagemId, int sequencia, bool cega) =>
        new(conf.Esperado, contado, CaixaRegras.Diferenca(conf.Esperado, contado), contagemId, sequencia, cega, conf.Digital, conf.IfoodOnline, conf.Avisos);

    /// <summary>
    /// Regras 1 e 2 do CONTRATO: <c>contagemId</c> é a última contagem do ciclo (<c>409 CONTAGEM_DESATUALIZADA</c>) e o esperado não mudou desde
    /// ela (<c>409 ESPERADO_MUDOU</c>, com os valores novos). Nada é fechado nos dois casos.
    /// </summary>
    private async Task ValidarContagemDoFechamento(NpgsqlConnection c, Guid loja, DateOnly hoje, Guid contagemId, decimal contado, ConferenciaAgora conf)
    {
        var ultima = await UltimaDoCiclo(c, null, loja, hoje);
        if (ultima is null || ultima.Id != contagemId || ultima.Contado != contado)
            throw new GestaoException("CONTAGEM_DESATUALIZADA", "A contagem mudou depois dessa conferência: conte de novo antes de fechar.", 409);
        var digitalAntes = ultima.Digital is null ? null : JsonSerializer.Deserialize<Dictionary<string, decimal>>(ultima.Digital, Json);
        var mudou = ultima.Esperado != conf.Esperado
            || (digitalAntes is not null && FormaCaixa.Maquininha.Any(f => CaixaRegras.R2(digitalAntes.GetValueOrDefault(f)) != conf.Digital[f].Esperado));
        if (mudou)
            throw new GestaoException("ESPERADO_MUDOU", "O esperado mudou desde a sua contagem: confira os valores novos e conte de novo.", 409,
                Resposta(conf, contado, null, ultima.Sequencia, false));
    }

    private static Dictionary<string, decimal> InformadoLegado(IReadOnlyDictionary<string, ConferenciaDigitalForma> d) =>
        d.ToDictionary(k => k.Key, k => k.Value.Informado ?? 0m);

    private static Dictionary<string, ConferenciaDigitalForma>? LerConferenciaDigital(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<Dictionary<string, ConferenciaDigitalForma>>(json, Json);
}
