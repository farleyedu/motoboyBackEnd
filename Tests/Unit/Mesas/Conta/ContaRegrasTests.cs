using APIBack.Mesas.Conta;
using Xunit;
using R = APIBack.Mesas.Conta.ContaRegras;

namespace APIBack.Tests.Unit.Mesas.Conta;

/// <summary>Regras puras do dinheiro do P14: arredondamento, subtotal, taxas, isenção, divisão de item, pagar a mais (crédito/gorjeta/troco) e saldo.</summary>
public sealed class ContaRegrasTests
{
    private static readonly Guid C1 = Guid.NewGuid(), C2 = Guid.NewGuid(), C3 = Guid.NewGuid(), Col = Guid.NewGuid();

    private static ItemConta Item(decimal preco, decimal qtd, params (Guid Comanda, decimal Pct)[] partes) =>
        new(preco, qtd, "entregue", false, false, partes.Length == 0
            ? new[] { new ParteItem(Col, 100m) } : partes.Select(p => new ParteItem(p.Comanda, p.Pct)).ToArray());

    private static TaxaCfg Servico(decimal pct = 10m) => new("tx-servico", "servico", "Serviço", pct, null, false, true, "garcom");
    private static TaxaCfg Couvert(decimal valor = 12m) => new("tx-couvert", "couvert", "Couvert", null, valor, true, true, "gestor");
    private static TaxaCfg Rolha(decimal valor = 40m) => new("tx-rolha", "rolha", "Rolha", null, valor, false, true, "gestor");
    private static TaxaCfg Minima(decimal valor = 60m) => new("tx-minima", "consumacaoMinima", "Mínima", null, valor, true, true, "gestor");

    private static readonly ComandaConta Coletiva = new(Col, "coletiva", true, false);

    // ---------------- subtotal e serviço ----------------

