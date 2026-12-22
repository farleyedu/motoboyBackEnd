using APIBack.Acontecimentos;
using APIBack.DTOs.Delivery;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using APIBack.Repository;
using APIBack.Security;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// 6C5 contra PostgreSQL de verdade: o dinheiro da entrega fica com o motoboy até o acerto; o lote (parcial ou total) liquida para a
/// gaveta numa transação só, lança a diferença com motivo, não acerta o mesmo pedido duas vezes e a correção vira lote novo.
/// </summary>
public partial class DeliverySyncDatabaseTests
{
    private static decimal Gaveta(IReadOnlyList<ContaDto> contas) => contas.Single(k => k.Nome == "Gaveta do caixa").Saldo;

    [DeliveryDatabaseFact]
    public async Task Gestao6C5_acerto_parcial_com_diferenca_cartao_conferido_e_correcao_em_lote_novo()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var gerente = GestaoPapeis.Resolver((_, _) => true, false);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);

        // Pedido 23 pelo app (dinheiro 66,90 + Pix 20); pedido 24 com cartão na maquininha da loja, também com o motoboy 1.
        await new PedidoQueueRepository(db.Source).CompleteDeliveryAsync(db.StoreId, 1, 7, db.SessionId, 4, CompletionRequest(), default);
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Delivery,
                new[] { new DeliveryPaymentPart { Method = "cartao_entrega", Amount = 64, ReceivedConfirmed = true } }, motoboyId: 1);
            await tx.CommitAsync();
        }
        Assert.Equal(100m, Gaveta(await livro.Contas(db.StoreId, default)));

        var mb = Assert.Single(await caixa.MotoboysDoDia(db.StoreId, hoje, default), m => m.MotoboyId == 1);
        Assert.Equal((66.90m, 64m, 20m), (mb.DinheiroCom, mb.CartaoAConferir, mb.Integracao));
        Assert.Equal(new[] { 23, 24 }, mb.Pendentes.Select(e => e.PedidoId).OrderBy(x => x));
        Assert.Null(mb.Chegada); // a chegada vem da 6C6

        // Não bateu sem motivo é recusado; com motivo, lote parcial (o 24 fica com o motoboy) e a falta vira quebra.
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Acertar(db.StoreId, 7, operador,
            new AcertoRequest("a1", hoje, 1, new[] { new ItemAcertoRequest(23) }, 60m, null), default))).Codigo);
        var lote = await caixa.Acertar(db.StoreId, 7, operador, new AcertoRequest("a1", hoje, 1, new[] { new ItemAcertoRequest(23) }, 60m, "faltou troco"), default);
        Assert.Equal(("L-0001", 66.90m, 60m, -6.90m, "parcial", 1), (lote.Numero, lote.Esperado, lote.Entregue, lote.Diferenca, lote.Situacao, lote.PendentesDepois));
        Assert.Equal(new ItemAcertoDto(23, 66.90m, 20m, 0m, 0m, false), Assert.Single(lote.Itens));
        Assert.Equal(160m, Gaveta(await livro.Contas(db.StoreId, default))); // 100 + 66,90 − 6,90

        // Reenvio igual devolve o mesmo lote; mesma chave com outro conteúdo, recusado; outra tela com dado velho, 409.
        Assert.Equal(lote.Id, (await caixa.Acertar(db.StoreId, 7, operador, new AcertoRequest("a1", hoje, 1, new[] { new ItemAcertoRequest(23) }, 60m, "faltou troco"), default)).Id);
        Assert.Equal("IDEMPOTENCIA_CONFLITO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Acertar(db.StoreId, 7, operador,
            new AcertoRequest("a1", hoje, 1, new[] { new ItemAcertoRequest(23) }, 66.90m, null), default))).Codigo);
        Assert.Equal("ACERTO_DESATUALIZADO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Acertar(db.StoreId, 7, operador,
            new AcertoRequest("a2", hoje, 1, new[] { new ItemAcertoRequest(23) }, 66.90m, null), default))).Codigo);
        Assert.Equal(160m, Gaveta(await livro.Contas(db.StoreId, default)));

        // A fita mostra o dinheiro do acerto como venda e a falta como saída; a venda "com o motoboy" não aparece antes.
        var fita = (await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita;
        Assert.Contains(fita, l => l.Tipo == "venda" && l.Forma == FormaCaixa.Dinheiro && l.Valor == 66.90m && l.Descricao.Contains("Acerto L-0001"));
        Assert.Contains(fita, l => l.Valor == -6.90m);
        Assert.Single(fita, l => l.Valor == 66.90m);

        // Cartão: o comprovante não confirma sozinho; conferido na maquininha, entra (sem dinheiro a devolver) e fecha o motoboy.
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Acertar(db.StoreId, 7, operador,
            new AcertoRequest("a3", hoje, 1, new[] { new ItemAcertoRequest(24) }, 0m, null), default))).Codigo);
        var lote2 = await caixa.Acertar(db.StoreId, 7, operador, new AcertoRequest("a3", hoje, 1, new[] { new ItemAcertoRequest(24, true) }, 0m, null), default);
        Assert.Equal(("L-0002", "conferido", 0m, 64m, true), (lote2.Numero, lote2.Situacao, lote2.Esperado, lote2.Itens[0].CartaoManual, lote2.Itens[0].ConferidoManual));
        var situacao = await caixa.SituacaoDoMotoboy(db.StoreId, 1, default);
        Assert.Equal((true, 0, "L-0002"), (situacao.TudoAcertado, situacao.Pendentes, situacao.UltimoLote!.Numero));

        // Correção (só o gerente): lote novo aponta o original, a diferença nova vai para o livro e o original não muda.
        Assert.Equal("SEM_PERMISSAO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.CorrigirAcerto(db.StoreId, 7, operador, lote.Id,
            new CorrigirAcertoRequest("c1", 66.90m, "achou a nota"), default))).Codigo);
        var correcao = await caixa.CorrigirAcerto(db.StoreId, 7, gerente, lote.Id, new CorrigirAcertoRequest("c1", 66.90m, "achou a nota na mochila"), default);
        Assert.Equal(("correcao", lote.Id, 0m), (correcao.Tipo, correcao.CorrigeId, correcao.Diferenca));
        Assert.Equal(166.90m, Gaveta(await livro.Contas(db.StoreId, default)));
        var doDia = await caixa.Acertos(db.StoreId, hoje, default);
        Assert.Equal((60m, correcao.Id), (doDia.Single(l => l.Id == lote.Id).Entregue, doDia.Single(l => l.Id == lote.Id).CorrigidoPor));
        Assert.Equal("JA_CORRIGIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.CorrigirAcerto(db.StoreId, 7, gerente, lote.Id,
            new CorrigirAcertoRequest("c2", 70m, "de novo"), default))).Codigo);

        // O fechamento conta com a gaveta certa: 166,90.
        var contagem = new ContagemCaixa(new Dictionary<int, int> { [100] = 1, [50] = 1, [10] = 1, [5] = 1 }, 1.90m);
        Assert.Equal(0m, (await caixa.ConferirContagem(db.StoreId, 7, hoje, contagem, default)).Diferenca);
    }

    [DeliveryDatabaseFact]
    public async Task Gestao6C5_acerto_marca_o_pedido_como_pago_para_pedidos_e_caixa_concordarem()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);

        // Pedido 24 entregue pelo motoboy 1, em dinheiro: o dinheiro fica com ele (conta "Dinheiro com motoboys") e o pedido "a receber".
        await livro.CriarConta(db.StoreId, 7, new ContaRequest { ChaveIdempotencia = "caixa:motoboys", Tipo = TipoConta.Recebivel, Subtipo = VendaDoPedido.SubtipoMotoboys, Nome = "Dinheiro com motoboys" }, default);
        await db.Execute("UPDATE pedido SET status_pagamento = 'Pendente', motoboy_responsavel = 1 WHERE id = 24");
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Delivery,
                new[] { new DeliveryPaymentPart { Method = "dinheiro", Amount = 64, ReceivedConfirmed = false } }, motoboyId: 1);
            await tx.CommitAsync();
        }
        // Antes do acerto: Pedidos ainda vê "a receber" (status_pagamento Pendente) e o dinheiro está com o motoboy.
        Assert.Equal("Pendente", await db.Scalar<string>("SELECT status_pagamento::text FROM pedido WHERE id = 24"));
        Assert.Equal(64m, Assert.Single(await caixa.MotoboysDoDia(db.StoreId, hoje, default), m => m.MotoboyId == 1).DinheiroCom);

        // O acerto liquida o dinheiro E marca o pedido como pago: Pedidos (Situação / "a receber no Caixa") passa a concordar com o Caixa.
        await caixa.Acertar(db.StoreId, 7, operador, new AcertoRequest("a1", hoje, 1, new[] { new ItemAcertoRequest(24) }, 64m, null), default);
        Assert.Equal("Pago", await db.Scalar<string>("SELECT status_pagamento::text FROM pedido WHERE id = 24"));
        Assert.Empty((await caixa.MotoboysDoDia(db.StoreId, hoje, default)).SelectMany(m => m.Pendentes));
        Assert.Empty(await caixa.AReceberNoCaixa(db.StoreId, default));
    }

    [DeliveryDatabaseFact]
    public async Task Gestao6C5_recebimento_no_caixa_quita_a_venda_que_ficou_a_receber_uma_vez()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        // Pedido 24 concluído sem forma de pagamento (sem motoboy): a venda fica a receber, sem conta.
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Salao);
            await tx.CommitAsync();
        }
        var aReceber = Assert.Single(await caixa.AReceberNoCaixa(db.StoreId, default));
        Assert.Equal((24, 64m), (aReceber.PedidoId, aReceber.AReceber));
        Assert.DoesNotContain((await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita, l => l.Valor == 64m);

        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Receber(db.StoreId, 7, operador,
            new RecebimentoRequest("r1", hoje, 24, FormaCaixa.Dinheiro, 50m), default))).Codigo);
        var dia = await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("r1", hoje, 24, FormaCaixa.Dinheiro, 100m), default);
        Assert.Contains(dia.Fita, l => l.Tipo == "venda" && l.Valor == 64m && l.Forma == FormaCaixa.Dinheiro);
        Assert.Equal(164m, Gaveta(await livro.Contas(db.StoreId, default))); // troco não entra no livro
        await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("r1", hoje, 24, FormaCaixa.Dinheiro, 100m), default); // reenvio
        Assert.Equal(164m, Gaveta(await livro.Contas(db.StoreId, default)));
        Assert.Equal("SEM_A_RECEBER", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Receber(db.StoreId, 7, operador,
            new RecebimentoRequest("r2", hoje, 24, FormaCaixa.Pix, 64m), default))).Codigo);
        Assert.Empty(await caixa.AReceberNoCaixa(db.StoreId, default));
    }

    [DeliveryDatabaseFact]
    public async Task Recebimento_dividido_em_formas_quita_o_pedido_de_uma_vez_e_cada_parte_vai_para_a_sua_conta()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Salao);
            await tx.CommitAsync();
        }
        Assert.Equal(64m, Assert.Single(await caixa.AReceberNoCaixa(db.StoreId, default)).AReceber);
        await livro.CriarConta(db.StoreId, 7, new ContaRequest { ChaveIdempotencia = "maq-dividido", Tipo = TipoConta.Recebivel, Subtipo = "maquininha", Nome = "Stone" }, default);
        var antes = Gaveta(await livro.Contas(db.StoreId, default));

        // Regras: as partes têm de cobrir o pedido; uma parte por forma; dinheiro não pode ser menor que a parte.
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("d0", hoje, 24, null, 0,
            new[] { new ParteDoRecebimento(FormaCaixa.Dinheiro, 40m), new ParteDoRecebimento(FormaCaixa.Pix, 20m) }), default))).Codigo);
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("d0", hoje, 24, null, 0,
            new[] { new ParteDoRecebimento(FormaCaixa.Pix, 30m), new ParteDoRecebimento(FormaCaixa.Pix, 34m) }), default))).Codigo);
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("d0", hoje, 24, null, 0,
            new[] { new ParteDoRecebimento(FormaCaixa.Dinheiro, 40m, 30m), new ParteDoRecebimento(FormaCaixa.Pix, 24m) }), default))).Codigo);
        Assert.Single(await caixa.AReceberNoCaixa(db.StoreId, default)); // nada ficou pela metade

        // R$ 40 em dinheiro (cliente deu R$ 50) + R$ 24 no Pix.
        var partes = new[] { new ParteDoRecebimento(FormaCaixa.Dinheiro, 40m, 50m), new ParteDoRecebimento(FormaCaixa.Pix, 24m) };
        var dia = await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("d1", hoje, 24, null, 0, partes), default);
        Assert.Contains(dia.Fita, l => l.Tipo == "venda" && l.Forma == FormaCaixa.Dinheiro && l.Valor == 40m);
        Assert.Contains(dia.Fita, l => l.Tipo == "venda" && l.Forma == FormaCaixa.Pix && l.Valor == 24m);
        Assert.Equal(antes + 40m, Gaveta(await livro.Contas(db.StoreId, default))); // só a parte em dinheiro entra na gaveta
        Assert.Empty(await caixa.AReceberNoCaixa(db.StoreId, default));

        // Reenvio com a mesma chave não paga de novo.
        await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("d1", hoje, 24, null, 0, partes), default);
        Assert.Equal(antes + 40m, Gaveta(await livro.Contas(db.StoreId, default)));
    }

    [DeliveryDatabaseFact]
    public async Task Recebimento_parcial_deixa_o_saldo_a_receber_e_o_resto_quita_sem_cobrar_de_novo()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Salao);
            await tx.CommitAsync();
        }
        var antes = Gaveta(await livro.Contas(db.StoreId, default));

        // Sem forma/valor, ou acima do saldo: recusa e nada muda.
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Receber(db.StoreId, 7, operador,
            new RecebimentoRequest("p0", hoje, 24, FormaCaixa.Dinheiro, 20m, null, true), default))).Codigo);
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.Receber(db.StoreId, 7, operador,
            new RecebimentoRequest("p0", hoje, 24, null, 0, new[] { new ParteDoRecebimento(FormaCaixa.Dinheiro, 99m) }, true), default))).Codigo);
        Assert.Equal(64m, Assert.Single(await caixa.AReceberNoCaixa(db.StoreId, default)).AReceber);

        // R$ 20 agora: sobram R$ 44, e a gaveta só ganha o que entrou.
        await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("p1", hoje, 24, null, 0, new[] { new ParteDoRecebimento(FormaCaixa.Dinheiro, 20m) }, true), default);
        Assert.Equal(44m, Assert.Single(await caixa.AReceberNoCaixa(db.StoreId, default)).AReceber);
        Assert.Equal(antes + 20m, Gaveta(await livro.Contas(db.StoreId, default)));

        // Reenvio da mesma chave não cobra de novo.
        await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("p1", hoje, 24, null, 0, new[] { new ParteDoRecebimento(FormaCaixa.Dinheiro, 20m) }, true), default);
        Assert.Equal(44m, Assert.Single(await caixa.AReceberNoCaixa(db.StoreId, default)).AReceber);
        Assert.Equal(antes + 20m, Gaveta(await livro.Contas(db.StoreId, default)));

        // O resto quita.
        await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("p2", hoje, 24, FormaCaixa.Dinheiro, 44m), default);
        Assert.Empty(await caixa.AReceberNoCaixa(db.StoreId, default));
        Assert.Equal(antes + 64m, Gaveta(await livro.Contas(db.StoreId, default)));
    }

    [DeliveryDatabaseFact]
    public async Task Devolucao_nao_passa_do_pedido_soma_as_anteriores_e_grava_o_vinculo()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);

        // Pedido 24 (R$ 64) concluído sem forma e recebido em dinheiro no caixa: R$ 64 em dinheiro na gaveta, ligados ao pedido.
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Salao);
            await tx.CommitAsync();
        }
        await caixa.Receber(db.StoreId, 7, operador, new RecebimentoRequest("r1", hoje, 24, FormaCaixa.Dinheiro, 64m), default);
        var gaveta0 = Gaveta(await livro.Contas(db.StoreId, default));

        // 88: devolução acima do que o pedido permite é recusada e nada sai da gaveta.
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.RegistrarMovimento(db.StoreId, 7, operador,
            new MovimentoCaixaRequest("dev-x", hoje, MovimentoCaixa.Devolucao, 100m, "cliente desistiu", "24"), default))).Codigo);
        Assert.Equal(gaveta0, Gaveta(await livro.Contas(db.StoreId, default)));

        // Devolução parcial de R$ 20 ligada ao pedido 24: sai da gaveta e a linha fica ligada ao pedido (#89), não "sem pedido".
        await caixa.RegistrarMovimento(db.StoreId, 7, operador, new MovimentoCaixaRequest("dev-1", hoje, MovimentoCaixa.Devolucao, 20m, "faltou item", "24"), default);
        Assert.Equal(CaixaRegras.R2(gaveta0 - 20m), Gaveta(await livro.Contas(db.StoreId, default)));
        var fita = (await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita;
        Assert.Equal(24, Assert.Single(fita, l => l.Tipo == "canc" && l.Valor == -20m).PedidoId);
        var extrato = await caixa.Extrato(db.StoreId, hoje, default);
        Assert.Contains(Assert.Single(extrato!.Vendas, v => v.PedidoId == 24).Partes, p => p.Tipo == "devolucao" && p.Valor == -20m);

        // 88 (somando devoluções anteriores): 20 já voltaram; outra de R$ 50 passaria de 64 e é recusada; R$ 44 (total 64) é aceita.
        Assert.Equal("CAMPO_INVALIDO", (await Assert.ThrowsAsync<GestaoException>(() => caixa.RegistrarMovimento(db.StoreId, 7, operador,
            new MovimentoCaixaRequest("dev-2", hoje, MovimentoCaixa.Devolucao, 50m, "resto", "24"), default))).Codigo);
        await caixa.RegistrarMovimento(db.StoreId, 7, operador, new MovimentoCaixaRequest("dev-3", hoje, MovimentoCaixa.Devolucao, 44m, "resto", "24"), default);
        Assert.Equal(CaixaRegras.R2(gaveta0 - 64m), Gaveta(await livro.Contas(db.StoreId, default)));
    }

    private static decimal Adiantamentos(IReadOnlyList<ContaDto> contas) => contas.Single(k => k.Nome == "Adiantamentos de clientes").Saldo;

    [DeliveryDatabaseFact]
    public async Task Adiantamento_entra_no_ato_sem_faturar_e_a_venda_nao_conta_o_dinheiro_de_novo()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await db.Execute("UPDATE pedido SET status_pedido = @s, status_pagamento = 'Pendente', motoboy_responsavel = NULL WHERE id = 24", new { s = (int)APIBack.Model.Enum.StatusPedido.Pendente });
        var antes = Gaveta(await livro.Contas(db.StoreId, default));

        // Recebeu antes de entregar: entrou na gaveta, deve ao cliente e ainda não é venda. Reenvio não lança de novo.
        var dia = await caixa.ReceberAntecipado(db.StoreId, 7, operador, new RecebimentoAntecipadoRequest("a1", hoje, 24, FormaCaixa.Dinheiro, 100m), default);
        await caixa.ReceberAntecipado(db.StoreId, 7, operador, new RecebimentoAntecipadoRequest("a1", hoje, 24, FormaCaixa.Dinheiro, 100m), default);
        var contas = await livro.Contas(db.StoreId, default);
        Assert.Equal(antes + 64m, Gaveta(contas));
        Assert.Equal(-64m, Adiantamentos(contas));
        Assert.Equal(0, await Vendas(db));
        Assert.Contains(dia.Fita, l => l.Tipo == "adiant" && l.Valor == 64m && l.PedidoId == 24 && l.Destino == FormaDestino.Gaveta);

        // A conclusão fatura e zera o adiantamento; a gaveta não muda.
        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            await VendaDoPedido.PublicarAsync(livro, c, tx, db.StoreId, 24, 7, ModalidadeVenda.Delivery);
            await tx.CommitAsync();
        }
        contas = await livro.Contas(db.StoreId, default);
        Assert.Equal(antes + 64m, Gaveta(contas));
        Assert.Equal(0m, Adiantamentos(contas));
        Assert.Equal(1, await Vendas(db));
        Assert.Empty(await caixa.AReceberNoCaixa(db.StoreId, default));
    }

    [DeliveryDatabaseFact]
    public async Task Cancelar_pedido_pago_antes_devolve_o_adiantamento()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var operador = GestaoPapeis.Resolver((m, _) => m is "Caixa", false);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await db.Execute("UPDATE pedido SET status_pedido = @s, status_pagamento = 'Pendente', motoboy_responsavel = NULL WHERE id = 24", new { s = (int)APIBack.Model.Enum.StatusPedido.Pendente });
        var antes = Gaveta(await livro.Contas(db.StoreId, default));
        await caixa.ReceberAntecipado(db.StoreId, 7, operador, new RecebimentoAntecipadoRequest("a2", hoje, 24, FormaCaixa.Dinheiro, 64m), default);

        await using (var c = await db.Source.OpenConnectionAsync())
        {
            await using var tx = await c.BeginTransactionAsync();
            Assert.NotNull(await VendaDoPedido.DevolverAdiantamentoAsync(livro, c, tx, db.StoreId, 24, 7, "cliente desistiu"));
            // Cancelar de novo não devolve duas vezes.
            Assert.Null(await VendaDoPedido.DevolverAdiantamentoAsync(livro, c, tx, db.StoreId, 24, 7, "cliente desistiu"));
            await tx.CommitAsync();
        }
        var contas = await livro.Contas(db.StoreId, default);
        Assert.Equal(antes, Gaveta(contas));
        Assert.Equal(0m, Adiantamentos(contas));
        Assert.Equal(0, await Vendas(db));
        var d = (await caixa.CarregarDia(db.StoreId, hoje, default))!;
        Assert.Contains(d.Fita, l => l.Tipo == "canc" && l.Valor == -64m && l.PedidoId == 24);
    }
}
