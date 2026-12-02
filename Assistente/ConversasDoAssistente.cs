using System.Text;
using System.Text.RegularExpressions;
using Dapper;
using Npgsql;

namespace APIBack.Assistente;

public sealed record ConversaDoAssistenteDto(Guid Id, string Titulo, DateTimeOffset UltimaAtividade, DateTimeOffset CriadaEm, bool AcaoPendente);

public sealed record ListaDeConversasDoAssistenteDto(IReadOnlyList<ConversaDoAssistenteDto> Itens, string? ProximoCursor);

/// <summary>
/// GET /api/v2/assistente/conversas (CONTRATO do chat novo §4.3): só as conversas da pessoa logada na loja do token, dentro da guarda de
/// 30 dias (<see cref="AssistenteService.GuardaConversa"/>), da mais recente para a mais antiga. Cursor opaco por (última atividade, id).
/// </summary>
public sealed partial class ConversasDoAssistente(NpgsqlDataSource fonte, TimeProvider? relogio = null)
{
    public const int LimitePadrao = 30, LimiteMaximo = 50, TamanhoDoTitulo = 60;
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;

    public async Task<ListaDeConversasDoAssistenteDto> ListarAsync(Guid loja, int usuario, int? limite, string? cursor, CancellationToken ct)
    {
        var quantos = Math.Clamp(limite ?? LimitePadrao, 1, LimiteMaximo);
        var depoisDe = LerCursor(cursor);
        var agora = _relogio.GetUtcNow();
        await using var cx = await fonte.OpenConnectionAsync(ct);
        var linhas = (await cx.QueryAsync<(Guid Id, DateTime CriadaEm, DateTime AtualizadaEm, string? Primeira, bool AcaoPendente)>(new CommandDefinition($@"
SELECT c.id, c.criada_em, c.atualizada_em,
       (SELECT m.texto FROM assistente_mensagens m
         WHERE m.conversa_id = c.id AND m.estabelecimento_id = @loja AND m.papel = 'usuario'
         ORDER BY m.criada_em, m.id LIMIT 1),
       EXISTS (SELECT 1 FROM assistente_acoes a
                WHERE a.conversa_id = c.id AND a.estabelecimento_id = @loja AND a.usuario_id = @usuario
                  AND a.situacao = 'pendente' AND a.expira_em > @agora)
  FROM assistente_conversas c
 WHERE c.estabelecimento_id = @loja AND c.usuario_id = @usuario AND c.atualizada_em >= @desde
   {(depoisDe is null ? "" : "AND (c.atualizada_em, c.id) < (@cursorEm, @cursorId)")}
 ORDER BY c.atualizada_em DESC, c.id DESC
 LIMIT @mais;",
            new { loja, usuario, agora, desde = agora - AssistenteService.GuardaConversa, cursorEm = depoisDe?.Em, cursorId = depoisDe?.Id, mais = quantos + 1 },
            cancellationToken: ct))).ToList();

        var itens = linhas.Take(quantos).Select(l => new ConversaDoAssistenteDto(l.Id, Titulo(l.Primeira), Utc(l.AtualizadaEm), Utc(l.CriadaEm), l.AcaoPendente)).ToList();
        var proximo = linhas.Count > quantos ? EscreverCursor(itens[^1].UltimaAtividade, itens[^1].Id) : null;
        return new ListaDeConversasDoAssistenteDto(itens, proximo);
    }

    private static DateTimeOffset Utc(DateTime valor) => new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));

    /// <summary>Primeira pergunta numa linha só, cortada na palavra.</summary>
    public static string Titulo(string? primeiraPergunta)
    {
        var texto = Espacos().Replace(primeiraPergunta ?? "", " ").Trim();
        if (texto.Length == 0) return "Conversa";
        if (texto.Length <= TamanhoDoTitulo) return texto;
        var corte = texto[..TamanhoDoTitulo];
        var espaco = corte.LastIndexOf(' ');
        if (espaco >= TamanhoDoTitulo / 2) corte = corte[..espaco];
        if (char.IsHighSurrogate(corte[^1])) corte = corte[..^1];
        return corte.TrimEnd(' ', ',', '.', ';', ':') + "…";
    }

    public static string EscreverCursor(DateTimeOffset em, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{em.UtcTicks}:{id:N}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static (DateTimeOffset Em, Guid Id)? LerCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return null;
        try
        {
            var b64 = cursor.Trim().Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            var partes = Encoding.UTF8.GetString(Convert.FromBase64String(b64)).Split(':');
            if (partes.Length == 2 && long.TryParse(partes[0], out var ticks) && ticks > 0 && ticks < DateTimeOffset.MaxValue.UtcTicks
                && Guid.TryParseExact(partes[1], "N", out var id))
                return (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        }
        catch (FormatException)
        {
        }
        throw new AssistenteException(400, "CURSOR_INVALIDO", "Recarregue a lista de conversas.");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacos();
}
