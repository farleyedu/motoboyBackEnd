using System.Collections.Concurrent;
using System.Diagnostics;
using Npgsql;

namespace APIBack.ConsoleSql;

public sealed record ColunaResultado(string Nome, string Tipo);

/// <param name="Celulas">Texto como o PostgreSQL escreve; nulo é NULL.</param>
public sealed record ResultadoComando(int Linha, string Comando, IReadOnlyList<ColunaResultado>? Colunas,
    IReadOnlyList<string?[]>? Celulas, long Linhas, bool Cortado, long Ms);

public sealed record ErroExecucao(string Codigo, string Mensagem, int? Linha, string? Detalhe, string? Dica, string? Onde,
    bool Bloqueado, string? Regra, string? ComoLiberar);

public sealed record RespostaExecucao(string Modo, IReadOnlyList<ResultadoComando> Resultados, IReadOnlyList<string> Mensagens,
    ErroExecucao? Erro, long Ms, long LinhasAfetadas);

/// <summary>
/// Roda um script, comando por comando, numa conexão nova que é descartada no fim. Leitura usa o usuário que só lê
/// (<see cref="PapelDeLeitura"/>); completo usa a conexão principal e se comporta como o DBeaver (cada comando fora de BEGIN grava).
/// </summary>
public sealed class ExecutorSql(IConfiguration configuration, PapelDeLeitura leitura)
{
    private static readonly ConcurrentDictionary<Guid, CancellationTokenSource> Rodando = new();
    private static readonly SemaphoreSlim UmaPorVez = new(1, 1);
    private const string ComoAutorizar = "Clique em Autorizar alterações e confirme pelo seu WhatsApp (vale 2 horas).";

    public static bool Cancelar(Guid id)
    {
        if (!Rodando.TryGetValue(id, out var cts)) return false;
        try { cts.Cancel(); } catch (ObjectDisposedException) { return false; }
        return true;
    }

    public async Task<RespostaExecucao> ExecutarAsync(Guid id, string script, bool completo, int linhasMaximas, int segundos, int primeiraLinha, CancellationToken ct)
    {
        var comandos = SeparadorSql.Separar(script);
        if (comandos.Count == 0) throw new ConsoleSqlException("VAZIO", "Não há comando para rodar.");
        linhasMaximas = Math.Clamp(linhasMaximas, 1, ConsoleSqlRegras.LinhasMaximo);
        segundos = Math.Clamp(segundos, 1, ConsoleSqlRegras.SegundosMaximo);

        if (!await UmaPorVez.WaitAsync(0, ct))
            throw new ConsoleSqlException("OCUPADO", "Já há um script rodando. Cancele ou espere terminar.", 409);
        try
        {
            var conexao = completo
                ? new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"))
                    { Pooling = false, ApplicationName = "zippy-console-completo" }.ConnectionString
                : await leitura.ConexaoAsync(ct);

            // O limite é contado aqui e cancela no banco; um "SET statement_timeout" no script não o desliga.
            using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Rodando[id] = cancelamento;
            cancelamento.CancelAfter(TimeSpan.FromSeconds(segundos));
            return await RodarAsync(conexao, comandos, completo, linhasMaximas, segundos, primeiraLinha, cancelamento.Token, ct);
        }
        finally
        {
            Rodando.TryRemove(id, out _);
            UmaPorVez.Release();
        }
    }

