using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.Acontecimentos;
using APIBack.DTOs.Delivery;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Extrato de vendas do dia (prompt 33): uma linha por pedido, e a soma igual à do fechamento, centavo a centavo.</summary>
public partial class DeliverySyncDatabaseTests
{
    private static decimal Vendido(CaixaDoDia dia, string? forma = null) =>
        (dia.FitaDoDia ?? dia.Fita).Where(l => l.Tipo == "venda" && (forma is null || l.Forma == forma)).Sum(l => l.Valor);

    private static decimal Vendido(ExtratoDoDia x, string? forma = null, int? turno = null) =>
        x.Vendas.SelectMany(v => v.Partes).Where(p => p.Tipo == "venda" && (forma is null || p.Forma == forma) && (turno is null || p.Turno == turno)).Sum(p => p.Valor);

    private static async Task PrepararPedidosDoExtrato(Database db, DateOnly hoje) => await db.Execute(@"
CREATE TABLE IF NOT EXISTS cardapio_produto(id uuid PRIMARY KEY, id_estabelecimento uuid, imagem_url text);
CREATE TABLE IF NOT EXISTS pedido_item(id bigserial PRIMARY KEY, pedido_id int, produto_id uuid, nome text, quantidade int, preco_unitario numeric,
 observacao text, adicionais jsonb, ordem int DEFAULT 0);
ALTER TABLE pedido ADD COLUMN IF NOT EXISTS canal text, ADD COLUMN IF NOT EXISTS origem text, ADD COLUMN IF NOT EXISTS modalidade text,
 ADD COLUMN IF NOT EXISTS desconto numeric, ADD COLUMN IF NOT EXISTS taxa_entrega numeric, ADD COLUMN IF NOT EXISTS dia_operacional date;
UPDATE pedido SET canal = 'balcao', modalidade = 'retirada', troco = '100.00', desconto = 1.5 WHERE id = 23;
INSERT INTO pedido_item(pedido_id, nome, quantidade, preco_unitario, adicionais, ordem) VALUES
 (23, 'Pão de queijo', 2, 5.00, '[{""nome"":""Requeijão"",""preco"":1.00}]', 0), (23, 'Café', 1, 6.00, NULL, 1);
INSERT INTO pedido(id, id_estabelecimento, status_pedido, value, nome_cliente, dia_operacional) VALUES
 (25, @StoreId, 4, '12.00', 'Desistiu', @hoje), (26, @StoreId, 3, '40.00', 'Ana', @hoje), (27, @StoreId, 1, '30.00', 'Beto', @hoje);",
        new { db.StoreId, hoje = hoje.ToDateTime(TimeOnly.MinValue) });

    private static Task<AcontecimentoPublicado> VendaNoLivro(AcontecimentosService livro, Database db, int pedido, DateOnly hoje,
        params (string Forma, decimal Valor, Guid Conta)[] partes) =>
        livro.Publicar(db.StoreId, 7, new PublicarAcontecimentoRequest
        {
            ChaveIdempotencia = $"ext:{pedido}", Tipo = "venda", Modulo = ModuloGestao.Pedidos, DataFato = DateTimeOffset.UtcNow, Descricao = $"Pedido #{pedido}",
            Origem = new OrigemRef { Tipo = "pedido", Id = pedido.ToString() },
            Dados = JsonSerializer.SerializeToElement(new { forma = partes[0].Forma, pagamentos = partes.Select(p => new { forma = p.Forma, valor = p.Valor }) }),
            Lancamentos = partes.Select(p => new LancamentoRequest { Natureza = Natureza.Receita, Valor = p.Valor, ContaId = p.Conta, DataPagamento = hoje }).ToList(),
        }, default);

    [DeliveryDatabaseFact]
    public async Task Extrato_soma_o_mesmo_que_o_fechamento_por_forma_e_por_turno()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await PrepararPedidosDoExtrato(db, hoje);
        var contas = await livro.Contas(db.StoreId, default);
        var gaveta = contas.Single(k => k.Nome == "Gaveta do caixa").Id;
        var maquininha = contas.Single(k => k.Subtipo == "maquininha").Id;

        // Dividida no 1º turno; o 24 fica a receber; sangria e o estorno dela não podem aparecer.
        await VendaNoLivro(livro, db, 23, hoje, ("din", 10.10m, gaveta), ("pix", 4.40m, maquininha));
        await P5Venda(livro, db, 24, ModalidadeVenda.Salao);
        await caixa.RegistrarMovimento(db.StoreId, 7, P5Gerente, new MovimentoCaixaRequest("ext-s", hoje, MovimentoCaixa.Sangria, 5m, "cofre", null), default);
        var sangria = (await caixa.CarregarDia(db.StoreId, hoje, default))!.Fita.Single(l => l.Tipo == "sang");
        await caixa.EstornarMovimento(db.StoreId, 7, P5Gerente, Guid.Parse(sangria.Id.Split(':')[0]), new EstornarMovimentoRequest("ext-es", "foi engano"), default);

