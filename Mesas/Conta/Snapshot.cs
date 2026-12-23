using System.Text.Json;
using System.Text.Json.Nodes;
using APIBack.Mesas.Nucleo;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Conta;

/// <summary>
/// Retrato da conta de uma sessão num instante: lê itens, partes, taxas, descontos, isenções, créditos e pagamentos e entrega
/// a conta da mesa e de cada comanda já calculadas (pelo <see cref="ContaRegras"/>). Usado pela leitura e por todos os comandos.
/// </summary>
public sealed class Snapshot
{
    public Guid SessaoId { get; private set; }
    public Guid MesaId { get; private set; }
    public int Pessoas { get; private set; }
    public int Rolhas { get; private set; }
    public decimal Rodizio { get; private set; }
    public string? Divisao { get; private set; }
    public ContaMesa Mesa { get; private set; } = null!;
    public IReadOnlyList<ComandaCompleta> Comandas { get; private set; } = Array.Empty<ComandaCompleta>();
    private IReadOnlyList<TaxaCfg> _config = Array.Empty<TaxaCfg>();
    private IReadOnlyList<ItemRow> _itens = Array.Empty<ItemRow>();

    public sealed record ComandaRow(Guid Id, string Tipo, bool Aberta, Guid? PessoaId, string Nome, bool Fechada, bool Paga);
    public sealed record ComandaCompleta(ComandaRow Row, ContaComanda Conta);
    public sealed class ItemRow { public Guid Id { get; set; } public int EmPreparoFlag { get; set; } }

    public int EmPreparo(Guid comandaId) =>
        _itens.Count(i => i.EmPreparoFlag == 1 && Comandas.Any(c => c.Row.Id == comandaId)
            && PartesPorItem.TryGetValue(i.Id, out var ps) && ps.Any(p => p.ComandaId == comandaId));
    private IReadOnlyDictionary<Guid, List<ParteItem>> PartesPorItem { get; set; } = new Dictionary<Guid, List<ParteItem>>();

    public static IReadOnlyList<TaxaCfg> LerTaxas(JsonObject config)
    {
        var lista = new List<TaxaCfg>();
        if (config["taxas"] is JsonArray arr)
            foreach (var n in arr)
            {
                if (n is not JsonObject o) continue;
                lista.Add(new TaxaCfg(
                    o["id"]?.GetValue<string>() ?? "",
                    o["tipo"]?.GetValue<string>() ?? "",
                    o["rotulo"]?.GetValue<string>() ?? "",
                    Num(o["percentual"]),
                    Num(o["valor"]),
                    o["porPessoa"]?.GetValue<bool>() ?? false,
                    o["ativa"]?.GetValue<bool>() ?? false,
                    o["quemLibera"]?.GetValue<string>() ?? "gestor"));
            }
        return lista;
    }

    private static decimal? Num(JsonNode? n)
    {
        if (n is JsonValue v)
        {
            if (v.TryGetValue<double>(out var d)) return (decimal)d;
            if (v.TryGetValue<decimal>(out var m)) return m;
        }
        return null;
    }

