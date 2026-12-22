using System.Globalization;
using System.Text.Json;
using APIBack.DTOs.Delivery;
using APIBack.Model.Enum;
using APIBack.Repository;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>Extrato de vendas do dia (ver <see cref="IExtratoDoCaixa"/>): a fita do fechamento agrupada por pedido, com os itens em lote.</summary>
public sealed partial class CaixaService : IExtratoDoCaixa
{
    private const string ParteVenda = "venda", ParteAntecipada = "antecipado", ParteDevolucao = "devolucao";

    private sealed class PedidoRow
    {
        public int Id { get; set; }
        public int? Status { get; set; }
        public string? Valor { get; set; }
        public string? Origem { get; set; }
        public string? Canal { get; set; }
        public string? Modalidade { get; set; }
        public string? Cliente { get; set; }
        public string? Subtotal { get; set; }
        public string? Taxa { get; set; }
        public string? Desconto { get; set; }
        public string? Troco { get; set; }
        public string? Observacoes { get; set; }
        public string? Items { get; set; }
    }

    private sealed class ItemDoPedidoRow
    {
        public int PedidoId { get; set; }
        public Guid? ProdutoId { get; set; }
        public string Nome { get; set; } = "";
        public int Quantidade { get; set; }
        public decimal PrecoUnitario { get; set; }
        public string? Observacao { get; set; }
        public string? Adicionais { get; set; }
        public string? ImagemUrl { get; set; }
    }

    private sealed class IfoodRow
    {
        public int PedidoId { get; set; }
        public string? Numero { get; set; }
        public string? Tipo { get; set; }
        public decimal? Total { get; set; }
        public string? Itens { get; set; }
        public string? Totais { get; set; }
    }

    private sealed record PedidosDoExtrato(IReadOnlyDictionary<int, PedidoRow> Pedidos, ILookup<int, ItemDoPedidoRow> Itens,
        IReadOnlyDictionary<int, IfoodRow> Ifood);

