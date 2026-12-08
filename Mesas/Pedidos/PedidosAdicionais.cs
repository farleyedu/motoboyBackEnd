using System.Text.Json;
using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Sessao;
using Dapper;

namespace APIBack.Mesas.Pedidos;

/// <summary>Um adicional escolhido, com o preço do momento do pedido.</summary>
public sealed record AdicionalDoItem(Guid Id, string Grupo, string Nome, decimal Preco);

/// <summary>Adicionais do item da mesa. O app manda só os ids; nome e preço saem sempre do cardápio.</summary>
internal static class PedidosAdicionais
{
    private sealed class Row
    {
        public Guid ProdutoId { get; set; }
        public Guid Id { get; set; }
        public Guid GrupoId { get; set; }
        public string Grupo { get; set; } = "";
        public int Max { get; set; }
        public string Nome { get; set; } = "";
        public decimal Preco { get; set; }
    }

    public static async Task<IReadOnlyList<AdicionalDoItem>> Escolhidos(MesasOperacao op, Guid produtoId, string produto, IReadOnlyList<Guid>? ids)
    {
        if (ids is not { Count: > 0 }) return Array.Empty<AdicionalDoItem>();
        if (ids.Count > 30) throw MesasException.Validacao("Adicionais demais num item só.");
        var rows = (await op.C.QueryAsync<Row>(op.Sql("""
            SELECT pg.id_produto AS produtoId, i.id, g.id AS grupoId, g.nome AS grupo, g.max_selecionados AS max, i.nome, i.preco
              FROM cardapio_produto_grupo pg
              JOIN cardapio_grupo_adicional g ON g.id = pg.id_grupo AND g.ativo AND g.deleted_at IS NULL
              JOIN cardapio_grupo_adicional_item i ON i.id_grupo = g.id AND i.ativo
             WHERE g.id_estabelecimento = @loja AND pg.id_produto = @produtoId AND i.id = ANY(@ids)
            """, new { loja = op.Ctx.Loja, produtoId, ids = ids.Distinct().ToArray() }))).ToDictionary(r => r.Id);
        if (ids.Any(id => !rows.ContainsKey(id)))
            throw MesasException.Validacao($"Um adicional de {produto} não está mais disponível. Confira de novo.");
        var escolhidos = ids.Distinct().Select(id => rows[id]).ToList();
        var passou = escolhidos.GroupBy(r => r.GrupoId).FirstOrDefault(g => g.First().Max > 0 && g.Count() > g.First().Max);
        if (passou is not null) throw MesasException.Validacao($"{passou.First().Grupo}: escolha até {passou.First().Max}.");
        return escolhidos.Select(r => new AdicionalDoItem(r.Id, r.Grupo, r.Nome, r.Preco)).ToList();
    }

    public static string Json(IReadOnlyList<AdicionalDoItem> lista) => JsonSerializer.Serialize(lista, MesasComandos.Json);

    public static IReadOnlyList<AdicionalDoItem> Ler(string? json) =>
        string.IsNullOrWhiteSpace(json) ? Array.Empty<AdicionalDoItem>()
            : JsonSerializer.Deserialize<List<AdicionalDoItem>>(json, MesasComandos.Json) ?? new();

    /// <summary>O que se cobra aparece para a cozinha: ao mudar a observação, o nome do adicional pago não some.</summary>
    public static string ManterPagos(string obs, IReadOnlyList<AdicionalDoItem> adicionais)
    {
        var faltam = adicionais.Where(a => a.Preco > 0 && !obs.Contains(a.Nome, StringComparison.OrdinalIgnoreCase)).Select(a => a.Nome).ToList();
        if (faltam.Count == 0) return obs;
        var novo = string.Join(" · ", obs.Length == 0 ? faltam : faltam.Append(obs));
        return novo.Length <= 200 ? novo : novo[..200];
    }
}