    public static async Task<Snapshot> Ler(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, Guid sessaoId, IReadOnlyList<TaxaCfg> taxas, CancellationToken ct)
    {
        CommandDefinition Sql(string sql, object args) => new(sql, args, tx, cancellationToken: ct);

        var ses = await c.QueryFirstOrDefaultAsync<SessaoRow>(Sql("""
            SELECT mesa_id AS MesaId, rodizio::text AS RodizioTxt, rolhas AS Rolhas, ocupantes_anonimos AS Anonimos FROM mesa_sessao WHERE id = @s AND estabelecimento_id = @loja
            """, new { s = sessaoId, loja })) ?? throw MesasException.NaoEncontrado("Sessão não encontrada.");

        var comandas = (await c.QueryAsync<ComandaDb>(Sql("""
            SELECT id AS Id, tipo AS Tipo, aberta AS Aberta, pessoa_id AS PessoaId, nome AS Nome,
                   (fechada_em IS NOT NULL) AS Fechada, (fechamento IS NOT NULL) AS Paga
              FROM mesa_comanda WHERE sessao_id = @s ORDER BY ordem, criado_em
            """, new { s = sessaoId }))).ToList();

        var itensDb = (await c.QueryAsync<ItemDb>(Sql("""
            SELECT id AS Id, preco AS Preco, qtd AS Qtd, estado AS Estado, incluso AS Incluso, (cortesia IS NOT NULL) AS Cortesia,
                   (CASE WHEN estado IN ('aguardando_aprovacao','em_fila','em_preparo','pronto','aguardando_retirada') THEN 1 ELSE 0 END) AS EmPreparo
              FROM mesa_item WHERE sessao_id = @s
            """, new { s = sessaoId }))).ToList();

        var partesDb = (await c.QueryAsync<ParteDb>(Sql(
            "SELECT item_id AS ItemId, comanda_id AS ComandaId, percentual AS Percentual FROM mesa_item_parte ip WHERE ip.item_id = ANY(@ids)",
            new { ids = itensDb.Select(i => i.Id).ToArray() }))).ToList();
        var partesPorItem = partesDb.GroupBy(p => p.ItemId).ToDictionary(g => g.Key, g => g.Select(p => new ParteItem(p.ComandaId, p.Percentual)).ToList());

        var itens = itensDb.Select(i => new ItemConta(i.Preco, i.Qtd, i.Estado, i.Incluso, i.Cortesia,
            partesPorItem.TryGetValue(i.Id, out var ps) ? ps : new List<ParteItem>())).ToList();

        var descontos = (await c.QueryAsync<DescontoDb>(Sql(
            "SELECT comanda_id AS ComandaId, percentual AS Percentual, valor AS Valor FROM mesa_desconto WHERE sessao_id = @s", new { s = sessaoId })))
            .Select(d => new DescontoConta(d.ComandaId, d.Percentual, d.Valor)).ToList();

        var isencoes = (await c.QueryAsync<IsencaoDb>(Sql(
            "SELECT comanda_id AS ComandaId, taxa_id AS TaxaId, por AS Por, motivo AS Motivo FROM mesa_isencao WHERE sessao_id = @s", new { s = sessaoId })))
            .Select(x => new IsencaoConta(x.ComandaId, x.TaxaId, x.Por, x.Motivo)).ToList();

        var creditosDb = (await c.QueryAsync<CreditoDb>(Sql(
            "SELECT valor AS Valor, estornado AS Estornado, distribuicao::text AS DistTxt FROM mesa_credito WHERE sessao_id = @s", new { s = sessaoId }))).ToList();
        var creditos = creditosDb.Select(k => new CreditoConta(k.Valor, k.Estornado, ParseDist(k.DistTxt))).ToList();

        var pagsDb = (await c.QueryAsync<PagDb>(Sql(
            "SELECT id AS Id, comanda_id AS ComandaId, valor AS Valor, recebimento_id AS RecebimentoId, estorna_id AS EstornaId FROM mesa_pagamento WHERE sessao_id = @s",
            new { s = sessaoId }))).ToList();
        var alvosEstorno = pagsDb.Where(p => p.EstornaId is not null).Select(p => p.EstornaId!.Value).ToHashSet();
        var recEstornados = pagsDb.Where(p => alvosEstorno.Contains(p.Id)).Select(p => p.RecebimentoId).ToHashSet();
        var pagamentos = pagsDb.Select(p => new PagamentoConta(p.Id, p.ComandaId, p.Valor, p.RecebimentoId,
            p.EstornaId is null && !recEstornados.Contains(p.RecebimentoId))).ToList();

        var pessoas = await c.ExecuteScalarAsync<int>(Sql("SELECT COUNT(*) FROM mesa_pessoa WHERE sessao_id = @s", new { s = sessaoId }));
        var divisao = await c.QueryFirstOrDefaultAsync<string?>(Sql("SELECT modo FROM mesa_divisao WHERE sessao_id = @s AND ativa LIMIT 1", new { s = sessaoId }));

        var rodizio = RodizioTotal(ses.RodizioTxt);
        var n = pessoas + ses.Anonimos;
        if (n == 0) n = QtdRodizio(ses.RodizioTxt);

        var comandasConta = comandas.Select(x => new ComandaConta(x.Id, x.Tipo, x.Aberta, x.Fechada || x.Paga)).ToList();
        var mesa = ContaRegras.Mesa(itens, rodizio, n, ses.Rolhas, descontos, taxas, isencoes, comandasConta, creditos, pagamentos);

        var snap = new Snapshot
        {
            SessaoId = sessaoId, MesaId = ses.MesaId, Pessoas = n, Rolhas = ses.Rolhas, Rodizio = rodizio, Divisao = divisao,
            Mesa = mesa, _config = taxas, PartesPorItem = partesPorItem,
            _itens = itensDb.Select(i => new ItemRow { Id = i.Id, EmPreparoFlag = i.EmPreparo }).ToList(),
        };
        snap.Comandas = comandas.Select(x =>
        {
            var cc = comandasConta.First(k => k.Id == x.Id);
            var conta = ContaRegras.Comanda(cc, itens, rodizio, mesa, isencoes, pagamentos, creditos);
            return new ComandaCompleta(new ComandaRow(x.Id, x.Tipo, x.Aberta, x.PessoaId, x.Nome, x.Fechada, x.Paga), conta);
        }).ToList();
        return snap;
    }

