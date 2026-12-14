using APIBack.Repository;
using APIBack.DTOs.Delivery;
using System.Text.Json;
using APIBack.Acontecimentos;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using APIBack.Security;
using Dapper;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Roteiro do P5 (docs/caixa-fechamento no painel): o fluxo do fechamento contra PostgreSQL de verdade.</summary>
public partial class DeliverySyncDatabaseTests
{
    private static GestaoPapeis.Acesso P5Gerente => GestaoPapeis.Resolver((_, _) => true, false);
    private static GestaoPapeis.Acesso P5Operador => GestaoPapeis.Resolver((m, _) => m is "Caixa", false);

    private static async Task P5Venda(AcontecimentosService livro, Database db, int pedido, string modalidade,
        IReadOnlyList<DeliveryPaymentPart>? partes = null, int? motoboyId = null)
    {
        await using var c = await db.Source.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, pedido, 7, modalidade, partes, motoboyId: motoboyId);
        await tx.CommitAsync();
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_exemplo_do_problema_recontagem_esperado_mudou_gerente_e_segundo_turno()
    {
        await using var db = await VendaDatabase(abrirCaixa: false);
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await caixa.Abrir(db.StoreId, 7, P5Operador, new AbrirCaixaRequest(hoje, 100), default);
        await caixa.RegistrarMovimento(db.StoreId, 7, P5Operador, new MovimentoCaixaRequest("p5s", hoje, MovimentoCaixa.Suprimento, 0.03m, "moedas", null), default);

        // Passo 3: esperado 100,03 contado 2; débito 80, crédito 10, Pix 7 informados sem venda registrada.
        var dois = new ContagemCaixa(new Dictionary<int, int> { [2] = 1 }, 0);
        var c1 = await caixa.ConferirContagem(db.StoreId, 7, hoje, dois, default);
        Assert.Equal((100.03m, 2m, -98.03m, 1, true), (c1.Esperado, c1.Contado, c1.Diferenca, c1.Sequencia, c1.Cega));

        // Passo 4: duas recontagens ficam registradas e a primeira deixa de valer.
        var c2 = await caixa.ConferirContagem(db.StoreId, 7, hoje, dois, default);
        var c3 = await caixa.ConferirContagem(db.StoreId, 7, hoje, dois, default);
        Assert.Equal((2, false, 3, false), (c2.Sequencia, c2.Cega, c3.Sequencia, c3.Cega));
        var informado = new Dictionary<string, DigitalInformadoRequest>
        {
            ["deb"] = new(80, false, "Débito sem pedido lançado"),
            ["cre"] = new(10, false, "Crédito sem pedido lançado"),
            ["pix"] = new(7, false, "Pix caiu direto na conta"),
        };
        FecharCaixaRequest Fechar(Guid? id, IReadOnlyDictionary<string, DigitalInformadoRequest> digital, string? gaveta, ContagemCaixa contagem, decimal fica = 50) =>
            new(hoje, contagem, null, gaveta, fica, id, digital);
        async Task<string> Codigo(FecharCaixaRequest r) =>
            (await Assert.ThrowsAsync<GestaoException>(() => caixa.Fechar(db.StoreId, 7, P5Operador, r, default))).Codigo;

        Assert.Equal("CONTAGEM_DESATUALIZADA", await Codigo(Fechar(c1.ContagemId, informado, "Faltou dinheiro", dois)));
        var vazio = new Dictionary<string, DigitalInformadoRequest>(informado) { ["pix"] = new(null) };
        Assert.Equal("CONFERENCIA_INCOMPLETA", await Codigo(Fechar(c3.ContagemId, vazio, "Faltou dinheiro", dois)));
        var semTexto = new Dictionary<string, DigitalInformadoRequest>(informado) { ["pix"] = new(7) };
        await Assert.ThrowsAsync<GestaoException>(() => caixa.Fechar(db.StoreId, 7, P5Operador, Fechar(c3.ContagemId, semTexto, "Faltou dinheiro", dois), default));
        await Assert.ThrowsAsync<GestaoException>(() => caixa.Fechar(db.StoreId, 7, P5Operador, Fechar(c3.ContagemId, informado, null, dois), default));

        // Passo 5: entra uma venda em Pix entre a contagem e o fechar.
        await P5Venda(livro, db, 24, ModalidadeVenda.Salao);
        await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("p5r", hoje, 24, FormaCaixa.Pix, 64m), default);
        var mudou = await Assert.ThrowsAsync<GestaoException>(() => caixa.Fechar(db.StoreId, 7, P5Operador, Fechar(c3.ContagemId, informado, "Faltou dinheiro", dois), default));
        Assert.Equal("ESPERADO_MUDOU", mudou.Codigo);
        var detalhes = JsonSerializer.SerializeToElement(mudou.Dados, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(64m, detalhes.GetProperty("digital").GetProperty("pix").GetProperty("esperado").GetDecimal());

        // O valor novo vem do próprio erro ou de uma contagem nova; fecha e vai ao gerente, sem nada no livro.
        var c4 = await caixa.ConferirContagem(db.StoreId, 7, hoje, dois, default);
        var dia = await caixa.Fechar(db.StoreId, 7, P5Operador, Fechar(c4.ContagemId, informado, "Não sei onde foi o dinheiro", dois, fica: 50), default);
        Assert.False(dia.Aberto);
        Assert.Null(dia.Fechamento);
        var envio = dia.Aguardando!;
        Assert.Equal((100.03m, 2m, -98.03m, 2m), (envio.Esperado, envio.Contado, envio.Diferenca, envio.Fica)); // troco <= contado
        Assert.Equal("Não sei onde foi o dinheiro", envio.Justificativa);
        Assert.Equal(("divergente", 80m, 0m), (envio.ConferenciaDigital!["deb"].Situacao, envio.ConferenciaDigital["deb"].Informado, envio.ConferenciaDigital["deb"].Esperado));
        Assert.Equal(("divergente", 7m, 64m), (envio.ConferenciaDigital["pix"].Situacao, envio.ConferenciaDigital["pix"].Informado, envio.ConferenciaDigital["pix"].Esperado));
        Assert.Equal(new[] { 1, 2, 3, 4 }, envio.Contagens!.Select(x => x.Sequencia));
        Assert.All(envio.Contagens!, x => Assert.Equal((7, 2m), (x.Por, x.Contado)));
        Assert.Equal(0, await db.Scalar<int>("SELECT count(*)::int FROM gestao_lancamentos WHERE categoria IN ('quebra_de_caixa','sobra_de_caixa')"));

        // Passo 6: o gerente devolve (a próxima contagem volta a ser cega, mas a numeração segue: prompt 26) e depois aprova recontando.
        dia = await caixa.DecidirFechamento(db.StoreId, 7, P5Gerente, hoje, new("devolver", null, null, null, "Conte de novo"), default);
        Assert.True(dia.Aberto);
        var c5 = await caixa.ConferirContagem(db.StoreId, 7, hoje, dois, default);
        Assert.Equal((5, true), (c5.Sequencia, c5.Cega));
        await caixa.Fechar(db.StoreId, 7, P5Operador, Fechar(c5.ContagemId, informado, "Continua faltando", dois), default);
        var recontagem = new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0.03m);
        dia = await caixa.DecidirFechamento(db.StoreId, 7, P5Gerente, hoje, new("aprovar", recontagem, "Estava no cofre", 30, null,
            new Dictionary<string, DigitalInformadoRequest> { ["pix"] = new(64) }), default);
        var f = dia.Fechamento!;
        Assert.Equal((100.03m, 100.03m, 30m, 70.03m), (f.Esperado, f.Contado, f.Fica, f.Cofre));
        Assert.Equal(("bate", "divergente", "divergente"), (f.ConferenciaDigital!["pix"].Situacao, f.ConferenciaDigital["deb"].Situacao, f.ConferenciaDigital["cre"].Situacao));
        // Nenhuma quebra: a gaveta bateu na recontagem e o digital divergente não gera lançamento.
        Assert.Equal(0, await db.Scalar<int>("SELECT count(*)::int FROM gestao_lancamentos WHERE categoria IN ('quebra_de_caixa','sobra_de_caixa')"));

