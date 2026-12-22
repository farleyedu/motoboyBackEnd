using System.Globalization;
using APIBack.Model.Enum;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Pedidos que ainda estão em operação na loja (pendente, atribuído, em rota, aguardando motoboy). Só leitura: não publica venda,
/// não liquida recebível e não mexe em estoque. Concluído, cancelado, rascunho e encerrado automático não entram.
/// Pedido de dia anterior que segue ativo aparece com a data original em <c>Dia</c>; a competência não é alterada.
/// </summary>
public static class PedidosEmAbertoQuery
{
    private static readonly int[] StatusAbertos =
    {
        (int)StatusPedido.Pendente, (int)StatusPedido.Atribuido, (int)StatusPedido.EmRota, (int)StatusPedido.AguardandoMotoboy,
    };

    internal sealed class Linha
    {
        public int Id { get; set; }
        public int? Status { get; set; }
        public string? Valor { get; set; }
        public string? DataPedido { get; set; }
        public string? Origem { get; set; }
        public string? Canal { get; set; }
        public string? NumeroIfood { get; set; }
        public string? TipoIfood { get; set; }
        public decimal? TotalIfood { get; set; }
        public decimal? PendenteIfood { get; set; }
        public string? StatusPagamento { get; set; }
        public string? TipoPagamento { get; set; }
        public int? MotoboyResponsavel { get; set; }
        public string? Modalidade { get; set; }
    }