    public async Task<ExtratoDoDia?> Extrato(Guid loja, DateOnly dia, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var b = await LerBase(c, loja, dia, ct);
        if (dia > b.EmOperacao && dia > b.Calendario) return null;
        if (b.Do(dia) is not { } row) return new ExtratoDoDia(dia, Array.Empty<TurnoDoExtrato>(), Array.Empty<VendaDoExtrato>());

        var contasTarefa = livro.Contas(loja, ct);
        var contas = await ContasDoCaixa(c, loja, null, ct);
        // A mesma janela e a mesma fita do "Vendido" do recibo e do resumo (CarregarDia): a conta não é refeita aqui.
        var (inicio, fim) = JanelaDoCaixa(row, b.Fuso, diaTodo: true);
        var livroTarefa = LerLivroDaFita(loja, b.Fuso, contasTarefa, inicio, fim, ct);
        // O banco guarda só o status atual do pedido: o que estava em aberto num dia passado não se reconstrói.
        var emAbertoTarefa = dia == b.EmOperacao
            ? EmOutraConexao(async x => await PedidosEmAbertoQuery.Carregar(x, loja, TemMaquininha(await contasTarefa), ct), ct)
            : Task.FromResult<IReadOnlyList<PedidoEmAberto>>(Array.Empty<PedidoEmAberto>());

        List<FechamentoAnterior> anteriores;
        List<LinhaVenda> faltam;
        await using (var r = await c.QueryMultipleAsync(new CommandDefinition(SqlAnteriores + SqlVendas + @"
   AND a.data_fato <= @fim AND s.status_registro = 'a_receber' AND (s.conta_id IS NULL OR s.conta_id = @gaveta OR g.subtipo = @motoboys)
   AND NOT coalesce(a.dados->'pendencias' @> '[""pago_antes_sem_caixa""]'::jsonb, false)
   AND NOT coalesce(a.dados->'pendencias' @> '[""sem_conta_maquininha""]'::jsonb, false)
 ORDER BY a.data_fato, s.linha;", new
               {
                   loja, dia = row.Dia, desde = inicio, fim = fim ?? _relogio.GetUtcNow(), gaveta = contas.Gaveta,
                   motoboys = Vendas.VendaDoPedido.SubtipoMotoboys,
               }, cancellationToken: ct)))
        {
            anteriores = (await LerAnteriores(r)).ToList();
            faltam = (await r.ReadAsync<LinhaVenda>()).ToList();
        }

        var lido = await livroTarefa;
        var fita = Fita(loja, lido, contas.Gaveta, inicio, fim);
        var emAberto = await emAbertoTarefa;
        var turnos = anteriores.Where(t => t.Destino == DestinoNovoTurno).Select(t => new TurnoDoExtrato(t.Turno, t.AbertoEm, t.FechadoEm))
            .Append(new TurnoDoExtrato(row.Turno, Utc(row.AbertoEm), fim)).OrderBy(t => t.Turno).ToList();
        // Cada turno vale da hora em que abriu até o próximo abrir: é o corte que a fita de cada fechamento usa.
        int TurnoEm(DateTimeOffset em) => (turnos.LastOrDefault(t => t.AbertoEm <= em) ?? turnos[0]).Turno;

        var grupos = new Dictionary<string, Grupo>();
        Grupo Do(int? pedido, Guid acontecimento)
        {
            var id = pedido is { } p ? $"p{p}" : acontecimento.ToString();
            return grupos.TryGetValue(id, out var g) ? g : grupos[id] = new Grupo(id, pedido);
        }
        // Recebimento ou venda desfeita (estorno lançado por engano): a correção some e a venda fica com o que sobrou; toda desfeita sai.
        // Devolução não aponta a venda (CorrigeVendaId nulo) e continua aparecendo como devolução.
        var vendasNaFita = fita.Where(l => l.Tipo == "venda").Select(l => l.Id).ToHashSet();
        var correcoesDaVenda = fita.Where(l => l.CorrigeVendaId is { } v && vendasNaFita.Contains(v))
            .GroupBy(l => l.CorrigeVendaId!).ToDictionary(g => g.Key, g => g.Sum(l => l.Valor));
        foreach (var linha in fita)
        {
            if (linha.CorrigeVendaId is { } corrigida && vendasNaFita.Contains(corrigida)) continue;
            var l = linha.Tipo == "venda" && correcoesDaVenda.TryGetValue(linha.Id, out var corr) ? linha with { Valor = CaixaRegras.R2(linha.Valor + corr) } : linha;
            if (l.Tipo == "venda" && l.Valor <= 0) continue;
            var tipo = l.Tipo switch
            {
                "venda" => ParteVenda,
                "adiant" => ParteAntecipada,
                // Devolução desfeita (a linha e o estorno dela) e estorno de movimento de gaveta não são devolução a cliente.
                // Devolução (avulsa ou ligada a um pedido) não aponta a venda (CorrigeVendaId nulo); desfeita, sai da conta.
                "canc" when l.Anula is null && !(l.Estornada && l.CorrigeVendaId is null) => ParteDevolucao,
                "corr" when l.PedidoId is not null => ParteDevolucao,
                _ => null,
            };
            if (tipo is null) continue;
            var acontecimento = lido.PorId[Guid.Parse(l.Id.Split(':')[0])];
            // Devolução de parte da venda: no livro é uma despesa, e o pedido é o que a pessoa informou.
            var pedido = l.PedidoId ?? (acontecimento.Tipo == TipoDevolucao ? PedidoInformado(acontecimento.Dados) : null);
            var g = Do(pedido, acontecimento.Id);
            g.Partes.Add(new ParteDoExtrato(l.Id, tipo, l.Forma, l.Valor, TurnoEm(acontecimento.DataFato), acontecimento.DataFato,
                l.Canal == CanalDaLinha.Online, l.ComMotoboy, l.FormaAnterior));
            g.Descricao ??= acontecimento.Descricao;
            g.LancadoPor ??= acontecimento.ResponsavelNome;
        }
        foreach (var f in faltam)
        {
            var falta = CaixaRegras.SaldoDaLinha(f.Liquido, f.JaLiquidado);
            if (falta <= 0) continue;
            var g = Do(int.Parse(f.PedidoTexto, CultureInfo.InvariantCulture), f.VendaId);
            g.AReceber = CaixaRegras.R2(g.AReceber + falta);
            g.FormaPrevista ??= f.Forma;
            g.ComMotoboy |= f.MotoboyId is not null;
            g.VendidoEm ??= Utc(f.Em);
            g.Descricao ??= f.Descricao;
            if (lido.PorId.TryGetValue(f.VendaId, out var venda)) g.LancadoPor ??= venda.ResponsavelNome;
        }
        foreach (var p in emAberto.Where(p => p.PedidoId > 0))
        {
            var g = Do(p.PedidoId, Guid.Empty);
            g.Aberto = p;
            // Pago no caixa antes da entrega: o dinheiro já está nas partes.
            if (g.Partes.Count > 0 || g.AReceber > 0) continue;
            if (p.Pagamento == PagamentoDoPedido.AReceber) { g.AReceber = p.Valor; g.FormaPrevista = p.FormaPrevista; g.ComMotoboy = p.MotoboyId is not null; }
            else { g.EmAndamento = p.Valor; g.FormaPrevista = p.Pagamento == PagamentoDoPedido.RecebivelExterno ? FormaCaixa.Ifood : p.FormaPrevista; }
        }

        var detalhes = await LerPedidosDoExtrato(c, loja, dia, grupos.Values.Select(g => g.Pedido).OfType<int>().ToArray(), ct);
        // Pedido cancelado sem ter passado pelo caixa: aparece riscado, para ninguém procurar o número que falta.
        foreach (var p in detalhes.Pedidos.Values.Where(p => p.Status == (int)StatusPedido.Cancelado)) Do(p.Id, Guid.Empty);

        var vendas = grupos.Values.Select(g => Venda(g, detalhes, row.Turno, TurnoEm))
            .OrderBy(v => v.Em ?? DateTimeOffset.MaxValue).ThenBy(v => v.PedidoId ?? 0).ToList();
        return new ExtratoDoDia(dia, turnos, vendas);
    }

