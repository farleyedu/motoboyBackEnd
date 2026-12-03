using System;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Ficha da loja na Gestão: isenção de mensalidade, baixa com forma e encerrar o teste antes, contra PostgreSQL real.</summary>
public sealed partial class AssinaturaDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task IsentarExigeMotivoZeraOValorGuardaOOriginalEDesfazAntesDoVencimento()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Assinar("rota");
        await db.GerarProximaFatura();
        var proxima = await db.CobrancaDoCiclo(2);

        var semMotivo = await Assert.ThrowsAsync<PagamentoException>(() => db.Gestao.IsentarAsync(proxima, new IsentarCobrancaRequest { Motivo = "ab" }, 1));
        Assert.Equal(GestaoAssinaturaService.CodigoMotivoObrigatorio, semMotivo.Codigo);
        Assert.Equal(400, semMotivo.Http);

        var isenta = await db.Gestao.IsentarAsync(proxima, new IsentarCobrancaRequest { Motivo = "mês de cortesia" }, 1);
        Assert.Equal("isenta", isenta.Status);
        Assert.Equal(0m, isenta.Valor);
        Assert.Equal(249m, isenta.ValorOriginal);
        Assert.Equal("mês de cortesia", isenta.IsentaMotivo);
        Assert.True(isenta.PodeDesfazerIsencao);
        Assert.Contains("Isenta", await db.Scalar<string>("SELECT titulo FROM acompanhamento_evento ORDER BY id DESC LIMIT 1"));

        var desfeita = await db.Gestao.DesfazerIsencaoAsync(proxima, 1);
        Assert.Equal("aberta", desfeita.Status);
        Assert.Equal(249m, desfeita.Valor);
        Assert.Null(desfeita.ValorOriginal);
    }

    [DeliveryDatabaseFact]
    public async Task IsencaoNaoDesfazDepoisDeVencidaNemIsentaCobrancaPaga()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Assinar("rota");
        await db.GerarProximaFatura();
        var proxima = await db.CobrancaDoCiclo(2);
        await db.Gestao.IsentarAsync(proxima, new IsentarCobrancaRequest { Motivo = "cortesia" }, 1);
        await db.Execute($"UPDATE comercial_cobranca SET vencimento = NOW() - INTERVAL '3 days' WHERE id = '{proxima}'");

        var vencida = await Assert.ThrowsAsync<PagamentoException>(() => db.Gestao.DesfazerIsencaoAsync(proxima, 1));
        Assert.Equal(GestaoAssinaturaService.CodigoIsencaoVencida, vencida.Codigo);

        var primeira = (await db.Assinaturas.CobrancasAsync(db.Loja)).First(c => c.Status == "paga").Id;
        var paga = await Assert.ThrowsAsync<PagamentoException>(() => db.Gestao.IsentarAsync(primeira, new IsentarCobrancaRequest { Motivo = "cortesia" }, 1));
        Assert.Equal(409, paga.Http);
    }

    [DeliveryDatabaseFact]
    public async Task BaixaManualGuardaFormaDataEObservacaoEBloqueiaDataFutura()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Assinaturas.ContratarAsync(db.Loja, new ContratarRequest { Plano = "rota", Periodicidade = "mensal", IdempotencyKey = "k-baixa" }, 7);
        var c = (await db.Assinaturas.CobrancasAsync(db.Loja)).Single(x => x.PodePagar && x.Tipo == "ciclo");

        var futura = await Assert.ThrowsAsync<PagamentoException>(() => db.Assinaturas.BaixaManualAsync(c.Id,
            new BaixaManualRequest { Forma = "pix_direto", PagoEm = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-dd") }, 1));
        Assert.Equal(400, futura.Http);
        var invalida = await Assert.ThrowsAsync<PagamentoException>(() => db.Assinaturas.BaixaManualAsync(c.Id, new BaixaManualRequest { Forma = "cheque" }, 1));
        Assert.Equal(400, invalida.Http);

        var dia = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd");
        var paga = await db.Assinaturas.BaixaManualAsync(c.Id, new BaixaManualRequest { Forma = "pix_direto", PagoEm = dia, Observacao = "caiu na conta PJ" }, 1);
        Assert.Equal("pix_direto", paga.Forma);
        Assert.Equal("caiu na conta PJ", paga.Observacao);
        Assert.Equal(dia, paga.PagoEm!.Value.UtcDateTime.ToString("yyyy-MM-dd"));
    }

    [DeliveryDatabaseFact]
    public async Task EncerrarTesteAtivaOPlanoEscolhidoMasExigePlanoELojaEmTeste()
    {
        await using var db = await Banco.Criar(situacao: "teste");
        var semPlano = await Assert.ThrowsAsync<PagamentoException>(() => db.Gestao.EncerrarTesteAsync(db.Loja, 1));
        Assert.Equal(400, semPlano.Http);
        Assert.Equal(GestaoAssinaturaService.CodigoPlanoNaoEscolhido, semPlano.Codigo);

        await db.Execute("UPDATE estabelecimentos SET plano_comercial = 'turbo'");
        var r = await db.Gestao.EncerrarTesteAsync(db.Loja, 1);
        Assert.Equal("turbo", r.Plano);
        Assert.NotNull(r.CobrancaId);
        Assert.Equal("ativo", await db.Scalar<string>("SELECT situacao_comercial FROM estabelecimentos"));

        var denovo = await Assert.ThrowsAsync<PagamentoException>(() => db.Gestao.EncerrarTesteAsync(db.Loja, 1));
        Assert.Equal(GestaoAssinaturaService.CodigoNaoEstaEmTeste, denovo.Codigo);
    }
}