    private static async Task<RespostaExecucao> RodarAsync(string conexao, IReadOnlyList<ComandoSql> comandos, bool completo,
        int linhasMaximas, int segundos, int primeiraLinha, CancellationToken limite, CancellationToken pedido)
    {
        var resultados = new List<ResultadoComando>();
        var mensagens = new List<string>();
        ErroExecucao? erro = null;
        long afetadas = 0, tamanho = 0;
        var relogio = Stopwatch.StartNew();
        var modo = completo ? "completo" : "leitura";

        await using var cx = new NpgsqlConnection(conexao);
        cx.Notice += (_, e) =>
        {
            if (mensagens.Count < 500) mensagens.Add($"{e.Notice.Severity}: {e.Notice.MessageText}");
        };

        ComandoSql? atual = null;
        try
        {
            await cx.OpenAsync(limite);

            async Task Interno(string sql)
            {
                await using var c = new NpgsqlCommand(sql, cx) { CommandTimeout = 0 };
                await c.ExecuteNonQueryAsync(limite);
            }

            // A consulta logo depois do BEGIN tira a "foto" da transação: dali em diante o script não consegue passá-la para escrita.
            async Task AbrirLeitura() { await Interno("BEGIN READ ONLY"); await Interno("SELECT 1"); }

            if (!completo) await AbrirLeitura();

            foreach (var comando in comandos)
            {
                atual = comando;
                var p1 = comando.Palavras.Count > 0 ? comando.Palavras[0] : "";
                var p2 = comando.Palavras.Count > 1 ? comando.Palavras[1] : "";
                var linha = comando.Linha + primeiraLinha - 1;

                if (p1 == "COPY" && comando.Palavras.Contains("STDIN"))
                {
                    erro = new ErroExecucao("NAO_SUPORTADO", "COPY ... FROM STDIN não é suportado nesta tela.", linha, null,
                        "Use INSERT.", null, true, "A tela não tem como enviar o fluxo de dados do COPY.", null);
                    break;
                }

                if (!completo)
                {
                    if (p1 == "BEGIN" || (p1 == "START" && p2 == "TRANSACTION"))
                    {
                        mensagens.Add($"Linha {linha}: {p1} ignorado, a leitura já roda dentro de uma transação somente leitura.");
                        continue;
                    }
                    var volta = p1 == "ROLLBACK" && !comando.Palavras.Contains("TO");
                    if (volta || p1 == "ABORT")
                    {
                        await Interno("ROLLBACK");
                        await AbrirLeitura();
                        continue;
                    }
                    if (p1 is "COMMIT" or "END" || (p1 == "PREPARE" && p2 == "TRANSACTION"))
                    {
                        erro = Bloqueio(linha, $"{p1} é bloqueado no modo de leitura.", "Sem autorização nada é confirmado no banco.");
                        break;
                    }
                }

                var inicio = relogio.ElapsedMilliseconds;
                await using var cmd = new NpgsqlCommand(comando.Texto, cx) { CommandTimeout = 0, AllResultTypesAreUnknown = true };
                await using var leitor = await cmd.ExecuteReaderAsync(limite);
                List<ColunaResultado>? colunas = null;
                List<string?[]>? celulas = null;
                long total = 0;
                var cortado = false;
                if (leitor.FieldCount > 0)
                {
                    colunas = Enumerable.Range(0, leitor.FieldCount)
                        .Select(i => new ColunaResultado(leitor.GetName(i), leitor.GetDataTypeName(i))).ToList();
                    celulas = new List<string?[]>();
                }
                do
                {
                    while (await leitor.ReadAsync(limite))
                    {
                        total++;
                        if (celulas == null) continue;
                        if (celulas.Count >= linhasMaximas || tamanho >= ConsoleSqlRegras.RespostaMaxima) { cortado = true; continue; }
                        var valores = new string?[leitor.FieldCount];
                        for (var i = 0; i < valores.Length; i++)
                        {
                            if (await leitor.IsDBNullAsync(i, limite)) continue;
                            var v = leitor.GetString(i);
                            if (v.Length > ConsoleSqlRegras.CelulaMaxima) { v = v[..ConsoleSqlRegras.CelulaMaxima]; cortado = true; }
                            valores[i] = v;
                            tamanho += v.Length;
                        }
                        celulas.Add(valores);
                    }
                } while (await leitor.NextResultAsync(limite));
                await leitor.CloseAsync();

                var linhas = colunas != null ? total : Math.Max(0, (long)leitor.RecordsAffected);
                if (p1 is "INSERT" or "UPDATE" or "DELETE" or "MERGE" || (colunas == null && leitor.RecordsAffected > 0))
                    afetadas += Math.Max(0, (long)leitor.RecordsAffected);
                var rotulo = string.Join(' ', comando.Palavras.Take(p1 is "CREATE" or "ALTER" or "DROP" ? 3 : 1));
                if (resultados.Count < 500)
                    resultados.Add(new ResultadoComando(linha, rotulo, colunas, celulas, linhas, cortado, relogio.ElapsedMilliseconds - inicio));
            }

            if (completo && erro == null && cx.FullState.HasFlag(System.Data.ConnectionState.Open) && TerminaEmTransacao(comandos))
                mensagens.Add("O script terminou com uma transação aberta (BEGIN sem COMMIT): ela foi desfeita.");
        }
        catch (PostgresException ex)
        {
            erro = Traduzir(ex, atual, primeiraLinha, completo);
        }
        catch (OperationCanceledException) when (!pedido.IsCancellationRequested)
        {
            var estourou = relogio.Elapsed.TotalSeconds >= segundos;
            erro = new ErroExecucao(estourou ? "TEMPO_ESGOTADO" : "CANCELADO",
                estourou ? $"O script passou do limite de {segundos} s e foi cancelado." : "Execução cancelada.",
                atual == null ? null : atual.Linha + primeiraLinha - 1, null, null, null, estourou,
                estourou ? "Limite de tempo por execução." : null,
                estourou ? $"Aumente o limite de tempo (máximo {ConsoleSqlRegras.SegundosMaximo} s) ou divida o script." : null);
        }
        catch (NpgsqlException ex)
        {
            erro = new ErroExecucao("CONEXAO", ex.Message, atual == null ? null : atual.Linha + primeiraLinha - 1, null, null, null, false, null, null);
        }

        // Fechar sem pool descarta a sessão: transação aberta, tabela temporária e SET morrem aqui.
        return new RespostaExecucao(modo, resultados, mensagens, erro, relogio.ElapsedMilliseconds, afetadas);
    }