        // Passo 9: histórico traz os mesmos números.
        var historico = Assert.Single(await caixa.Fechamentos(db.StoreId, new DateOnly(hoje.Year, hoje.Month, 1), default));
        Assert.Equal((f.Esperado, f.Contado, f.Fica), (historico.Esperado, historico.Contado, historico.Fica));
        Assert.Equal((80m, 10m, 64m), (historico.Maquininha["deb"], historico.Maquininha["cre"], historico.Maquininha["pix"]));
        Assert.Equal((0m, 0m, 64m), (historico.MaquininhaEsperado["deb"], historico.MaquininhaEsperado["cre"], historico.MaquininhaEsperado["pix"]));
        Assert.NotNull(historico.ConferenciaDigital);
        // Prompt 26, item 4: a contagem devolvida continua no histórico, marcada, com quem devolveu e o motivo.
        // A 6ª é a recontagem do gerente ao aprovar: também é "quem contou".
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, historico.Contagens!.Select(x => x.Sequencia));
        var devolvida = Assert.Single(historico.Contagens!, x => x.Devolvida);
        Assert.Equal((4, "Conte de novo"), (devolvida.Sequencia, devolvida.Devolucao?.Motivo));
        // Item 6: quem abriu e quem aprovou vêm separados de quem fechou.
        Assert.Equal((7, 7), (historico.AbertoPor, historico.Operador));

        // Item 5: depois de desfazer, quem conta já viu o esperado: a contagem nova não é às cegas e a numeração segue.
        dia = await caixa.Reabrir(db.StoreId, 7, P5Gerente, new ReabrirCaixaRequest(hoje, "Faltou um pedido"), default);
        Assert.True(dia.Aberto);
        var c6 = await caixa.ConferirContagem(db.StoreId, 7, hoje, dois, default);
        Assert.Equal((7, false), (c6.Sequencia, c6.Cega));
        await caixa.Fechar(db.StoreId, 7, P5Gerente, Fechar(c6.ContagemId, informado, "Continua faltando", dois), default);

        // Passo 7: segundo turno no mesmo dia começa do zero no digital.
        await caixa.NovoTurno(db.StoreId, 7, P5Gerente, new NovoTurnoRequest(hoje, 30), default);
        var t2 = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int> { [20] = 1, [10] = 1 }, 0), default);
        Assert.Equal((30m, 0m, 0m, 1, true), (t2.Esperado, t2.Diferenca, t2.Digital!["pix"].Esperado, t2.Sequencia, t2.Cega));
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_pedido_sem_forma_com_motoboy_acertado_em_pix_nao_vira_dinheiro()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await db.Execute("UPDATE pedido SET tipo_pagamento = NULL, status_pagamento = NULL WHERE id = 24");
        await P5Venda(livro, db, 24, ModalidadeVenda.Delivery, motoboyId: 1);

        var mb = Assert.Single(await caixa.MotoboysDoDia(db.StoreId, hoje, default), m => m.MotoboyId == 1);
        var entrega = Assert.Single(mb.Pendentes, e => e.PedidoId == 24);
        Assert.Equal("sem_forma", Assert.Single(entrega.Partes).Tipo);

        await Assert.ThrowsAsync<GestaoException>(() => caixa.Acertar(db.StoreId, 7, P5Operador,
            new AcertoRequest("sf1", hoje, 1, new[] { new ItemAcertoRequest(24) }, 0m, null), default));
        await caixa.Acertar(db.StoreId, 7, P5Operador,
            new AcertoRequest("sf2", hoje, 1, new[] { new ItemAcertoRequest(24, true, FormaCaixa.Pix) }, 0m, null), default);

        var c = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0), default);
        Assert.Equal((100m, 64m), (c.Esperado, c.Digital!["pix"].Esperado)); // gaveta não mudou; Pix entrou no digital
        var fita = (await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita;
        var linha = Assert.Single(fita, l => l.PedidoId == 24);
        Assert.Equal((FormaCaixa.Pix, 64m), (linha.Forma, linha.Valor));
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_loja_sem_conta_de_maquininha_ainda_espera_pix_e_cartao()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        // Passo 2: loja sem nenhuma conta de maquininha ativa.
        await db.Execute("UPDATE gestao_contas SET ativo = FALSE WHERE subtipo IN ('maquininha', 'maquininha_pendente')");
        await P5Venda(livro, db, 24, ModalidadeVenda.Delivery, new[] { new DeliveryPaymentPart { Method = "cartao_entrega", Amount = 64, ReceivedConfirmed = true } });

        var c = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0), default);
        var digital = c.Digital!.Where(d => d.Key is "deb" or "cre" or "pix").Sum(d => d.Value.Esperado);
        Assert.Equal(64m, digital);
        Assert.Equal(100m, c.Esperado);
    }

    private sealed class P5Relogio : TimeProvider
    {
        public TimeSpan Adiante;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Adiante;
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_pix_cobrado_online_fica_fora_do_esperado_da_maquininha()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        // Cobranca paga ligada ao pedido (so as colunas que a venda consulta).
        await db.Execute("CREATE TABLE IF NOT EXISTS pagamento_intent(id_estabelecimento uuid, pedido_id integer, status text, valor_pago numeric)");
        await db.Execute("INSERT INTO pagamento_intent VALUES ((SELECT id_estabelecimento FROM pedido WHERE id = 24), 24, 'pago', 64)");
        await db.Execute("UPDATE pedido SET tipo_pagamento = 'PIX', status_pagamento = 'Pago' WHERE id = 24");
        await P5Venda(livro, db, 24, ModalidadeVenda.Delivery);

        var c = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0), default);
        Assert.Equal((0m, 64m), (c.Digital!["pix"].Esperado, c.Digital["pixOnline"].Esperado));
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_gerente_troca_pix_por_debito_sem_mexer_no_livro_e_depois_desfaz()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await P5Venda(livro, db, 24, ModalidadeVenda.Salao);
        var dia = await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("tf0", hoje, 24, FormaCaixa.Pix, 64m), default);
        var linha = Assert.Single(dia.Fita, l => l.PedidoId == 24);
        Assert.Equal((true, true), (linha.Corrigivel, linha.PodeTrocarForma));
        var antes = await db.Scalar<int>("SELECT count(*)::int FROM gestao_acontecimentos");

        var pedido = new TrocarFormaRequest("tf1", linha.Id, FormaCaixa.Debito, "Passou no débito");
        var r = await caixa.TrocarForma(db.StoreId, 7, P5Gerente, hoje, pedido, default);
        Assert.True(r.Efetivada);
        var nova = Assert.Single(r.Dia!.Fita, l => l.PedidoId == 24);
        Assert.Equal((FormaCaixa.Debito, FormaCaixa.Pix, 64m), (nova.Forma, nova.FormaAnterior, nova.Valor));
        Assert.Equal(antes, await db.Scalar<int>("SELECT count(*)::int FROM gestao_acontecimentos"));
        // Reenvio da mesma chave não repete; forma igual e dinheiro são recusados.
        Assert.True((await caixa.TrocarForma(db.StoreId, 7, P5Gerente, hoje, pedido, default)).Efetivada);
        await Assert.ThrowsAsync<GestaoException>(() => caixa.TrocarForma(db.StoreId, 7, P5Gerente, hoje, new("tf2", linha.Id, FormaCaixa.Debito, "de novo"), default));
        await Assert.ThrowsAsync<GestaoException>(() => caixa.TrocarForma(db.StoreId, 7, P5Gerente, hoje, new("tf3", linha.Id, FormaCaixa.Dinheiro, "era dinheiro"), default));

        var c = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0), default);
        Assert.Equal((100m, 0m, 64m), (c.Esperado, c.Digital!["pix"].Esperado, c.Digital["deb"].Esperado));

        // Era dinheiro: desfaz o recebimento (como no dinheiro). A linha negativa sai na forma trocada e o pedido volta a receber.
        dia = await caixa.EstornarMovimento(db.StoreId, 7, P5Gerente, Guid.Parse(linha.Id.Split(':')[0]), new("tf4", "Foi em dinheiro"), default);
        Assert.Equal(new[] { (FormaCaixa.Debito, 64m), (FormaCaixa.Debito, -64m) }, dia.Fita.Where(l => l.PedidoId == 24).Select(l => (l.Forma, l.Valor)));
        Assert.All(dia.Fita.Where(l => l.PedidoId == 24), l => Assert.False(l.PodeTrocarForma || l.Corrigivel));
        dia = await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("tf5", hoje, 24, FormaCaixa.Dinheiro, 64m), default);
        c = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0), default);
        Assert.Equal((164m, 0m, 0m), (c.Esperado, c.Digital!["pix"].Esperado, c.Digital["deb"].Esperado));
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_operador_pede_a_troca_da_forma_e_o_gerente_decide()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        // Venda de entrega paga no cartão: não passou pelo balcão, então só troca a forma (não se desfaz).
        await P5Venda(livro, db, 24, ModalidadeVenda.Delivery, new[] { new DeliveryPaymentPart { Method = "cartao_entrega", Amount = 64, ReceivedConfirmed = true } });
        var linha = Assert.Single((await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita, l => l.PedidoId == 24);
        Assert.Equal((false, true), (linha.Corrigivel, linha.PodeTrocarForma));
        var forma = linha.Forma;
        var outra = forma == FormaCaixa.Credito ? FormaCaixa.Debito : FormaCaixa.Credito;

        var r = await caixa.TrocarForma(db.StoreId, 7, P5Operador, hoje, new("op1", linha.Id, outra, "Era outra forma"), default);
        Assert.False(r.Efetivada);
        Assert.Equal(("trocar_forma", "pendente", forma, outra, 64m),
            (r.Solicitacao!.Tipo, r.Solicitacao.Status, r.Solicitacao.FormaAnterior, r.Solicitacao.FormaNova, r.Solicitacao.Movimento!.Valor));
        var dia = (await caixa.CarregarDia(db.StoreId, hoje, default))!;
        var parada = Assert.Single(dia.Fita, l => l.PedidoId == 24);
        Assert.Equal((forma, (Guid?)r.Solicitacao.Id, false), (parada.Forma, parada.SolicitacaoPendente, parada.PodeTrocarForma));
        Assert.Equal(1, dia.SolicitacoesPendentes);
        var duplicada = await Assert.ThrowsAsync<GestaoException>(() => caixa.TrocarForma(db.StoreId, 7, P5Operador, hoje, new("op2", linha.Id, outra, "de novo"), default));
        Assert.Equal("SOLICITACAO_DUPLICADA", duplicada.Codigo);
        await Assert.ThrowsAsync<GestaoException>(() => caixa.Decidir(db.StoreId, 7, P5Operador, r.Solicitacao.Id, new("aprovar", null), default));

        var decidida = await caixa.Decidir(db.StoreId, 7, P5Gerente, r.Solicitacao.Id, new("aprovar", null), default);
        Assert.Equal("aprovada", decidida.Status);
        var trocada = Assert.Single((await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita, l => l.PedidoId == 24);
        Assert.Equal((outra, forma, true), (trocada.Forma, trocada.FormaAnterior, trocada.PodeTrocarForma));

        // Rejeitada não muda nada.
        var volta = await caixa.TrocarForma(db.StoreId, 7, P5Operador, hoje, new("op3", linha.Id, forma, "Voltar"), default);
        await caixa.Decidir(db.StoreId, 7, P5Gerente, volta.Solicitacao!.Id, new("rejeitar", "Está certo assim"), default);
        Assert.Equal(outra, Assert.Single((await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita, l => l.PedidoId == 24).Forma);
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_pix_online_e_pix_de_acerto_tem_os_limites_certos()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await db.Execute("UPDATE pedido SET tipo_pagamento = NULL, status_pagamento = NULL WHERE id = 24");
        await P5Venda(livro, db, 24, ModalidadeVenda.Delivery, motoboyId: 1);
        await caixa.Acertar(db.StoreId, 7, P5Operador, new AcertoRequest("al1", hoje, 1, new[] { new ItemAcertoRequest(24, true, FormaCaixa.Pix) }, 0m, null), default);

        var linha = Assert.Single((await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita, l => l.PedidoId == 24);
        Assert.Equal((false, true), (linha.Corrigivel, linha.PodeTrocarForma));
        var erro = await Assert.ThrowsAsync<GestaoException>(() => caixa.EstornarMovimento(db.StoreId, 7, P5Gerente,
            Guid.Parse(linha.Id.Split(':')[0]), new("al2", "desfazer"), default));
        Assert.Equal("NAO_ELEGIVEL", erro.Codigo);
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_dinheiro_de_acerto_de_motoboy_nao_se_desfaz_pela_fita()
    {
        // "din" = o motoboy já devia dinheiro; null = pedido sem forma, escolhida em dinheiro no acerto.
        foreach (var semForma in new[] { false, true })
        {
            await using var db = await VendaDatabase();
            var livro = Livro(db.Source);
            var caixa = new CaixaService(db.Source, livro);
            var hoje = await caixa.Hoje(db.StoreId, default);
            await db.Execute(semForma ? "UPDATE pedido SET tipo_pagamento = NULL, status_pagamento = NULL WHERE id = 24"
                : "UPDATE pedido SET tipo_pagamento = 'Dinheiro', status_pagamento = NULL WHERE id = 24");
            await P5Venda(livro, db, 24, ModalidadeVenda.Delivery, motoboyId: 1);
            await caixa.Acertar(db.StoreId, 7, P5Operador, new AcertoRequest("ad1", hoje, 1,
                new[] { new ItemAcertoRequest(24, true, semForma ? FormaCaixa.Dinheiro : null) }, 64m, null), default);

            var linha = Assert.Single((await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita, l => l.PedidoId == 24);
            Assert.Equal((FormaCaixa.Dinheiro, 64m, false), (linha.Forma, linha.Valor, linha.Corrigivel));
            var movimento = Guid.Parse(linha.Id.Split(':')[0]);
            var direto = await Assert.ThrowsAsync<GestaoException>(() => caixa.EstornarMovimento(db.StoreId, 7, P5Gerente, movimento, new("ad2", "desfazer"), default));
            var pedido = await Assert.ThrowsAsync<GestaoException>(() => caixa.Solicitar(db.StoreId, 7, P5Operador, movimento, new("ad3", "desfazer"), default));
            Assert.Equal(("NAO_ELEGIVEL", "NAO_ELEGIVEL"), (direto.Codigo, pedido.Codigo));
        }
    }

    [DeliveryDatabaseFact]
    public async Task RoteiroP5_caixa_de_expediente_anterior_e_regularizado()
    {
        await using var db = await VendaDatabase(abrirCaixa: false);
        var livro = Livro(db.Source);
        var relogio = new P5Relogio();
        var caixa = new CaixaService(db.Source, livro, relogio);
        relogio.Adiante = TimeSpan.FromDays(-2);
        var ontem = await caixa.Hoje(db.StoreId, default);
        await caixa.Abrir(db.StoreId, 7, P5Gerente, new AbrirCaixaRequest(ontem, 100), default);
        relogio.Adiante = TimeSpan.Zero;

        var cem = new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0);
        var c = await caixa.ConferirContagem(db.StoreId, 7, ontem, cem, default);
        var semMovimento = new Dictionary<string, DigitalInformadoRequest> { ["deb"] = new(null, true), ["cre"] = new(null, true), ["pix"] = new(null, true) };
        var dia = await caixa.Regularizar(db.StoreId, 7, P5Gerente,
            new RegularizarCaixaRequest(ontem, cem, null, null, 100, "Esqueceram aberto", c.ContagemId, semMovimento), default);
        Assert.Equal((100m, 100m), (dia.Fechamento!.Esperado, dia.Fechamento.Contado));
        Assert.All(dia.Fechamento.ConferenciaDigital!.Values, v => Assert.Equal("sem_movimento", v.Situacao));
    }
    // Prompt 26, item 8: "1 venda ficou sem conta de maquininha" com o Pix esperado igual à única venda digital. Loja sem maquininha
    // cadastrada (a venda cai em "Maquininha a conciliar"), lançada em Débito e trocada para Pix: o aviso não pode aparecer.
    [DeliveryDatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Prompt26_debito_trocado_para_pix_sem_maquininha_cadastrada_nao_acusa_venda_sem_conta(bool pagoNaVenda)
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await db.Execute("UPDATE gestao_contas SET ativo = FALSE WHERE subtipo = 'maquininha'");
        CaixaDoDia dia;
        if (pagoNaVenda)
        {
            await P5Venda(livro, db, 24, ModalidadeVenda.Salao, new[] { new DeliveryPaymentPart { Method = "debito", Amount = 64, ReceivedConfirmed = true } });
            dia = await caixa.CarregarDia(db.StoreId, hoje, default);
        }
        else
        {
            await P5Venda(livro, db, 24, ModalidadeVenda.Salao);
            dia = await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("p26a", hoje, 24, FormaCaixa.Debito, 64m), default);
        }
        var linha = Assert.Single(dia.Fita, l => l.PedidoId == 24 && l.Valor > 0);
        Assert.Equal(FormaCaixa.Debito, linha.Forma);
        Assert.True((await caixa.TrocarForma(db.StoreId, 7, P5Gerente, hoje, new("p26b", linha.Id, FormaCaixa.Pix, "Foi Pix"), default)).Efetivada);

        var c = await caixa.ConferirContagem(db.StoreId, 7, hoje, new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0), default);
        Assert.Equal((64m, 0m), (c.Digital!["pix"].Esperado, c.Digital["deb"].Esperado));
        Assert.DoesNotContain(c.Avisos ?? Array.Empty<string>(), a => a.Contains("sem conta"));
    }
}
