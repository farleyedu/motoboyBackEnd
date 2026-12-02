using System.Collections.Concurrent;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace APIBack.Atendimento.Chat;

/// <summary>
/// A migração 20261221_01 já foi aplicada neste banco? Só guarda o "sim": enquanto ausente, reconsulta, e o recebimento e o envio de
/// mensagens seguem como antes dela.
/// </summary>
public static class ChatSchema
{
    private static readonly ConcurrentDictionary<string, bool> Prontos = new();

    public static async Task<bool> ProntoAsync(NpgsqlConnection cx, NpgsqlTransaction? tx = null)
    {
        var chave = cx.ConnectionString;
        if (Prontos.ContainsKey(chave)) return true;
        var pronto = await cx.ExecuteScalarAsync<bool>(@"
SELECT to_regclass('mensagem_midia') IS NOT NULL AND to_regclass('mensagem_reacao') IS NOT NULL AND to_regclass('mensagem_envio') IS NOT NULL
   AND to_regclass('chat_arquivo') IS NOT NULL AND to_regclass('pedido_evento') IS NOT NULL
   AND (SELECT COUNT(*) FROM information_schema.columns
         WHERE table_schema = current_schema()
           AND ((table_name = 'mensagens' AND column_name IN ('autor_tipo', 'resposta_a', 'resposta_provedor'))
             OR (table_name = 'conversas' AND column_name IN ('humano_desde', 'humano_origem'))
             OR (table_name = 'pedido' AND column_name IN ('pronto_em', 'pronto_por')))) = 7;", transaction: tx);
        if (pronto) Prontos[chave] = true;
        return pronto;
    }
}