    private static bool TerminaEmTransacao(IReadOnlyList<ComandoSql> comandos)
    {
        var aberta = false;
        foreach (var c in comandos)
        {
            var p = c.Palavras.Count > 0 ? c.Palavras[0] : "";
            if (p is "BEGIN" or "START") aberta = true;
            else if (p is "COMMIT" or "END" or "ABORT" || (p == "ROLLBACK" && !c.Palavras.Contains("TO"))) aberta = false;
        }
        return aberta;
    }

    private static ErroExecucao Bloqueio(int linha, string mensagem, string regra) =>
        new("PRECISA_AUTORIZACAO", mensagem, linha, null, null, null, true, regra, ComoAutorizar);

    private static ErroExecucao Traduzir(PostgresException ex, ComandoSql? comando, int primeiraLinha, bool completo)
    {
        int? linha = null;
        if (comando != null)
        {
            var extra = ex.Position > 0 ? comando.Texto.Take(Math.Min(comando.Texto.Length, ex.Position - 1)).Count(c => c == '\n') : 0;
            linha = comando.Linha + primeiraLinha - 1 + extra;
        }
        string? regra = null, como = null;
        var codigo = ex.SqlState;
        if (!completo && ex.SqlState == "25006")
        {
            regra = "Sem autorização o banco só aceita leitura (transação somente leitura).";
            como = ComoAutorizar;
        }
        else if (!completo && ex.SqlState == "42501")
        {
            regra = "O usuário de leitura do banco não tem essa permissão: ele não grava e não vê colunas de senha, token ou cifradas " +
                    "(por isso SELECT * falha em tabela que as tem: liste as colunas).";
            como = "Liste só as colunas permitidas (a aba Esquema monta o SELECT) ou autorize as alterações.";
        }
        return new ErroExecucao(codigo, ex.MessageText, linha, ex.Detail, ex.Hint, ex.Where, regra != null, regra, como);
    }
}
