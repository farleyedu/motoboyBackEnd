using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.GestaoLogica;
using APIBack.GestaoLogica.Caixa;
using APIBack.GestaoLogica.Vendas;
using Moq;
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
        // Prompt 30 (15/12/2026): o fechamento ainda levava 8 a 10 s. Antes: fechar 85, aprovar 30, enviar 63, recontar 77.
        Assert.True(idasFechar <= 30, $"fechar fez {idasFechar} idas ao banco");
        Assert.True(idasAprovar <= 19, $"aprovar fez {idasAprovar} idas ao banco");
        Assert.True(idasEnviar <= 27, $"enviar fez {idasEnviar} idas ao banco");
        Assert.True(idasRecontar <= 29, $"aprovar recontando fez {idasRecontar} idas ao banco");
    }

    /// <summary>
    /// Prompt 30: a venda de balcão levava de 6 a 10 s. O pedido, o livro, o horário e o Caixa são os de verdade; loja, cardápio e cliente
    /// entram como leituras simples (uma ida cada, e as duas primeiras andam juntas).
    /// </summary>
    [DeliveryDatabaseFact]
    public async Task Venda_de_balcao_contagem_e_operacao_cabem_em_poucas_idas_ao_banco()
    {
        await using var db = await VendaDatabase(abrirCaixa: false);
        async Task Migrar(string arquivo) =>
            await db.Execute(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", arquivo)));
        await db.Execute(@"
CREATE TABLE IF NOT EXISTS delivery_tracking_schema_versions(version text PRIMARY KEY);
CREATE SEQUENCE pedido_seq START 1000;
ALTER TABLE pedido ALTER COLUMN id SET DEFAULT nextval('pedido_seq'), ADD COLUMN IF NOT EXISTS region text, ADD COLUMN IF NOT EXISTS horario_pedido text,
 ADD COLUMN IF NOT EXISTS modalidade text, ADD COLUMN IF NOT EXISTS dia_operacional date;
ALTER TABLE estabelecimentos ADD COLUMN IF NOT EXISTS aceita_pedidos boolean DEFAULT true;
CREATE TABLE IF NOT EXISTS estabelecimento_horario(estabelecimento_id uuid, dia_semana int, fechado boolean, abre_as time, fecha_as time);
CREATE TABLE IF NOT EXISTS estabelecimento_horario_especial(estabelecimento_id uuid, data date, fechado boolean, abre_as time, fecha_as time);
CREATE TABLE IF NOT EXISTS loja_abertura(estabelecimento_id uuid, data_local date, aberta_em timestamptz, usuario_id int, origem text, inicio_previsto time,
 PRIMARY KEY(estabelecimento_id, data_local));
INSERT INTO estabelecimento_horario SELECT @StoreId, d, false, '06:00', '05:59' FROM generate_series(0, 6) d;", new { db.StoreId });
        await Migrar("20260925_02_schema.sql");

        var livro = Livro(db.Source);
        var horarios = new APIBack.Repository.HorarioOperacaoRepository(db.Source);
        CaixaService Caixa() => new(db.Source, livro, horarios: horarios); // um por requisição, como na API
        var hoje = await Caixa().Hoje(db.StoreId, default);
        await Caixa().Abrir(db.StoreId, 7, P5Operador, new AbrirCaixaRequest(hoje, 100), default);

        var produto = Guid.NewGuid();
        var loja = new Moq.Mock<APIBack.Repository.Interface.IRestaurantSettingsRepository>();
        loja.Setup(r => r.GetAsync(db.StoreId)).ReturnsAsync(new APIBack.DTOs.Delivery.RestaurantSettingsDto { Latitude = -19.9, Longitude = -43.9 });
        var cardapio = new Moq.Mock<APIBack.Repository.Interface.ICardapioRepository>();
        cardapio.Setup(m => m.ListarProdutosPublicosPorIdsAsync(db.StoreId, Moq.It.IsAny<IReadOnlyCollection<Guid>>(), false))
            .ReturnsAsync(new[] { APIBack.Tests.Unit.CoreFixtures.Product(produto, 12.50m) });
        var pedidos = new APIBack.Service.PedidoCoreService(new APIBack.Repository.PedidoQueueRepository(db.Source, livro: livro), loja.Object, cardapio.Object,
            Moq.Mock.Of<APIBack.Repository.Interface.IDeliveryZonaRepository>(), horarios, Moq.Mock.Of<APIBack.Service.IAtendenteConfirmacaoSender>(),
            Moq.Mock.Of<APIBack.Repository.Interface.IClienteCadastroRepository>(), Moq.Mock.Of<APIBack.Repository.Interface.IClienteEnderecoRepository>());

        async Task<CaixaDoDia> Vender(string chave)
        {
            var caixa = Caixa();
            await caixa.ExigirVendaNova(db.StoreId, hoje, default);
            await pedidos.CreateBalcaoAsync(db.StoreId, 7, new(chave, new[] { new APIBack.DTOs.Delivery.PedidoItemRequest { ProdutoId = produto, Quantidade = 1 } },
                "Dinheiro", 20m));
            return (await caixa.CarregarDia(db.StoreId, hoje, default))!;
        }
        await Vender("v1"); // a primeira aprende as tabelas que existem; em produção isso acontece uma vez por processo
        var (dia, idasVender, msVender) = await ContarIdas(() => Vender("v2"));
        Assert.Equal(2, dia.Fita.Count(l => l.Valor == 12.50m && l.Destino == FormaDestino.Gaveta));
        Assert.Equal(1, await db.Scalar<int>("SELECT count(*)::int FROM pedido_item i JOIN pedido p ON p.id = i.pedido_id WHERE p.origem_ref = 'caixa:v2'"));
        Assert.Equal(hoje, DateOnly.FromDateTime(await db.Scalar<DateTime>("SELECT dia_operacional::timestamp FROM pedido WHERE origem_ref = 'caixa:v2'")));
        AnotarIdas("venda de balcão", idasVender, msVender);

        var contagem = new ContagemCaixa(new Dictionary<int, int> { [100] = 1 }, 25m);
        var (conferida, idasContar, msContar) = await ContarIdas(() => Caixa().ConferirContagem(db.StoreId, 7, hoje, contagem, default));
        Assert.Equal(0m, conferida.Diferenca);
        AnotarIdas("ver o resultado", idasContar, msContar);
        var (operacao, idasOperacao, msOperacao) = await ContarIdas(() => Caixa().Operacao(db.StoreId, default, P5Operador));
        Assert.Equal(hoje, operacao.Dia);
        AnotarIdas("operação", idasOperacao, msOperacao);

        // Oito das idas são sondas de tabelas que este banco de teste não tem (em produção existem e a resposta fica guardada), e boa parte
        // anda em paralelo. Antes: venda 89, contagem 24, operação 19.
        Assert.True(idasVender <= 42, $"a venda fez {idasVender} idas ao banco");
        Assert.True(idasContar <= 13, $"a contagem fez {idasContar} idas ao banco");
        Assert.True(idasOperacao <= 12, $"a operação fez {idasOperacao} idas ao banco");
    }

    private static readonly object Travinha = new();
}
