using APIBack.Acontecimentos;
using APIBack.GestaoLogica.Caixa;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Contagem por cédula, diferença, troco que fica, movimentos de gaveta e justificativa.</summary>
public class GestaoCaixaRegrasTests
{
    [Fact]
    public void Recontagem_entra_no_dia_do_fechamento()
    {
        var fechamento = new DateOnly(2026, 12, 14);
        var hoje = new DateOnly(2026, 12, 16);
        Assert.Equal(fechamento, CaixaRegras.DataDaRecontagem(fechamento, hoje, Array.Empty<DateOnly>()));
    }

    [Fact]
    public void Recontagem_de_mes_fechado_entra_hoje()
    {
        var fechamento = new DateOnly(2026, 11, 30);
        var hoje = new DateOnly(2026, 12, 2);
        Assert.Equal(hoje, CaixaRegras.DataDaRecontagem(fechamento, hoje, new[] { new DateOnly(2026, 11, 1) }));
    }

    [Theory]
    [InlineData(64, 0, 64)] // nada recebido
    [InlineData(64, 20, 44)] // recebeu uma parte: o resto continua a receber
    [InlineData(64, 64, 0)] // quitada: sai da lista
    [InlineData(64, 70, 0)] // nunca fica negativo
    public void Saldo_da_linha_desconta_o_que_ja_entrou(decimal liquido, decimal ja, decimal saldo) =>
        Assert.Equal(saldo, CaixaRegras.SaldoDaLinha(liquido, ja));

    [Fact]
    public void Conta_cedulas_e_moedas_e_recusa_contagem_invalida()
    {
        Assert.Equal(283.55m, CaixaRegras.TotalContado(new ContagemCaixa(new Dictionary<int, int> { [100] = 2, [50] = 1, [20] = 1, [10] = 1, [2] = 1 }, 1.55m)));
        Assert.Throws<GestaoException>(() => CaixaRegras.TotalContado(new ContagemCaixa(new Dictionary<int, int> { [3] = 1 }, 0)));
        Assert.Throws<GestaoException>(() => CaixaRegras.TotalContado(new ContagemCaixa(new Dictionary<int, int> { [10] = -1 }, 0)));
    }

    [Theory]
    [InlineData("PAUSADA", null, "pausada")]
    [InlineData("SEM_HORARIO", null, "horário de funcionamento")]
    [InlineData("FORA_HORARIO", "hoje às 18:00", "abre hoje às 18:00")]
    [InlineData("FORA_HORARIO", null, "Abra a loja antes de abrir o caixa")]
    [InlineData(null, null, "Abra a loja antes de abrir o caixa")]
    public void Loja_fechada_diz_o_motivo_e_manda_abrir_a_loja_primeiro(string? motivo, string? proxima, string trecho) =>
        Assert.Contains(trecho, CaixaRegras.MensagemLojaFechada(motivo, proxima));

    [Theory]
    // pago de verdade (online, balcão pago na hora): não cobra, mesmo com a forma combinada
    [InlineData("Pago", "Pix", false, null, false, "pago", "pix", null)]
    [InlineData("pago_online", "cartao_online", false, null, false, "pago", "cre", null)]
    // criado pelo Delivery/chat com "Pago online": o status nasce Pendente, mas o texto diz que o cliente já pagou
    [InlineData("Pendente", "Pago online - Pix", false, null, false, "pago", "pix", null)]
    [InlineData("Pendente", "Pago online - Pix", false, null, true, "pago", "pix", null)]
    // forma combinada NÃO prova recebimento: cobra no caixa, ou do motoboy quando ele está com o pedido
    [InlineData("Pendente", "Dinheiro", false, null, false, "a_receber", "din", "caixa")]
    [InlineData("Pendente", "Dinheiro", false, null, true, "a_receber", "din", "motoboy")]
    [InlineData(null, null, false, null, false, "a_receber", null, "caixa")]
    // ausência de informação nunca vira pago
    [InlineData("", "link", false, null, false, "a_receber", null, "caixa")]
    // iFood: o que o app cobrou é recebível externo; sobra a cobrar só se o snapshot disser que falta
    [InlineData("Pendente", null, true, 0.0, false, "recebivel_externo", null, "ifood")]
    [InlineData("Pendente", null, true, null, false, "recebivel_externo", null, "ifood")]
    [InlineData("Pendente", "Dinheiro", true, 20.0, true, "a_receber", "din", "motoboy")]
    public void Pedido_em_aberto_tem_situacao_financeira_propria(string? status, string? tipo, bool ifood, double? pendente, bool motoboy,
        string pagamento, string? forma, string? responsavel) =>
        Assert.Equal((pagamento, forma, responsavel),
            CaixaRegras.SituacaoDoPagamento(status, tipo, ifood, pendente is null ? null : (decimal)pendente, motoboy));

