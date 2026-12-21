using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using APIBack.DTOs.Gestao;
using APIBack.Repository;

namespace APIBack.Service
{
    /// <summary>
    /// Regras puras da tela "App do motoboy" (docs/app-motoboy em zippy-admin): estado geral, quem está atrás de quem,
    /// travas, "precisa de você" e contagem por aba. A tela não decide nada disso. Dado ausente vira "naoInformado".
    /// </summary>
    public static partial class AppMotoboyRegras
    {
        public const string Ok = "ok", Atencao = "atencao", TravaNivel = "trava", NaoInformado = "naoInformado", Erro = "erro";

        public const int MinimoDeTestadores = 12;
        public const int DiasDeTeste = 14;
        public const int DiasDeCodigoParado = 14;
        public const int DiasParaParouDeUsar = 14;
        /// <summary>Com menos motoboys que isto na semana, "nenhuma falha" não prova nada.</summary>
        public const int AmostraMinima = 10;
        private const int MaximoEmPrecisaDeVoce = 5;

        private const string Servidor = "servidor", Manual = "manual";

        public static AppMotoboyResposta Montar(AppMotoboyLeituras l)
        {
            var fuso = HorarioRegras.ResolverFuso(null);
            var hoje = DiaEm(l.Agora, fuso);
            var m = new Anotacoes(l.Manual.Dados);
            var manualLido = l.Manual.Dados != null;

            var lugares = Lugares(l, m);
            var loja = Loja(l, m, hoje, fuso);
            var motoboys = l.Motoboys.Dados == null ? null : Motoboys(l);
            var saude = l.Saude.Dados == null ? null : Saude(l);
            var travas = Travas(l, m, lugares, hoje, fuso);
            var resumo = Resumo(l, m, hoje, fuso, lugares, manualLido ? loja : null, motoboys, saude, travas);

            var versaoEm = m.UltimaDe(k => k.StartsWith("versao:", StringComparison.Ordinal) || k == "versaoMinima");
            var lojaEm = m.UltimaDe(k => k is "testadores" or "diasSeguidos" or "dataDoDecimoSegundo" or "producaoLiberada"
                || k.StartsWith("passo:", StringComparison.Ordinal));
            var avisosEm = m.UltimaDe(k => k == "avisoCanal" || k.StartsWith("aviso:", StringComparison.Ordinal));
            var fase = Fase(l, m, loja, lugares, hoje, fuso);

            return new AppMotoboyResposta(
                new Bloco<ResumoApp>(Ok, null, l.Agora, Servidor, null, resumo),
                BlocoManual(l, fase, m.Obter("fase"), fase == null ? "Ninguém anotou em que fase o app está." : null),
                BlocoManual(l, manualLido ? new VersoesApp(lugares, m.Texto("versaoMinima"), l.MotoboysPorVersao) : null, versaoEm, null),
                ProximaVersao(l, m),
                BlocoDeFonte(l.Historico, l.Historico.Dados, Manual),
                BlocoManual(l, manualLido ? loja : null, lojaEm,
                    loja.Testadores == null ? "Ninguém anotou quantas pessoas estão no teste fechado." : null),
                new Bloco<IReadOnlyList<LinkDoApp>>(Ok, null, l.Agora, Servidor, null, Links(loja.ProducaoLiberada)),
                BlocoDeFonte(l.Motoboys, motoboys, Servidor),
                BlocoDeFonte(l.Saude, saude, Servidor),
                new Bloco<IReadOnlyList<ServicoApp>>(Ok, null, l.Agora, Servidor, null, Servicos(l)),
                BlocoManual(l, manualLido ? Avisos(m) : null, avisosEm, null),
                new Bloco<IReadOnlyList<TravaApp>>(l.Manual.Falhou ? Erro : Ok,
                    l.Manual.Falhou ? "Não deu para ler as anotações." : null, l.Manual.Falhou ? l.Manual.LidoEm : l.Agora, Servidor, null, travas));
        }

        private static Bloco<T> BlocoDeFonte<TOrigem, T>(Leitura<TOrigem> origem, T? dados, string fonte)
            where TOrigem : class where T : class =>
            new(origem.Falhou ? Erro : Ok, origem.Falhou ? "Não deu para ler agora." : null, origem.LidoEm, fonte, null, dados);

        private static Bloco<T> BlocoManual<T>(AppMotoboyLeituras l, T? dados, Anotacao? ultima, string? semDado) where T : class
        {
            if (l.Manual.Falhou)
                return new Bloco<T>(Erro, "Não deu para ler as anotações.", l.Manual.LidoEm, Manual, ultima?.Quem, dados);
            return new Bloco<T>(semDado == null ? Ok : NaoInformado, semDado, ultima?.Em, Manual, ultima?.Quem, dados);
        }

        // ------------------------------------------------------------------ versões

