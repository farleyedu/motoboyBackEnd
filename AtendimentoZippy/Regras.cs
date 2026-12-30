using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace APIBack.AtendimentoZippy
{
    public static class EstadoZippy { public const string Robo = "robo", Humano = "humano", Encerrada = "encerrada"; }

    public static class MeioZippy { public const string Whatsapp = "whatsapp", Instagram = "instagram"; }

    public static class EtapaZippy
    {
        public const string Novo = "novo", Conversa = "conversa", ConviteDemo = "convite_demo", ConvitePessoa = "convite_pessoa",
            Negocio = "negocio", Bairro = "bairro",
            // Fim = o robo passou para a equipe e ninguem respondeu ainda; Assumida = uma pessoa ja respondeu.
            Fim = "fim", Assumida = "assumida";
    }

    /// <summary>De onde veio quem usou o #ZIP. O comeco da mensagem pronta diz; sem nenhum deles, e o link do Instagram.</summary>
    public static class OrigemZippy
    {
        public const string Instagram = "Link do Instagram (#ZIP)", Pagina = "Página Zippy Delivery", Checkout = "Checkout Zippy Delivery", Assinou = "Assinou no checkout";
    }

    public static class Intencao
    {
        public const string Preco = "preco", ComoFunciona = "como_funciona", Whatsapp = "whatsapp", Motoboy = "motoboy", QueroVer = "quero_ver",
            Robo = "robo", FalarPessoa = "falar_pessoa", Conversa = "conversa", Fora = "fora";
        public static readonly string[] Todas = { Preco, ComoFunciona, Whatsapp, Motoboy, QueroVer, Robo, FalarPessoa, Conversa, Fora };
    }

    public sealed class ConfigZippy
    {
        public bool Ligado { get; set; }
        /// <summary>Direct e comentarios: liga separado do WhatsApp.</summary>
        public bool InstagramLigado { get; set; }
        public Guid? CanalId { get; set; }
        public int? ResponsavelUsuarioId { get; set; }
        public bool OfertaLigada { get; set; } = true;
        /// <summary>Quantas vagas a oferta tem. O robo NAO conta vagas vendidas: quem desliga a oferta e a Gestao.</summary>
        public int Vagas { get; set; } = 50;
        /// <summary>So o que a Gestao mudou; o resto vem de <see cref="TextosZippy.Padrao"/>.</summary>
        public Dictionary<string, string> Textos { get; set; } = new();

        public bool OfertaNoAr => OfertaLigada && Vagas > 0;
        public string Texto(string chave) =>
            (Textos.TryGetValue(chave, out var t) && !string.IsNullOrWhiteSpace(t) ? t : TextosZippy.Padrao[chave])
                .Replace("{vagas}", Vagas.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Tabela aprovada (docs/atendimento-instagram/DECISOES.md, zippy-admin). O robo so manda o que esta aqui.</summary>
    public static class TextosZippy
    {
        public const string Saudacao = "saudacao", Preco = "preco", ComoFunciona = "como_funciona", Whatsapp = "whatsapp", Motoboy = "motoboy",
            QueroVer = "quero_ver", Bairro = "bairro", Demonstracao = "demonstracao", Robo = "robo", Chamar = "chamar", Fora = "fora",
            Sair = "sair", Arquivo = "arquivo",
            ComentarioPublico = "comentario_publico", ComentarioDirect = "comentario_direct", Continuar = "continuar",
            QueroTestar = "quero_testar", Assinou = "assinou";

        public static readonly IReadOnlyDictionary<string, string> Padrao = new Dictionary<string, string>
        {
            [Saudacao] = "Oi, {nome}! Tudo bem? Aqui é o Farley, da Zippy 🙂\n\nDeixei essa primeira resposta pronta pra você não ficar esperando.\n\n" +
                "A Zippy é um sistema pra quem tem delivery: junta os pedidos, o caixa, os motoboys e o WhatsApp num lugar só.\n\n" +
                "Me conta, como posso te ajudar? Fico à disposição pra qualquer dúvida.",
            [Preco] = "Pros {vagas} primeiros, tá de R$ 399 por R$ 94,99 por mês, por até 6 meses, já com 3 motoboys. Quer que eu te mostre funcionando?",
            [ComoFunciona] = "O cliente pede pelo link do seu cardápio, o pedido cai no painel, você passa pro motoboy e acompanha até a entrega. O caixa mostra o que já entrou e o que falta receber.",
            [Whatsapp] = "Seu cliente chama e já recebe um menu na hora, com o link do cardápio. Se quiser falar com alguém, a conversa passa pra sua equipe.",
            [Motoboy] = "Usa, sim. Ele vê a entrega no celular e você sabe quem está com cada pedido.",
            [QueroVer] = "Boa! Qual o nome do seu negócio?",
            [Bairro] = "E em que bairro ele fica?",
            [Demonstracao] = "Já combino a demonstração com você por aqui.",
            [Robo] = "Essa parte é automática, sim 😄 Mas eu acompanho as conversas. Quer que eu te chame pessoalmente?",
            [Chamar] = "Combinado! Já anotei aqui e te falo por essa conversa.",
            [Fora] = "Essa eu prefiro confirmar antes de te responder. Já anotei aqui e te falo por essa conversa.",
            [Sair] = "Tudo bem, encerrei por aqui. Para voltar, use o link do Instagram.",
            [Arquivo] = "Ainda não consigo abrir áudio ou arquivo. Pode escrever? Se preferir, chamo a equipe.",
            [ComentarioPublico] = "Te chamei no Direct! 🧡",
            [ComentarioDirect] = "Oi! Aqui é o Farley, da Zippy 🙂 Vi que você comentou ZIP no nosso post.\n\nA Zippy é um sistema pra quem tem delivery. Quer que eu te mostre funcionando?",
            [Continuar] = "Se preferir continuar no WhatsApp, é só tocar no link e enviar a mensagem do jeito que está, sem apagar o #ZIP:\n{link}",
            [QueroTestar] = "Oi, {nome}! Aqui é o Farley, da Zippy 🙂 Já vi que você quer começar os 15 dias grátis.\n\nPra eu preparar tudo: qual o nome do seu negócio?",
            [Assinou] = "Oi, {nome}! Aqui é o Farley, da Zippy 🧡 Obrigado por assinar!\n\nJá estou preparando o seu acesso e te mando por essa conversa.",
        };

        public static string ComNome(string texto, string? nomePerfil)
        {
            var nome = RegrasZippy.PrimeiroNome(nomePerfil);
            return nome == null ? texto.Replace(", {nome}", "").Replace(" {nome}", "").Replace("{nome}", "") : texto.Replace("{nome}", nome);
        }
    }

    /// <summary>O que o robo faz com uma mensagem: respostas em ordem, o novo estado e o aviso para a Gestao.</summary>
    public sealed record Passo(IReadOnlyList<string> Respostas, string Etapa, string Estado = EstadoZippy.Robo, string? Atencao = null,
        string? Negocio = null, string? Bairro = null, bool Encerrar = false);

    public static class RegrasZippy
    {
        public const string AvisoAssinou = "Diz que assinou: confira a assinatura e libere o acesso";
        public static readonly TimeSpan Parada = TimeSpan.FromDays(7);
        public const string FalhaIa = "Falha: a IA não respondeu";
        private static readonly Regex Marca = new(@"#zip(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool TemMarca(string? texto) => texto != null && Marca.IsMatch(texto);

        public static string SemMarca(string? texto) => Marca.Replace(texto ?? "", " ").Trim();

        /// <summary>Entra na Zippy: tem #ZIP no texto, ou a Meta mandou os dados do anuncio (message.referral).</summary>
        public static bool Entra(JsonElement mensagem) =>
            TemMarca(TextoDe(mensagem)) || (mensagem.ValueKind == JsonValueKind.Object && mensagem.TryGetProperty("referral", out var r) && r.ValueKind == JsonValueKind.Object);

        public static (string Origem, string? AnuncioId) Origem(JsonElement mensagem)
        {
            if (mensagem.ValueKind != JsonValueKind.Object || !mensagem.TryGetProperty("referral", out var r) || r.ValueKind != JsonValueKind.Object)
                return (OrigemDoTexto(TextoDe(mensagem)) ?? OrigemZippy.Instagram, null);
            var nome = Campo(r, "headline") ?? Campo(r, "body") ?? Campo(r, "source_id") ?? "sem nome";
            if (nome.Length > 80) nome = nome[..80];
            return ($"Anúncio: {nome}", Campo(r, "source_id"));
        }

        /// <summary>Origem pelo comeco das mensagens prontas da pagina e do checkout. So vale com #ZIP; nulo = nenhuma delas.</summary>
        public static string? OrigemDoTexto(string? texto)
        {
            if (!TemMarca(texto)) return null;
            var inicio = Regex.Replace(Simples(texto!), "^(oi|ola) ", "");
            if (inicio.StartsWith("vim da pagina", StringComparison.Ordinal)) return OrigemZippy.Pagina;
            if (inicio.StartsWith("vim do checkout", StringComparison.Ordinal)) return OrigemZippy.Checkout;
            return inicio.StartsWith("acabei de assinar", StringComparison.Ordinal) ? OrigemZippy.Assinou : null;
        }

        private static bool QuerTestar(string? texto) =>
            OrigemDoTexto(texto) is OrigemZippy.Pagina or OrigemZippy.Checkout && Simples(texto!).Contains("15 dias gratis", StringComparison.Ordinal);

        /// <summary>Texto que a pessoa escreveu ou tocou. Nulo = audio, foto, arquivo, localizacao...</summary>
        public static string? TextoDe(JsonElement mensagem)
        {
            if (mensagem.ValueKind != JsonValueKind.Object) return null;
            if (mensagem.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.Object) return Campo(t, "body");
            if (mensagem.TryGetProperty("button", out var b) && b.ValueKind == JsonValueKind.Object) return Campo(b, "text");
            if (mensagem.TryGetProperty("interactive", out var i) && i.ValueKind == JsonValueKind.Object)
                foreach (var tipo in new[] { "button_reply", "list_reply" })
                    if (i.TryGetProperty(tipo, out var resposta)) return Campo(resposta, "title");
            return null;
        }

        private static string? Campo(JsonElement e, string nome) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
                ? v.GetString() : null;

        public static string? PrimeiroNome(string? perfil)
        {
            var primeiro = (perfil ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (primeiro == null || primeiro.Length is < 2 or > 20 || !primeiro.All(char.IsLetter)) return null;
            return char.ToUpper(primeiro[0]) + primeiro[1..].ToLower();
        }

        private static string Simples(string texto)
        {
            var sb = new StringBuilder();
            foreach (var c in texto.ToLowerInvariant().Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        public static bool PediuSair(string? texto) => texto != null && Simples(texto) == "sair";
        /// <summary>So quando pergunta de QUEM responde; "o robo atende meus clientes?" e duvida do produto e vai para a IA.</summary>
        public static bool PerguntaSeERobo(string texto) => Regex.IsMatch(Simples(texto),
            @"\b(voce|vc|tu|isso|isso aqui|aqui) (e|eh) (um |uma )?(robo|bot)\b|\b(falando|falo|conversando) com (um |uma |o )?(robo|bot)\b|^(e |eh )?(um )?(robo|bot)$");
        public static bool Sim(string texto) => Regex.IsMatch(Simples(texto), @"^(sim|quero|pode|claro|bora|manda|isso|ok|beleza|blz|com certeza|por favor)\b( (sim|pode|quero|ser|por favor|claro))*$");
        public static bool Nao(string texto) => Regex.IsMatch(Simples(texto), @"^(nao|agora nao|depois|nao precisa|nao obrigad[oa])( obrigad[oa])?$");

        private static Passo Um(string texto, string etapa, string estado = EstadoZippy.Robo, string? atencao = null) => new(new[] { texto }, etapa, estado, atencao);
        private static Passo Nada(string etapa) => new(Array.Empty<string>(), etapa);

        private static Passo PassarAoFarley(ConfigZippy cfg, string texto, string motivo) =>
            Um(cfg.Texto(texto), EtapaZippy.Fim, EstadoZippy.Humano, motivo);

        /// <summary>
        /// Decide a resposta. Pura. A intencao vem da IA (nulo = a IA nao respondeu) e so ESCOLHE um texto da tabela: nada do que o
        /// cliente escreve vira resposta ou instrucao.
        /// </summary>
        public static Passo Decidir(ConfigZippy cfg, string etapa, string? nomePerfil, string? negocio, string? texto, Func<string?> classificar)
        {
            if (PediuSair(texto)) return new Passo(new[] { cfg.Texto(TextosZippy.Sair) }, EtapaZippy.Fim, EstadoZippy.Encerrada, Encerrar: true);
            // Quem ja assinou nao ouve oferta de novo. A mensagem nao prova o pagamento: uma pessoa confere antes de liberar.
            if (OrigemDoTexto(texto) == OrigemZippy.Assinou)
                return Um(TextosZippy.ComNome(cfg.Texto(TextosZippy.Assinou), nomePerfil), EtapaZippy.Fim, EstadoZippy.Humano, AvisoAssinou);
            if (QuerTestar(texto))
                return string.IsNullOrWhiteSpace(negocio)
                    ? Um(TextosZippy.ComNome(cfg.Texto(TextosZippy.QueroTestar), nomePerfil), EtapaZippy.Negocio, atencao: "Quer começar os 15 dias grátis")
                    : PedirNegocio(cfg, negocio);
            if (etapa == EtapaZippy.Novo) return Um(TextosZippy.ComNome(cfg.Texto(TextosZippy.Saudacao), nomePerfil), EtapaZippy.Conversa);
            if (texto == null) return Um(cfg.Texto(TextosZippy.Arquivo), etapa);

            var limpo = SemMarca(texto);
            if (limpo.Length == 0 || Simples(limpo).EndsWith("quero conhecer a zippygo", StringComparison.Ordinal)) return Nada(etapa);
            if (PerguntaSeERobo(limpo)) return Um(cfg.Texto(TextosZippy.Robo), EtapaZippy.ConvitePessoa, atencao: "Perguntou se é um robô");

            if (etapa == EtapaZippy.ConviteDemo && Sim(limpo)) return PedirNegocio(cfg, negocio);
            if (etapa == EtapaZippy.ConvitePessoa && Sim(limpo)) return PassarAoFarley(cfg, TextosZippy.Chamar, "Quer falar com você");
            if (etapa is EtapaZippy.ConviteDemo or EtapaZippy.ConvitePessoa && Nao(limpo)) return Nada(EtapaZippy.Conversa);

            var intencao = classificar();

            // Respondendo o nome ou o bairro: so o que e claramente pergunta da tabela ou pedido de gente desvia.
            if (etapa is EtapaZippy.Negocio or EtapaZippy.Bairro && !limpo.Contains('?') && intencao is null or Intencao.Fora or Intencao.Conversa or Intencao.QueroVer)
            {
                var valor = limpo.Length > 80 ? limpo[..80] : limpo;
                return etapa == EtapaZippy.Negocio
                    ? new Passo(new[] { cfg.Texto(TextosZippy.Bairro) }, EtapaZippy.Bairro, Negocio: valor)
                    : new Passo(new[] { cfg.Texto(TextosZippy.Demonstracao) }, EtapaZippy.Fim, EstadoZippy.Humano, "Quer ver funcionando", Bairro: valor);
            }

            var volta = etapa is EtapaZippy.Negocio or EtapaZippy.Bairro ? etapa : EtapaZippy.Conversa;
            return intencao switch
            {
                // Falha da IA avisa a Gestao, mas NUNCA cala o robo: a proxima mensagem tenta de novo.
                null => Um(cfg.Texto(TextosZippy.Fora), volta, atencao: FalhaIa),
                Intencao.Preco when cfg.OfertaNoAr => Um(cfg.Texto(TextosZippy.Preco), volta == EtapaZippy.Conversa ? EtapaZippy.ConviteDemo : volta),
                Intencao.ComoFunciona => Um(cfg.Texto(TextosZippy.ComoFunciona), volta),
                Intencao.Whatsapp => Um(cfg.Texto(TextosZippy.Whatsapp), volta),
                Intencao.Motoboy => Um(cfg.Texto(TextosZippy.Motoboy), volta),
                Intencao.QueroVer => PedirNegocio(cfg, negocio),
                Intencao.Robo => Um(cfg.Texto(TextosZippy.Robo), EtapaZippy.ConvitePessoa, atencao: "Perguntou se é um robô"),
                Intencao.FalarPessoa => PassarAoFarley(cfg, TextosZippy.Chamar, "Quer falar com você"),
                Intencao.Conversa => Nada(volta),
                _ => PassarAoFarley(cfg, TextosZippy.Fora, "Pergunta fora da tabela"),
            };
        }

        /// <summary>Decide o passo, chamando a IA so quando a regra precisa dela.</summary>
        public static async Task<Passo> DecidirComIaAsync(ConfigZippy cfg, ConversaZippy c, string? texto, IClassificadorZippy ia, CancellationToken ct)
        {
            string? intencao = null;
            var classificou = false;
            Passo Agora() => Decidir(cfg, c.Etapa, c.NomePerfil, c.Negocio, texto, () => { classificou = true; return intencao; });
            var passo = Agora();
            if (!classificou) return passo;
            intencao = await ia.ClassificarAsync(SemMarca(texto), ct);
            return Agora();
        }

        /// <summary>Leva o passo do robo para a conversa (ainda falta gravar).</summary>
        public static void Aplicar(ConversaZippy c, Passo passo, DateTime agora)
        {
            c.Etapa = passo.Etapa;
            c.Atencao = passo.Atencao;
            if (passo.Negocio != null) c.Negocio = passo.Negocio;
            if (passo.Bairro != null) c.Bairro = passo.Bairro;
            if (passo.Estado == EstadoZippy.Humano) c.Estado = EstadoZippy.Humano;
            if (passo.Encerrar)
            {
                c.Estado = EstadoZippy.Encerrada;
                c.EncerradaEm = agora;
            }
        }

        private static Passo PedirNegocio(ConfigZippy cfg, string? negocio) => string.IsNullOrWhiteSpace(negocio)
            ? Um(cfg.Texto(TextosZippy.QueroVer), EtapaZippy.Negocio)
            : Um(cfg.Texto(TextosZippy.Bairro), EtapaZippy.Bairro);
    }
}
