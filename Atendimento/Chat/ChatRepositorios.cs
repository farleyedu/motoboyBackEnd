using System;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Automation.Helpers;
using Dapper;
using Npgsql;

namespace APIBack.Atendimento.Chat;

/// <summary>Resultado de pedir uma chave de envio.</summary>
/// <param name="Acao">enviar (chave nova), reenviar (a anterior falhou com certeza) ou devolver (já existe: devolve a mesma mensagem).</param>
public sealed record ReservaDeEnvio(string Acao, Guid IdMensagem, string Situacao);

public sealed class ConflitoDeChaveException() : Exception("Esta chave já foi usada com outro conteúdo.");

/// <summary>Idempotency-Key do envio da loja (tabela mensagem_envio), por conversa.</summary>
public sealed class EnvioRepositorio(NpgsqlDataSource source)
{
    public const int TamanhoMaximoDaChave = 100;
    /// <summary>Envio que ficou "enviando" por mais que isso (processo caiu no meio) passa a ser incerto: ninguém reenvia sozinho.</summary>
    public static readonly TimeSpan EnviandoVence = TimeSpan.FromMinutes(2);

    public async Task<bool> DisponivelAsync()
    {
        await using var cx = await source.OpenConnectionAsync();
        return await ChatSchema.ProntoAsync(cx);
    }