        /// <summary>"9" é 9; "8?" é 8, ainda sem confirmar. Outro texto (um commit, por exemplo) não se compara.</summary>
        internal static (int Numero, bool Incerta)? LerVersao(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var incerta = texto.EndsWith('?');
            return int.TryParse(incerta ? texto[..^1] : texto, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                ? (n, incerta) : null;
        }

        private static List<LugarDaVersao> Lugares(AppMotoboyLeituras l, Anotacoes m)
        {
            var fuso = HorarioRegras.ResolverFuso(null);
            var expo = m.Versao("expo");
            var interno = m.Versao("interno");
            var fechado = m.Versao("fechado");
            var producao = m.Versao("producao");
            var web = m.Versao("web");
            var liberada = m.Sim("producaoLiberada") == true;

            // Se uma versão está publicada em algum lugar, ela foi gerada: a anotação do Expo nunca fica atrás.
            var maiorPublicada = new[] { interno, fechado, producao }.Select(v => LerVersao(v.Versao)?.Numero).Max();
            var geradaAnotada = LerVersao(expo.Versao)?.Numero;
            if (maiorPublicada > (geradaAnotada ?? 0)) expo = (maiorPublicada.ToString(), null, null);
            var referencia = LerVersao(expo.Versao)?.Numero;

            return new List<LugarDaVersao>
            {
                Codigo(l, fuso),
                expo.Versao == null
                    ? new("expo", null, null, null, "Falta ligar o Expo", NaoInformado, null, "expo")
                    : new("expo", expo.Versao, expo.Data, expo.Commit, "Anotada; o Expo ainda não é lido", Ok, null, Manual),
                Publicado("interno", interno, referencia, "Quem está no teste interno", "Não informado"),
                Publicado("fechado", fechado, referencia, "Quem está no teste fechado", "Não informado"),
                Publicado("producao", producao, referencia, "Quem baixa pela Play Store",
                    liberada ? "Não informado" : "Ainda não existe"),
                Web(web, referencia),
            };
        }

        private static LugarDaVersao Codigo(AppMotoboyLeituras l, TimeZoneInfo fuso)
        {
            if (l.Codigo == null)
                return new("codigo", null, null, null, "Falta ligar o GitHub", NaoInformado, null, "github");
            var mudancas = l.Codigo.Mudancas;
            if (mudancas.Count == 0)
                return new("codigo", "0 mudanças", null, null, "Em dia", Ok, null, "github");

            var dias = DiasParado(mudancas, DiaEm(l.Agora, fuso), fuso);
            var ultima = mudancas.MaxBy(x => x.Data)!;
            var velho = dias > DiasDeCodigoParado;
            return new("codigo", $"+{mudancas.Count} {Plural(mudancas.Count, "mudança", "mudanças")}", ultima.Data, ultima.Commit,
                velho ? $"Parado há {dias} dias" : "Esperando gerar", velho ? TravaNivel : Atencao,
                "Nenhum celular tem essas mudanças.", "github");
        }

        private static int DiasParado(IReadOnlyList<MudancaNoCodigo> mudancas, DateOnly hoje, TimeZoneInfo fuso) =>
            hoje.DayNumber - DiaEm(mudancas.Min(x => x.Data), fuso).DayNumber;

        private static LugarDaVersao Publicado(
            string lugar, (string? Versao, DateTimeOffset? Data, string? Commit) v, int? referencia, string quem, string semVersao)
        {
            if (v.Versao == null)
                return new(lugar, null, null, null, semVersao, NaoInformado, null, Manual);
            var (situacao, nivel, risco) = Comparar(v.Versao, referencia, quem);
            return new(lugar, v.Versao, v.Data, v.Commit, situacao, nivel, risco, Manual);
        }

        private static (string Situacao, string Nivel, string? Risco) Comparar(string versao, int? referencia, string quem)
        {
            if (LerVersao(versao) is not { } lida || referencia == null)
                return ("Não dá para comparar", NaoInformado, null);
            var atras = referencia.Value - lida.Numero;
            if (atras > 0)
                return ($"{atras} {Plural(atras, "versão atrás", "versões atrás")}", Atencao,
                    $"{quem} não tem o que entrou na versão {referencia}.");
            return lida.Incerta ? ("Falta confirmar", NaoInformado, null) : ("Em dia", Ok, null);
        }

        private static LugarDaVersao Web((string? Versao, DateTimeOffset? Data, string? Commit) web, int? referencia)
        {
            if (web.Versao == null)
                return new("web", null, null, null, "Não se sabe a versão", NaoInformado, null, Manual);
            if (LerVersao(web.Versao) is { } lida && referencia != null && lida.Numero > referencia)
                return new("web", web.Versao, web.Data, web.Commit, "Na frente do Android", Atencao,
                    "Quem usa o app no Android não tem o que já está na web.", Manual);
            return Publicado("web", web, referencia, "Quem usa pelo navegador (iPhone)", "Não se sabe a versão");
        }

        // ------------------------------------------------------------------ fase e caminho até a loja

        private static readonly (string Titulo, string Detalhe)[] PassosDoDono =
        {
            ("Criar o Grupo do Google", "E ligar em Teste fechado > Testadores."),
            ("Chamar as 12 pessoas do interno", "Sair do interno, entrar no fechado e instalar."),
            ("Completar 15 a 20 pessoas", "Com Android, abrindo o app com frequência."),
            ("Anotar o dia em que a 12ª entrou", "O pedido só vale 14 dias seguidos depois."),
            ("Guardar os comentários dos testadores", "O Google pergunta sobre o teste no pedido."),
        };

        public static int QuantidadeDePassosDoDono => PassosDoDono.Length;

        private static LojaApp Loja(AppMotoboyLeituras l, Anotacoes m, DateOnly hoje, TimeZoneInfo fuso)
        {
            var testadores = m.Inteiro("testadores");
            var decimoSegundo = m.Dia("dataDoDecimoSegundo");
            int? dias = null;
            DateTimeOffset? pedido = null;
            // Com menos de 12 (ou sem saber quantos são) os dias seguidos não contam.
            if (testadores >= MinimoDeTestadores)
            {
                if (decimoSegundo is { } dia)
                {
                    dias = Math.Max(0, hoje.DayNumber - dia.DayNumber);
                    pedido = MeioDia(dia.AddDays(DiasDeTeste), fuso);
                }
                else
                {
                    dias = m.Inteiro("diasSeguidos");
                }
            }

            return new LojaApp(testadores, new MetaDeTestadores(MinimoDeTestadores, new[] { 15, 20 }), dias,
                decimoSegundo is { } d ? MeioDia(d, fuso) : null, pedido,
                PassosDoDono.Select((p, i) => new PassoComTexto(p.Titulo, p.Detalhe, m.Sim($"passo:{i}") == true)).ToList(),
                Fila: null, ProducaoLiberada: m.Sim("producaoLiberada") == true);
        }

        private static FaseApp? Fase(
            AppMotoboyLeituras l, Anotacoes m, LojaApp loja, List<LugarDaVersao> lugares, DateOnly hoje, TimeZoneInfo fuso)
        {
            if (m.Inteiro("fase") is not (>= 1 and <= 5) || l.Manual.Dados == null) return null;
            var atual = m.Inteiro("fase")!.Value;
            var interno = lugares.First(x => x.Lugar == "interno").Versao;

            var passo = atual switch
            {
                1 => "Gerar uma versão e mandar ao teste interno.",
                2 => "Levar as pessoas do teste interno para o teste fechado.",
                3 => ProximoPassoDoTesteFechado(loja, hoje, fuso),
                4 => "Esperar a resposta do Google (até 7 dias).",
                _ => "Publicar as próximas versões na Play Store.",
            };

            return new FaseApp(atual, passo, new Dictionary<int, string>
            {
                [1] = l.Codigo == null ? "O código muda aqui"
                    : $"{l.Codigo.Mudancas.Count} {Plural(l.Codigo.Mudancas.Count, "mudança esperando", "mudanças esperando")}",
                [2] = interno == null ? "Versão não informada" : $"Versão {interno} no ar · não conta para a loja",
                [3] = loja.Testadores == null ? "Pessoas não informadas" : $"{loja.Testadores} de {MinimoDeTestadores} pessoas",
                [4] = "Você pede; o Google leva até 7 dias",
                [5] = loja.ProducaoLiberada ? "Liberada" : "Qualquer um baixa; só trabalha quem a loja aprova",
            });
        }

        private static string ProximoPassoDoTesteFechado(LojaApp loja, DateOnly hoje, TimeZoneInfo fuso)
        {
            if (loja.Testadores is not { } t) return "Anotar quantas pessoas estão no teste fechado.";
            if (t < MinimoDeTestadores)
                return $"Chegar a {MinimoDeTestadores} pessoas no teste fechado. {Plural(MinimoDeTestadores - t, "Falta", "Faltam")} {MinimoDeTestadores - t}.";
            if (loja.PedidoPossivelEm is { } quando)
                return DiaEm(quando, fuso) > hoje
                    ? $"Manter {MinimoDeTestadores} ou mais pessoas até {DiaCurto(quando, fuso)}."
                    : "Pedir a produção no Play Console.";
            return "Anotar o dia em que a 12ª pessoa entrou.";
        }

        // ------------------------------------------------------------------ próxima versão

        private static Bloco<ProximaVersaoApp> ProximaVersao(AppMotoboyLeituras l, Anotacoes m)
        {
            var dados = new ProximaVersaoApp(
                l.Codigo?.Mudancas ?? Array.Empty<MudancaNoCodigo>(),
                ArquivosNaoSalvos: null,
                new[]
                {
                    new PassoComTexto("Fazer o app dizer a própria versão", "Etapa 1. Sem ela, a próxima sai sem mostrar quem atualizou.",
                        l.MotoboysPorVersao != null),
                    new PassoComTexto("Mandar para o teste fechado",
                        m.Texto("envioDestino") == "alpha" ? "O envio já aponta para o teste fechado." : "Conferir o destino do envio antes de mandar.",
                        m.Texto("envioDestino") == "alpha"),
                },
                m.Texto("textoNovidades") ?? "");
            var anotacao = m.Obter("textoNovidades");
            if (l.Manual.Falhou)
                return new(Erro, "Não deu para ler as anotações.", l.Manual.LidoEm, Manual, anotacao?.Quem, l.Manual.Dados == null ? null : dados);
            return l.Codigo == null
                ? new(NaoInformado, "A lista de mudanças ainda não vem sozinha (falta ligar o GitHub).", anotacao?.Em, "github", anotacao?.Quem, dados)
                : new(Ok, null, l.Agora, "github", anotacao?.Quem, dados);
        }

        // ------------------------------------------------------------------ motoboys e saúde

        internal static string? SituacaoDoMotoboy(LinhaDeMotoboy r, DateTimeOffset agora, int presencaSegundos)
        {
            if (r.TurnoAberto)
            {
                if (r.Pausado) return "pausado";
                if (r.UltimoContato == null || r.UltimoContato < agora.AddSeconds(-presencaSegundos)) return "semSinal";
                return r.EmRota ? "emEntrega" : "online";
            }
            if (r.UltimoTurnoEm == null) return "nuncaAbriuTurno";
            // Fora do turno, mas usou há pouco: não entra na lista.
            return r.UltimoTurnoEm < agora.AddDays(-DiasParaParouDeUsar) ? "parouDeUsar" : null;
        }

        private static readonly string[] OrdemDasSituacoes =
            { "emEntrega", "online", "semSinal", "pausado", "nuncaAbriuTurno", "parouDeUsar" };

        private static string? Onde(string? aparelho) =>
            string.IsNullOrWhiteSpace(aparelho) ? null : aparelho == "web" ? "web" : "celular";

        private static MotoboysApp Motoboys(AppMotoboyLeituras l)
        {
            var lista = l.Motoboys.Dados!
                .Select(r => (r, situacao: SituacaoDoMotoboy(r, l.Agora, l.PresencaSegundos)))
                .Where(x => x.situacao != null)
                .Select(x => new MotoboyDoApp(
                    x.r.Id.ToString(CultureInfo.InvariantCulture), x.r.Nome,
                    x.r.Avatar?.StartsWith("http", StringComparison.OrdinalIgnoreCase) == true ? x.r.Avatar : null,
                    x.r.Loja, x.situacao!, x.r.UltimoContato ?? x.r.UltimoTurnoEm, Onde(x.r.TipoDeAparelho),
                    Versao: null, Aparelho: null))
                .OrderBy(x => Array.IndexOf(OrdemDasSituacoes, x.Situacao)).ThenBy(x => x.Nome, StringComparer.OrdinalIgnoreCase)
                .ToList();
            int Contar(string s) => lista.Count(x => x.Situacao == s);
            return new MotoboysApp(
                new ContagensDeMotoboys(Contar("online"), Contar("emEntrega"), Contar("semSinal"),
                    Contar("nuncaAbriuTurno") + Contar("parouDeUsar")),
                lista);
        }

        private static SaudeApp Saude(AppMotoboyLeituras l)
        {
            var n = l.Saude.Dados!;
            // A idade do GPS é medida na hora da leitura, não de agora: a leitura pode ter até 10 minutos.
            var referencia = l.Saude.LidoEm ?? l.Agora;
            var atrasados = n.TurnosAbertos
                .Where(t => t.UltimaPosicao == null || t.UltimaPosicao < referencia.AddSeconds(-l.PosicaoRecenteSegundos))
                .ToList();
            return new SaudeApp(
                7, new AmostraApp(n.Motoboys, n.Turnos), n.Motoboys < AmostraMinima,
                new TurnosCaidos(n.CaidosComPedido, n.UltimosCaidos.Select(c => new TurnoCaido(
                    c.Data, c.Motoboy, c.Loja,
                    $"{DisconnectIncidentRules.ReasonText(c.Motivo)} {c.Pedidos} {Plural(c.Pedidos, "pedido", "pedidos")}.",
                    c.Plataforma == null ? null : Onde(c.Plataforma))).ToList()),
                new NotificacoesApp(n.Enviadas, n.Falharam),
                new GpsAtrasado(atrasados.Count, atrasados.Count(t => t.TipoDeAparelho == "web")),
                Travamentos: null, FalhasPorVersao: null, Avaliacoes: null);
        }

        // ------------------------------------------------------------------ travas

        private static List<TravaApp> Travas(
            AppMotoboyLeituras l, Anotacoes m, List<LugarDaVersao> lugares, DateOnly hoje, TimeZoneInfo fuso)
        {
            var travas = new List<TravaApp>();
            var android = lugares.Where(x => x.Lugar is "interno" or "fechado" or "producao")
                .Select(x => LerVersao(x.Versao)?.Numero).Max();

            var destino = m.Texto("envioDestino");
            travas.Add(new("destinoEnvio", "Destino do envio de versões",
                destino switch { "alpha" => Ok, "internal" => TravaNivel, null => NaoInformado, _ => Atencao },
                "Teste fechado, publicado",
                destino switch
                {
                    "alpha" => "Teste fechado", "internal" => "Teste interno, como rascunho", "production" => "Produção",
                    _ => "Não informado",
                },
                "Trocar o destino no arquivo de configuração do Expo (eas.json) para o teste fechado (\"alpha\").", null));

            var mudancas = l.Codigo?.Mudancas;
            var parado = mudancas is { Count: > 0 } ? DiasParado(mudancas, hoje, fuso) : 0;
            travas.Add(new("mudancasParadas", "Mudanças que nenhum celular tem",
                mudancas == null ? NaoInformado : mudancas.Count == 0 ? Ok : parado > DiasDeCodigoParado ? TravaNivel : Atencao,
                "Nenhuma parada",
                mudancas == null ? "Não informado: falta ligar o GitHub"
                    : mudancas.Count == 0 ? "Nenhuma parada"
                    : $"{mudancas.Count} {Plural(mudancas.Count, "mudança", "mudanças")}, a mais antiga há {parado} {Plural(parado, "dia", "dias")}",
                "Gerar uma versão nova e mandar ao teste fechado.", new("Ver no Expo", LinkExpo)));

            var interno = lugares.First(x => x.Lugar == "interno");
            var fechado = lugares.First(x => x.Lugar == "fechado");
            var vi = LerVersao(interno.Versao);
            var vf = LerVersao(fechado.Versao);
            travas.Add(new("fechadoAtras", "Teste fechado atrás do interno",
                vi == null || vf == null ? NaoInformado
                    : vf.Value.Numero < vi.Value.Numero ? Atencao
                    : vf.Value.Incerta || vi.Value.Incerta ? NaoInformado : Ok,
                "Mesma versão nos dois",
                vi == null || vf == null ? "Não informado" : $"Fechado na {fechado.Versao}, interno na {interno.Versao}",
                "Mandar a próxima versão ao teste fechado.", new("Abrir no Play Console", LinkTesteFechado)));

            var web = lugares.First(x => x.Lugar == "web");
            var vw = LerVersao(web.Versao);
            travas.Add(new("webAtras", "Web e Android iguais",
                vw == null || android == null ? NaoInformado : vw.Value.Numero == android ? (vw.Value.Incerta ? NaoInformado : Ok) : Atencao,
                "Web na mesma versão do Android",
                vw == null || android == null ? "Não informado: não se sabe a versão da web" : $"Web na {web.Versao}, Android na {android}",
                "Publicar a web junto com a versão do Android.", new("Abrir a web", LinkWeb)));

            var pendencias = m.Pendencias();
            var abertas = pendencias?.Where(p => !p.Resolvida).Select(p => p.Titulo).ToList();
            travas.Add(new("playConsole", "Pendências no Play Console",
                abertas == null ? NaoInformado : abertas.Count == 0 ? Ok : Atencao,
                "Nenhuma",
                abertas == null ? "Não informado: declaração de dados, política, localização em segundo plano"
                    : abertas.Count == 0 ? $"Nenhuma, anotado em {DiaCurto(m.Obter("pendencias")!.Em, fuso)}"
                    : string.Join("; ", abertas),
                "Abrir o painel do app e anotar o que aparecer.", new("Abrir no Play Console", LinkPainelPlay)));

            // Se esta resposta saiu, o servidor está no ar.
            var commit = l.Servidor.Commit is { Length: >= 7 } c ? $" (publicação {c[..7]})" : "";
            travas.Add(new("servidor", "Servidor no ar", Ok, "Respondendo",
                $"No ar desde {DataEHora(l.Servidor.NoArDesde, fuso)}{commit}", "Abrir o servidor no Render.",
                new("Abrir servidor", LinkServidor)));

            travas.Add(new("chaveMaps", "Chave do Google Maps restrita ao Android", NaoInformado, "Sim", "Não informado",
                "Conferir no Google Cloud (só sim ou não, nunca o valor).", null));

            var minima = LerVersao(m.Texto("versaoMinima"))?.Numero;
            var abaixo = minima == null || l.MotoboysPorVersao == null ? (int?)null
                : l.MotoboysPorVersao.Where(v => LerVersao(v.Versao)?.Numero < minima).Sum(v => v.Quantidade);
            travas.Add(new("versaoMinima", "Motoboys abaixo da versão mínima",
                abaixo == null ? NaoInformado : abaixo == 0 ? Ok : TravaNivel,
                "Nenhum",
                minima == null ? "Não informado: versão mínima não definida"
                    : abaixo == null ? "Não informado: o app ainda não conta a versão"
                    : abaixo == 0 ? "Nenhum" : $"{abaixo} {Plural(abaixo.Value, "motoboy", "motoboys")} abaixo da {minima}",
                "Pedir que atualizem o app. Nunca travar quem está com pedido na mão.", null));

            return travas;
        }

        // ------------------------------------------------------------------ resumo

        private static ResumoApp Resumo(
            AppMotoboyLeituras l, Anotacoes m, DateOnly hoje, TimeZoneInfo fuso, List<LugarDaVersao> lugares,
            LojaApp? loja, MotoboysApp? motoboys, SaudeApp? saude, List<TravaApp> travas)
        {
            var itens = new List<ItemPrecisa>();
            TravaApp T(string id) => travas.First(x => x.Id == id);
            bool Acende(string id) => T(id).Nivel is Atencao or TravaNivel;

            var semLeitura = new List<string>();
            void Falha(bool falhou, string id, string nome, string aba)
            {
                if (!falhou) return;
                semLeitura.Add(nome);
                itens.Add(new(id, $"Não deu para ler {nome}", "Atualize em alguns minutos.", Atencao, aba, null));
            }
            Falha(l.Manual.Falhou, "semAnotacoes", "as anotações", "geral");
            Falha(l.Motoboys.Falhou, "semMotoboys", "os motoboys", "motoboys");
            Falha(l.Saude.Falhou, "semSaude", "a saúde", "saude");
            Falha(l.Historico.Falhou, "semHistorico", "o histórico", "versoes");

            if (Acende("versaoMinima"))
                itens.Add(new("versaoMinima", "Motoboys abaixo da versão mínima", T("versaoMinima").Encontrado, TravaNivel, "motoboys", null));
            if (Acende("destinoEnvio"))
                itens.Add(new("destinoEnvio", "Mandar versões ao teste fechado", $"Hoje o envio vai para: {T("destinoEnvio").Encontrado.ToLowerInvariant()}.",
                    T("destinoEnvio").Nivel, "travas", null));
            if (Acende("mudancasParadas"))
                itens.Add(new("mudancasParadas", "Gerar a próxima versão", T("mudancasParadas").Encontrado + ".",
                    T("mudancasParadas").Nivel, "versoes", "proxima"));

            if (loja?.Testadores is { } t && t < MinimoDeTestadores && m.Inteiro("fase") is <= 3 or null)
                itens.Add(new("testadores", $"Teste fechado: {t} de {MinimoDeTestadores} pessoas",
                    $"Sem {MinimoDeTestadores}, os {DiasDeTeste} dias não começam.", Atencao, "loja", null));
            else if (loja is { ProducaoLiberada: false, PedidoPossivelEm: { } quando } && DiaEm(quando, fuso) <= hoje && m.Inteiro("fase") is <= 3 or null)
                itens.Add(new("pedirProducao", "Pedir a produção ao Google", "Os 14 dias com 12 ou mais já passaram.", Atencao, "loja", null));

            if (saude is { TurnosCaidosComPedido.Quantidade: > 0 })
                itens.Add(new("turnosCaidos",
                    $"{saude.TurnosCaidosComPedido.Quantidade} {Plural(saude.TurnosCaidosComPedido.Quantidade, "turno caiu", "turnos caíram")} com pedido na mão",
                    "Nos últimos 7 dias.", Atencao, "saude", "app"));
            var enviadasEFalhas = saude == null ? 0 : saude.Notificacoes.Enviadas + saude.Notificacoes.Falharam;
            var notificacaoRuim = saude != null && enviadasEFalhas > 0 && saude.Notificacoes.Falharam * 20 > enviadasEFalhas;
            if (notificacaoRuim)
                itens.Add(new("notificacoes", "Notificações falhando",
                    $"{saude!.Notificacoes.Falharam} de {enviadasEFalhas} nos últimos 7 dias.", Atencao, "saude", "app"));

            if (Acende("fechadoAtras"))
                itens.Add(new("fechadoAtras", "Teste fechado atrás do interno", T("fechadoAtras").Encontrado + ".", Atencao, "versoes", "lugares"));
            if (Acende("webAtras"))
                itens.Add(new("webAtras", "Web diferente do Android", T("webAtras").Encontrado + ".", Atencao, "versoes", "lugares"));
            if (Acende("playConsole"))
                itens.Add(new("playConsole", "Pendências no Play Console", T("playConsole").Encontrado, Atencao, "travas", null));

            // OrderBy é estável: dentro do mesmo nível vale a ordem acima.
            var precisa = itens.OrderBy(x => x.Nivel == TravaNivel ? 0 : 1).ToList();

            // "Parado" é só quando os motoboys podem estar sem trabalhar; o resto é "atenção".
            var parados = travas.Any(x => x.Id is "versaoMinima" or "servidor" && x.Nivel == TravaNivel);
            var estado = parados ? "parado" : precisa.Count > 0 ? "atencao" : "normal";
            var naoConferidas = travas.Count(x => x.Nivel == NaoInformado);
            var motivo = estado switch
            {
                "parado" => T("versaoMinima").Encontrado + ".",
                "atencao" when semLeitura.Count > 0 => $"Não deu para ler {string.Join(", ", semLeitura)}.",
                "atencao" => precisa.Count == 1 ? $"{precisa[0].Titulo}."
                    : $"{precisa[0].Titulo}, e mais {precisa.Count - 1} {Plural(precisa.Count - 1, "pendência", "pendências")}.",
                _ => naoConferidas == 0 ? "Nada pendente."
                    : $"Nada travado no que dá para conferir; {naoConferidas} {Plural(naoConferidas, "item não informado", "itens não informados")}.",
            };

            var contagens = new Dictionary<string, Contagem>();
            if (l.Codigo is { Mudancas.Count: > 0 })
                contagens["versoes"] = new($"{l.Codigo.Mudancas.Count}", lugares.First(x => x.Lugar == "codigo").Nivel);
            if (loja?.Testadores is { } testadores)
                contagens["loja"] = new($"{testadores}/{MinimoDeTestadores}", testadores >= MinimoDeTestadores ? Ok : Atencao);
            if (motoboys != null && !l.Motoboys.Falhou)
                contagens["motoboys"] = new($"{motoboys.Contagens.Online + motoboys.Contagens.EmEntrega}", Ok);
            var problemasDeSaude = saude == null ? 0
                : new[] { saude.TurnosCaidosComPedido.Quantidade > 0, notificacaoRuim, saude.GpsAtrasado.Quantidade > 0 }.Count(x => x);
            if (problemasDeSaude > 0)
                contagens["saude"] = new($"{problemasDeSaude}", Atencao);
            var acesas = travas.Where(x => x.Nivel is Atencao or TravaNivel).ToList();
            if (acesas.Count > 0)
                contagens["travas"] = new($"{acesas.Count}", acesas.Any(x => x.Nivel == TravaNivel) ? TravaNivel : Atencao);

            return new ResumoApp(estado, motivo, precisa.Take(MaximoEmPrecisaDeVoce).ToList(), contagens);
        }

        // ------------------------------------------------------------------ links, serviços e avisos

        private const string PlayConsole = "https://play.google.com/console/u/0/developers/6616696742123221863/app/4974624673660573043";
        private const string LinkPainelPlay = PlayConsole + "/app-dashboard";
        private const string LinkTesteFechado = PlayConsole + "/tracks/4700481584148113435?tab=testers";
        private const string LinkTesteInterno = PlayConsole + "/tracks/internal-testing?tab=testers";
        private const string LinkExpo = "https://expo.dev/accounts/farleyedu/projects/zippygo-motoboy/builds";
        private const string LinkWeb = "https://zippygo-motoboy.vercel.app";
        private const string LinkServidor = "https://zippy-api.onrender.com";

        /// <summary>Os endereços num lugar só. Sem endereço informado pelo dono: url nula. Não invente.</summary>
        internal static IReadOnlyList<LinkDoApp> Links(bool producaoLiberada)
        {
            static LinkDoApp L(string id, string titulo, string? url, string? obs = null, bool? disponivel = null) =>
                new(id, titulo, url, disponivel ?? url != null, obs);
            return new[]
            {
                L("motoboy", "Link do motoboy", null, "Ainda não criado (Etapa 3 do plano)."),
                L("web", "Versão web", LinkWeb, "iPhone e quem ainda não foi liberado no Android."),
                L("android", "Instalar no Android", "https://play.google.com/apps/testing/com.zippy.zippyboy",
                    "Só funciona para o Gmail que já está no grupo de testadores."),
                L("playStore", "Play Store", "https://play.google.com/store/apps/details?id=com.zippy.zippyboy",
                    producaoLiberada ? null : "Disponível depois da produção.", producaoLiberada),
                L("apk", "Versão rápida (APK)", null, "Endereço da última versão de teste não informado."),
                L("playPainel", "Play Console: painel do app", LinkPainelPlay),
                L("playFechado", "Play Console: teste fechado", LinkTesteFechado),
                L("playInterno", "Play Console: teste interno", LinkTesteInterno),
                L("expoVersoes", "Expo: versões geradas", LinkExpo),
                L("vercelApp", "Painel da Vercel do app", null, "Falta saber em qual conta está."),
                L("servidor", "Servidor", LinkServidor),
                L("painel", "Painel ZippyGo", "https://zippy-admin-one.vercel.app"),
                L("github", "Repositórios no GitHub", null, "Endereços não informados."),
            };
        }

        private static IReadOnlyList<ServicoApp> Servicos(AppMotoboyLeituras l)
        {
            var s = l.Servidor;
            var fuso = HorarioRegras.ResolverFuso(null);
            var commit = s.Commit is { Length: >= 7 } c ? $" · publicação {c[..7]}" : "";
            static AcessoDoServico A(string nome, bool existe) => new(nome, existe);
            ServicoApp AindaNao(string id, string nome, string detalhe, params AcessoDoServico[] acesso) =>
                new(id, nome, detalhe, NaoInformado, "Ainda não é lido", acesso, null, null);
            return new[]
            {
                new ServicoApp("servidor", "Servidor", $"No ar desde {DataEHora(s.NoArDesde, fuso)}{commit}", Ok, "No ar",
                    Array.Empty<AcessoDoServico>(), null, l.Agora),
                new ServicoApp("maps", "Google Maps", "Endereços e rotas, pelo servidor", s.ChaveMaps ? Ok : Atencao,
                    s.ChaveMaps ? "Chave configurada" : "Sem chave", new[] { A("Google__MapsApiKey", s.ChaveMaps) }, null, l.Agora),
                new ServicoApp("notificacoes", "Notificações", "Avisos no celular e no navegador",
                    s.ChavesDeNotificacao ? Ok : Atencao, s.ChavesDeNotificacao ? "Configuradas" : "Sem chave da web",
                    new[] { A("Delivery__WebPush__PublicKey e PrivateKey", s.ChavesDeNotificacao) }, null, l.Agora),
                AindaNao("expo", "Expo e GitHub", "Versões geradas e mudanças no código",
                    A(AppMotoboyChaves.Expo, s.TokenExpo), A(AppMotoboyChaves.Github, s.TokenGithub)),
                AindaNao("google", "Google Play", "Versão em cada lugar do Google", A(AppMotoboyChaves.Google, s.ContaGoogle)),
                AindaNao("vercel", "Vercel", "De qual versão é a web", A(AppMotoboyChaves.Vercel, s.TokenVercel)),
            };
        }

        /// <summary>Os mesmos do protótipo. O envio de verdade é a Parte D.</summary>
        internal static readonly (string Id, string Titulo, string Quando, bool Ligado)[] RegrasDeAviso =
        {
            ("turnoCaiuComPedido", "Turno caiu com pedido na mão", "na hora", true),
            ("falhaNumaVersao", "Falha nova numa versão", "a partir da 3ª no mesmo dia", true),
            ("chaveVencendo", "Chave ou limite perto de vencer", "15 dias antes", true),
            ("mudancasParadas", "Mudanças paradas no código", "há mais de 30 dias", false),
            ("testadorSaiu", "Testador saiu do teste fechado", "a contagem dele recomeça", true),
            ("googlePediu", "Google pediu alguma coisa", "pendência nova no Play Console (anotada à mão)", false),
        };

        internal static readonly string[] Canais = { "painel", "painelWhatsapp", "painelEmail" };

        private static AvisosApp Avisos(Anotacoes m) => new(
            RegrasDeAviso.Select(r => new RegraDeAviso(r.Id, r.Titulo, r.Quando, m.Sim($"aviso:{r.Id}") ?? r.Ligado)).ToList(),
            m.Texto("avisoCanal") ?? "painel",
            WhatsappDisponivel: false,
            MotivoWhatsapp: "O envio de avisos ainda não foi ligado. Por enquanto nada é enviado.",
            Ultimos: Array.Empty<AvisoEnviado>());

        // ------------------------------------------------------------------ apoio

        private static DateOnly DiaEm(DateTimeOffset instante, TimeZoneInfo fuso) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, fuso).DateTime);

