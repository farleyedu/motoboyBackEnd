using System.Collections.Concurrent;
using Dapper;
using Npgsql;

namespace APIBack.Repository;

/// <summary>
/// "Esta migração já foi aplicada?" sem perguntar ao banco a cada requisição. Só o "sim" fica guardado (tabela não some de um banco em
/// uso); enquanto falta, pergunta de novo, então a API publicada antes da migração passa a usá-la sem reiniciar. A chave inclui a conexão:
/// bancos ou esquemas diferentes no mesmo processo (testes) não se misturam.
/// </summary>
internal static class SondaDeEsquema
{
    private static readonly ConcurrentDictionary<(string Conexao, string Objeto), byte> Presentes = new();

    /// <summary>Verdadeiro quando todas as tabelas (ou views) existem. No máximo uma ida ao banco.</summary>
    public static async ValueTask<bool> TabelasAsync(NpgsqlConnection c, NpgsqlTransaction? tx, CancellationToken ct, params string[] tabelas)
    {
        var faltam = tabelas.Where(t => !Presentes.ContainsKey((c.ConnectionString, t))).ToArray();
        if (faltam.Length == 0) return true;
        var achadas = (await c.QueryAsync<string>(new CommandDefinition(
            "SELECT t FROM unnest(@faltam::text[]) AS t WHERE to_regclass(t) IS NOT NULL;", new { faltam }, tx, cancellationToken: ct))).ToList();
        foreach (var t in achadas) Presentes[(c.ConnectionString, t)] = 1;
        return achadas.Count == faltam.Length;
    }

    public static ValueTask<bool> TabelaAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string tabela, CancellationToken ct = default) =>
        TabelasAsync(c, tx, ct, tabela);

    /// <summary>Verdadeiro quando a tabela tem a coluna, no esquema atual.</summary>
    public static async ValueTask<bool> ColunaAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string tabela, string coluna, CancellationToken ct = default)
    {
        var chave = (c.ConnectionString, tabela + "." + coluna);
        if (Presentes.ContainsKey(chave)) return true;
        var ha = await c.ExecuteScalarAsync<bool>(new CommandDefinition(@"SELECT EXISTS (SELECT 1 FROM information_schema.columns
 WHERE table_schema = current_schema() AND table_name = @tabela AND column_name = @coluna);", new { tabela, coluna }, tx, cancellationToken: ct));
        if (ha) Presentes[chave] = 1;
        return ha;
    }
}
