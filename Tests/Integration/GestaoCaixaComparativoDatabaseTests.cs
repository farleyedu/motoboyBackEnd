using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Acontecimentos;
using APIBack.GestaoLogica.Caixa;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Dias com que o resumo do expediente se compara (prompt 34): uma chamada no lugar de um dia inteiro por dia anterior.</summary>
public partial class DeliverySyncDatabaseTests
{
    /// <summary>Um dia de caixa já fechado às 20h, com vendas em dinheiro às 12h e às 18h. No 2º turno, ele abriu às 15h.</summary>
    private static async Task DiaFechadoCom(AcontecimentosService livro, Database db, Guid gaveta, DateOnly dia, int turno, params decimal[] vendas)
    {
        var fuso = await livro.Fuso(db.StoreId, default);
        DateTimeOffset As(int hora) => new(TimeZoneInfo.ConvertTimeToUtc(dia.ToDateTime(new TimeOnly(hora, 0)), fuso), TimeSpan.Zero);
        await db.Execute(@"INSERT INTO gestao_caixa_dias(estabelecimento_id, dia, fundo, aberto_por, aberto_em, abertura_id, fechado_por, fechado_em, fechamento_id, turno,
  esperado, contado, maquininha, maquininha_esperado, fica, cofre)
 VALUES (@StoreId, @dia, 0, 7, @abre, @a, 7, @fecha, @f, @turno, 0, 0, '{}', '{}', 0, 0)",
            new { db.StoreId, dia = dia.ToDateTime(TimeOnly.MinValue), abre = As(turno > 1 ? 15 : 8), a = Guid.NewGuid(), fecha = As(20), f = Guid.NewGuid(), turno });
        for (var i = 0; i < vendas.Length; i++)
            await livro.Publicar(db.StoreId, 7, new PublicarAcontecimentoRequest
            {
                ChaveIdempotencia = $"cmp:{dia:yyyyMMdd}:{i}", Tipo = "venda", Modulo = ModuloGestao.Pedidos, DataFato = As(i == 0 ? 12 : 18), Descricao = "Venda",
                Lancamentos = new List<LancamentoRequest> { new() { Natureza = Natureza.Receita, Valor = vendas[i], ContaId = gaveta, DataPagamento = dia } },
            }, default);
    }

    [DeliveryDatabaseFact]
    public async Task Comparativo_traz_numa_leitura_o_mesmo_vendido_de_cada_dia_anterior()
    {
        await using var db = await VendaDatabase();
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        var gaveta = (await livro.Contas(db.StoreId, default)).Single(k => k.Nome == "Gaveta do caixa").Id;
        Assert.Empty((await caixa.Comparativo(db.StoreId, hoje, default)).Dias);

        // Nove dias com venda (o da semana passada fechou sem vender); o de ontem teve dois turnos; o de 15 dias atrás está fora.
        foreach (var n in new[] { 1, 2, 3, 4, 5, 6, 8, 9, 10, 15 })
            await DiaFechadoCom(livro, db, gaveta, hoje.AddDays(-n), n == 1 ? 2 : 1, 10m + n, 5m);
        await DiaFechadoCom(livro, db, gaveta, hoje.AddDays(-7), 1);

        var (media, idas, ms) = await ContarIdas(() => caixa.Comparativo(db.StoreId, hoje, default));
        AnotarIdas("comparativo do dia", idas, ms);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 8 }.Select(n => hoje.AddDays(-n)), media.Dias.Select(d => d.Dia));
        foreach (var d in media.Dias)
        {
            Assert.Equal(Vendido((await caixa.CarregarDia(db.StoreId, d.Dia, default))!), d.Vendas.Sum(v => v.Valor));
            Assert.Equal(2, d.Vendas.Count); // o dia inteiro, também com dois turnos
        }
        // O número de idas não cresce com os dias: era uma leitura completa por dia.
        Assert.True(idas <= 14, $"{idas} comandos");

        // Com venda no mesmo dia da semana passada, é só ele.
        await DiaFechadoCom(livro, db, gaveta, hoje.AddDays(-14), 1, 33m);
        var semana = await caixa.Comparativo(db.StoreId, hoje.AddDays(-7), default);
        Assert.Equal((hoje.AddDays(-14), 33m), (Assert.Single(semana.Dias).Dia, semana.Dias[0].Vendas.Single().Valor));
    }
}