        var aberto = (await caixa.Extrato(db.StoreId, hoje, default))!;
        Assert.Equal(Vendido((await caixa.CarregarDia(db.StoreId, hoje, default))!), Vendido(aberto));
        Assert.Equal(new[] { 23, 24, 25, 27 }, aberto.Vendas.Select(v => v.PedidoId!.Value).OrderBy(x => x));

        var dividida = aberto.Vendas.Single(v => v.PedidoId == 23);
        Assert.Equal(("recebido", "Balcão", "retirada", "Cliente"), (dividida.Situacao, dividida.Canal, dividida.Modalidade, dividida.Cliente));
        Assert.Equal(new[] { ("din", 10.10m), ("pix", 4.40m) }, dividida.Partes.Select(p => (p.Forma, p.Valor)).OrderBy(p => p.Forma));
        Assert.Equal((100m, 1.5m, 86.90m), (dividida.TrocoPara, dividida.Desconto, dividida.ValorDoPedido));
        Assert.Equal(new[] { ("Pão de queijo", 2), ("Café", 1) }, dividida.Itens.Select(i => (i.Nome, i.Quantidade)));
        Assert.Equal("Requeijão", Assert.Single(dividida.Itens[0].Adicionais).Nome);

        var falta = aberto.Vendas.Single(v => v.PedidoId == 24);
        Assert.Equal(("a_receber", 64m, 0), (falta.Situacao, falta.AReceber, falta.Partes.Count));
        var emOperacao = aberto.Vendas.Single(v => v.PedidoId == 27);
        Assert.Equal(("a_receber", 30m), (emOperacao.Situacao, emOperacao.AReceber));
        var cancelado = aberto.Vendas.Single(v => v.PedidoId == 25);
        Assert.Equal(("cancelado", 12m, 0), (cancelado.Situacao, cancelado.ValorDoPedido, cancelado.Partes.Count));

