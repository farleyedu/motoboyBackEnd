using System.Text.Json.Nodes;
using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Pedidos;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Garcom;

// Lançar pedido pelo app do garçom (P13): o cardápio com o que acabou e o que sai mais, e os itens da mesa com a conta de cada um.

public sealed record GarcomCategoriaDto(Guid Id, string Nome, string? Emoji, string? Foto, string Tipo, bool Bebida);
/// <summary><c>Preco</c> maior que zero é adicional pago: o item da mesa ainda não soma adicional, então o app não deixa escolher.</summary>
public sealed record GarcomOpcaoDto(Guid Id, string Nome, decimal Preco);
public sealed record GarcomGrupoDto(Guid Id, string Nome, int Min, int Max, IReadOnlyList<GarcomOpcaoDto> Opcoes);
public sealed record GarcomProdutoDto(Guid Id, Guid CategoriaId, string Nome, string? Descricao, string? Foto, decimal Preco, bool Acabou,
    decimal PedidosHoje, Guid? Combina, IReadOnlyList<GarcomGrupoDto> Grupos);
public sealed record GarcomAutonomiaDto(IReadOnlyDictionary<string, string> Regras, decimal LimiteCortesia);
public sealed record GarcomCardapioDto(IReadOnlyList<GarcomCategoriaDto> Categorias, IReadOnlyList<GarcomProdutoDto> Produtos, GarcomAutonomiaDto Autonomia);

public sealed record GarcomItemDto(Guid Id, Guid PedidoId, Guid ProdutoId, string Nome, string? Foto, decimal Qtd, decimal Preco, string Estado,
    string EstacaoId, string? Obs, string? Alergia, IReadOnlyList<Guid> ComandaIds, string TipoPrato, bool Bebida, int Refazer, string? MotivoVoltou,
    bool EsperandoGerente, bool EsperandoEntrada, bool SemPainel, bool Cortesia, string? QuemLeva, DateTime PedidoEm, DateTime? TPronto,
    DateTime? PegouEm, string? PegouNome, IReadOnlyList<Guid> AdicionalIds);
public sealed record GarcomMesaItensDto(Guid MesaId, Guid? SessaoId, IReadOnlyList<GarcomItemDto> Itens, DateTime Agora);

public static class GarcomCardapioRegras
{
    private static readonly string[] Bebidas = { "bebid", "drink", "cervej", "chope", "chopp", "vinho", "suco", "refrigerante", "coquete", "agua", "destilad" };
    /// <summary>"Mais uma rodada" repete bebida: pela categoria, ou pelo setor (o que sai do bar).</summary>
    public static bool EhBebida(string? slug, string estacao) => estacao == "bar" || (slug is not null && Bebidas.Any(slug.ToLowerInvariant().Contains));

    public static GarcomAutonomiaDto Autonomia(JsonObject cfg)
    {
        var regras = new Dictionary<string, string>(StringComparer.Ordinal);
        if (MesasConfigRegras.Ler(cfg, "autonomiaGarcom.regras") is JsonObject o)
            foreach (var (k, v) in o)
                if (PedidosRegras.Texto(v) is { Length: > 0 } t) regras[k] = t;
        return new(regras, PedidosRegras.LimiteCortesia(cfg));
    }
}

