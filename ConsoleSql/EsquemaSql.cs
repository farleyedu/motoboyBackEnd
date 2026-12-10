using Dapper;
using Npgsql;

namespace APIBack.ConsoleSql;

public sealed record TabelaResumo(string Esquema, string Nome, string Tipo, long LinhasAprox, int Colunas);
public sealed record ColunaEsquema(string Nome, string Tipo, bool Nulo, string? Padrao, bool Pk, bool Protegida);
public sealed record ChaveEstrangeira(string Nome, string Esquema, string Tabela, string[] Colunas,
    string EsquemaDestino, string TabelaDestino, string[] ColunasDestino, string Definicao);
public sealed record ItemDefinicao(string Nome, string Definicao, bool Ativo);
public sealed record TabelaDetalhe(TabelaResumo Tabela, IReadOnlyList<ColunaEsquema> Colunas, IReadOnlyList<ChaveEstrangeira> Referencia,
    IReadOnlyList<ChaveEstrangeira> ReferenciadaPor, IReadOnlyList<ItemDefinicao> Indices, IReadOnlyList<ItemDefinicao> Gatilhos);

/// <summary>Só a estrutura (catálogo do PostgreSQL), nunca dados das tabelas. As consultas são fixas.</summary>
public sealed class EsquemaSql(NpgsqlDataSource banco)
{
    private const string Resumo = @"
SELECT n.nspname::text AS Esquema, c.relname::text AS Nome,
       CASE c.relkind WHEN 'v' THEN 'visão' WHEN 'm' THEN 'visão materializada' ELSE 'tabela' END AS Tipo,
       GREATEST(COALESCE(s.n_live_tup, 0), c.reltuples::bigint, 0) AS LinhasAprox,
       (SELECT COUNT(*)::int FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped) AS Colunas
  FROM pg_class c
  JOIN pg_namespace n ON n.oid = c.relnamespace
  LEFT JOIN pg_stat_user_tables s ON s.relid = c.oid
 WHERE c.relkind IN ('r','p','v','m','f') AND n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg\_%'";

    public async Task<IReadOnlyList<TabelaResumo>> TabelasAsync(CancellationToken ct)
    {
        await using var cx = await banco.OpenConnectionAsync(ct);
        return (await cx.QueryAsync<TabelaResumo>(new CommandDefinition(Resumo + " ORDER BY 1, 2;", cancellationToken: ct))).AsList();
    }

    public async Task<TabelaDetalhe?> TabelaAsync(string esquema, string nome, CancellationToken ct)
    {
        await using var cx = await banco.OpenConnectionAsync(ct);
        CommandDefinition C(string sql, object p) => new(sql, p, cancellationToken: ct);
        var resumo = await cx.QueryFirstOrDefaultAsync<TabelaResumo>(C(Resumo + " AND n.nspname = @esquema AND c.relname = @nome;", new { esquema, nome }));
        if (resumo == null) return null;
        var p = new { esquema, nome };
        const string Alvo = "(SELECT c.oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = @esquema AND c.relname = @nome)";

        var colunas = (await cx.QueryAsync<(string Nome, string Tipo, bool Nulo, string? Padrao, bool Pk)>(C($@"
SELECT a.attname::text, format_type(a.atttypid, a.atttypmod), NOT a.attnotnull, pg_get_expr(d.adbin, d.adrelid),
       EXISTS (SELECT 1 FROM pg_index i WHERE i.indrelid = a.attrelid AND i.indisprimary AND a.attnum = ANY(i.indkey))
  FROM pg_attribute a
  LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
 WHERE a.attrelid = {Alvo} AND a.attnum > 0 AND NOT a.attisdropped
 ORDER BY a.attnum;", p))).Select(c => new ColunaEsquema(c.Nome, c.Tipo, c.Nulo, c.Padrao, c.Pk, ConsoleSqlRegras.ColunaSensivel(c.Nome))).ToList();

        string Chaves(string filtro) => $@"
SELECT k.conname::text AS Nome, n.nspname::text AS Esquema, c.relname::text AS Tabela,
       ARRAY(SELECT a.attname::text FROM unnest(k.conkey) WITH ORDINALITY u(n, i) JOIN pg_attribute a ON a.attrelid = k.conrelid AND a.attnum = u.n ORDER BY u.i) AS Colunas,
       nd.nspname::text AS EsquemaDestino, d.relname::text AS TabelaDestino,
       ARRAY(SELECT a.attname::text FROM unnest(k.confkey) WITH ORDINALITY u(n, i) JOIN pg_attribute a ON a.attrelid = k.confrelid AND a.attnum = u.n ORDER BY u.i) AS ColunasDestino,
       pg_get_constraintdef(k.oid) AS Definicao
  FROM pg_constraint k
  JOIN pg_class c ON c.oid = k.conrelid JOIN pg_namespace n ON n.oid = c.relnamespace
  JOIN pg_class d ON d.oid = k.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
 WHERE k.contype = 'f' AND {filtro} = {Alvo}
 ORDER BY 3, 1;";

        async Task<List<ChaveEstrangeira>> Fks(string filtro) => (await cx.QueryAsync(C(Chaves(filtro), p))).Select(r => new ChaveEstrangeira(
            (string)r.nome, (string)r.esquema, (string)r.tabela, (string[])r.colunas,
            (string)r.esquemadestino, (string)r.tabeladestino, (string[])r.colunasdestino, (string)r.definicao)).ToList();

        var indices = (await cx.QueryAsync<(string Nome, string Definicao, bool Ativo)>(C($@"
SELECT i.relname::text, pg_get_indexdef(x.indexrelid), x.indisvalid
  FROM pg_index x JOIN pg_class i ON i.oid = x.indexrelid
 WHERE x.indrelid = {Alvo} ORDER BY 1;", p))).Select(i => new ItemDefinicao(i.Nome, i.Definicao, i.Ativo)).ToList();

        var gatilhos = (await cx.QueryAsync<(string Nome, string Definicao, bool Ativo)>(C($@"
SELECT t.tgname::text, pg_get_triggerdef(t.oid), t.tgenabled <> 'D'
  FROM pg_trigger t WHERE t.tgrelid = {Alvo} AND NOT t.tgisinternal ORDER BY 1;", p))).Select(i => new ItemDefinicao(i.Nome, i.Definicao, i.Ativo)).ToList();

        return new TabelaDetalhe(resumo, colunas, await Fks("k.conrelid"), await Fks("k.confrelid"), indices, gatilhos);
    }
}
