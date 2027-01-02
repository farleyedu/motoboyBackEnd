using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using APIBack.ComprasZippy;
using APIBack.Payments.MercadoPago;

namespace APIBack.AtendimentoZippy
{
    public static class EstadoZippy { public const string Robo = "robo", Humano = "humano", Encerrada = "encerrada"; }

    public static class MeioZippy { public const string Whatsapp = "whatsapp", Instagram = "instagram"; }

    public static class EtapaZippy
    {
        public const string Novo = "novo", Conversa = "conversa", ConviteDemo = "convite_demo", ConvitePessoa = "convite_pessoa",
            Negocio = "negocio", Bairro = "bairro", Vende = "vende", Email = "email",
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
        /// <summary>Loja que vende. Nulo = a loja da Zippy; as outras têm configuração própria e nunca falam os textos da Zippy.</summary>
        public Guid? LojaId { get; set; }
        /// <summary>As vendas pela página estão prontas (ChaveDasVendas): vale a oferta nova. Sem isso, o robô segue com os textos de antes. Não é gravado.</summary>
        public bool VendasNoAr { get; set; }
        /// <summary>O robô pode montar a loja de demonstração e mandar o link da compra. Só a Zippy, no WhatsApp, com as vendas ligadas. Não é gravado.</summary>
        public bool VendaLigada { get; set; }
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
        public string Padrao(string chave) =>
            LojaId == null && !VendasNoAr && TextosZippy.AntesDaVenda.TryGetValue(chave, out var antes) ? antes : TextosZippy.PadraoDe(LojaId)[chave];