        /// <summary>Um dia sem hora sai ao meio-dia da loja, para nenhuma tela mostrar o dia anterior.</summary>
        internal static DateTimeOffset MeioDia(DateOnly dia, TimeZoneInfo fuso)
        {
            var local = dia.ToDateTime(new TimeOnly(12, 0));
            return new DateTimeOffset(local, fuso.GetUtcOffset(local));
        }

        private static string DiaCurto(DateTimeOffset instante, TimeZoneInfo fuso) =>
            TimeZoneInfo.ConvertTime(instante, fuso).ToString("dd/MM", CultureInfo.InvariantCulture);

        private static string DataEHora(DateTimeOffset instante, TimeZoneInfo fuso) =>
            TimeZoneInfo.ConvertTime(instante, fuso).ToString("dd/MM 'às' HH:mm", CultureInfo.InvariantCulture);

        private static string Plural(int n, string um, string varios) => n == 1 ? um : varios;

        /// <summary>Leitura dos campos anotados. Valor nulo ou de outro tipo conta como não informado.</summary>
        private sealed class Anotacoes(IReadOnlyDictionary<string, Anotacao>? dados)
        {
            public Anotacao? Obter(string chave) => dados != null && dados.TryGetValue(chave, out var a) ? a : null;

            private JsonElement? Valor(string chave, JsonValueKind tipo) =>
                Obter(chave)?.Valor is { } v && v.ValueKind == tipo ? v : null;

