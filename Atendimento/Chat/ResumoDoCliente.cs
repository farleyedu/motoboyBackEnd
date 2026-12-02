using System;
using System.Threading.Tasks;
using APIBack.Model.Enum;
using APIBack.Repository;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Atendimento.Chat;

public sealed class ResumoDoClienteDto
{
    public Guid ClienteId { get; init; }
    /// <summary>Data do primeiro pedido na loja; nulo se nunca pediu.</summary>
    public DateTime? Desde { get; init; }
    /// <summary>Pedidos feitos (rascunho não conta; cancelado conta).</summary>
    public int TotalPedidos { get; init; }
    public int Concluidos { get; init; }
    /// <summary>Soma dos concluídos.</summary>
    public decimal Gasto { get; init; }
    /// <summary>Média dos concluídos; nulo sem nenhum concluído.</summary>
    public decimal? Media { get; init; }
    public FavoritoDoClienteDto? Favorito { get; init; }
    public UltimoPedidoDoClienteDto? Ultimo { get; init; }
}

public sealed class FavoritoDoClienteDto
{
    public Guid? ProdutoId { get; init; }
    public string Nome { get; init; } = "";
    /// <summary>Unidades pedidas (sem os cancelados).</summary>
    public decimal Vezes { get; init; }
    public string? FotoUrl { get; init; }
    /// <summary>Produto ainda existe, ativo e disponível no cardápio.</summary>
    public bool AVenda { get; init; }
}

public sealed class UltimoPedidoDoClienteDto
{
    public int Id { get; init; }
    public string Status { get; init; } = "";
    public int? Etapa { get; init; }
    public decimal? Total { get; init; }
    public DateTime? CriadoEm { get; init; }
}

/// <summary>GET /api/v2/clientes/{id}/resumo: sempre na loja do token; cliente de outra loja é 404.</summary>
public sealed class ResumoDoClienteRepositorio(NpgsqlDataSource fonte)
{
    private const string Numero = @"'^-?[0-9]+(\.[0-9]+)?$'";
    private static readonly string Valor = $"CASE WHEN p.value::text ~ {Numero} THEN p.value::text::NUMERIC END";

    public async Task<ResumoDoClienteDto?> LerAsync(Guid loja, Guid cliente)
    {
        await using var cx = await fonte.OpenConnectionAsync();
        if (!await cx.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM clientes WHERE id = @Cliente AND id_estabelecimento = @Loja)",
                new { Cliente = cliente, Loja = loja }))
            return null;
        if (!await PedidoColumnTypes.HasCoreSchemaAsync(cx, null)) return new ResumoDoClienteDto { ClienteId = cliente };

        var p = new { Loja = loja, Cliente = cliente };
        var doCliente = $"p.id_estabelecimento = @Loja AND COALESCE(p.status_pedido, 1) <> {(int)StatusPedido.Rascunho} AND {PedidosDoCliente.DoCliente}";
        var conta = await cx.QuerySingleAsync<(int Total, int Concluidos, decimal? Gasto, decimal? Media, int? Primeiro, int? Ultimo)>($@"
SELECT COUNT(*)::int,
       COUNT(*) FILTER (WHERE p.status_pedido = {(int)StatusPedido.Concluido})::int,
       SUM({Valor}) FILTER (WHERE p.status_pedido = {(int)StatusPedido.Concluido}),
       AVG({Valor}) FILTER (WHERE p.status_pedido = {(int)StatusPedido.Concluido}),
       MIN(p.id), MAX(p.id)
  FROM pedido p WHERE {doCliente};", p);
        if (conta.Total == 0) return new ResumoDoClienteDto { ClienteId = cliente };

        var desde = DeliveryRules.ParseStoredDateTime(await cx.ExecuteScalarAsync<string?>(
            "SELECT data_pedido::text FROM pedido WHERE id = @Id", new { Id = conta.Primeiro }));

        var pronto = await ChatSchema.ProntoAsync(cx);
        var ultimo = await cx.QuerySingleAsync<(int Status, decimal? Total, string? Data, DateTime? ProntoEm)>($@"
SELECT COALESCE(p.status_pedido, 1), {Valor}, p.data_pedido::text, {(pronto ? "p.pronto_em" : "NULL::timestamptz")}
  FROM pedido p WHERE p.id = @Id;", new { Id = conta.Ultimo });
        var statusUltimo = StatusPedidoExtensions.ToApiKey(ultimo.Status);

        var favorito = await cx.QueryFirstOrDefaultAsync<(Guid? ProdutoId, string Nome, decimal Vezes)?>($@"
SELECT (array_agg(i.produto_id ORDER BY p.id DESC))[1], (array_agg(i.nome ORDER BY p.id DESC))[1], SUM(i.quantidade)::numeric
  FROM pedido_item i JOIN pedido p ON p.id = i.pedido_id
 WHERE {doCliente} AND COALESCE(p.status_pedido, 1) <> {(int)StatusPedido.Cancelado}
 GROUP BY COALESCE(i.produto_id::text, lower(btrim(i.nome)))
 ORDER BY SUM(i.quantidade) DESC, MAX(p.id) DESC
 LIMIT 1;", p);

        FavoritoDoClienteDto? fav = null;
        if (favorito is { } f)
        {
            (string? Foto, bool AVenda) produto = (null, false);
            if (f.ProdutoId.HasValue && await cx.ExecuteScalarAsync<bool>("SELECT to_regclass('cardapio_produto') IS NOT NULL"))
                produto = await cx.QueryFirstOrDefaultAsync<(string?, bool)>(@"
SELECT imagem_url, (ativo AND disponivel AND deleted_at IS NULL)
  FROM cardapio_produto WHERE id = @Id AND id_estabelecimento = @Loja;", new { Id = f.ProdutoId, Loja = loja });
            fav = new FavoritoDoClienteDto { ProdutoId = f.ProdutoId, Nome = f.Nome, Vezes = f.Vezes, FotoUrl = produto.Foto, AVenda = produto.AVenda };
        }

        return new ResumoDoClienteDto
        {
            ClienteId = cliente,
            Desde = desde,
            TotalPedidos = conta.Total,
            Concluidos = conta.Concluidos,
            Gasto = decimal.Round(conta.Gasto ?? 0m, 2),
            Media = conta.Media is { } m ? decimal.Round(m, 2) : null,
            Favorito = fav,
            Ultimo = new UltimoPedidoDoClienteDto
            {
                Id = conta.Ultimo!.Value, Status = statusUltimo, Etapa = EtapaDoPedido.Calcular(statusUltimo, ultimo.ProntoEm is { } pe ? new DateTimeOffset(DateTime.SpecifyKind(pe, DateTimeKind.Utc)) : null),
                Total = ultimo.Total, CriadoEm = DeliveryRules.ParseStoredDateTime(ultimo.Data)
            }
        };
    }
}