    [Fact]
    public void Subtotal_e_servico_de_10_porcento()
    {
        var itens = new[] { Item(89.90m, 1), Item(12m, 2) };
        var m = R.Mesa(itens, 0, 2, 0, Array.Empty<DescontoConta>(), new[] { Servico() }, Array.Empty<IsencaoConta>(),
            new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(113.90m, m.Subtotal);        // 89,90 + 24
        Assert.Equal(11.39m, m.Taxa);             // 10%
        Assert.Equal(125.29m, m.Total);
        Assert.Equal(125.29m, m.Saldo);
    }

    [Fact]
    public void Arredondamento_meio_centavo_sobe()
    {
        // 33,33 * 3 = 99,99; serviço 10% = 9,999 -> 10,00 (away from zero)
        var m = R.Mesa(new[] { Item(33.33m, 3) }, 0, 1, 0, Array.Empty<DescontoConta>(), new[] { Servico() },
            Array.Empty<IsencaoConta>(), new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(99.99m, m.Subtotal);
        Assert.Equal(10.00m, m.Taxa);
        Assert.Equal(109.99m, m.Total);
    }

    [Fact]
    public void Couvert_por_pessoa_e_rolha_por_garrafa()
    {
        var m = R.Mesa(new[] { Item(50m, 1) }, 0, 3, 2, Array.Empty<DescontoConta>(), new[] { Couvert(12m), Rolha(40m) },
            Array.Empty<IsencaoConta>(), new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(50m, m.Subtotal);
        Assert.Equal(36m + 80m, m.Taxa);          // couvert 12*3 + rolha 40*2
        Assert.Equal(166m, m.Total);
    }

    [Fact]
    public void Consumacao_minima_cobra_a_diferenca()
    {
        // mínima 60/pessoa, 2 pessoas = 120; consumo 100 -> cobra 20
        var m = R.Mesa(new[] { Item(100m, 1) }, 0, 2, 0, Array.Empty<DescontoConta>(), new[] { Minima(60m) },
            Array.Empty<IsencaoConta>(), new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(20m, m.Taxa);
        Assert.Equal(120m, m.Total);
    }

    [Fact]
    public void Consumacao_minima_zero_quando_consumo_passa()
    {
        var m = R.Mesa(new[] { Item(200m, 1) }, 0, 2, 0, Array.Empty<DescontoConta>(), new[] { Minima(60m) },
            Array.Empty<IsencaoConta>(), new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(0m, m.Taxa);
        Assert.Equal(200m, m.Total);
    }

    [Fact]
    public void Desconto_percentual_entra_antes_do_servico()
    {
        var desc = new[] { new DescontoConta(null, 0.1m, null) };  // 10%
        var m = R.Mesa(new[] { Item(100m, 1) }, 0, 1, 0, desc, new[] { Servico() }, Array.Empty<IsencaoConta>(),
            new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(100m, m.Subtotal);
        Assert.Equal(10m, m.Desconto);
        Assert.Equal(9m, m.Taxa);                 // 10% de (100-10)
        Assert.Equal(99m, m.Total);
    }

    [Fact]
    public void Isencao_da_mesa_zera_o_servico()
    {
        var isen = new[] { new IsencaoConta(null, "tx-servico", "Ana", "Cortesia") };
        var m = R.Mesa(new[] { Item(100m, 1) }, 0, 1, 0, Array.Empty<DescontoConta>(), new[] { Servico() }, isen,
            new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(0m, m.Taxa);
        Assert.True(m.Taxas[0].Isenta);
        Assert.Equal(100m, m.Total);
    }

    [Fact]
    public void Cortesia_e_incluso_nao_entram_na_conta()
    {
        var cortesia = new ItemConta(50m, 1, "entregue", false, true, new[] { new ParteItem(Col, 100m) });
        var incluso = new ItemConta(30m, 1, "entregue", true, false, new[] { new ParteItem(Col, 100m) });
        var m = R.Mesa(new[] { Item(20m, 1), cortesia, incluso }, 0, 1, 0, Array.Empty<DescontoConta>(), Array.Empty<TaxaCfg>(),
            Array.Empty<IsencaoConta>(), new[] { Coletiva }, Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        Assert.Equal(20m, m.Subtotal);
    }

    // ---------------- divisão de item ----------------

    [Fact]
    public void Repartir_em_tres_iguais_fecha_100()
    {
        var partes = R.Repartir(new[] { C1, C2, C3 });
        Assert.Equal(3, partes.Count);
        Assert.Equal(100m, partes.Sum(p => p.Percentual));
    }

    [Fact]
    public void Dividir_item_por_percentual_fecha_cem()
    {
        var partes = R.DividirItem(90m, new (Guid, decimal?, decimal?)[] { (C1, 50m, null), (C2, 25m, null), (C3, 25m, null) });
        Assert.Equal(3, partes.Count);
        Assert.Equal(100m, partes.Sum(p => p.Percentual));
    }

    [Fact]
    public void Dividir_item_por_valor_vira_percentual()
    {
        var partes = R.DividirItem(100m, new (Guid, decimal?, decimal?)[] { (C1, null, 75m), (C2, null, 25m) });
        Assert.Equal(75m, partes[0].Percentual);
        Assert.Equal(25m, partes[1].Percentual);
    }

    [Fact]
    public void Dividir_item_soma_errada_recusa()
    {
        var ex = Assert.Throws<ContaRegraException>(() =>
            R.DividirItem(90m, new (Guid, decimal?, decimal?)[] { (C1, 50m, null), (C2, 30m, null) }));
        Assert.Equal("VALIDACAO", ex.Codigo);
    }

    [Fact]
    public void Dividir_item_aceita_fracao_zero_a_um()
    {
        var partes = R.DividirItem(90m, new (Guid, decimal?, decimal?)[] { (C1, 0.5m, null), (C2, 0.5m, null) });
        Assert.Equal(100m, partes.Sum(p => p.Percentual));
    }

    // ---------------- conta por comanda ----------------

    [Fact]
    public void Conta_por_comanda_rateia_taxa_e_item_dividido()
    {
        // C1: 60; C2: 40; item de 100 dividido 60/40. Serviço 10%.
        var itens = new[] { Item(100m, 1, (C1, 60m), (C2, 40m)) };
        var comandas = new[] { new ComandaConta(C1, "individual", true, false), new ComandaConta(C2, "individual", true, false) };
        var m = R.Mesa(itens, 0, 2, 0, Array.Empty<DescontoConta>(), new[] { Servico() }, Array.Empty<IsencaoConta>(), comandas,
            Array.Empty<CreditoConta>(), Array.Empty<PagamentoConta>());
        var c1 = R.Comanda(comandas[0], itens, 0, m, Array.Empty<IsencaoConta>(), Array.Empty<PagamentoConta>(), Array.Empty<CreditoConta>());
        var c2 = R.Comanda(comandas[1], itens, 0, m, Array.Empty<IsencaoConta>(), Array.Empty<PagamentoConta>(), Array.Empty<CreditoConta>());
        Assert.Equal(60m, c1.Subtotal);
        Assert.Equal(6m, c1.Taxa);
        Assert.Equal(66m, c1.Total);
        Assert.Equal(44m, c2.Total);
        Assert.Equal(m.Total, R.R2(c1.Total + c2.Total));
    }

    // ---------------- receber: parcial, a mais, crédito, gorjeta, troco ----------------

    [Fact]
    public void Pagamento_parcial_deixa_saldo()
    {
        var rc = R.Receber(new[] { (50m, "pix") }, 100m, null, Array.Empty<ComandaSaldo>());
        Assert.Equal(0m, rc.Excesso);
        Assert.Single(rc.Pagamentos);
        Assert.Equal(50m, rc.Pagamentos[0].Valor);
    }

    [Fact]
    public void Pagar_a_mais_sem_outra_conta_exige_excedente()
    {
        var ex = Assert.Throws<ContaRegraException>(() => R.Receber(new[] { (120m, "dinheiro") }, 100m, null, Array.Empty<ComandaSaldo>()));
        Assert.Equal("EXIGE_EXCEDENTE", ex.Codigo);
    }

    [Fact]
    public void Pagar_a_mais_como_troco_registra_so_o_saldo()
    {
        var rc = R.Receber(new[] { (120m, "dinheiro") }, 100m, "troco", Array.Empty<ComandaSaldo>());
        Assert.Equal(20m, rc.Excesso);
        Assert.Equal(20m, rc.Troco);
        Assert.Equal(100m, rc.Pagamentos.Sum(p => p.Valor));   // só o saldo entra como pagamento
        Assert.Equal(20m, rc.Pagamentos[^1].Troco);
    }

    [Fact]
    public void Pagar_a_mais_como_gorjeta_nao_vira_pagamento()
    {
        var rc = R.Receber(new[] { (110m, "pix") }, 100m, "gorjeta", Array.Empty<ComandaSaldo>());
        Assert.Equal(10m, rc.Gorjeta);
        Assert.Equal(0m, rc.Troco);
        Assert.Equal(100m, rc.Pagamentos.Sum(p => p.Valor));
    }

    [Fact]
    public void Pagar_a_mais_abate_outras_contas_na_proporcao()
    {
        // paga 100 numa conta de 40; sobra 60 abate C2 (saldo 30) e C3 (saldo 30) meio a meio.
        var outras = new[] { new ComandaSaldo(C2, 30m), new ComandaSaldo(C3, 30m) };
        var rc = R.Receber(new[] { (100m, "pix") }, 40m, null, outras);
        Assert.Equal(60m, rc.Excesso);
        Assert.Equal(60m, rc.Credito);
        Assert.Equal(0m, rc.Gorjeta + rc.Troco);
        Assert.Equal(2, rc.Abatido.Count);
        Assert.Equal(60m, rc.Abatido.Sum(a => a.Valor));
        Assert.Equal(40m, rc.Pagamentos.Sum(p => p.Valor));
    }

    [Fact]
    public void Pagar_a_mais_abate_o_que_cabe_e_resto_vira_gorjeta()
    {
        // paga 100 numa conta de 40; sobra 60, mas as outras só têm 20 de saldo; 40 restantes viram gorjeta.
        var outras = new[] { new ComandaSaldo(C2, 20m) };
        var rc = R.Receber(new[] { (100m, "dinheiro") }, 40m, "gorjeta", outras);
        Assert.Equal(60m, rc.Excesso);
        Assert.Equal(20m, rc.Credito);
        Assert.Equal(40m, rc.Gorjeta);
        Assert.Equal(40m, rc.Pagamentos.Sum(p => p.Valor));
    }

    // ---------------- estorno (flag Live) ----------------

    [Fact]
    public void Pagamento_estornado_nao_conta_no_pago()
    {
        var reb = Guid.NewGuid();
        var vivo = new PagamentoConta(Guid.NewGuid(), null, 50m, Guid.NewGuid(), true);
        var morto = new PagamentoConta(Guid.NewGuid(), null, 50m, reb, false);  // estornado
        var m = R.Mesa(new[] { Item(100m, 1) }, 0, 1, 0, Array.Empty<DescontoConta>(), Array.Empty<TaxaCfg>(),
            Array.Empty<IsencaoConta>(), new[] { Coletiva }, Array.Empty<CreditoConta>(), new[] { vivo, morto });
        Assert.Equal(50m, m.Pago);
        Assert.Equal(50m, m.Saldo);
    }

    [Fact]
    public void Credito_estornado_nao_abate()
    {
        var cred = new CreditoConta(30m, true, new[] { new DistribuicaoCredito(C1, 30m) });
        var m = R.Mesa(new[] { Item(100m, 1) }, 0, 1, 0, Array.Empty<DescontoConta>(), Array.Empty<TaxaCfg>(),
            Array.Empty<IsencaoConta>(), new[] { Coletiva }, new[] { cred }, Array.Empty<PagamentoConta>());
        Assert.Equal(0m, m.Credito);
        Assert.Equal(100m, m.Saldo);
    }
}