            public int? Inteiro(string chave) => Valor(chave, JsonValueKind.Number) is { } v && v.TryGetInt32(out var n) ? n : null;
            public string? Texto(string chave) => Valor(chave, JsonValueKind.String)?.GetString();
            public bool? Sim(string chave) => Obter(chave)?.Valor.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            };

            public DateOnly? Dia(string chave) =>
                DateOnly.TryParseExact(Texto(chave), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

            public (string? Versao, DateTimeOffset? Data, string? Commit) Versao(string lugar)
            {
                if (Valor($"versao:{lugar}", JsonValueKind.Object) is not { } v) return (null, null, null);
                string? Campo(string nome) => v.TryGetProperty(nome, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
                DateTimeOffset? data = DateOnly.TryParseExact(Campo("data"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? MeioDia(d, HorarioRegras.ResolverFuso(null)) : null;
                return (Campo("versao"), data, Campo("commit"));
            }

            public IReadOnlyList<(string Titulo, bool Resolvida)>? Pendencias() =>
                Valor("pendencias", JsonValueKind.Array) is { } v
                    ? v.EnumerateArray().Select(p => (p.GetProperty("titulo").GetString() ?? "", p.GetProperty("resolvida").GetBoolean())).ToList()
                    : null;

            public Anotacao? UltimaDe(Func<string, bool> filtro) =>
                dados?.Where(x => filtro(x.Key)).Select(x => x.Value).MaxBy(x => x.Em);
        }
    }

    /// <summary>Variáveis secretas (só leitura) que as Partes B e C vão usar. Aqui só os nomes.</summary>
    public static class AppMotoboyChaves
    {
        public const string Expo = "AppMotoboy__ExpoToken";
        public const string Github = "AppMotoboy__GithubToken";
        public const string Vercel = "AppMotoboy__VercelToken";
        public const string Google = "AppMotoboy__GooglePlayContaJson";
    }
}