        public string Texto(string chave) =>
            (Textos.TryGetValue(chave, out var t) && !string.IsNullOrWhiteSpace(t) ? t : Padrao(chave))
                .Replace("{vagas}", Vagas.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Tabela aprovada (docs/atendimento-instagram/DECISOES.md, zippy-admin). O robo so manda o que esta aqui.</summary>
    public static class TextosZippy
    {
        public const string Saudacao = "saudacao", Preco = "preco", ComoFunciona = "como_funciona", Whatsapp = "whatsapp", Motoboy = "motoboy",
            QueroVer = "quero_ver", Bairro = "bairro", Demonstracao = "demonstracao", Robo = "robo", Chamar = "chamar", Fora = "fora",
            Sair = "sair", Arquivo = "arquivo",
            ComentarioPublico = "comentario_publico", ComentarioDirect = "comentario_direct", Continuar = "continuar",
            QueroTestar = "quero_testar", Assinou = "assinou",
            QuinzeDias = "quinze_dias", Vende = "vende", Email = "email", EmailInvalido = "email_invalido", Preparando = "preparando", DemoPronta = "demo_pronta",
            DemoExistente = "demo_existente", DemoVencida = "demo_vencida", LojaComprada = "loja_comprada", DemoFalhou = "demo_falhou", LinkCompra = "link_compra", TudoBem = "tudo_bem";

        public static readonly IReadOnlyDictionary<string, string> Padrao = new Dictionary<string, string>
        {
            [Saudacao] = "Oi, {nome}! Tudo bem? Aqui é o Farley, da Zippy 🙂\n\nDeixei essa primeira resposta pronta pra você não ficar esperando.\n\n" +
                "A Zippy é um sistema pra quem tem delivery: junta os pedidos, o caixa, os motoboys e o WhatsApp num lugar só.\n\n" +
                "Me conta, como posso te ajudar? Fico à disposição pra qualquer dúvida.",
            [Preco] = "Pros {vagas} primeiros, tá de R$ 399 por R$ 94,99 por mês, no cartão ou no Pix.\n\n" +
                "No cartão, você testa 15 dias grátis. No Pix, paga o primeiro mês agora.\n\n" +
                "Dá pra testar sem cadastrar o pagamento também. Nesse caso, depois do teste fica R$ 124,99 por mês.\n\nQuer que eu te mostre funcionando?",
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
            [Assinou] = "Oi, {nome}! Aqui é o Farley, da Zippy 🧡 Obrigado por assinar!\n\nO seu acesso aparece na página da compra, assim que o pagamento é confirmado:\n{compra}\n\nSe não aparecer, me chama por aqui.",
            [QuinzeDias] = "Dá pra testar de dois jeitos:\n\nCom o cartão, são 15 dias grátis completos, já na sua loja:\n{compra}\n\n" +
                "Sem o cartão, eu monto uma loja de demonstração pra você agora. Se você assinar, ela vira a sua loja definitiva.\n\nPra montar a demonstração, só preciso de umas respostas rápidas.",
            [Vende] = "Legal! E o que você vende?",
            [Email] = "Última: qual o seu e-mail? É com ele que você entra na loja.",
            [EmailInvalido] = "Não achei o e-mail na sua mensagem. Me manda só ele, assim: nome@exemplo.com\n\nSe preferir falar com uma pessoa, é só pedir.",
            [Preparando] = "Show! Estou preparando a sua loja de demonstração, só um instante.",
            [DemoPronta] = "Prontinho, sua loja de demonstração está no ar 🧡\n\nEntre por aqui:\n{entrada}\n\nEla fica aberta até {ate}. Gostou? Assine por este link e ela vira a sua loja definitiva, com o que você já montou:\n{compra}",
            [DemoExistente] = "Você já tem uma loja de demonstração, aberta até {ate}. Entre por aqui:\n{entrada}\n\nPara ficar com ela de vez, assine por este link:\n{compra}",
            [DemoVencida] = "O prazo da sua loja de demonstração terminou, mas ela está guardada. Para voltar a usar, assine por este link:\n{compra}",
            [LojaComprada] = "Sua loja já está pronta. Entre por aqui:\n{entrada}",
            [DemoFalhou] = "Poxa, não consegui montar a sua loja agora. Já avisei a equipe, e uma pessoa te responde por essa conversa.",
            [LinkCompra] = "Boa! É só preencher por aqui:\n{compra}\n\nQualquer dúvida, me chama por essa conversa.",
            [TudoBem] = "Sem problema! Qualquer dúvida, é só me chamar por aqui.",
        };

        /// <summary>As outras lojas: uma resposta só, sem falar da Zippy, e a conversa passa para a equipe delas.</summary>
        public static readonly IReadOnlyDictionary<string, string> PadraoDasLojas = new Dictionary<string, string>
        {
            [Saudacao] = "Oi, {nome}! Recebemos a sua mensagem. Esta primeira resposta é automática, e uma pessoa da equipe já te responde por aqui.",
            [Sair] = "Tudo bem, encerramos por aqui.",
        };

        /// <summary>Enquanto a página não vende sozinha, o acesso ainda é liberado por uma pessoa e a oferta é a antiga.</summary>
        public static readonly IReadOnlyDictionary<string, string> AntesDaVenda = new Dictionary<string, string>
        {
            [Preco] = "Pros {vagas} primeiros, tá de R$ 399 por R$ 94,99 por mês, por até 6 meses, já com 3 motoboys. Quer que eu te mostre funcionando?",
            [Assinou] = "Oi, {nome}! Aqui é o Farley, da Zippy 🧡 Obrigado por assinar!\n\nJá estou preparando o seu acesso e te mando por essa conversa.",
        };

        /// <summary>Textos que só existem com as vendas ligadas.</summary>
        public static readonly IReadOnlySet<string> SoComVenda = new HashSet<string>
        {
            QuinzeDias, Vende, Email, EmailInvalido, Preparando, DemoPronta, DemoExistente, DemoVencida, LojaComprada, DemoFalhou, LinkCompra, TudoBem
        };

        public static IReadOnlyDictionary<string, string> PadraoDe(Guid? loja) => loja == null ? Padrao : PadraoDasLojas;

        public static string ComNome(string texto, string? nomePerfil)
        {
            var nome = RegrasZippy.PrimeiroNome(nomePerfil);
            return nome == null ? texto.Replace(", {nome}", "").Replace(" {nome}", "").Replace("{nome}", "") : texto.Replace("{nome}", nome);
        }
    }

    /// <summary>O que o robo faz com uma mensagem: respostas em ordem, o novo estado e o aviso para a Gestao.</summary>
    public sealed record Passo(IReadOnlyList<string> Respostas, string Etapa, string Estado = EstadoZippy.Robo, string? Atencao = null,
        string? Negocio = null, string? Bairro = null, bool Encerrar = false, string? Vende = null, string? Email = null, bool CriarDemonstracao = false);

    public static class RegrasZippy
    {
        public const string AvisoAssinou = "Diz que assinou: confira a compra";
        /// <summary>Enquanto está assim, o servidor das vendas ainda vai dizer se há compra neste número (LinkDaCompra.cs).</summary>
        public const string PediuLink = "Procurando a compra para mandar o link", LinkEnviado = "Já comprou: recebeu o link da compra", SemCompra = "Diz que comprou, mas não há compra neste número";
        public const string ProcurandoCompra = "Oi, {nome}! Recebi a sua mensagem 🧡 Vou achar a sua compra por este número e já te mando o link.",
            LinkParaCriar = "Achei a sua compra! Toque no link e crie a sua loja de teste. Criar não cobra nada agora:\n{entrada}\n\nO link vale por 24 horas e é só seu: não repasse para ninguém.",
            LinkParaVer = "Achei a sua compra! Ela abre por este link:\n{entrada}\n\nO link vale por 24 horas e é só seu: não repasse para ninguém.",
            CompraNaoAchada = "Não achei compra da Zippy neste número. Se você comprou com outro WhatsApp, mande a mensagem por ele. Se foi com este mesmo, me conta por aqui que uma pessoa te responde.";
        /// <summary>A página onde se compra a Zippy. O código da demonstração faz a compra virar a MESMA loja.</summary>
        public const string PaginaDaCompra = "https://mensagens-do-dia-seven.vercel.app/p/zippy-delivery";
        /// <summary>Conversa de venda sem mensagem do cliente por este tempo se encerra sozinha.</summary>
        public static readonly TimeSpan FimDaConversa = TimeSpan.FromHours(24);
        public const string SemResposta = "Mensagem sem resposta", ConfiraEnvio = "Confira se a resposta foi enviada", NaoEnviada = "A resposta automática não foi enviada",
            DemoFalhou = "A loja de demonstração não foi criada", DemoCriada = "Loja de demonstração criada", Esperando = "Esperando resposta há mais de 24 horas";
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

        /// <summary>As duas mensagens prontas de "Suas compras" (mensagens-do-dia, p/depois.js e p/p.js): a pessoa já comprou e quer abrir a compra.</summary>
        public static bool PedeLinkDaCompra(ConfigZippy cfg, ConversaZippy c, string? texto) =>
            cfg.LojaId == null && c.LojaId == null && c.Meio == MeioZippy.Whatsapp && OrigemDoTexto(texto) == OrigemZippy.Assinou
            && Regex.IsMatch(Simples(texto!), @"\b(criar a minha loja|achar ou abrir a minha compra)\b");

        private static bool QuerTestar(string? texto) =>
            OrigemDoTexto(texto) is OrigemZippy.Pagina or OrigemZippy.Checkout && Simples(texto!).Contains("15 dias gratis", StringComparison.Ordinal);

        private static bool PedeDemonstracao(string? texto) =>
            OrigemDoTexto(texto) is OrigemZippy.Pagina or OrigemZippy.Checkout && Simples(texto!).Contains("demonstracao", StringComparison.Ordinal);

        /// <summary>Quer testar sem cartão, ou pergunta se o teste pede cartão. "Meu cliente paga sem cartão?" é dúvida do produto e segue para a IA.</summary>
        public static bool SemCartao(string texto)
        {
            var s = Simples(texto);
            return Regex.IsMatch(s, @"\bsem (\w+ ){0,3}(cartao|pagamento)\b|\bnao tenho cartao\b|\b(precisa|tem que|preciso) (\w+ ){0,3}cartao\b")
                && Regex.IsMatch(s, @"\b(test\w*|gratis|15 dias|demonstracao|cadastr\w*)\b");
        }

        public static bool QuerComprar(string texto) => Regex.IsMatch(Simples(texto),
            @"^((eu |ja )?(quero|queria|vou|posso|bora|vamos) (\w+ )?(assinar|comprar|contratar)|(manda|me manda|envia|qual) (o |e o )?link (da compra|para assinar|pra assinar|de compra)|(como|onde) (eu )?(faco para |faco pra |que )?(assino|assinar|compro|comprar|contrato|contratar))\b");

        /// <summary>O e-mail que veio na mensagem, já conferido pela mesma regra da compra. Nulo = não veio um e-mail válido.</summary>
        public static string? EmailDe(string? texto)
        {
            var achado = Regex.Match(texto ?? "", @"[^\s,;:<>()""@]{1,64}@[^\s,;:<>()""@]+\.[^\s,;:<>()""@]{2,}").Value.TrimEnd('.', '!', '?');
            if (achado.Length == 0) return null;
            try { return CompraRegras.Email(achado); }
            catch (PagamentoException) { return null; }
        }

        public static string LinkDaCompra(string? codigo) => string.IsNullOrWhiteSpace(codigo) ? PaginaDaCompra : $"{PaginaDaCompra}?demo={Uri.EscapeDataString(codigo)}";

        /// <summary>O texto pronto para esta pessoa: nome e link da compra dela.</summary>
        public static string Para(ConfigZippy cfg, ConversaZippy c, string chave) =>
            TextosZippy.ComNome(cfg.Texto(chave), c.NomePerfil).Replace("{compra}", LinkDaCompra(c.DemonstracaoCodigo));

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

        private static bool Perguntando(string etapa) => etapa is EtapaZippy.Negocio or EtapaZippy.Bairro or EtapaZippy.Vende or EtapaZippy.Email;

        /// <summary>Pergunta o que falta para a demonstração, uma coisa por vez. Sabendo tudo, manda criar.</summary>
        private static Passo Proxima(ConfigZippy cfg, ConversaZippy c, string? negocio = null, string? bairro = null, string? vende = null, string? email = null)
        {
            static bool Falta(string? antes, string? agora) => string.IsNullOrWhiteSpace(agora ?? antes);
            Passo Pergunta(string texto, string etapa) => new(new[] { Para(cfg, c, texto) }, etapa, Negocio: negocio, Bairro: bairro, Vende: vende, Email: email);
            // Quem já tem uma loja recebe a mesma, sem responder tudo de novo.
            if (c.DemonstracaoCodigo == null || Falta(c.Email, email))
            {
                if (Falta(c.Negocio, negocio)) return Pergunta(TextosZippy.QueroVer, EtapaZippy.Negocio);
                if (Falta(c.Bairro, bairro)) return Pergunta(TextosZippy.Bairro, EtapaZippy.Bairro);
                if (Falta(c.Vende, vende)) return Pergunta(TextosZippy.Vende, EtapaZippy.Vende);
                if (Falta(c.Email, email)) return Pergunta(TextosZippy.Email, EtapaZippy.Email);
            }
            // Se o servidor cair no meio, um "sim" da pessoa retoma daqui.
            return Pergunta(TextosZippy.Preparando, EtapaZippy.ConviteDemo) with { CriarDemonstracao = true };
        }

        /// <summary>
        /// Decide a resposta. Pura. A intencao vem da IA (nulo = a IA nao respondeu) e so ESCOLHE um texto da tabela: nada do que o
        /// cliente escreve vira resposta ou instrucao.
        /// </summary>
        public static Passo Decidir(ConfigZippy cfg, ConversaZippy c, string? texto, Func<string?> classificar)
        {
            var (etapa, negocio) = (c.Etapa, c.Negocio);
            if (PediuSair(texto)) return new Passo(new[] { cfg.Texto(TextosZippy.Sair) }, EtapaZippy.Fim, EstadoZippy.Encerrada, Encerrar: true);
            if (cfg.LojaId != null) return Um(Para(cfg, c, TextosZippy.Saudacao), EtapaZippy.Fim, EstadoZippy.Humano, "Interessado novo");
            if (PedeLinkDaCompra(cfg, c, texto))
                return Um(TextosZippy.ComNome(ProcurandoCompra, c.NomePerfil), EtapaZippy.Fim, EstadoZippy.Humano, AvisoAssinou);
            // Quem ja assinou nao ouve oferta de novo. A mensagem nao prova o pagamento: vai para a pagina da compra, que confere.
            if (OrigemDoTexto(texto) == OrigemZippy.Assinou)
                return Um(Para(cfg, c, TextosZippy.Assinou), EtapaZippy.Fim, EstadoZippy.Humano, AvisoAssinou);
            if (cfg.VendaLigada && texto != null && (QuerTestar(texto) || PedeDemonstracao(texto) || SemCartao(SemMarca(texto))))
            {
                var abertura = Para(cfg, c, TextosZippy.QuinzeDias);
                if (etapa == EtapaZippy.Novo) abertura = TextosZippy.ComNome("Oi, {nome}! Aqui é o Farley, da Zippy 🙂\n\n", c.NomePerfil) + abertura;
                var proxima = Proxima(cfg, c);
                return proxima.CriarDemonstracao ? proxima : proxima with { Respostas = proxima.Respostas.Prepend(abertura).ToArray(), Atencao = "Quer começar os 15 dias grátis" };
            }
            if (QuerTestar(texto))
                return string.IsNullOrWhiteSpace(negocio)
                    ? Um(Para(cfg, c, TextosZippy.QueroTestar), EtapaZippy.Negocio, atencao: "Quer começar os 15 dias grátis")
                    : PedirNegocio(cfg, negocio);
            if (etapa == EtapaZippy.Novo) return Um(Para(cfg, c, TextosZippy.Saudacao), EtapaZippy.Conversa);
            if (texto == null) return Um(cfg.Texto(TextosZippy.Arquivo), etapa);

            var limpo = SemMarca(texto);
            if (limpo.Length == 0 || Simples(limpo).EndsWith("quero conhecer a zippygo", StringComparison.Ordinal)) return Nada(etapa);
            if (PerguntaSeERobo(limpo)) return Um(cfg.Texto(TextosZippy.Robo), EtapaZippy.ConvitePessoa, atencao: "Perguntou se é um robô");

            if (cfg.VendaLigada)
            {
                if (etapa == EtapaZippy.Email && EmailDe(limpo) is { } email) return Proxima(cfg, c, email: email);
                // Endereco digitado errado tambem nao vai para a IA.
                if (etapa == EtapaZippy.Email && limpo.Contains('@')) return Um(cfg.Texto(TextosZippy.EmailInvalido), EtapaZippy.Email);
                if (Perguntando(etapa) && Nao(limpo)) return Um(cfg.Texto(TextosZippy.TudoBem), EtapaZippy.Conversa);
                if (QuerComprar(limpo)) return Um(Para(cfg, c, TextosZippy.LinkCompra), Perguntando(etapa) ? etapa : EtapaZippy.Conversa, atencao: "Quer assinar");
            }

            if (etapa == EtapaZippy.ConviteDemo && Sim(limpo)) return VerFuncionando(cfg, c);
            if (etapa == EtapaZippy.ConvitePessoa && Sim(limpo)) return PassarAoFarley(cfg, TextosZippy.Chamar, "Quer falar com você");
            if (etapa is EtapaZippy.ConviteDemo or EtapaZippy.ConvitePessoa && Nao(limpo)) return Nada(EtapaZippy.Conversa);

            var intencao = classificar();

            // Respondendo uma das perguntas: so o que e claramente pergunta da tabela ou pedido de gente desvia.
            if (Perguntando(etapa) && !limpo.Contains('?') && intencao is null or Intencao.Fora or Intencao.Conversa or Intencao.QueroVer)
            {
                var valor = limpo.Length > 80 ? limpo[..80] : limpo;
                if (cfg.VendaLigada || etapa is EtapaZippy.Vende or EtapaZippy.Email)
                    return etapa switch
                    {
                        EtapaZippy.Negocio => Proxima(cfg, c, negocio: valor),
                        EtapaZippy.Bairro => Proxima(cfg, c, bairro: valor),
                        // As vendas foram desligadas no meio das perguntas: uma pessoa segue daqui.
                        _ when !cfg.VendaLigada => PassarAoFarley(cfg, TextosZippy.Demonstracao, "Quer ver funcionando"),
                        EtapaZippy.Vende => Proxima(cfg, c, vende: valor),
                        _ => Um(cfg.Texto(TextosZippy.EmailInvalido), EtapaZippy.Email),
                    };
                return etapa == EtapaZippy.Negocio
                    ? new Passo(new[] { cfg.Texto(TextosZippy.Bairro) }, EtapaZippy.Bairro, Negocio: valor)
                    : new Passo(new[] { cfg.Texto(TextosZippy.Demonstracao) }, EtapaZippy.Fim, EstadoZippy.Humano, "Quer ver funcionando", Bairro: valor);
            }

            var volta = Perguntando(etapa) ? etapa : EtapaZippy.Conversa;
            return intencao switch
            {
                // Falha da IA avisa a Gestao, mas NUNCA cala o robo: a proxima mensagem tenta de novo.
                null => Um(cfg.Texto(TextosZippy.Fora), volta, atencao: FalhaIa),
                Intencao.Preco when cfg.OfertaNoAr => Um(cfg.Texto(TextosZippy.Preco), volta == EtapaZippy.Conversa ? EtapaZippy.ConviteDemo : volta),
                Intencao.ComoFunciona => Um(cfg.Texto(TextosZippy.ComoFunciona), volta),
                Intencao.Whatsapp => Um(cfg.Texto(TextosZippy.Whatsapp), volta),
                Intencao.Motoboy => Um(cfg.Texto(TextosZippy.Motoboy), volta),
                Intencao.QueroVer => VerFuncionando(cfg, c),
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
            Passo Agora() => Decidir(cfg, c, texto, () => { classificou = true; return intencao; });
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
            if (passo.Vende != null) c.Vende = passo.Vende;
            if (passo.Email != null) c.Email = passo.Email;
            if (passo.Estado == EstadoZippy.Humano) c.Estado = EstadoZippy.Humano;
            if (passo.Encerrar)
            {
                c.Estado = EstadoZippy.Encerrada;
                c.EncerradaEm = agora;
            }
        }

        private static Passo VerFuncionando(ConfigZippy cfg, ConversaZippy c) => cfg.VendaLigada ? Proxima(cfg, c) : PedirNegocio(cfg, c.Negocio);

        private static Passo PedirNegocio(ConfigZippy cfg, string? negocio) => string.IsNullOrWhiteSpace(negocio)
            ? Um(cfg.Texto(TextosZippy.QueroVer), EtapaZippy.Negocio)
            : Um(cfg.Texto(TextosZippy.Bairro), EtapaZippy.Bairro);
    }
}