public sealed class GarcomCardapioService(NpgsqlDataSource source)
{
    private sealed class CategoriaRow
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = "";
        public string Slug { get; set; } = "";
        public string? Emoji { get; set; }
        public string? Foto { get; set; }
    }
    private sealed class ProdutoRow
    {
        public Guid Id { get; set; }
        public Guid CategoriaId { get; set; }
        public string Nome { get; set; } = "";
        public string? Descricao { get; set; }
        public string? Foto { get; set; }
        public decimal Preco { get; set; }
        public bool Disponivel { get; set; }
    }
    private sealed class OpcaoRow
    {
        public Guid ProdutoId { get; set; }
        public Guid GrupoId { get; set; }
        public string Grupo { get; set; } = "";
        public int Min { get; set; }
        public int Max { get; set; }
        public Guid Id { get; set; }
        public string Nome { get; set; } = "";
        public decimal Preco { get; set; }
    }
    private sealed class ItemRow
    {
        public Guid Id { get; set; }
        public Guid PedidoId { get; set; }
        public Guid ProdutoId { get; set; }
        public string Nome { get; set; } = "";
        public string? Foto { get; set; }
        public decimal Qtd { get; set; }
        public decimal Preco { get; set; }
        public string Estado { get; set; } = "";
        public string EstacaoId { get; set; } = "";
        public string? Obs { get; set; }
        public string? Alergia { get; set; }
        public string? Adicionais { get; set; }
        public Guid[] ComandaIds { get; set; } = Array.Empty<Guid>();
        public string TipoPrato { get; set; } = "outro";
        public string? Slug { get; set; }
        public int Refazer { get; set; }
        public string? Motivo { get; set; }
        public bool EsperandoGerente { get; set; }
        public bool EsperandoEntrada { get; set; }
        public bool Cortesia { get; set; }
        public string? QuemLeva { get; set; }
        public DateTime PedidoEm { get; set; }
        public DateTime? TPronto { get; set; }
        public DateTime? PegouEm { get; set; }
        public string? PegouNome { get; set; }
    }

    /// <summary>Cardápio da loja do garçom (só o que está no ar), com "acabou", o que sai mais hoje e o que costuma ir junto.</summary>
    public async Task<GarcomCardapioDto> CardapioAsync(MesasContexto ctx, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        CommandDefinition Sql(string sql, object? args = null) => new(sql, args, cancellationToken: ct);
        var cfg = await Config(c, ctx.Loja, ct);
        var args = new { loja = ctx.Loja };

        var categorias = (await c.QueryAsync<CategoriaRow>(Sql("""
            SELECT id, nome, slug, emoji, imagem_url AS foto FROM cardapio_categoria
             WHERE id_estabelecimento = @loja AND ativo AND deleted_at IS NULL ORDER BY ordem, nome
            """, args))).ToList();
        var produtos = (await c.QueryAsync<ProdutoRow>(Sql("""
            SELECT p.id, p.categoria_id, p.nome, COALESCE(NULLIF(p.descricao_curta, ''), p.descricao) AS descricao, p.imagem_url AS foto,
                   p.preco_base AS preco, p.disponivel
              FROM cardapio_produto p JOIN cardapio_categoria c ON c.id = p.categoria_id
             WHERE p.id_estabelecimento = @loja AND p.ativo AND p.deleted_at IS NULL AND c.ativo AND c.deleted_at IS NULL
             ORDER BY p.ordem, p.nome
            """, args))).ToList();
        var opcoes = (await c.QueryAsync<OpcaoRow>(Sql("""
            SELECT pg.id_produto AS produto_id, g.id AS grupo_id, g.nome AS grupo, g.min_selecionados AS min, g.max_selecionados AS max, i.id, i.nome, i.preco
              FROM cardapio_produto_grupo pg
              JOIN cardapio_grupo_adicional g ON g.id = pg.id_grupo AND g.ativo AND g.deleted_at IS NULL
              JOIN cardapio_grupo_adicional_item i ON i.id_grupo = g.id AND i.ativo
             WHERE g.id_estabelecimento = @loja
             ORDER BY COALESCE(pg.ordem, g.ordem), g.nome, i.ordem, i.nome
            """, args))).ToLookup(o => o.ProdutoId);
        var hoje = (await c.QueryAsync<(Guid Id, decimal Qtd)>(Sql("""
            SELECT produto_id, sum(qtd) FROM mesa_item
             WHERE estabelecimento_id = @loja AND estado NOT IN ('cancelado', 'rascunho') AND criado_em > NOW() - INTERVAL '12 hours' GROUP BY 1
            """, args))).ToDictionary(x => x.Id, x => x.Qtd);
        // O par que mais saiu no mesmo pedido nos últimos 30 dias; abaixo de 3 vezes é acaso.
        var combina = (await c.QueryAsync<(Guid Id, Guid Com)>(Sql("""
            SELECT DISTINCT ON (a.produto_id) a.produto_id, b.produto_id AS com
              FROM mesa_item a JOIN mesa_item b ON b.pedido_id = a.pedido_id AND b.produto_id <> a.produto_id AND b.estado <> 'cancelado'
             WHERE a.estabelecimento_id = @loja AND a.estado <> 'cancelado' AND a.criado_em > NOW() - INTERVAL '30 days'
             GROUP BY a.produto_id, b.produto_id HAVING count(DISTINCT a.pedido_id) >= 3
             ORDER BY a.produto_id, count(DISTINCT a.pedido_id) DESC, b.produto_id
            """, args))).ToDictionary(x => x.Id, x => x.Com);

        var esgotados = (MesasConfigRegras.Ler(cfg, "esgotados") as JsonArray)?.Select(PedidosRegras.Texto).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
        var ids = categorias.Select(x => x.Id).ToHashSet();
        return new GarcomCardapioDto(
            categorias.Select(x => new GarcomCategoriaDto(x.Id, x.Nome, x.Emoji, x.Foto, PedidosRegras.TipoPrato(x.Slug),
                GarcomCardapioRegras.EhBebida(x.Slug, PedidosRegras.Rotear(cfg, Guid.Empty, x.Id)[0].EstacaoId))).ToList(),
            produtos.Where(p => ids.Contains(p.CategoriaId)).Select(p => new GarcomProdutoDto(p.Id, p.CategoriaId, p.Nome, p.Descricao, p.Foto, p.Preco,
                !p.Disponivel || esgotados.Contains(p.Id.ToString()), hoje.GetValueOrDefault(p.Id), combina.TryGetValue(p.Id, out var com) ? com : null,
                opcoes[p.Id].GroupBy(o => o.GrupoId).Select(g => new GarcomGrupoDto(g.Key, g.First().Grupo, g.First().Min, g.First().Max,
                    g.Select(o => new GarcomOpcaoDto(o.Id, o.Nome, o.Preco)).ToList())).ToList())).ToList(),
            GarcomCardapioRegras.Autonomia(cfg));
    }

    /// <summary>Itens da sessão aberta na mesa (mesas juntas contam juntas), com as contas de cada um. Mesa sem sessão = lista vazia.</summary>
    public async Task<GarcomMesaItensDto> ItensAsync(MesasContexto ctx, Guid mesaId, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        CommandDefinition Sql(string sql, object? args = null) => new(sql, args, cancellationToken: ct);
        var agora = await c.ExecuteScalarAsync<DateTime>(Sql("SELECT NOW()"));
        var mesa = (await c.QueryAsync<(Guid Id, Guid? SessaoId)>(Sql("""
            SELECT m.id, e.sessao_id FROM mesa m JOIN mesa_estado e ON e.mesa_id = m.id WHERE m.id = @mesaId AND m.estabelecimento_id = @loja
            """, new { mesaId, loja = ctx.Loja }))).ToList();
        if (mesa.Count == 0) throw MesasException.NaoEncontrado("Mesa não encontrada.");
        if (mesa[0].SessaoId is not Guid sessaoId) return new(mesaId, null, Array.Empty<GarcomItemDto>(), agora);
        var cfg = await Config(c, ctx.Loja, ct);
        var itens = await c.QueryAsync<ItemRow>(Sql("""
            SELECT i.id, i.pedido_id, i.produto_id, i.nome, i.foto_url AS foto, i.qtd, i.preco, i.estado, i.estacao_id, i.obs, i.alergia, i.adicionais::text AS adicionais,
                   ARRAY(SELECT ip.comanda_id FROM mesa_item_parte ip WHERE ip.item_id = i.id ORDER BY ip.percentual DESC, ip.comanda_id) AS comanda_ids,
                   i.tipo_prato, cat.slug, i.refazer::int AS refazer, i.motivo, i.cortesia IS NOT NULL AS cortesia, i.quem_leva,
                   EXISTS (SELECT 1 FROM mesa_solicitacao so WHERE so.item_id = i.id AND so.estado = 'pendente') AS esperando_gerente,
                   (p.segurar_principal AND p.solto_em IS NULL AND i.tipo_prato = 'principal' AND i.estado = 'em_fila' AND EXISTS (
                      SELECT 1 FROM mesa_item e WHERE e.pedido_id = i.pedido_id AND e.tipo_prato = 'entrada'
                         AND e.estado IN ('rascunho', 'aguardando_aprovacao', 'em_fila', 'em_preparo'))) AS esperando_entrada,
                   p.criado_em AS pedido_em, i.t_pronto, i.pegou_em, i.pegou_por_nome AS pegou_nome
              FROM mesa_item i
              JOIN mesa_pedido p ON p.id = i.pedido_id
              LEFT JOIN cardapio_produto pr ON pr.id = i.produto_id
              LEFT JOIN cardapio_categoria cat ON cat.id = pr.categoria_id
             WHERE i.estabelecimento_id = @loja AND i.sessao_id = @sessaoId AND i.estado NOT IN ('cancelado', 'rascunho')
             ORDER BY p.criado_em, i.criado_em, i.id
            """, new { loja = ctx.Loja, sessaoId }));
        return new(mesaId, sessaoId, itens.Select(i => new GarcomItemDto(i.Id, i.PedidoId, i.ProdutoId, i.Nome, i.Foto, i.Qtd, i.Preco, i.Estado,
            i.EstacaoId, i.Obs, i.Alergia, i.ComandaIds, i.TipoPrato, GarcomCardapioRegras.EhBebida(i.Slug, i.EstacaoId), i.Refazer,
            i.Refazer > 0 ? i.Motivo : null, i.EsperandoGerente, i.EsperandoEntrada, !PedidosRegras.TemPainel(cfg, i.EstacaoId), i.Cortesia,
            i.QuemLeva, i.PedidoEm, i.TPronto, i.PegouEm, i.PegouNome, PedidosAdicionais.Ler(i.Adicionais).Select(a => a.Id).ToList())).ToList(), agora);
    }

    private static async Task<JsonObject> Config(NpgsqlConnection c, Guid loja, CancellationToken ct)
    {
        var dados = await c.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT dados::text FROM mesas_config WHERE estabelecimento_id = @loja",
            new { loja }, cancellationToken: ct));
        return MesasConfigRegras.Efetiva(dados is null ? null : JsonNode.Parse(dados) as JsonObject);
    }
}