    [Theory]
    // forma combinada, pedido não pago: não prova recebimento
    [InlineData("Dinheiro", false, false)]
    [InlineData("Pix", false, false)]
    [InlineData("cartao_entrega", false, false)]
    // pedido pago (balcão pago na hora) ou pago online: recebido
    [InlineData("Dinheiro", true, true)]
    [InlineData("Pago online - Pix", false, true)]
    [InlineData("Pago online - cartao", false, true)]
    public void Venda_so_conta_como_recebida_se_o_pedido_esta_pago_ou_foi_pago_online(string tipo, bool pedidoPago, bool recebida)
    {
        var parte = Assert.Single(APIBack.GestaoLogica.Vendas.VendaRegras.Composicao(50m, tipo, null, null, pedidoPago));
        Assert.Equal(recebida, parte.Recebida);
        Assert.Equal(50m, parte.Valor);
        // A forma combinada continua informada (a tela mostra "pagar em dinheiro"), só não vira recebimento.
        Assert.NotNull(parte.Forma);
    }

    [Fact]
    public void Venda_sem_forma_nem_pagamento_conferido_nunca_vira_recebida_por_ausencia_de_informacao()
    {
        var parte = Assert.Single(APIBack.GestaoLogica.Vendas.VendaRegras.Composicao(50m, null, null, null, pedidoPago: false));
        Assert.Null(parte.Forma);
        Assert.False(parte.Recebida);
    }

    [Fact]
    public void Forma_da_linha_da_fita_vem_da_conta_e_venda_dividida_nao_vira_tudo_dinheiro()
    {
        var partes = new List<(string? Forma, decimal Valor)> { ("din", 66.90m), ("pix", 20m) };
        // A forma principal da venda é din, mas a linha de R$ 20 entrou na maquininha: não é dinheiro da gaveta.
        Assert.Equal("din", CaixaRegras.FormaDaLinha(FormaDestino.Gaveta, "din", partes, 66.90m));
        Assert.Equal("pix", CaixaRegras.FormaDaLinha(FormaDestino.Maquininha, "din", partes, 20m));
        Assert.Equal("ifood", CaixaRegras.FormaDaLinha(FormaDestino.Ifood, "din", partes, 50m));
        // Cartão e Pix sem parte que case com o valor: a principal vale se for de maquininha; senão Pix (nunca din).
        Assert.Equal("cre", CaixaRegras.FormaDaLinha(FormaDestino.Maquininha, "cre", new List<(string?, decimal)>(), 40.5m));
        // Sem forma conhecida a linha NÃO vira Pix: fica "outro" (fora de qualquer forma conferida).
        Assert.Equal("outro", CaixaRegras.FormaDaLinha(FormaDestino.Maquininha, "din", new List<(string?, decimal)>(), 9m));
        Assert.Equal("outro", CaixaRegras.FormaDaLinha(FormaDestino.Maquininha, null, new List<(string?, decimal)>(), 9m));
    }

    [Fact]
    public void Diferenca_justificativa_e_troco_que_fica()
    {
        Assert.Equal(-2m, CaixaRegras.Diferenca(25, 23));
        Assert.Throws<GestaoException>(() => CaixaRegras.ExigirJustificativa(-2, " "));
        CaixaRegras.ExigirJustificativa(0, null);
        Assert.Equal((10m, 13m), CaixaRegras.Repartir(23, 10));
        Assert.Equal((23m, 0m), CaixaRegras.Repartir(23, 50)); // não fica mais do que há
        Assert.True(CaixaRegras.MaquininhaConfere(96.5m, 96.505m));
    }

