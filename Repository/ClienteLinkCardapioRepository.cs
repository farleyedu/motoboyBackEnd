using APIBack.Repository.Interface;
using Dapper;
using Npgsql;

namespace APIBack.Repository;

/// <summary>Códigos dos links do cardápio (cliente_links_cardapio) e pedidos de link feitos pelo site (cliente_pedidos_link_cardapio).</summary>
public sealed class ClienteLinkCardapioRepository(NpgsqlDataSource source) : IClienteLinkCardapioRepository
{
    public async Task<Guid?> ObterClienteDaConversaAsync(Guid estabelecimentoId, Guid conversaId)
    {
        await using var cx = await source.OpenConnectionAsync();
        return await cx.QuerySingleOrDefaultAsync<Guid?>(@"SELECT c.id_cliente FROM conversas c JOIN clientes cl ON cl.id = c.id_cliente
WHERE c.id = @Conversa AND c.id_estabelecimento = @Est AND cl.id_estabelecimento = @Est AND cl.ativo", new { Conversa = conversaId, Est = estabelecimentoId });
    }

    public async Task CriarAsync(Guid estabelecimentoId, Guid clienteId, Guid? conversaId, string hash, string origem, DateTimeOffset expiraEm, TimeSpan guardarVencidoPor)
    {
        await using var cx = await source.OpenConnectionAsync();
        // Código vencido há mais tempo que o reconhecimento não serve para nada: sai da tabela.
        await cx.ExecuteAsync("DELETE FROM cliente_links_cardapio WHERE id_estabelecimento = @Est AND expira_em < NOW() - @Guardar",
            new { Est = estabelecimentoId, Guardar = guardarVencidoPor });
        await cx.ExecuteAsync(@"INSERT INTO cliente_links_cardapio (token_hash, id_estabelecimento, id_cliente, id_conversa, origem, expira_em)
VALUES (@Hash, @Est, @Cliente, @Conversa, @Origem, @Expira)", new { Hash = hash, Est = estabelecimentoId, Cliente = clienteId, Conversa = conversaId, Origem = origem, Expira = expiraEm });
    }

    public async Task<LinkCardapioCliente?> ObterAsync(Guid estabelecimentoId, string hash, TimeSpan reconhecerVencidoPor)
    {
        await using var cx = await source.OpenConnectionAsync();
        return await cx.QuerySingleOrDefaultAsync<LinkCardapioCliente>(@"SELECT l.id_cliente AS ClienteId, cl.telefone_e164 AS Telefone, l.expira_em AS ExpiraEm
FROM cliente_links_cardapio l JOIN clientes cl ON cl.id = l.id_cliente AND cl.id_estabelecimento = l.id_estabelecimento
WHERE l.token_hash = @Hash AND l.id_estabelecimento = @Est AND cl.ativo AND l.expira_em > NOW() - @Reconhecer",
            new { Hash = hash, Est = estabelecimentoId, Reconhecer = reconhecerVencidoPor });
    }

    public async Task<bool> RegistrarPedidoAsync(Guid estabelecimentoId, string telefoneDigitos, int limite, TimeSpan janela)
    {
        await using var cx = await source.OpenConnectionAsync();
        await using var tx = await cx.BeginTransactionAsync();
        // Serializa os pedidos do mesmo número: dois cliques ao mesmo tempo não passam do limite.
        await cx.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@Chave, 0))", new { Chave = $"link-cardapio:{estabelecimentoId}:{telefoneDigitos}" }, tx);
        await cx.ExecuteAsync("DELETE FROM cliente_pedidos_link_cardapio WHERE id_estabelecimento = @Est AND pedido_em < NOW() - INTERVAL '1 day'", new { Est = estabelecimentoId }, tx);
        var recentes = await cx.ExecuteScalarAsync<int>(@"SELECT COUNT(*) FROM cliente_pedidos_link_cardapio
WHERE id_estabelecimento = @Est AND telefone_digitos = @Telefone AND pedido_em > NOW() - @Janela", new { Est = estabelecimentoId, Telefone = telefoneDigitos, Janela = janela }, tx);
        if (recentes >= limite) { await tx.RollbackAsync(); return false; }
        await cx.ExecuteAsync("INSERT INTO cliente_pedidos_link_cardapio (id_estabelecimento, telefone_digitos) VALUES (@Est, @Telefone)",
            new { Est = estabelecimentoId, Telefone = telefoneDigitos }, tx);
        await tx.CommitAsync();
        return true;
    }

    public async Task MarcarAtendidoAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes)
    {
        await using var cx = await source.OpenConnectionAsync();
        await cx.ExecuteAsync(@"UPDATE cliente_pedidos_link_cardapio SET atendido_em = NOW()
WHERE id_estabelecimento = @Est AND telefone_digitos = ANY(@Variantes) AND atendido_em IS NULL", new { Est = estabelecimentoId, Variantes = variantes.ToArray() });
    }

    public async Task<bool> ConsumirPendenteAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes, TimeSpan janela)
    {
        if (variantes.Count == 0) return false;
        await using var cx = await source.OpenConnectionAsync();
        // Um UPDATE só: a mesma mensagem processada duas vezes não manda o link duas vezes.
        return await cx.ExecuteAsync(@"UPDATE cliente_pedidos_link_cardapio SET atendido_em = NOW()
WHERE id_estabelecimento = @Est AND telefone_digitos = ANY(@Variantes) AND atendido_em IS NULL AND pedido_em > NOW() - @Janela",
            new { Est = estabelecimentoId, Variantes = variantes.ToArray(), Janela = janela }) > 0;
    }
}