    private sealed class Grupo(string id, int? pedido)
    {
        public string Id { get; } = id;
        public int? Pedido { get; } = pedido;
        public List<ParteDoExtrato> Partes { get; } = new();
        public decimal AReceber { get; set; }
        public decimal EmAndamento { get; set; }
        public string? FormaPrevista { get; set; }
        public bool ComMotoboy { get; set; }
        public DateTimeOffset? VendidoEm { get; set; }
        public string? Descricao { get; set; }
        public string? LancadoPor { get; set; }
        public PedidoEmAberto? Aberto { get; set; }
    }

    private static VendaDoExtrato Venda(Grupo g, PedidosDoExtrato detalhes, int turnoAtual, Func<DateTimeOffset, int> turnoEm)
    {
        var vendeu = g.Partes.Any(p => p.Tipo == ParteVenda);
        // O que foi pago antes vira venda na conclusão (linha própria da fita): as duas juntas contariam o mesmo dinheiro em dobro.
        var partes = g.Partes.Where(p => !vendeu || p.Tipo != ParteAntecipada).ToList();
        var entrou = partes.Where(p => p.Tipo != ParteDevolucao).Sum(p => p.Valor);
        var voltou = -partes.Where(p => p.Tipo == ParteDevolucao).Sum(p => p.Valor);
        var p = g.Pedido is { } id ? detalhes.Pedidos.GetValueOrDefault(id) : null;
        var ifood = g.Pedido is { } idIfood ? detalhes.Ifood.GetValueOrDefault(idIfood) : null;
        var cancelado = p?.Status == (int)StatusPedido.Cancelado;
        var situacao = g.AReceber > 0 ? SituacaoDoExtrato.AReceber
            : cancelado ? SituacaoDoExtrato.Cancelado
            : voltou > 0 && voltou + 0.004m >= entrou ? SituacaoDoExtrato.Devolvido
            : voltou > 0 ? SituacaoDoExtrato.DevolvidoEmParte
            : vendeu ? SituacaoDoExtrato.Recebido
            : partes.Count > 0 ? SituacaoDoExtrato.Antecipado
            : SituacaoDoExtrato.Andamento;
        var em = partes.Where(x => x.Tipo != ParteDevolucao).Select(x => (DateTimeOffset?)x.Em).Min() ?? g.VendidoEm
            ?? partes.Select(x => (DateTimeOffset?)x.Em).Min();
        var ehIfood = ifood is not null || p?.Origem == "ifood";
        var linha = new PedidosEmAbertoQuery.Linha { Origem = p?.Origem, Canal = p?.Canal, Modalidade = p?.Modalidade, TipoIfood = ifood?.Tipo };
        var totais = Totais(ifood?.Totais);
        return new VendaDoExtrato(g.Id, g.Pedido,
            !string.IsNullOrWhiteSpace(ifood?.Numero) ? $"#{ifood!.Numero!.Trim()}" : g.Pedido is { } n ? $"#{n}" : "",
            em, em is { } quando ? turnoEm(quando) : turnoAtual,
            p is null && ifood is null ? null : PedidosEmAbertoQuery.Onde(linha, ehIfood), PedidosEmAbertoQuery.ModalidadeDe(linha, ehIfood),
            Texto(p?.Cliente), situacao, partes, g.AReceber, g.EmAndamento, g.FormaPrevista, g.ComMotoboy, Texto(g.LancadoPor), g.Descricao,
            ifood?.Total ?? ValorLido(p?.Valor), totais.Subtotal ?? ValorLido(p?.Subtotal), totais.Taxa ?? ValorLido(p?.Taxa), totais.Desconto ?? ValorLido(p?.Desconto),
            ValorLido(p?.Troco) is > 0 and var troco ? troco : null, Texto(p?.Observacoes), DeOutroDia: g.Pedido is not null && entrou == 0 && voltou > 0, Itens(g.Pedido, p, ifood, detalhes));
    }