    public static async Task<IReadOnlyList<PedidoEmAberto>> Carregar(NpgsqlConnection c, Guid loja, bool contaMaquininha, CancellationToken ct)
    {
        var (colunas, temIfood) = await Esquema(c, ct);
        var origem = colunas.Contains("origem") ? "p.origem::text" : "NULL::text";
        var canal = colunas.Contains("canal") ? "p.canal::text" : "NULL::text";
        var statusPagamento = colunas.Contains("status_pagamento") ? "p.status_pagamento::text" : "NULL::text";
        var tipoPagamento = colunas.Contains("tipo_pagamento") ? "p.tipo_pagamento::text" : "NULL::text";
        var motoboy = colunas.Contains("motoboy_responsavel") ? "p.motoboy_responsavel" : "NULL::integer";
        var modalidade = colunas.Contains("modalidade") ? "p.modalidade::text" : "NULL::text";
        var ifood = temIfood
            ? @"l.display_number::text AS NumeroIfood, s.order_type::text AS TipoIfood, s.order_amount AS TotalIfood, s.pending_amount AS PendenteIfood"
            : "NULL::text AS NumeroIfood, NULL::text AS TipoIfood, NULL::numeric AS TotalIfood, NULL::numeric AS PendenteIfood";
        var juncoes = temIfood
            ? @"LEFT JOIN ifood_order_links l ON l.pedido_id = p.id AND l.estabelecimento_id = p.id_estabelecimento
  LEFT JOIN ifood_order_snapshots s ON s.merchant_id = l.merchant_id AND s.external_order_id = l.external_order_id
                                   AND s.estabelecimento_id = l.estabelecimento_id"
            : "";
        // Pedido do iFood concluído/cancelado no app é terminal: o status da loja pode ter ficado "rascunho", mas ele não está mais
        // em operação e não entra em "em aberto" (#103). Pedido sem iFood (snapshot nulo) nunca é filtrado por aqui. Só filtra se a
        // coluna remote_status existir (o import real a grava; esquemas antigos ou tabelas de teste mínimas, não).
        var temRemoteStatus = temIfood && await APIBack.Repository.SondaDeEsquema.ColunaAsync(c, null, "ifood_order_snapshots", "remote_status", ct);
        var terminalIfood = temRemoteStatus ? " AND (s.remote_status IS NULL OR s.remote_status NOT IN ('CANCELLED', 'CONCLUDED'))" : "";

        var linhas = await c.QueryAsync<Linha>(new CommandDefinition($@"
SELECT p.id AS Id, p.status_pedido AS Status, p.value::text AS Valor, p.data_pedido::text AS DataPedido,
       {origem} AS Origem, {canal} AS Canal, {statusPagamento} AS StatusPagamento, {tipoPagamento} AS TipoPagamento,
       {motoboy} AS MotoboyResponsavel, {modalidade} AS Modalidade, {ifood}
  FROM pedido p
  {juncoes}
 WHERE p.id_estabelecimento = @loja AND COALESCE(p.status_pedido, 1) = ANY(@status){terminalIfood}
 ORDER BY p.id", new { loja, status = StatusAbertos }, cancellationToken: ct));

        return linhas.Select(l => Traduzir(l, contaMaquininha)).ToList();
    }

    private static readonly string[] ColunasOpcionais = { "origem", "canal", "status_pagamento", "tipo_pagamento", "motoboy_responsavel", "modalidade" };

    private static async Task<(HashSet<string> Colunas, bool TemIfood)> Esquema(NpgsqlConnection c, CancellationToken ct)
    {
        var colunas = new HashSet<string>();
        foreach (var coluna in ColunasOpcionais)
            if (await APIBack.Repository.SondaDeEsquema.ColunaAsync(c, null, "pedido", coluna, ct)) colunas.Add(coluna);
        return (colunas, await APIBack.Repository.SondaDeEsquema.TabelasAsync(c, null, ct, "ifood_order_links", "ifood_order_snapshots"));
    }

    private static PedidoEmAberto Traduzir(Linha l, bool contaMaquininha)
    {
        var ifood = !string.IsNullOrWhiteSpace(l.NumeroIfood) || l.Origem == "ifood";
        var numero = !string.IsNullOrWhiteSpace(l.NumeroIfood) ? $"#{l.NumeroIfood!.Trim()}" : $"#{l.Id}";
        // iFood: total oficial atual do pedido (não o saldo a receber). Demais: valor gravado no pedido.
        var valor = ifood && l.TotalIfood is { } oficial ? oficial : Dinheiro(l.Valor);
        var (pagamento, forma, responsavel) = CaixaRegras.SituacaoDoPagamento(l.StatusPagamento, l.TipoPagamento, ifood, l.PendenteIfood,
            l.MotoboyResponsavel.HasValue);
        return new PedidoEmAberto(numero, Onde(l, ifood), CaixaRegras.R2(valor), StatusPedidoExtensions.ToApiKey(l.Status), DiaOriginal(l.DataPedido),
            l.Id, pagamento, forma, responsavel, ModalidadeDe(l, ifood), l.MotoboyResponsavel,
            CaixaRegras.Conciliacao(pagamento, forma, ifood, l.TipoPagamento, contaMaquininha));
    }

    /// <summary>
    /// Só o que alguém afirmou: a coluna gravada pela origem ou, no iFood, o tipo do pedido no app. Sem isso é nula (desconhecida):
    /// nunca se deduz delivery pela falta de endereço nem retirada pela falta de motoboy.
    /// </summary>
    internal static string? ModalidadeDe(Linha l, bool ifood)
    {
        if (!string.IsNullOrWhiteSpace(l.Modalidade)) return l.Modalidade.Trim().ToLowerInvariant();
        return ifood ? APIBack.Model.Delivery.PedidoModalidade.DoTipoIfood(l.TipoIfood) : null;
    }

    internal static string Onde(Linha l, bool ifood)
    {
        if (ifood)
            return l.TipoIfood?.Trim().ToUpperInvariant() switch
            {
                "DELIVERY" => "iFood · entrega", "TAKEOUT" => "iFood · retirada", "INDOOR" => "iFood · no local", _ => "iFood",
            };
        var chave = (string.IsNullOrWhiteSpace(l.Canal) ? l.Origem : l.Canal)?.Trim().ToLowerInvariant();
        return chave switch
        {
            null or "" => "Pedido", "whatsapp" or "bot" => "WhatsApp", "app" => "App", "balcao" or "balcão" => "Balcão",
            "cardapio" => "Cardápio web", "atendente" or "manual" => "Atendente", "simulador" => "Simulador",
            _ => char.ToUpperInvariant(chave[0]) + chave[1..],
        };
    }

    internal static decimal Dinheiro(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return 0;
        var t = texto.Trim().Replace("R$", "").Trim();
        // "1.234,50" (pt-BR) ou "1234.50" (banco).
        if (t.Contains(',')) t = t.Replace(".", "").Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : 0;
    }

    /// <summary>Coluna legada: "AAAA-MM-DD…" ou "dd/MM/AAAA". Devolve AAAA-MM-DD, ou null se não der para ler.</summary>
    internal static string? DiaOriginal(string? bruto)
    {
        if (string.IsNullOrWhiteSpace(bruto)) return null;
        var t = bruto.Trim();
        if (t.Length >= 10 && DateOnly.TryParseExact(t[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso))
            return iso.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (t.Length >= 10 && DateOnly.TryParseExact(t[..10], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var br))
            return br.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return null;
    }
}