    [Fact]
    public void Movimento_nao_tira_mais_do_que_ha_na_gaveta()
    {
        Assert.Equal("SEM_SALDO", Assert.Throws<GestaoException>(() => CaixaRegras.ValidarMovimento(MovimentoCaixa.Sangria, 200, 192.9m)).Codigo);
        CaixaRegras.ValidarMovimento(MovimentoCaixa.Suprimento, 200, 0);
        Assert.Throws<GestaoException>(() => CaixaRegras.ValidarMovimento(MovimentoCaixa.Pagamento, 0, 10));
        Assert.Throws<GestaoException>(() => CaixaRegras.ValidarMovimento("troco", 1, 10));
    }

    [Fact]
    public void Recebimento_antecipado_nao_cobra_pedido_pago_online_mesmo_com_status_pendente()
    {
        var erro = AntecipadoRegras.Barreira((int)APIBack.Model.Enum.StatusPedido.Pendente, "Pendente", "Pago online - Pix", "Dinheiro", false, false);
        Assert.Equal("JA_PAGO", erro!.Codigo);
        Assert.False(erro.Replay);
    }

    // ---- P2: conferência digital

    private static LinhaFita Digital(string tipo, string forma, decimal valor, int? pedido = null, string? canal = null, bool comMotoboy = false) =>
        new($"x{valor}{tipo}{pedido}", "10:00", tipo, "d", forma, valor, PedidoId: pedido, Destino: FormaDestino.Maquininha, Canal: canal, ComMotoboy: comMotoboy);

    [Fact]
    public void Estorno_e_ajuste_digital_descontam_do_esperado_da_forma()
    {
        var fita = new[] { Digital("venda", "pix", 80m, 1), Digital("venda", "pix", 30m, 2), Digital("canc", "pix", -80m, 1), Digital("corr", "pix", -5m, 2) };
        Assert.Equal(25m, CaixaRegras.MaquininhaEsperada(fita, "pix"));
        var (formas, _) = CaixaRegras.DigitalDaFita(fita);
        Assert.Equal(25m, formas["pix"].Esperado);
        // o pedido 1 foi estornado por inteiro: não aparece mais na lista
        Assert.Equal(new[] { 2 }, formas["pix"].Pedidos.Select(p => p.PedidoId));
    }

    [Fact]
    public void Canal_online_fica_fora_do_esperado_da_maquininha_e_vai_para_a_linha_online()
    {
        var fita = new[] { Digital("venda", "pix", 40m, 1), Digital("venda", "pix", 25m, 2, CanalDaLinha.Online), Digital("venda", "cre", 10m, 3, CanalDaLinha.Online),
            new LinhaFita("i", "10:00", "venda", "d", "ifood", 50m, Destino: FormaDestino.Ifood) };
        Assert.Equal(40m, CaixaRegras.MaquininhaEsperada(fita, "pix"));
        var (formas, ifood) = CaixaRegras.DigitalDaFita(fita);
        Assert.Equal(25m, formas["pixOnline"].Esperado);
        Assert.Equal(10m, formas["cartaoOnline"].Esperado);
        Assert.Equal(50m, ifood);
    }

    [Fact]
    public void Cartao_com_motoboy_conta_no_esperado_e_vem_marcado_na_lista()
    {
        var (formas, _) = CaixaRegras.DigitalDaFita(new[] { Digital("venda", "cre", 60m, 7, comMotoboy: true) });
        Assert.Equal(60m, formas["cre"].Esperado);
        Assert.True(formas["cre"].Pedidos.Single().ComMotoboy);
    }

    [Theory]
    [InlineData(80.0, 80.0, false, "bate")]
    [InlineData(80.0, 79.995, false, "bate")] // abaixo de 1 centavo
    [InlineData(80.0, 70.0, false, "divergente")]
    [InlineData(0.0, 0.0, false, "sem_movimento")]
    [InlineData(0, null, true, "sem_movimento")]
    [InlineData(10, null, true, "divergente")] // "sem movimento" com algo esperado é divergência, não zero escondido
    [InlineData(0.0, 5.0, false, "divergente")]
    public void Situacao_por_forma(double esperado, double? informado, bool semMovimento, string situacao) =>
        Assert.Equal(situacao, CaixaRegras.SituacaoDaForma("pix", (decimal)esperado, informado is null ? null : (decimal)informado, semMovimento).Situacao);