    /// <summary>Os pedidos do extrato e os itens de todos eles num comando só (as colunas de <c>pedido</c> variam entre bancos: lê por jsonb).</summary>
    private static async Task<PedidosDoExtrato> LerPedidosDoExtrato(NpgsqlConnection c, Guid loja, DateOnly dia, int[] ids, CancellationToken ct)
    {
        var temDia = await SondaDeEsquema.ColunaAsync(c, null, "pedido", "dia_operacional", ct);
        var temItens = await SondaDeEsquema.TabelasAsync(c, null, ct, "pedido_item", "cardapio_produto");
        var temIfood = await SondaDeEsquema.TabelasAsync(c, null, ct, "ifood_order_links", "ifood_order_snapshots");
        // Os cancelados do dia só pelo dia operacional gravado no pedido; pedido antigo, sem ele, não é procurado.
        var quais = temDia
            ? "(p.id = ANY(@ids) OR (p.dia_operacional = CAST(@dia AS date) AND p.status_pedido = @cancelado))"
            : "p.id = ANY(@ids)";
        await using var r = await c.QueryMultipleAsync(new CommandDefinition($@"
SELECT p.id AS Id, p.status_pedido AS Status, x.j->>'value' AS Valor, x.j->>'origem' AS Origem, x.j->>'canal' AS Canal,
       x.j->>'modalidade' AS Modalidade, x.j->>'nome_cliente' AS Cliente, x.j->>'subtotal' AS Subtotal, x.j->>'taxa_entrega' AS Taxa,
       x.j->>'desconto' AS Desconto, x.j->>'troco' AS Troco, x.j->>'observacoes' AS Observacoes, x.j->>'items' AS Items
  FROM pedido p CROSS JOIN LATERAL (SELECT to_jsonb(p) AS j) x
 WHERE p.id_estabelecimento = @loja AND {quais};" + (temItens ? $@"
SELECT i.pedido_id AS PedidoId, i.produto_id AS ProdutoId, i.nome AS Nome, i.quantidade AS Quantidade, i.preco_unitario AS PrecoUnitario,
       i.observacao AS Observacao, i.adicionais::text AS Adicionais, cp.imagem_url AS ImagemUrl
  FROM pedido p
  JOIN pedido_item i ON i.pedido_id = p.id
  LEFT JOIN cardapio_produto cp ON cp.id = i.produto_id AND cp.id_estabelecimento = p.id_estabelecimento
 WHERE p.id_estabelecimento = @loja AND {quais}
 ORDER BY i.pedido_id, i.ordem, i.id;" : "") + (temIfood ? $@"
SELECT l.pedido_id AS PedidoId, l.display_number::text AS Numero, s.order_type::text AS Tipo, s.order_amount AS Total,
       to_jsonb(s)->'payload'->>'items' AS Itens, to_jsonb(s)->'payload'->>'total' AS Totais
  FROM pedido p
  JOIN ifood_order_links l ON l.pedido_id = p.id AND l.estabelecimento_id = p.id_estabelecimento
  JOIN ifood_order_snapshots s ON s.merchant_id = l.merchant_id AND s.external_order_id = l.external_order_id AND s.estabelecimento_id = l.estabelecimento_id
 WHERE p.id_estabelecimento = @loja AND {quais};" : ""),
            new { loja, ids, dia = dia.ToDateTime(TimeOnly.MinValue), cancelado = (int)StatusPedido.Cancelado }, cancellationToken: ct));
        var pedidos = (await r.ReadAsync<PedidoRow>()).ToDictionary(p => p.Id);
        var itens = temItens ? (await r.ReadAsync<ItemDoPedidoRow>()).ToList() : new List<ItemDoPedidoRow>();
        var ifood = temIfood ? (await r.ReadAsync<IfoodRow>()).GroupBy(i => i.PedidoId).ToDictionary(g => g.Key, g => g.First()) : new Dictionary<int, IfoodRow>();
        return new PedidosDoExtrato(pedidos, itens.ToLookup(i => i.PedidoId), ifood);
    }

