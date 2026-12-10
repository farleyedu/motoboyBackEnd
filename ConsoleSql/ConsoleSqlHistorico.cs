using Dapper;
using Npgsql;

namespace APIBack.ConsoleSql;

public sealed record ExecucaoResumo(Guid Id, int UsuarioId, string UsuarioNome, DateTime Quando, string Modo, string Script,
    string Estado, int? DuracaoMs, long? Linhas, string? Erro);

/// <summary>Quem rodou, quando, o quê e o resultado. Gravado ANTES de rodar; os dados devolvidos não são guardados.</summary>
public sealed class ConsoleSqlHistorico(NpgsqlDataSource banco, ILogger<ConsoleSqlHistorico> logger)
{
    public async Task IniciarAsync(Guid id, int usuario, string nome, string modo, string script, CancellationToken ct)
    {
        await using var cx = await banco.OpenConnectionAsync(ct);
        await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO console_sql_execucao (id, usuario_id, usuario_nome, modo, script) VALUES (@id, @usuario, @nome, @modo, @script);",
            new { id, usuario, nome, modo, script }, cancellationToken: ct));
        // Segunda trilha, fora do banco: um script autorizado pode apagar a tabela, não o log do servidor.
        logger.LogWarning("[console-sql] ev=executar execucao={Id} usuario={Usuario} modo={Modo} script={Script}",
            id, usuario, modo, script.Length > 2000 ? script[..2000] + "…" : script);
    }

    public async Task ConcluirAsync(Guid id, string estado, long ms, long linhas, string? erro)
    {
        logger.LogWarning("[console-sql] ev=fim execucao={Id} estado={Estado} ms={Ms} linhas={Linhas} erro={Erro}", id, estado, ms, linhas, erro);
        try
        {
            await using var cx = await banco.OpenConnectionAsync(CancellationToken.None);
            await cx.ExecuteAsync("UPDATE console_sql_execucao SET estado = @estado, duracao_ms = @ms, linhas = @linhas, erro = @erro WHERE id = @id;",
                new { id, estado, ms = (int)Math.Min(ms, int.MaxValue), linhas, erro });
        }
        catch (Exception ex)
        {
            // O próprio script pode ter apagado ou travado a tabela: o log do servidor já registrou.
            logger.LogError(ex, "[console-sql] não foi possível completar o histórico {Id}", id);
        }
    }

    public async Task<IReadOnlyList<ExecucaoResumo>> ListarAsync(CancellationToken ct)
    {
        await using var cx = await banco.OpenConnectionAsync(ct);
        return (await cx.QueryAsync<ExecucaoResumo>(new CommandDefinition(@"
SELECT id AS Id, usuario_id AS UsuarioId, usuario_nome AS UsuarioNome, quando AS Quando, modo AS Modo, left(script, 20000) AS Script,
       estado AS Estado, duracao_ms AS DuracaoMs, linhas AS Linhas, erro AS Erro
  FROM console_sql_execucao ORDER BY quando DESC LIMIT 100;", cancellationToken: ct))).AsList();
    }
}