    public async Task<ReservaDeEnvio> ReservarAsync(Guid conversa, Guid loja, string chave, string impressao, Guid idNovo)
    {
        await using var cx = await source.OpenConnectionAsync();
        await using var tx = await cx.BeginTransactionAsync();
        var criado = await cx.ExecuteScalarAsync<Guid?>(@"
INSERT INTO mensagem_envio (id_conversa, chave, id_estabelecimento, impressao, id_mensagem, situacao)
VALUES (@Conversa, @Chave, @Loja, @Impressao, @Id, 'enviando')
ON CONFLICT (id_conversa, chave) DO NOTHING RETURNING id_mensagem;", new { Conversa = conversa, Chave = chave, Loja = loja, Impressao = impressao, Id = idNovo }, tx);
        if (criado.HasValue) { await tx.CommitAsync(); return new ReservaDeEnvio("enviar", criado.Value, "enviando"); }

        var atual = await cx.QuerySingleAsync<(string Impressao, Guid IdMensagem, string Situacao, DateTime IniciadoEm, Guid Loja)>(@"
SELECT impressao, id_mensagem, situacao, iniciado_em, id_estabelecimento FROM mensagem_envio WHERE id_conversa = @Conversa AND chave = @Chave FOR UPDATE;",
            new { Conversa = conversa, Chave = chave }, tx);
        if (atual.Loja != loja || atual.Impressao != impressao) throw new ConflitoDeChaveException();
        var situacao = atual.Situacao;
        if (situacao == "enviando" && DateTime.SpecifyKind(atual.IniciadoEm, DateTimeKind.Utc) < DateTime.UtcNow - EnviandoVence) situacao = "incerta";
        if (situacao == "falhou")
        {
            await cx.ExecuteAsync("UPDATE mensagem_envio SET situacao = 'enviando', iniciado_em = NOW() WHERE id_conversa = @Conversa AND chave = @Chave;", new { Conversa = conversa, Chave = chave }, tx);
            await tx.CommitAsync();
            return new ReservaDeEnvio("reenviar", atual.IdMensagem, "enviando");
        }
        if (situacao != atual.Situacao)
            await cx.ExecuteAsync("UPDATE mensagem_envio SET situacao = @Situacao WHERE id_conversa = @Conversa AND chave = @Chave;", new { Conversa = conversa, Chave = chave, Situacao = situacao }, tx);
        await tx.CommitAsync();
        return new ReservaDeEnvio("devolver", atual.IdMensagem, situacao);
    }

    public async Task ConcluirAsync(Guid conversa, string chave, string situacao)
    {
        await using var cx = await source.OpenConnectionAsync();
        await cx.ExecuteAsync("UPDATE mensagem_envio SET situacao = @Situacao WHERE id_conversa = @Conversa AND chave = @Chave;", new { Conversa = conversa, Chave = chave, Situacao = situacao });
    }

    /// <summary>A mensagem já gravada, para devolver no lugar de enviar de novo.</summary>
    public async Task<Automation.Dtos.ConversationMessageItemDto?> MensagemAsync(Guid loja, Guid conversaDaTela, Guid id)
    {
        await using var cx = await source.OpenConnectionAsync();
        var item = await cx.QuerySingleOrDefaultAsync<Automation.Dtos.ConversationMessageItemDto>(@"
SELECT m.id AS Id, COALESCE(m.criada_por, '') AS CriadaPor, COALESCE(m.conteudo, '') AS Conteudo, COALESCE(m.tipo::text, 'texto') AS Tipo,
       COALESCE(m.status::text, '') AS Status, m.data_envio AS DataEnvio, COALESCE(m.data_criacao, m.data_envio, NOW()) AS DataCriacao" + DetalhesDasMensagens.Colunas(true) + @"
  FROM mensagens m JOIN conversas c ON c.id = m.id_conversa WHERE m.id = @Id AND c.id_estabelecimento = @Loja;", new { Id = id, Loja = loja });
        if (item != null) await DetalhesDasMensagens.CompletarAsync(cx, loja, conversaDaTela, new[] { item }, true);
        return item;
    }

    /// <summary>
    /// Mensagem citada: precisa ser da conversa (mesmo cliente, mesma loja) e ter o id real da Meta. Devolve o id da Meta, ou nulo quando
    /// ela não pode ser citada no WhatsApp.
    /// </summary>
    public async Task<(bool Existe, string? Provedor)> CitavelAsync(Guid loja, Guid conversa, Guid mensagem)
    {
        await using var cx = await source.OpenConnectionAsync();
        var provedor = await cx.QuerySingleOrDefaultAsync<string?>(@"
SELECT COALESCE(m.id_provedor, '') FROM mensagens m JOIN conversas c ON c.id = m.id_conversa
  JOIN conversas sel ON sel.id = @Conversa AND sel.id_estabelecimento = @Loja
 WHERE m.id = @Mensagem AND c.id_estabelecimento = @Loja
   AND (c.id = sel.id OR c.id_cliente = sel.id_cliente OR COALESCE(c.id_conversa_grupo, c.id) = COALESCE(sel.id_conversa_grupo, sel.id));",
            new { Loja = loja, Conversa = conversa, Mensagem = mensagem });
        if (provedor == null) return (false, null);
        return (true, provedor.StartsWith("wamid.", StringComparison.Ordinal) ? provedor : null);
    }
}

public interface IReacoesDoChat
{
    /// <summary>Reação do cliente. Nulo = o chat novo ainda não está ativo (segue o fluxo antigo); false = mensagem não é desta loja.</summary>
    Task<bool?> DoClienteAsync(Guid loja, string telefone, ReacaoRecebida reacao);
}

public sealed class ReacoesDoChat(NpgsqlDataSource source) : IReacoesDoChat
{
    public async Task<bool?> DoClienteAsync(Guid loja, string telefone, ReacaoRecebida reacao)
    {
        await using var cx = await source.OpenConnectionAsync();
        if (!await ChatSchema.ProntoAsync(cx)) return null;
        var digitos = new string((telefone ?? string.Empty).Where(char.IsDigit).ToArray());
        // Só a mensagem desta loja trocada com este telefone: um cliente nunca reage na conversa de outro.
        var mensagem = await cx.QuerySingleOrDefaultAsync<Guid?>(@"
SELECT m.id FROM mensagens m JOIN conversas c ON c.id = m.id_conversa JOIN clientes cl ON cl.id = c.id_cliente
 WHERE m.id_provedor = @Provedor AND c.id_estabelecimento = @Loja
   AND RIGHT(regexp_replace(cl.telefone_e164, '[^0-9]', '', 'g'), 10) = RIGHT(@Digitos, 10)
 LIMIT 1;", new { Provedor = reacao.ProvedorMensagemId, Loja = loja, Digitos = digitos });
        if (mensagem == null) return false;
        await GravarAsync(cx, loja, mensagem.Value, AutorDaMensagem.Cliente, null, reacao.Emoji);
        return true;
    }

    /// <summary>A loja reage pelo mesmo número: no WhatsApp do cliente vale uma reação da loja por mensagem, então a de outra pessoa da equipe sai.</summary>
    public async Task DaLojaAsync(Guid loja, Guid mensagem, int usuario, string? nome, string emoji)
    {
        await using var cx = await source.OpenConnectionAsync();
        await using var tx = await cx.BeginTransactionAsync();
        await cx.ExecuteAsync("DELETE FROM mensagem_reacao WHERE id_mensagem = @Mensagem AND id_estabelecimento = @Loja AND autor_chave LIKE 'u:%';",
            new { Mensagem = mensagem, Loja = loja }, tx);
        if (emoji.Length > 0)
            await cx.ExecuteAsync(@"INSERT INTO mensagem_reacao (id_mensagem, id_estabelecimento, autor_chave, autor_nome, emoji) VALUES (@Mensagem, @Loja, @Autor, @Nome, @Emoji);",
                new { Mensagem = mensagem, Loja = loja, Autor = $"u:{usuario}", Nome = nome, Emoji = emoji }, tx);
        await tx.CommitAsync();
    }

    private static Task GravarAsync(NpgsqlConnection cx, Guid loja, Guid mensagem, string autor, string? nome, string emoji) =>
        emoji.Length == 0
            ? cx.ExecuteAsync("DELETE FROM mensagem_reacao WHERE id_mensagem = @Mensagem AND autor_chave = @Autor;", new { Mensagem = mensagem, Autor = autor })
            : cx.ExecuteAsync(@"
INSERT INTO mensagem_reacao (id_mensagem, id_estabelecimento, autor_chave, autor_nome, emoji) VALUES (@Mensagem, @Loja, @Autor, @Nome, @Emoji)
ON CONFLICT (id_mensagem, autor_chave) DO UPDATE SET emoji = EXCLUDED.emoji, em = NOW();",
                new { Mensagem = mensagem, Loja = loja, Autor = autor, Nome = nome, Emoji = emoji });
}

/// <summary>Arquivos enviados pela loja (chat_arquivo) e a mensagem/mídia de uma conversa, sempre presos à loja.</summary>
public sealed class ArquivosDoChatRepositorio(NpgsqlDataSource source)
{
    public async Task<bool> DisponivelAsync()
    {
        await using var cx = await source.OpenConnectionAsync();
        return await ChatSchema.ProntoAsync(cx);
    }

    public async Task<bool> ConversaDaLojaAsync(Guid loja, Guid conversa)
    {
        await using var cx = await source.OpenConnectionAsync();
        return await cx.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM conversas WHERE id = @Conversa AND id_estabelecimento = @Loja);", new { Conversa = conversa, Loja = loja });
    }

    public async Task GravarAsync(ArquivoDoChat a)
    {
        await using var cx = await source.OpenConnectionAsync();
        await cx.ExecuteAsync(@"
INSERT INTO chat_arquivo (id, id_estabelecimento, id_conversa, armazenamento, chave, nome, mime, bytes, criado_por)
VALUES (@Id, @IdEstabelecimento, @IdConversa, @Armazenamento, @Chave, @Nome, @Mime, @Bytes, @CriadoPor);", a);
    }

    /// <summary>O arquivo é desta loja e de uma conversa do mesmo cliente (o histórico junta as conversas dele).</summary>
    public async Task<ArquivoDoChat?> ObterAsync(Guid loja, Guid conversa, Guid arquivo)
    {
        await using var cx = await source.OpenConnectionAsync();
        if (!await ChatSchema.ProntoAsync(cx)) return null;
        return await cx.QuerySingleOrDefaultAsync<ArquivoDoChat>(@"
SELECT a.id AS Id, a.id_estabelecimento AS IdEstabelecimento, a.id_conversa AS IdConversa, a.armazenamento AS Armazenamento, a.chave AS Chave,
       a.nome AS Nome, a.mime AS Mime, a.bytes AS Bytes, a.criado_por AS CriadoPor
  FROM chat_arquivo a JOIN conversas c ON c.id = a.id_conversa
  JOIN conversas sel ON sel.id = @Conversa AND sel.id_estabelecimento = @Loja
 WHERE a.id = @Arquivo AND a.id_estabelecimento = @Loja AND c.id_estabelecimento = @Loja
   AND (c.id = sel.id OR c.id_cliente = sel.id_cliente OR COALESCE(c.id_conversa_grupo, c.id) = COALESCE(sel.id_conversa_grupo, sel.id));",
            new { Loja = loja, Conversa = conversa, Arquivo = arquivo });
    }

    /// <summary>A mensagem aparece na tela desta conversa (mesmo cliente ou mesmo grupo) e é desta loja.</summary>
    public async Task<bool> MensagemDaConversaAsync(Guid loja, Guid conversa, Guid mensagem)
    {
        await using var cx = await source.OpenConnectionAsync();
        return await cx.ExecuteScalarAsync<bool>(@"
SELECT EXISTS (SELECT 1 FROM mensagens m JOIN conversas c ON c.id = m.id_conversa
  JOIN conversas sel ON sel.id = @Conversa AND sel.id_estabelecimento = @Loja
 WHERE m.id = @Mensagem AND c.id_estabelecimento = @Loja
   AND (c.id = sel.id OR c.id_cliente = sel.id_cliente OR COALESCE(c.id_conversa_grupo, c.id) = COALESCE(sel.id_conversa_grupo, sel.id)));",
            new { Loja = loja, Conversa = conversa, Mensagem = mensagem });
    }

    /// <summary>Mídia que chegou antes da migração: id da Meta e número guardados no webhook.</summary>
    public async Task<(string? Mensagem, string? Telefone)> WebhookDaMensagemAsync(Guid loja, Guid mensagem)
    {
        await using var cx = await source.OpenConnectionAsync();
        if (!await cx.ExecuteScalarAsync<bool>("SELECT to_regclass('wa_evento') IS NOT NULL")) return (null, null);
        return await cx.QuerySingleOrDefaultAsync<(string?, string?)>(@"
SELECT (e.payload->'message')::text, e.phone_number_id FROM mensagens m JOIN conversas c ON c.id = m.id_conversa
  JOIN wa_evento e ON e.tipo = 'mensagem' AND e.chave = m.id_provedor
 WHERE m.id = @Mensagem AND c.id_estabelecimento = @Loja LIMIT 1;", new { Mensagem = mensagem, Loja = loja });
    }
}