    public ContaDto ParaDto(string papel)
    {
        bool PodeLiberar(string taxaId)
        {
            var cf = _config.FirstOrDefault(x => x.Id == taxaId);
            return papel is MesasPermissoes.PapelDono or MesasPermissoes.PapelGerente
                || (papel == MesasPermissoes.PapelGarcom && cf?.QuemLibera == "garcom");
        }
        var taxas = Mesa.Taxas.Select(t => new TaxaLeituraDto(t.Id, t.Tipo, t.Rotulo, t.Bruto, t.Valor, t.Isenta, t.Parcial, t.Por, t.Motivo, PodeLiberar(t.Id))).ToList();
        var porComanda = Comandas.Select(x => new ComandaLeituraDto(x.Row.Id, x.Row.Tipo, x.Row.Nome, x.Row.PessoaId, x.Row.Aberta,
            x.Row.Fechada, x.Conta.Situacao, x.Conta.Subtotal, x.Conta.Desconto, x.Conta.Taxa, x.Conta.Total, x.Conta.Pago, x.Conta.Abatido, x.Conta.Saldo)).ToList();
        return new ContaDto(SessaoId, MesaId, Mesa.Subtotal, Mesa.Desconto, Mesa.Taxa, Mesa.Rodizio, Mesa.Total, Mesa.Pago, Mesa.Saldo,
            Mesa.Credito, Pessoas, Rolhas, taxas, porComanda, Divisao);
    }

    private static IReadOnlyList<DistribuicaoCredito> ParseDist(string? txt)
    {
        if (string.IsNullOrWhiteSpace(txt)) return Array.Empty<DistribuicaoCredito>();
        try
        {
            using var doc = JsonDocument.Parse(txt);
            var lista = new List<DistribuicaoCredito>();
            foreach (var e in doc.RootElement.EnumerateArray())
                if (e.TryGetProperty("comandaId", out var cid) && e.TryGetProperty("valor", out var val) && Guid.TryParse(cid.GetString(), out var g))
                    lista.Add(new DistribuicaoCredito(g, val.GetDecimal()));
            return lista;
        }
        catch { return Array.Empty<DistribuicaoCredito>(); }
    }

    private static decimal RodizioTotal(string? txt)
    {
        if (string.IsNullOrWhiteSpace(txt)) return 0m;
        try
        {
            using var doc = JsonDocument.Parse(txt);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return 0m;
            decimal total = 0m;
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var preco = e.TryGetProperty("preco", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDecimal() : 0m;
                var qtd = e.TryGetProperty("qtd", out var q) && q.ValueKind == JsonValueKind.Number ? q.GetDecimal() : 0m;
                total += preco * qtd;
            }
            return ContaRegras.R2(total);
        }
        catch { return 0m; }
    }

    private static int QtdRodizio(string? txt)
    {
        if (string.IsNullOrWhiteSpace(txt)) return 0;
        try
        {
            using var doc = JsonDocument.Parse(txt);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return 0;
            var n = 0;
            foreach (var e in doc.RootElement.EnumerateArray())
                if (e.TryGetProperty("qtd", out var q) && q.ValueKind == JsonValueKind.Number) n += q.GetInt32();
            return n;
        }
        catch { return 0; }
    }

    private sealed class SessaoRow { public Guid MesaId { get; set; } public string? RodizioTxt { get; set; } public short Rolhas { get; set; } public short Anonimos { get; set; } }
    private sealed class ComandaDb { public Guid Id { get; set; } public string Tipo { get; set; } = ""; public bool Aberta { get; set; } public Guid? PessoaId { get; set; } public string Nome { get; set; } = ""; public bool Fechada { get; set; } public bool Paga { get; set; } }
    private sealed class ItemDb { public Guid Id { get; set; } public decimal Preco { get; set; } public decimal Qtd { get; set; } public string Estado { get; set; } = ""; public bool Incluso { get; set; } public bool Cortesia { get; set; } public int EmPreparo { get; set; } }
    private sealed class ParteDb { public Guid ItemId { get; set; } public Guid ComandaId { get; set; } public decimal Percentual { get; set; } }
    private sealed class DescontoDb { public Guid? ComandaId { get; set; } public decimal? Percentual { get; set; } public decimal? Valor { get; set; } }
    private sealed class IsencaoDb { public Guid? ComandaId { get; set; } public string TaxaId { get; set; } = ""; public string? Por { get; set; } public string? Motivo { get; set; } }
    private sealed class CreditoDb { public decimal Valor { get; set; } public bool Estornado { get; set; } public string? DistTxt { get; set; } }
    private sealed class PagDb { public Guid Id { get; set; } public Guid? ComandaId { get; set; } public decimal Valor { get; set; } public Guid RecebimentoId { get; set; } public Guid? EstornaId { get; set; } }
}