        // Recebido em Pix: sai de "a receber" e entra na soma.
        await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("ext-r", hoje, 24, FormaCaixa.Pix, 64m), default);
        var contagem = new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 10.10m);
        await caixa.ConferirContagem(db.StoreId, 7, hoje, contagem, default);
        var fechado = await caixa.Fechar(db.StoreId, 7, P5Gerente, new FecharCaixaRequest(hoje, contagem,
            new Dictionary<string, decimal> { ["deb"] = 0, ["cre"] = 0, ["pix"] = 68.40m }, null, 100), default);
        var turno1 = (await caixa.Extrato(db.StoreId, hoje, default))!;
        Assert.Equal(fechado.Fechamento!.Esperado - fechado.Fundo, Vendido(turno1, "din"));
        Assert.Equal(fechado.Fechamento.MaquininhaEsperado!["pix"], Vendido(turno1, "pix"));
        Assert.Equal("recebido", turno1.Vendas.Single(v => v.PedidoId == 24).Situacao);

        // 2º turno: cada parte fica no seu turno e o dia continua batendo com a fita do dia.
        await caixa.NovoTurno(db.StoreId, 7, P5Gerente, new NovoTurnoRequest(hoje, 100), default);
        await VendaNoLivro(livro, db, 26, hoje, ("din", 40m, gaveta));
        var dia = (await caixa.CarregarDia(db.StoreId, hoje, default))!;
        var (extrato, idas, ms) = await ContarIdas(() => caixa.Extrato(db.StoreId, hoje, default));
        AnotarIdas("extrato do dia", idas, ms);
        Assert.Equal(new[] { 1, 2 }, extrato!.Turnos.Select(t => t.Turno));
        Assert.Equal(118.50m, Vendido(extrato));
        foreach (var forma in new string?[] { null, "din", "pix", "deb", "cre", "ifood" }) Assert.Equal(Vendido(dia, forma), Vendido(extrato, forma));
        Assert.Equal(78.50m, Vendido(extrato, turno: 1));
        Assert.Equal(dia.Fita.Where(l => l.Tipo == "venda").Sum(l => l.Valor), Vendido(extrato, turno: 2));

        // Devolução inteira (estorno da venda) e em parte (despesa com o número do pedido): o Vendido não muda, a devolução aparece na venda.
        await caixa.RegistrarMovimento(db.StoreId, 7, P5Gerente, new MovimentoCaixaRequest("ext-d1", hoje, MovimentoCaixa.Devolucao, 40m, "veio frio", "26"), default);
        await caixa.RegistrarMovimento(db.StoreId, 7, P5Gerente, new MovimentoCaixaRequest("ext-d2", hoje, MovimentoCaixa.Devolucao, 5m, "faltou café", "23"), default);
        var comDevolucao = (await caixa.Extrato(db.StoreId, hoje, default))!;
        Assert.Equal(Vendido((await caixa.CarregarDia(db.StoreId, hoje, default))!), Vendido(comDevolucao));
        Assert.Equal(("devolvido", -40m), (comDevolucao.Vendas.Single(v => v.PedidoId == 26).Situacao, comDevolucao.Vendas.Single(v => v.PedidoId == 26).Partes.Single(p => p.Tipo == "devolucao").Valor));
        var parcial = comDevolucao.Vendas.Single(v => v.PedidoId == 23);
        Assert.Equal(("devolvido_parte", 1, 2), (parcial.Situacao, parcial.Turno, parcial.Partes.Single(p => p.Tipo == "devolucao").Turno));
        // Devolução não aponta a venda: o painel não tira do Vendido.
        Assert.All((await caixa.CarregarDia(db.StoreId, hoje, default))!.FitaDoDia!.Where(l => l.Tipo == "canc"), l => Assert.Null(l.CorrigeVendaId));

        // Desfazer um recebimento (Pix na maquininha) ou uma venda (dinheiro + Pix) aponta a linha de venda que desfez: sai do Vendido.
        await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("ext-r27", hoje, 27, FormaCaixa.Pix, 30m), default);
        var antes = (await caixa.CarregarDia(db.StoreId, hoje, default))!.FitaDoDia!;
        var recebido = antes.Single(l => l.Tipo == "venda" && l.PedidoId == 27);
        var venda23 = antes.Where(l => l.Tipo == "venda" && l.PedidoId == 23).ToList();
        await caixa.EstornarMovimento(db.StoreId, 7, P5Gerente, Guid.Parse(recebido.Id.Split(':')[0]), new EstornarMovimentoRequest("ext-x27", "lançado errado"), default);
        await caixa.EstornarMovimento(db.StoreId, 7, P5Gerente, Guid.Parse(venda23[0].Id.Split(':')[0]), new EstornarMovimentoRequest("ext-x23", "lançado errado"), default);
        var desfeitos = (await caixa.CarregarDia(db.StoreId, hoje, default))!.FitaDoDia!.Where(l => l.CorrigeVendaId is not null).ToList();
        Assert.Equal(new[] { recebido.Id }.Concat(venda23.Select(v => v.Id)).OrderBy(x => x), desfeitos.Select(l => l.CorrigeVendaId!).OrderBy(x => x));
        Assert.All(desfeitos, l => Assert.Equal(-antes.Single(v => v.Id == l.CorrigeVendaId).Valor, l.Valor));
        var semOsDesfeitos = (await caixa.Extrato(db.StoreId, hoje, default))!;
        Assert.Equal(Vendido(comDevolucao) - 14.50m, Vendido(semOsDesfeitos));
        Assert.Equal("a_receber", semOsDesfeitos.Vendas.Single(v => v.PedidoId == 27).Situacao);
        Assert.Equal(-5m, semOsDesfeitos.Vendas.Single(v => v.PedidoId == 23).Partes.Single().Valor);

        // Uma leitura por tela, sem ir pedido a pedido: o número não cresce com as vendas.
        Assert.True(idas <= 18, $"o extrato fez {idas} idas ao banco");
        // Dia sem caixa vem vazio; dia que ainda não chegou não existe.
        Assert.Empty((await caixa.Extrato(db.StoreId, hoje.AddDays(-1), default))!.Vendas);
        Assert.Null(await caixa.Extrato(db.StoreId, hoje.AddDays(3), default));
    }

    [DeliveryDatabaseFact]
    public async Task Extrato_pago_antes_da_entrega_nao_conta_em_dobro()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await PrepararPedidosDoExtrato(db, hoje);
        await caixa.ReceberAntecipado(db.StoreId, 7, P5Operador, new RecebimentoAntecipadoRequest("ext-a", hoje, 27, FormaCaixa.Dinheiro, 30m), default);
        var antes = (await caixa.Extrato(db.StoreId, hoje, default))!;
        var pedido = antes.Vendas.Single(v => v.PedidoId == 27);
        Assert.Equal(("antecipado", 0m, 30m), (pedido.Situacao, Vendido(antes), pedido.Partes.Single(p => p.Tipo == "antecipado").Valor));

        await P5Venda(livro, db, 27, ModalidadeVenda.Salao);
        var depois = (await caixa.Extrato(db.StoreId, hoje, default))!;
        Assert.Equal((30m, "recebido"), (Vendido(depois), depois.Vendas.Single(v => v.PedidoId == 27).Situacao));
        Assert.DoesNotContain(depois.Vendas.SelectMany(v => v.Partes), p => p.Tipo == "antecipado");
        Assert.Equal(Vendido((await caixa.CarregarDia(db.StoreId, hoje, default))!), Vendido(depois));
    }
}
