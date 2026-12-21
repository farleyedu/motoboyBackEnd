using System.Text.Json;
using APIBack.Controllers;
using APIBack.DTOs.Gestao;
using APIBack.Options;
using APIBack.Repository;
using APIBack.Security;
using APIBack.Service;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Regras puras da tela "App do motoboy" (zippy-admin/docs/app-motoboy). Sem banco, sem rede.</summary>
public sealed class AppMotoboyRegrasTests
{
    // 17/12/2026, meio-dia no fuso da loja.
    private static readonly DateTimeOffset Agora = new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);

    private static readonly ServidorInfo Servidor = new(Agora.AddHours(-3), null, false, false, false, false, false, false);

    private static Dictionary<string, Anotacao> Notas(params (string Chave, object? Valor)[] itens) =>
        itens.ToDictionary(i => i.Chave, i => new Anotacao(JsonSerializer.SerializeToElement(i.Valor), Agora.AddDays(-1), "Dono"));

    private static NumerosDaSaude Saude(int motoboys = 20, int turnos = 60) => new() { Motoboys = motoboys, Turnos = turnos };

    private static AppMotoboyLeituras Ler(
        Dictionary<string, Anotacao>? manual = null, CodigoPendente? codigo = null, IReadOnlyList<MotoboysNaVersao>? porVersao = null,
        NumerosDaSaude? saude = null, IReadOnlyList<LinhaDeMotoboy>? motoboys = null) => new()
    {
        Agora = Agora,
        Manual = new(manual ?? Notas(), Agora, false),
        Historico = new(Array.Empty<EventoApp>(), Agora, false),
        Motoboys = new(motoboys ?? Array.Empty<LinhaDeMotoboy>(), Agora, false),
        Saude = new(saude ?? Saude(), Agora, false),
        Servidor = Servidor,
        Codigo = codigo,
        MotoboysPorVersao = porVersao,
    };

    private static LugarDaVersao Lugar(AppMotoboyResposta r, string lugar) => r.Versoes.Dados!.Lugares.First(x => x.Lugar == lugar);
    private static TravaApp Trava(AppMotoboyResposta r, string id) => r.Travas.Dados!.First(x => x.Id == id);

    // ---------------------------------------------------------------- versões e travas

    [Fact]
    public void Fechado_atras_do_interno_e_atencao_com_o_risco_escrito()
    {
        var r = AppMotoboyRegras.Montar(Ler(Notas(
            ("versao:expo", new { versao = "9" }), ("versao:interno", new { versao = "9" }), ("versao:fechado", new { versao = "8" }))));

        var fechado = Lugar(r, "fechado");
        Assert.Equal("atencao", fechado.Nivel);
        Assert.False(string.IsNullOrWhiteSpace(fechado.Risco));
        Assert.Equal("atencao", Trava(r, "fechadoAtras").Nivel);
        Assert.Contains(r.Resumo.Dados!.PrecisaDeVoce, i => i.Id == "fechadoAtras");
    }

    [Fact]
    public void Codigo_com_mudancas_sem_gerar_ha_mais_de_14_dias_e_trava()
    {
        var antigas = new CodigoPendente(new[] { new MudancaNoCodigo(Agora.AddDays(-20), "Mapa novo", "abc1234", "novo") });
        var r = AppMotoboyRegras.Montar(Ler(codigo: antigas));

        Assert.Equal("trava", Lugar(r, "codigo").Nivel);
        Assert.Equal("trava", Trava(r, "mudancasParadas").Nivel);

        var recentes = new CodigoPendente(new[] { new MudancaNoCodigo(Agora.AddDays(-3), "Mapa novo", "abc1234", "novo") });
        var r2 = AppMotoboyRegras.Montar(Ler(codigo: recentes));
        Assert.Equal("atencao", Lugar(r2, "codigo").Nivel);
    }

    [Fact]
    public void Fonte_sem_resposta_e_nao_informado_nunca_ok_nem_zero()
    {
        var r = AppMotoboyRegras.Montar(Ler(manual: Notas()));

        Assert.Equal("naoInformado", Lugar(r, "codigo").Nivel);          // GitHub ainda não ligado
        Assert.Equal("naoInformado", Lugar(r, "expo").Nivel);            // ninguém anotou
        Assert.Equal("naoInformado", Trava(r, "mudancasParadas").Nivel);
        Assert.Equal("naoInformado", Trava(r, "versaoMinima").Nivel);    // o app ainda não conta a versão
        Assert.Equal("naoInformado", Trava(r, "chaveMaps").Nivel);
        Assert.Null(r.Versoes.Dados!.MotoboysPorVersao);
        Assert.Null(r.Loja.Dados!.Testadores);
        Assert.Null(r.Loja.Dados.DiasSeguidos);
        Assert.Null(r.Saude.Dados!.Travamentos);
        Assert.Null(r.Saude.Dados.FalhasPorVersao);
    }

    [Fact]
    public void Destino_do_envio_no_interno_e_trava()
    {
        Assert.Equal("trava", Trava(AppMotoboyRegras.Montar(Ler(Notas(("envioDestino", "internal")))), "destinoEnvio").Nivel);
        Assert.Equal("ok", Trava(AppMotoboyRegras.Montar(Ler(Notas(("envioDestino", "alpha")))), "destinoEnvio").Nivel);
        Assert.Equal("naoInformado", Trava(AppMotoboyRegras.Montar(Ler()), "destinoEnvio").Nivel);
    }

    [Fact]
    public void Motoboy_abaixo_da_versao_minima_e_trava_e_o_app_fica_parado()
    {
        var r = AppMotoboyRegras.Montar(Ler(
            Notas(("versaoMinima", "8")),
            porVersao: new[] { new MotoboysNaVersao("7", 3), new MotoboysNaVersao("9", 5) }));

        var trava = Trava(r, "versaoMinima");
        Assert.Equal("trava", trava.Nivel);
        Assert.Contains("3", trava.Encontrado);
        Assert.Equal("parado", r.Resumo.Dados!.Estado);
        Assert.Equal("versaoMinima", r.Resumo.Dados.PrecisaDeVoce[0].Id);

        var ok = AppMotoboyRegras.Montar(Ler(Notas(("versaoMinima", "8")), porVersao: new[] { new MotoboysNaVersao("9", 5) }));
        Assert.Equal("ok", Trava(ok, "versaoMinima").Nivel);
    }

    // ---------------------------------------------------------------- loja

    [Fact]
    public void Menos_de_12_testadores_os_dias_nao_contam_e_o_pedido_nao_tem_data()
    {
        var r = AppMotoboyRegras.Montar(Ler(Notas(
            ("fase", 3), ("testadores", 11), ("diasSeguidos", 20), ("dataDoDecimoSegundo", "2026-12-01"))));

        Assert.Null(r.Loja.Dados!.DiasSeguidos);
        Assert.Null(r.Loja.Dados.PedidoPossivelEm);
        Assert.Contains(r.Resumo.Dados!.PrecisaDeVoce, i => i.Id == "testadores");
    }

    [Fact]
    public void Com_12_e_a_data_da_decima_segunda_conta_os_dias_e_marca_o_pedido()
    {
        var r = AppMotoboyRegras.Montar(Ler(Notas(("fase", 3), ("testadores", 12), ("dataDoDecimoSegundo", "2026-12-10"))));

        Assert.Equal(7, r.Loja.Dados!.DiasSeguidos);
        Assert.NotNull(r.Loja.Dados.PedidoPossivelEm);
        Assert.Equal(new DateOnly(2026, 12, 24), DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            r.Loja.Dados.PedidoPossivelEm!.Value, HorarioRegras.ResolverFuso(null)).DateTime));
    }

    // ---------------------------------------------------------------- motoboys e saúde

    [Theory]
    [InlineData(3, true)]
    [InlineData(9, true)]
    [InlineData(10, false)]
    public void Poucos_motoboys_na_semana_e_amostra_pequena(int motoboys, bool pequena)
    {
        var r = AppMotoboyRegras.Montar(Ler(saude: Saude(motoboys)));
        Assert.Equal(pequena, r.Saude.Dados!.AmostraPequena);
        Assert.Equal(motoboys, r.Saude.Dados.Amostra.Motoboys);
    }

    [Fact]
    public void Turno_que_caiu_com_pedido_na_mao_entra_em_precisa_de_voce()
    {
        var saude = Saude();
        saude.CaidosComPedido = 2;
        saude.UltimosCaidos = new[]
        {
            new LinhaDeTurnoCaido { Data = Agora.AddHours(-5), Motoboy = "Joana", Loja = "Loja 1", Motivo = "heartbeat_timeout", Pedidos = 2, Plataforma = "web" },
        };
        var r = AppMotoboyRegras.Montar(Ler(saude: saude));

        Assert.Equal(2, r.Saude.Dados!.TurnosCaidosComPedido.Quantidade);
        Assert.Equal("web", r.Saude.Dados.TurnosCaidosComPedido.Ultimos[0].Onde);
        Assert.Contains(r.Resumo.Dados!.PrecisaDeVoce, i => i.Id == "turnosCaidos");
    }

    [Fact]
    public void Gps_atrasado_conta_so_turnos_abertos_com_posicao_velha_ou_sem_posicao()
    {
        var saude = Saude();
        saude.TurnosAbertos = new[]
        {
            new LinhaDeTurnoAberto { TipoDeAparelho = "web", UltimaPosicao = Agora.AddMinutes(-10) },
            new LinhaDeTurnoAberto { TipoDeAparelho = "android", UltimaPosicao = null },
            new LinhaDeTurnoAberto { TipoDeAparelho = "android", UltimaPosicao = Agora.AddSeconds(-30) },
        };
        var r = AppMotoboyRegras.Montar(Ler(saude: saude));
        Assert.Equal(2, r.Saude.Dados!.GpsAtrasado.Quantidade);
        Assert.Equal(1, r.Saude.Dados.GpsAtrasado.NaWeb);
    }

    [Fact]
    public void Situacao_do_motoboy()
    {
        LinhaDeMotoboy M(Action<LinhaDeMotoboy> f) { var m = new LinhaDeMotoboy { Id = 1, Nome = "A" }; f(m); return m; }
        string? S(LinhaDeMotoboy m) => AppMotoboyRegras.SituacaoDoMotoboy(m, Agora, 720);

        Assert.Equal("online", S(M(m => { m.TurnoAberto = true; m.UltimoContato = Agora.AddMinutes(-1); })));
        Assert.Equal("emEntrega", S(M(m => { m.TurnoAberto = true; m.UltimoContato = Agora.AddMinutes(-1); m.EmRota = true; })));
        Assert.Equal("semSinal", S(M(m => { m.TurnoAberto = true; m.UltimoContato = Agora.AddMinutes(-30); })));
        Assert.Equal("semSinal", S(M(m => m.TurnoAberto = true)));
        Assert.Equal("pausado", S(M(m => { m.TurnoAberto = true; m.Pausado = true; m.UltimoContato = Agora; })));
        Assert.Equal("nuncaAbriuTurno", S(M(_ => { })));
        Assert.Equal("parouDeUsar", S(M(m => m.UltimoTurnoEm = Agora.AddDays(-15))));
        Assert.Null(S(M(m => m.UltimoTurnoEm = Agora.AddDays(-2))));
    }

    [Fact]
    public void Lista_de_motoboys_so_mostra_a_foto_quando_e_endereco_de_internet()
    {
        var r = AppMotoboyRegras.Montar(Ler(motoboys: new[]
        {
            new LinhaDeMotoboy { Id = 1, Nome = "A", Avatar = "https://x/a.png", TurnoAberto = true, UltimoContato = Agora },
            new LinhaDeMotoboy { Id = 2, Nome = "B", Avatar = "arquivo-local.png", TurnoAberto = true, UltimoContato = Agora },
        }));
        var lista = r.Motoboys.Dados!.Lista;
        Assert.Equal("https://x/a.png", lista.First(x => x.Id == "1").FotoUrl);
        Assert.Null(lista.First(x => x.Id == "2").FotoUrl);
        Assert.Equal(2, r.Motoboys.Dados.Contagens.Online);
    }

    // ---------------------------------------------------------------- falhas de fonte e resumo

    [Fact]
    public void Fonte_que_falha_fica_com_erro_e_a_ultima_leitura_boa_e_as_outras_seguem()
    {
        var l = new AppMotoboyLeituras
        {
            Agora = Agora,
            Manual = new(Notas(("fase", 3)), Agora, false),
            Historico = new(Array.Empty<EventoApp>(), Agora, false),
            Motoboys = new(null, null, true),                                   // nunca leu
            Saude = new(Saude(), Agora.AddMinutes(-8), true),                   // leu há 8 minutos, agora falhou
            Servidor = Servidor,
        };
        var r = AppMotoboyRegras.Montar(l);

        Assert.Equal("erro", r.Motoboys.Situacao);
        Assert.Null(r.Motoboys.Dados);
        Assert.Equal("erro", r.Saude.Situacao);
        Assert.NotNull(r.Saude.Dados);
        Assert.Equal(Agora.AddMinutes(-8), r.Saude.AtualizadoEm);
        Assert.Equal("ok", r.Versoes.Situacao);
        Assert.Equal("ok", r.Servicos.Situacao);
        Assert.Contains(r.Resumo.Dados!.PrecisaDeVoce, i => i.Id == "semMotoboys");
        Assert.Contains(r.Resumo.Dados.PrecisaDeVoce, i => i.Id == "semSaude");
    }

    [Fact]
    public void Precisa_de_voce_tem_no_maximo_5_itens_com_os_mais_graves_primeiro()
    {
        var saude = Saude();
        saude.CaidosComPedido = 1;
        saude.Enviadas = 10;
        saude.Falharam = 10;
        var codigo = new CodigoPendente(new[] { new MudancaNoCodigo(Agora.AddDays(-30), "x", "abc1234", "novo") });
        var r = AppMotoboyRegras.Montar(Ler(Notas(
            ("fase", 3), ("testadores", 2), ("envioDestino", "internal"), ("versaoMinima", "8"),
            ("versao:expo", new { versao = "9" }), ("versao:interno", new { versao = "9" }), ("versao:fechado", new { versao = "8" }),
            ("pendencias", new[] { new { titulo = "Declaração de dados", resolvida = false } })),
            codigo, new[] { new MotoboysNaVersao("7", 1) }, saude));

        var itens = r.Resumo.Dados!.PrecisaDeVoce;
        Assert.Equal(5, itens.Count);
        var ultimaTrava = itens.ToList().FindLastIndex(i => i.Nivel == "trava");
        var primeiraAtencao = itens.ToList().FindIndex(i => i.Nivel == "atencao");
        Assert.True(ultimaTrava < primeiraAtencao);
    }

    [Fact]
    public void Tudo_em_dia_e_normal_e_sem_nada_a_fazer()
    {
        var r = AppMotoboyRegras.Montar(Ler(Notas(
            ("fase", 5), ("producaoLiberada", true), ("envioDestino", "alpha"), ("versaoMinima", "9"),
            ("versao:expo", new { versao = "9" }), ("versao:interno", new { versao = "9" }), ("versao:fechado", new { versao = "9" }),
            ("versao:producao", new { versao = "9" }), ("versao:web", new { versao = "9" }),
            ("pendencias", Array.Empty<object>())),
            new CodigoPendente(Array.Empty<MudancaNoCodigo>()), new[] { new MotoboysNaVersao("9", 12) }));

        Assert.Equal("normal", r.Resumo.Dados!.Estado);
        Assert.Empty(r.Resumo.Dados.PrecisaDeVoce);
    }

    [Fact]
    public void Links_que_o_dono_nao_informou_vem_sem_endereco()
    {
        var links = AppMotoboyRegras.Montar(Ler()).Links.Dados!;
        foreach (var id in new[] { "motoboy", "apk", "vercelApp", "github" })
            Assert.Null(links.First(x => x.Id == id).Url);
        Assert.All(links.Where(x => x.Url != null), x => Assert.StartsWith("https://", x.Url));
        Assert.False(links.First(x => x.Id == "playStore").Disponivel);
    }

    [Fact]
    public void Servicos_mostram_so_se_a_chave_existe_nunca_o_valor()
    {
        var com = Servidor with { TokenExpo = true, ChaveMaps = true };
        var l = Ler();
        var r = AppMotoboyRegras.Montar(new AppMotoboyLeituras
        {
            Agora = l.Agora, Manual = l.Manual, Historico = l.Historico, Motoboys = l.Motoboys, Saude = l.Saude, Servidor = com,
        });
        var json = JsonSerializer.Serialize(r.Servicos.Dados);
        Assert.DoesNotContain("AppMotoboy__ExpoToken\":\"", json);
        Assert.Contains(r.Servicos.Dados!, s => s.Id == "expo" && s.Acesso.Any(a => a.Existe == true));
    }

    // ---------------------------------------------------------------- PUT /manual

    private static (IReadOnlyList<MudancaManual> Mudancas, ErroDeCampoDto? Erro) Manual(string json) =>
        AppMotoboyRegras.LerManual(JsonDocument.Parse(json).RootElement.Clone(), new DateOnly(2026, 12, 17));

    [Fact]
    public void Manual_valido_vira_uma_mudanca_com_titulo_no_historico()
    {
        var (mudancas, erro) = Manual("""
            {"fase":3,"testadores":3,"dataDoDecimoSegundo":"2026-12-10","versaoPorLugar":{"fechado":{"versao":"9","data":"2026-12-16"}},
             "passoDoDonoFeito":{"indice":1,"feito":true},"pendenciasPlayConsole":[{"titulo":"Política","resolvida":false}],
             "versaoMinima":"8","producaoLiberada":false,"envioDestino":"alpha",
             "avisos":{"regras":[{"id":"turnoCaiuComPedido","ligado":false}],"canal":"painel"}}
            """);

        Assert.Null(erro);
        var chaves = mudancas.Select(m => m.Chave).ToList();
        Assert.Contains("fase", chaves);
        Assert.Contains("versao:fechado", chaves);
        Assert.Contains("passo:1", chaves);
        Assert.Contains("pendencias", chaves);
        Assert.Contains("aviso:turnoCaiuComPedido", chaves);
        Assert.Contains("avisoCanal", chaves);
        Assert.Equal("fase", mudancas.First(m => m.Chave == "fase").Tipo);
        Assert.All(mudancas, m => Assert.False(string.IsNullOrWhiteSpace(m.Titulo)));
        Assert.Equal("""{"versao":"9","data":"2026-12-16"}""", mudancas.First(m => m.Chave == "versao:fechado").ValorJson);
    }

    [Fact]
    public void Manual_aceita_apagar_com_nulo()
    {
        var (mudancas, erro) = Manual("""{"testadores":null,"versaoMinima":null,"dataDoDecimoSegundo":null}""");
        Assert.Null(erro);
        Assert.All(mudancas, m => Assert.Equal("null", m.ValorJson));
    }

    [Theory]
    [InlineData("{}", "corpo")]
    [InlineData("[]", "corpo")]
    [InlineData("""{"inventado":1}""", "inventado")]
    [InlineData("""{"fase":6}""", "fase")]
    [InlineData("""{"fase":"3"}""", "fase")]
    [InlineData("""{"testadores":-1}""", "testadores")]
    [InlineData("""{"dataDoDecimoSegundo":"2026-12-18"}""", "dataDoDecimoSegundo")]
    [InlineData("""{"dataDoDecimoSegundo":"ontem"}""", "dataDoDecimoSegundo")]
    [InlineData("""{"versaoPorLugar":{"lua":{"versao":"9"}}}""", "versaoPorLugar.lua")]
    [InlineData("""{"versaoPorLugar":{"interno":{"versao":"nove"}}}""", "versaoPorLugar.interno.versao")]
    [InlineData("""{"passoDoDonoFeito":{"indice":9,"feito":true}}""", "passoDoDonoFeito.indice")]
    [InlineData("""{"passoDoDonoFeito":{"indice":1}}""", "passoDoDonoFeito.feito")]
    [InlineData("""{"versaoMinima":"abc"}""", "versaoMinima")]
    [InlineData("""{"producaoLiberada":"sim"}""", "producaoLiberada")]
    [InlineData("""{"envioDestino":"prod"}""", "envioDestino")]
    [InlineData("""{"avisos":{"regras":[{"id":"nao-existe","ligado":true}]}}""", "avisos.regras.id")]
    [InlineData("""{"avisos":{"canal":"fumaça"}}""", "avisos.canal")]
    [InlineData("""{"pendenciasPlayConsole":[{"titulo":"","resolvida":false}]}""", "pendenciasPlayConsole.titulo")]
    public void Manual_invalido_devolve_o_campo_e_nao_grava_nada(string json, string campo)
    {
        var (mudancas, erro) = Manual(json);
        Assert.NotNull(erro);
        Assert.Equal(campo, erro!.Campo);
        Assert.False(string.IsNullOrWhiteSpace(erro.Mensagem));
        Assert.Empty(mudancas);
    }

    [Fact]
    public void Texto_de_novidades_passa_de_500_letras_e_recusado_mas_emoji_conta_como_uma()
    {
        Assert.Null(Manual(JsonSerializer.Serialize(new { textoNovidades = new string('a', 500) })).Erro);
        Assert.Equal("textoNovidades", Manual(JsonSerializer.Serialize(new { textoNovidades = new string('a', 501) })).Erro?.Campo);
        Assert.Null(Manual(JsonSerializer.Serialize(new { textoNovidades = string.Concat(Enumerable.Repeat("😀", 500)) })).Erro);
    }

    // ---------------------------------------------------------------- serviço (cache e fonte que falha)

    private sealed class RepositorioFalso : IAppMotoboyRepository
    {
        public int LeiturasDeMotoboys, LeiturasDeSaude;
        public bool SaudeFalha;
        public List<(IReadOnlyList<MudancaManual> Mudancas, int Usuario)> Gravacoes = new();

        public Task<IReadOnlyDictionary<string, Anotacao>> LerManualAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, Anotacao>>(Notas(("fase", 3)));
        public Task<IReadOnlyList<EventoApp>> LerHistoricoAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<EventoApp>>(Array.Empty<EventoApp>());
        public Task<IReadOnlyList<LinhaDeMotoboy>> LerMotoboysAsync(CancellationToken ct = default)
        {
            LeiturasDeMotoboys++;
            return Task.FromResult<IReadOnlyList<LinhaDeMotoboy>>(Array.Empty<LinhaDeMotoboy>());
        }
        public Task<NumerosDaSaude> LerSaudeAsync(CancellationToken ct = default)
        {
            LeiturasDeSaude++;
            return SaudeFalha ? throw new InvalidOperationException("banco fora") : Task.FromResult(Saude());
        }
        public Task GravarAsync(IReadOnlyList<MudancaManual> mudancas, int usuarioId, CancellationToken ct = default)
        {
            Gravacoes.Add((mudancas, usuarioId));
            return Task.CompletedTask;
        }
    }

    private sealed class RelogioFalso(DateTimeOffset inicio) : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = inicio;
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private static AppMotoboyService Servico(RepositorioFalso repo, RelogioFalso relogio) =>
        new(repo, new ConfigurationBuilder().Build(), Microsoft.Extensions.Options.Options.Create(new DeliveryTrackingOptions()), relogio,
            NullLogger<AppMotoboyService>.Instance);

    [Fact]
    public async Task Servico_guarda_10_minutos_e_atualizar_forca_a_leitura()
    {
        var repo = new RepositorioFalso();
        var relogio = new RelogioFalso(Agora);
        var s = Servico(repo, relogio);

        await s.ObterAsync(false);
        await s.ObterAsync(false);
        Assert.Equal(1, repo.LeiturasDeMotoboys);

        relogio.Agora = Agora.AddMinutes(9);
        await s.ObterAsync(false);
        Assert.Equal(1, repo.LeiturasDeMotoboys);

        await s.ObterAsync(true);
        Assert.Equal(2, repo.LeiturasDeMotoboys);

        relogio.Agora = Agora.AddMinutes(20);
        await s.ObterAsync(false);
        Assert.Equal(3, repo.LeiturasDeMotoboys);
    }

    [Fact]
    public async Task Servico_com_fonte_fora_do_ar_mostra_erro_com_a_ultima_leitura_boa_e_tenta_de_novo()
    {
        var repo = new RepositorioFalso();
        var relogio = new RelogioFalso(Agora);
        var s = Servico(repo, relogio);

        var boa = await s.ObterAsync(false);
        Assert.Equal("ok", boa.Saude.Situacao);

        repo.SaudeFalha = true;
        relogio.Agora = Agora.AddMinutes(11);
        var ruim = await s.ObterAsync(false);
        Assert.Equal("erro", ruim.Saude.Situacao);
        Assert.NotNull(ruim.Saude.Dados);
        Assert.Equal(Agora, ruim.Saude.AtualizadoEm);   // a hora da última leitura boa, não a de agora
        Assert.Equal("ok", ruim.Motoboys.Situacao);     // as outras seguem normais

        repo.SaudeFalha = false;
        var volta = await s.ObterAsync(true);
        Assert.Equal("ok", volta.Saude.Situacao);
    }

    [Fact]
    public async Task Salvar_manual_invalido_nao_grava_e_valido_grava_e_limpa_o_cache()
    {
        var repo = new RepositorioFalso();
        var s = Servico(repo, new RelogioFalso(Agora));
        await s.ObterAsync(false);

        var erro = await s.SalvarManualAsync(JsonDocument.Parse("""{"fase":9}""").RootElement.Clone(), 7);
        Assert.Equal("fase", erro?.Campo);
        Assert.Empty(repo.Gravacoes);

        Assert.Null(await s.SalvarManualAsync(JsonDocument.Parse("""{"fase":4}""").RootElement.Clone(), 7));
        Assert.Single(repo.Gravacoes);
        Assert.Equal(7, repo.Gravacoes[0].Usuario);

        await s.ObterAsync(false);                       // cache foi descartado
        Assert.Equal(2, repo.LeiturasDeMotoboys);
    }

    // ---------------------------------------------------------------- rotas: só o dono da plataforma

    private sealed class ServicoFalso : IAppMotoboyService
    {
        public int Chamadas;
        public Task<AppMotoboyResposta> ObterAsync(bool atualizar, CancellationToken ct = default)
        {
            Chamadas++;
            return Task.FromResult(AppMotoboyRegras.Montar(Ler()));
        }
        public Task<ErroDeCampoDto?> SalvarManualAsync(JsonElement corpo, int usuarioId, CancellationToken ct = default)
        {
            Chamadas++;
            return Task.FromResult<ErroDeCampoDto?>(null);
        }
    }

    private static GestaoAppMotoboyController Rota(ServicoFalso servico, int? usuario, bool superAdmin, Guid? loja)
    {
        var contexto = new DefaultHttpContext();
        if (usuario != null) contexto.Items["UserId"] = usuario.Value;
        if (loja != null) contexto.Items["EstabelecimentoId"] = loja.Value;
        if (superAdmin) contexto.Items["IsSuperAdmin"] = true;
        return new GestaoAppMotoboyController(servico) { ControllerContext = new() { HttpContext = contexto } };
    }

    [Theory]
    [InlineData(false, true)]    // super admin, mas de outra loja
    [InlineData(true, false)]    // da central, mas sem ser super admin
    [InlineData(false, false)]
    public async Task Quem_nao_e_dono_da_plataforma_recebe_403_e_nada_e_lido_nem_gravado(bool superAdmin, bool central)
    {
        var servico = new ServicoFalso();
        var rota = Rota(servico, 7, superAdmin, central ? PlatformAdministration.EstablishmentId : Guid.NewGuid());

        var get = await rota.Obter();
        var put = await rota.SalvarManual(JsonDocument.Parse("""{"fase":3}""").RootElement.Clone());

        Assert.Equal(403, Assert.IsType<ObjectResult>(get).StatusCode);
        Assert.Equal(403, Assert.IsType<ObjectResult>(put).StatusCode);
        Assert.Equal(0, servico.Chamadas);
    }

    [Fact]
    public async Task Sem_login_recebe_401()
    {
        var rota = Rota(new ServicoFalso(), null, true, PlatformAdministration.EstablishmentId);
        Assert.IsType<UnauthorizedObjectResult>(await rota.Obter());
    }

    [Fact]
    public async Task Dono_da_plataforma_le_e_grava()
    {
        var servico = new ServicoFalso();
        var rota = Rota(servico, 7, true, PlatformAdministration.EstablishmentId);

        Assert.IsType<OkObjectResult>(await rota.Obter());
        Assert.IsType<OkObjectResult>(await rota.SalvarManual(JsonDocument.Parse("""{"fase":3}""").RootElement.Clone()));
    }
}
