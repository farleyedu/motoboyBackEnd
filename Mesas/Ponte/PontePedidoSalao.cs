using APIBack.Acontecimentos;
using APIBack.DTOs.Delivery;
using APIBack.GestaoLogica.Vendas;
using APIBack.Mesas.Conta;
using Dapper;
using Npgsql;
using CR = APIBack.Mesas.Conta.ContaRegras;

namespace APIBack.Mesas.Ponte;

/// <summary>
/// Ponte da mesa para o Caixa (CONTRATO-API §1.6, D1): ao encerrar, a mesa vira UM <c>pedido</c> concluído modalidade <c>salao</c>
/// (origem <c>salao</c>, <c>origem_ref = mesa:&lt;sessao&gt;</c>), com os itens em <c>pedido_item</c>, e publica a venda no livro pelo
/// mesmo caminho do delivery (<see cref="VendaDoPedido"/>) — alimentando Caixa, estoque (<c>gestao_baixas_pedido</c>) e relatórios.
/// Gera uma só vez: <c>mesa_sessao.pedido_id</c> guarda o pedido criado. Os leitores de delivery ignoram <c>modalidade='salao'</c>.
/// </summary>
public static class PontePedidoSalao
{
    public static string OrigemRef(Guid sessaoId) => $"mesa:{sessaoId}";

    /// <summary>Cria o pedido salão e publica a venda. Devolve o id do pedido (ou o já criado). Null se não houver o que concluir.</summary>
    public static async Task<int?> GerarAsync(IAcontecimentosService livro, NpgsqlConnection c, NpgsqlTransaction tx, Guid loja,
        int? responsavelId, Guid sessaoId, IReadOnlyList<TaxaCfg> taxas, CancellationToken ct)
    {
        CommandDefinition Sql(string sql, object args) => new(sql, args, tx, cancellationToken: ct);

        // Já gerado? (idempotência: encerrar/ponte roda uma só vez por sessão.)
        var ja = await c.ExecuteScalarAsync<int?>(Sql("SELECT pedido_id FROM mesa_sessao WHERE id = @s", new { s = sessaoId }));
        if (ja is int existente) return existente;

        var snap = await Snapshot.Ler(c, tx, loja, sessaoId, taxas, ct);
        var mesaNumero = await c.ExecuteScalarAsync<string?>(Sql(
            "SELECT m.numero FROM mesa m JOIN mesa_sessao s ON s.mesa_id = m.id WHERE s.id = @s", new { s = sessaoId }));

        // Itens que foram à cozinha (consumo): entram no pedido para estoque e relatório. Cortesia/incluso contam no estoque, com preço 0.
        var itens = (await c.QueryAsync<ItemLinha>(Sql("""
            SELECT produto_id AS ProdutoId, nome AS Nome, qtd AS Qtd, preco AS Preco
              FROM mesa_item WHERE sessao_id = @s AND estado NOT IN ('cancelado', 'rascunho') ORDER BY criado_em, id
            """, new { s = sessaoId }))).ToList();

        var total = snap.Mesa.Total;
        var pago = snap.Mesa.Pago;
        var statusPagamento = snap.Mesa.Saldo <= 0.009m ? "Pago" : "Pendente";

        // Pagamentos conferidos (o que de fato entrou), por forma, para o livro distribuir no Caixa.
        var pagamentos = (await c.QueryAsync<PagForma>(Sql("""
            SELECT forma AS Forma, SUM(valor)::numeric AS Valor FROM mesa_pagamento p
             WHERE p.sessao_id = @s AND p.estorna_id IS NULL
               AND NOT EXISTS (SELECT 1 FROM mesa_pagamento e WHERE e.estorna_id = p.id
                   OR (e.estorna_id IS NOT NULL AND e.recebimento_id = p.recebimento_id))
             GROUP BY forma
            """, new { s = sessaoId }))).ToList();
        var conferidos = pagamentos.Where(p => p.Valor > 0)
            .Select(p => new DeliveryPaymentPart { Method = MetodoLivro(p.Forma), Amount = CR.R2(p.Valor), ReceivedConfirmed = true })
            .ToList();
        var principal = conferidos.OrderByDescending(p => p.Amount).FirstOrDefault()?.Method;

        // Cria o pedido salão. data_pedido é texto (padrão do schema legado); value/subtotal recebem o total calculado.
        var pedidoId = await c.ExecuteScalarAsync<int>(Sql("""
            INSERT INTO pedido (id_estabelecimento, nome_cliente, status_pedido, status_pagamento, modalidade, origem, origem_ref,
                                value, subtotal, tipo_pagamento, data_pedido)
            VALUES (@loja, @nome, @status, @pagto, 'salao', 'salao', @ref, @value, @subtotal, @tipo,
                    to_char(now(), 'YYYY-MM-DD HH24:MI:SS'))
            RETURNING id
            """, new
        {
            loja, nome = mesaNumero is null ? "Salão" : $"Mesa {mesaNumero}", status = (int)APIBack.Model.Enum.StatusPedido.Concluido,
            pagto = statusPagamento, @ref = OrigemRef(sessaoId), value = total, subtotal = snap.Mesa.Subtotal, tipo = principal,
        }));

        foreach (var it in itens)
        {
            var q = (int)Math.Round(it.Qtd, MidpointRounding.AwayFromZero);
            if (q <= 0) q = 1;
            await c.ExecuteAsync(Sql("""
                INSERT INTO pedido_item (pedido_id, produto_id, nome, quantidade, preco_unitario)
                VALUES (@pedido, @produto, @nome, @qtd, @preco)
                """, new { pedido = pedidoId, produto = it.ProdutoId, nome = it.Nome, qtd = q, preco = CR.R2(it.Preco) }));
        }

        await c.ExecuteAsync(Sql("UPDATE mesa_sessao SET pedido_id = @p WHERE id = @s", new { p = pedidoId, s = sessaoId }));

        // Publica a venda no livro (Caixa + estoque + relatórios) pelo mesmo caminho do delivery. Sem o livro no banco: não grava nada.
        await VendaDoPedido.PublicarAsync(livro, c, tx, loja, pedidoId, responsavelId, ModalidadeVenda.Salao, conferidos, ct);
        return pedidoId;
    }

    /// <summary>Forma da mesa → vocabulário do livro (VendaRegras.Forma). VR entra como crédito (cartão).</summary>
    private static string MetodoLivro(string forma) => forma switch
    {
        "dinheiro" => "dinheiro",
        "pix" => "pix",
        "cartao" => "credito",
        "vr" => "credito",
        _ => forma,
    };

    private sealed class ItemLinha { public Guid? ProdutoId { get; set; } public string Nome { get; set; } = ""; public decimal Qtd { get; set; } public decimal Preco { get; set; } }
    private sealed class PagForma { public string Forma { get; set; } = ""; public decimal Valor { get; set; } }
}