    [Fact]
    public void Vazio_nunca_e_zero()
    {
        var ex = Assert.Throws<GestaoException>(() => CaixaRegras.SituacaoDaForma("deb", 0m, null, false));
        Assert.Equal("CONFERENCIA_INCOMPLETA", ex.Codigo);
        Assert.Equal(422, ex.Status);
    }

    private static IReadOnlyDictionary<string, FormaDigitalDaContagem> Esperado(decimal deb, decimal cre, decimal pix) => new Dictionary<string, FormaDigitalDaContagem>
    {
        ["deb"] = new(deb, Array.Empty<PedidoDaConferencia>()), ["cre"] = new(cre, Array.Empty<PedidoDaConferencia>()), ["pix"] = new(pix, Array.Empty<PedidoDaConferencia>()),
    };

    [Fact]
    public void Digital_divergente_exige_justificativa_da_forma_e_envia_ao_gerente_mesmo_com_gaveta_batendo()
    {
        var esperado = Esperado(80m, 0m, 7m);
        var informado = new Dictionary<string, DigitalInformadoRequest>
        {
            ["deb"] = new(80m), ["cre"] = new(null, true), ["pix"] = new(5m, false, "Pix caiu direto na conta"),
        };
        var digital = CaixaRegras.ConferirDigital(esperado, informado, null);
        Assert.Equal("bate", digital["deb"].Situacao);
        Assert.Equal("sem_movimento", digital["cre"].Situacao);
        Assert.Equal("divergente", digital["pix"].Situacao);
        Assert.True(CaixaRegras.PrecisaDoGerente(0m, 5m, digital.Values));
        Assert.False(CaixaRegras.PrecisaDoGerente(2m, 5m, digital.Values.Where(d => d.Situacao != "divergente")));

        informado["pix"] = new(5m, false, "ok"); // menos de 3 letras
        Assert.Equal("CAMPO_INVALIDO", Assert.Throws<GestaoException>(() => CaixaRegras.ConferirDigital(esperado, informado, null)).Codigo);
    }

    [Fact]
    public void Cliente_antigo_usa_maquininha_numerica_mas_forma_ausente_e_incompleta()
    {
        var esperado = Esperado(10m, 0m, 0m);
        var completo = CaixaRegras.ConferirDigital(esperado, null, new Dictionary<string, decimal> { ["deb"] = 10m, ["cre"] = 0m, ["pix"] = 0m });
        Assert.Equal("bate", completo["deb"].Situacao);
        var ex = Assert.Throws<GestaoException>(() => CaixaRegras.ConferirDigital(esperado, null, new Dictionary<string, decimal> { ["deb"] = 10m }));
        Assert.Equal("CONFERENCIA_INCOMPLETA", ex.Codigo);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("  a ")]
    [InlineData(null)]
    public void Justificativa_da_gaveta_precisa_de_tres_letras(string? texto) =>
        Assert.Throws<GestaoException>(() => CaixaRegras.ExigirJustificativa(-1m, texto));

    [Theory]
    [InlineData("Troco dado errado:")]
    [InlineData("Venda lançada em outra forma: ")]
    public void Motivo_com_frase_pronta_sem_complemento_nao_vale(string texto)
    {
        Assert.False(CaixaRegras.MotivoCompleto(texto));
        Assert.Throws<GestaoException>(() => CaixaRegras.ExigirJustificativa(-1m, texto));
    }

    [Fact]
    public void Motivo_com_complemento_vale() => Assert.True(CaixaRegras.MotivoCompleto("Troco dado errado: faltou R$ 5"));

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    [InlineData(10.555)]
    public void Movimento_recusa_valor_zero_negativo_ou_com_mais_de_duas_casas(double valor) =>
        Assert.Throws<GestaoException>(() => CaixaRegras.ValidarMovimento("sang", (decimal)valor, 1000m));
}
