using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using APIBack.GestaoLogica;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// Prompt 26, item 2: fechar e aprovar passavam de 30 s no Render. Cada ida ao banco custa a distância até ele, então o
/// número de comandos é o que se mede aqui (o tempo local não mostra a rede). O limite trava a volta do excesso.
/// </summary>
public partial class DeliverySyncDatabaseTests
{
    /// <summary>Conta os comandos do Npgsql (uma ida ao banco cada) enquanto <paramref name="acao"/> roda nesta thread lógica.</summary>
    private static async Task<(T Resultado, int Comandos, long Ms)> ContarIdas<T>(Func<Task<T>> acao)
    {
        var contador = 0;
        var marca = new AsyncLocal<bool> { Value = true };
        using var ouvinte = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = _ => { if (marca.Value) Interlocked.Increment(ref contador); },
            ActivityStopped = a =>
            {
                if (!marca.Value) return;
                var log = Environment.GetEnvironmentVariable("CAIXA_IDAS_SQL");
                if (!string.IsNullOrWhiteSpace(log))
                    lock (Travinha) File.AppendAllText(log, ((a.GetTagItem("db.query.text") ?? a.GetTagItem("db.statement") ?? string.Join(" ", a.TagObjects)) + " " + a.Duration.TotalMilliseconds.ToString("0.0")?.ToString() ?? a.DisplayName)
                        .Replace('\n', ' ').Replace('\r', ' ') + "\n");
            },
        };
        ActivitySource.AddActivityListener(ouvinte);
        var relogio = Stopwatch.StartNew();
        var r = await acao();
        relogio.Stop();
        marca.Value = false;
        return (r, contador, relogio.ElapsedMilliseconds);
    }

    private static void AnotarIdas(string oQue, int comandos, long ms)
    {
        var arquivo = Environment.GetEnvironmentVariable("CAIXA_IDAS_ARQUIVO");
        if (!string.IsNullOrWhiteSpace(arquivo)) File.AppendAllText(arquivo, $"{oQue}\t{comandos} comandos\t{ms} ms\n");
    }

    [DeliveryDatabaseFact]
    public async Task Fechar_e_aprovar_cabem_em_poucas_idas_ao_banco()
    {
        await using var db = await VendaDatabase(abrirCaixa: false);
        var livro = Livro(db.Source);
        var caixa = new CaixaService(db.Source, livro);
        var hoje = await caixa.Hoje(db.StoreId, default);
        await caixa.Abrir(db.StoreId, 7, P5Operador, new AbrirCaixaRequest(hoje, 100), default);
        await caixa.RegistrarMovimento(db.StoreId, 7, P5Operador, new MovimentoCaixaRequest("idas-s", hoje, MovimentoCaixa.Suprimento, 20m, "troco", null), default);
        await caixa.RegistrarMovimento(db.StoreId, 7, P5Operador, new MovimentoCaixaRequest("idas-g", hoje, MovimentoCaixa.Sangria, 20m, "cofre", null), default);
        await P5Venda(livro, db, 24, ModalidadeVenda.Salao);
        await caixa.Receber(db.StoreId, 7, P5Operador, new RecebimentoRequest("idas-r", hoje, 24, FormaCaixa.Pix, 64m), default);
        await caixa.CarregarDia(db.StoreId, hoje, default); // aquece o pool como o painel já fez

        // Operador, tudo batendo: fecha direto (o caso do teste de 14/12).
        var cem = new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 0);
        var conf = await caixa.ConferirContagem(db.StoreId, 7, hoje, cem, default);
        var informado = new Dictionary<string, DigitalInformadoRequest>
        {
            ["deb"] = new(conf.Digital!["deb"].Esperado, conf.Digital["deb"].Esperado == 0, null),
            ["cre"] = new(null, true, null),
            ["pix"] = new(conf.Digital["pix"].Esperado, false, null),
        };
        var (fechado, idasFechar, msFechar) = await ContarIdas(() =>
            caixa.Fechar(db.StoreId, 7, P5Operador, new FecharCaixaRequest(hoje, cem, null, null, 50, conf.ContagemId, informado), default));
        Assert.NotNull(fechado.Fechamento);
        AnotarIdas("fechar (operador, bateu)", idasFechar, msFechar);

        // Aprovação do gerente sobre o fechamento do operador.
        var (aprovado, idasAprovar, msAprovar) = await ContarIdas(() =>
            caixa.DecidirFechamento(db.StoreId, 7, P5Gerente, hoje, new("aprovar", null, null, null, null), default));
        Assert.False(aprovado.AprovacaoPendente);
        AnotarIdas("aprovar (visto)", idasAprovar, msAprovar);

        // Segundo turno: operador envia com falta, gerente aprova recontando.
        await caixa.NovoTurno(db.StoreId, 7, P5Gerente, new NovoTurnoRequest(hoje, 50), default);
        var vinte = new ContagemCaixa(new Dictionary<int, int> { [20] = 1 }, 0);
        var c2 = await caixa.ConferirContagem(db.StoreId, 7, hoje, vinte, default);
        var semDigital = new Dictionary<string, DigitalInformadoRequest> { ["deb"] = new(null, true, null), ["cre"] = new(null, true, null), ["pix"] = new(null, true, null) };
        var (enviado, idasEnviar, msEnviar) = await ContarIdas(() =>
            caixa.Fechar(db.StoreId, 7, P5Operador, new FecharCaixaRequest(hoje, vinte, null, "Faltou troco", 20, c2.ContagemId, semDigital), default));
        Assert.NotNull(enviado.Aguardando);
        AnotarIdas("fechar (operador, vai ao gerente)", idasEnviar, msEnviar);
        var (recontado, idasRecontar, msRecontar) = await ContarIdas(() =>
            caixa.DecidirFechamento(db.StoreId, 7, P5Gerente, hoje, new("aprovar", new ContagemCaixa(new Dictionary<int, int> { [50] = 1 }, 0), null, 50, null), default));
        Assert.NotNull(recontado.Fechamento);
        AnotarIdas("aprovar recontando", idasRecontar, msRecontar);

        // Antes do prompt 26 (14/12/2026): fechar 96, aprovar 34, enviar ao gerente 70, aprovar recontando 85 idas. Cada ida ao Render
        // custa uma volta de rede; subir estes números é piorar o tempo que estourava os 30 s do painel.
        Assert.True(idasFechar <= 88, $"fechar fez {idasFechar} idas ao banco");
        Assert.True(idasAprovar <= 32, $"aprovar fez {idasAprovar} idas ao banco");
        Assert.True(idasEnviar <= 66, $"enviar fez {idasEnviar} idas ao banco");
        Assert.True(idasRecontar <= 80, $"aprovar recontando fez {idasRecontar} idas ao banco");
    }

    private static readonly object Travinha = new();
}