    private static IReadOnlyList<PedidoItemDto> Itens(int? pedido, PedidoRow? p, IfoodRow? ifood, PedidosDoExtrato detalhes)
    {
        if (pedido is not { } id) return Array.Empty<PedidoItemDto>();
        // iFood: os itens oficiais são os do pedido importado; o resto vem do cardápio e, no pedido antigo, do texto.
        if (ItensDoIfood(ifood?.Itens) is { Count: > 0 } doIfood) return doIfood;
        var doCardapio = detalhes.Itens[id].Select(i => PedidoConsultaRepository.ToItem(new PedidoConsultaRepository.ItemRow
        {
            ProdutoId = i.ProdutoId, Nome = i.Nome, Quantidade = i.Quantidade, PrecoUnitario = i.PrecoUnitario, Observacao = i.Observacao,
            Adicionais = i.Adicionais, ImagemUrl = i.ImagemUrl,
        })).ToList();
        return doCardapio.Count > 0 ? doCardapio : LegacyItemsParser.Parse(p?.Items);
    }

    private static List<PedidoItemDto> ItensDoIfood(string? json)
    {
        var itens = new List<PedidoItemDto>();
        if (string.IsNullOrWhiteSpace(json)) return itens;
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return itens;
        foreach (var e in doc.RootElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object))
        {
            if (Campo(e, "name") is not { } nome) continue;
            var item = new PedidoItemDto
            {
                Nome = nome, Quantidade = (int)Math.Max(1, Numero(e, "quantity") ?? 1), PrecoUnitario = Numero(e, "unitPrice"),
                Total = Numero(e, "totalPrice"), Observacao = Campo(e, "observations"), ImagemUrl = Campo(e, "imageUrl"),
            };
            if (e.TryGetProperty("options", out var opcoes) && opcoes.ValueKind == JsonValueKind.Array)
                foreach (var o in opcoes.EnumerateArray().Where(o => o.ValueKind == JsonValueKind.Object))
                    if (Campo(o, "name") is { } opcao)
                        item.Adicionais.Add(new PedidoAdicionalDto { Nome = opcao, Preco = Numero(o, "unitPrice") ?? 0, Quantidade = (int)Math.Max(1, Numero(o, "quantity") ?? 1) });
            itens.Add(item);
        }
        return itens;
    }

    private static (decimal? Subtotal, decimal? Taxa, decimal? Desconto) Totais(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return default;
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind == JsonValueKind.Object
            ? (Numero(doc.RootElement, "subTotal"), Numero(doc.RootElement, "deliveryFee"), Numero(doc.RootElement, "benefits")) : default;
    }

    private static string? Campo(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? Texto(v.GetString()) : null;

    private static decimal? Numero(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    /// <summary>Pedido que a pessoa informou na devolução ("42" ou "#42"); texto livre não liga a pedido nenhum.</summary>
    private static int? PedidoInformado(JsonElement dados) =>
        dados.ValueKind == JsonValueKind.Object && Campo(dados, "referencia") is { } r
        && int.TryParse(r.TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;

    private static string? Texto(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static decimal? ValorLido(string? s) => string.IsNullOrWhiteSpace(s) ? null : PedidosEmAbertoQuery.Dinheiro(s);
}
