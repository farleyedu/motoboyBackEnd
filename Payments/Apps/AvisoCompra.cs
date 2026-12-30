using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Atendimento.Templates;
using APIBack.Payments.MercadoPago;
using APIBack.Security;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.Payments.Apps
{
    /// <summary>Secao <c>Payments:AvisoCompra</c>. Trocar o endereco pede um modelo novo na Meta: o comeco do link fica fixo no modelo aprovado.</summary>
    public sealed class AvisoCompraOptions
    {
        public const string Secao = "Payments:AvisoCompra";
        public string Endereco { get; set; } = "https://compra.zippygo.com.br";
        public string Modelo { get; set; } = "compra_aprovada_link";
        public string BotaoUrl => Endereco.TrimEnd('/') + "/#{{1}}";
    }

    /// <summary>O texto combinado (docs/pedidos/5-APROVAR-MENSAGEM-NA-META.md, nas Cartinhas). A loja nao edita.</summary>
    public static class AvisoCompraTexto
    {
        public const string Corpo = "Olá, {{1}}! O pagamento da sua compra foi aprovado.\n\nProduto: {{2}}\nVendido por: {{3}}\n\n" +
                                    "Toque no botão abaixo para abrir a sua compra. Guarde esta mensagem para entrar de novo quando precisar.";
        public const string Rodape = "Mensagem automática sobre a sua compra";
        public const string Botao = "Abrir minha compra";

        private static readonly Regex Link = new(@"https?:|www\.|://|[\p{L}\d-]+\.(com|net|org|br|io|app|me|ly|gl|co|link|site|online|store|shop|info|xyz|top|page|dev)(?![\p{L}\d])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        private static readonly Regex Estranho = new(@"[{}<>\\|`\[\]=$%#@~^*_]|\d{6,}", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

        /// <summary>
        /// Uma linha, sem link, sem codigo e com tamanho limitado. Texto com link ou codigo nao e consertado: vira <paramref name="vazio"/>, para
        /// ninguem usar o campo do nome para mandar mensagem propria pelo numero da Zippy.
        /// </summary>
        public static string Limpar(string? texto, int maximo, string vazio)
        {
            if (string.IsNullOrWhiteSpace(texto)) return vazio;
            var s = new StringBuilder();
            foreach (var r in texto.Normalize(NormalizationForm.FormKC).EnumerateRunes().Take(1000))
            {
                var c = Rune.GetUnicodeCategory(r);
                if (Rune.IsWhiteSpace(r) || Rune.IsControl(r)) s.Append(' ');
                else if (Rune.IsLetterOrDigit(r) || c is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark || r.IsAscii) s.Append(r);
                else if (r.Value is '’' or '–' or '—') s.Append(r.Value == '’' ? '\'' : '-');
            }
            var limpo = Regex.Replace(s.ToString(), " {2,}", " ").Trim();
            if (limpo.Length == 0 || !limpo.Any(char.IsLetterOrDigit) || Link.IsMatch(limpo) || Estranho.IsMatch(limpo)) return vazio;
            if (limpo.Length <= maximo) return limpo;
            var fim = char.IsHighSurrogate(limpo[maximo - 2]) ? maximo - 2 : maximo - 1;
            return limpo[..fim].TrimEnd() + "…";
        }

        public static string Nome(string? v) => Limpar(v, 40, "cliente");
        public static string Produto(string? v) => Limpar(v, 90, "sua compra");
        public static string Loja(string? v) => Limpar(v, 40, "loja on-line");
    }

    public static class AvisoEstado
    {
        public const string Enviando = "enviando";
        public const string Enviado = "enviado";
        public const string Entregue = "entregue";
        public const string Falhou = "falhou";
        /// <summary>A Meta nao respondeu: pode ter chegado, entao nao se repete sozinho.</summary>
        public const string Incerto = "incerto";
    }

    public static class AvisoMotivo
    {
        public const string SemWhatsapp = "sem_whatsapp";
        public const string Limite = "limite";
        public const string Mensagem = "mensagem";
        public const string Outro = "outro";

        /// <summary>Codigo de erro da Meta em um motivo que a tela sabe explicar.</summary>
        public static string De(string? codigo) => codigo switch
        {
            "131026" => SemWhatsapp,
            "131048" or "131049" or "131056" or "130429" or "130472" or "80007" => Limite,
            "132000" or "132001" or "132005" or "132007" or "132012" or "132015" or "132016" => Mensagem,
            _ => Outro
        };
    }

    public sealed class AvisoCompraConfig
    {
        public bool Ligado { get; set; }
        public Guid? IdCanal { get; set; }
        /// <summary>A Zippy parou os avisos desta loja.</summary>
        public bool Parada { get; set; }
        public string? LojaNome { get; set; }
    }

    public sealed class AvisoEnvio
    {
        public Guid Id { get; set; }
        public Guid Referencia { get; set; }
        public string Estado { get; set; } = AvisoEstado.Enviando;
        public string? Motivo { get; set; }
        public DateTime Em { get; set; }
    }

    public sealed class AvisoLojaMes
    {
        public Guid Id { get; set; }
        public string? Nome { get; set; }
        public int Enviadas { get; set; }
        public int Falhas { get; set; }
        public int Duvidas { get; set; }
        public bool Parada { get; set; }
    }

    public interface IAvisoCompraStore
    {
        Task<AvisoCompraConfig> ConfigAsync(Guid? loja, CancellationToken ct = default);
        /// <summary>Grava a tentativa antes de falar com a Meta. A mesma referencia nunca envia duas vezes: devolve a que ja existia, com Novo falso.</summary>
        Task<(bool Novo, AvisoEnvio Envio)> IniciarAsync(Guid loja, Guid referencia, Guid compra, bool teste, CancellationToken ct = default);
        Task ConcluirAsync(Guid id, string estado, string? motivo, string? wamid);
        /// <summary>false = o recibo nao e de um aviso de compra. Repetido, atrasado ou fora de ordem: entregue nunca volta atras.</summary>
        Task<bool> AplicarReciboAsync(string wamid, Guid? envio, string status, string? motivo, CancellationToken ct = default);
        Task<IReadOnlyList<AvisoEnvio>> MudancasAsync(Guid loja, DateTime desde, CancellationToken ct = default);
        Task<IReadOnlyList<AvisoLojaMes>> MesAsync(IReadOnlyCollection<Guid> lojas, CancellationToken ct = default);
        Task<int> TestesNaHoraAsync(CancellationToken ct = default);
        Task SalvarLigadoAsync(bool ligado, int usuario, CancellationToken ct = default);
        Task SalvarCanalAsync(Guid canal, int usuario, CancellationToken ct = default);
        Task SalvarParadaAsync(Guid loja, bool parada, int usuario, CancellationToken ct = default);
    }

    public sealed class AvisoCompraPostgresStore(NpgsqlDataSource db) : IAvisoCompraStore
    {
        public async Task<AvisoCompraConfig> ConfigAsync(Guid? loja, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return await cx.QueryFirstOrDefaultAsync<AvisoCompraConfig>(new CommandDefinition(@"
SELECT c.ligado AS Ligado, c.id_canal AS IdCanal, EXISTS (SELECT 1 FROM aviso_compra_loja_parada p WHERE p.id_estabelecimento = @Loja) AS Parada,
       (SELECT e.nome_fantasia FROM estabelecimentos e WHERE e.id = @Loja) AS LojaNome
  FROM aviso_compra_config c WHERE c.id = 1;", new { Loja = loja ?? Guid.Empty }, cancellationToken: ct)) ?? new AvisoCompraConfig();
        }

        public async Task<(bool Novo, AvisoEnvio Envio)> IniciarAsync(Guid loja, Guid referencia, Guid compra, bool teste, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            var id = Guid.NewGuid();
            var novo = await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO aviso_compra_envio (id, id_estabelecimento, referencia, compra, teste) VALUES (@Id, @Loja, @Referencia, @Compra, @Teste)
ON CONFLICT (id_estabelecimento, referencia) DO NOTHING;", new { Id = id, Loja = loja, Referencia = referencia, Compra = compra, Teste = teste }, cancellationToken: ct)) == 1;
            return (novo, await cx.QuerySingleAsync<AvisoEnvio>(new CommandDefinition(
                "SELECT id AS Id, referencia AS Referencia, estado AS Estado, motivo AS Motivo, atualizado_em AS Em FROM aviso_compra_envio WHERE id_estabelecimento = @Loja AND referencia = @Referencia;",
                new { Loja = loja, Referencia = referencia }, cancellationToken: ct)));
        }

        public async Task ConcluirAsync(Guid id, string estado, string? motivo, string? wamid)
        {
            // Sem o cancelamento da requisicao: a mensagem ja saiu e isso precisa ficar gravado. O recibo pode ter chegado antes e vale mais.
            await using var cx = await db.OpenConnectionAsync();
            await cx.ExecuteAsync(@"
UPDATE aviso_compra_envio
   SET wamid = COALESCE(wamid, @Wamid), motivo = CASE WHEN estado = 'enviando' THEN @Motivo ELSE motivo END,
       estado = CASE WHEN estado = 'enviando' THEN @Estado ELSE estado END, atualizado_em = NOW()
 WHERE id = @Id;", new { Id = id, Estado = estado, Motivo = motivo, Wamid = wamid });
        }

        public async Task<bool> AplicarReciboAsync(string wamid, Guid? envio, string status, string? motivo, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE aviso_compra_envio e
   SET estado = n.estado, wamid = COALESCE(e.wamid, @Wamid),
       motivo = CASE WHEN n.estado = 'falhou' THEN CASE WHEN e.estado = 'falhou' THEN COALESCE(e.motivo, @Motivo) ELSE @Motivo END END,
       atualizado_em = CASE WHEN n.estado = e.estado THEN e.atualizado_em ELSE NOW() END
  FROM (SELECT id, CASE WHEN @Status IN ('delivered', 'read') THEN 'entregue'
                        WHEN estado IN ('entregue', 'falhou') THEN estado
                        WHEN @Status = 'failed' THEN 'falhou'
                        WHEN @Status = 'sent' THEN 'enviado'
                        ELSE estado END AS estado
          FROM aviso_compra_envio WHERE wamid = @Wamid OR id = @Envio FOR UPDATE) n
 WHERE e.id = n.id;", new { Wamid = wamid, Envio = envio ?? Guid.Empty, Status = status.ToLowerInvariant(), Motivo = motivo }, cancellationToken: ct)) > 0;
        }

        public async Task<IReadOnlyList<AvisoEnvio>> MudancasAsync(Guid loja, DateTime desde, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<AvisoEnvio>(new CommandDefinition(@"
SELECT id AS Id, referencia AS Referencia, estado AS Estado, motivo AS Motivo, atualizado_em AS Em
  FROM aviso_compra_envio
 WHERE id_estabelecimento = @Loja AND NOT teste AND estado <> 'enviando' AND atualizado_em >= @Desde
 ORDER BY atualizado_em LIMIT 500;", new { Loja = loja, Desde = desde }, cancellationToken: ct))).ToList();
        }

        public async Task<IReadOnlyList<AvisoLojaMes>> MesAsync(IReadOnlyCollection<Guid> lojas, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            // Conta compras, nao tentativas: vale o ultimo resultado de cada compra no mes.
            return (await cx.QueryAsync<AvisoLojaMes>(new CommandDefinition(@"
WITH ultimo AS (
    SELECT DISTINCT ON (id_estabelecimento, compra) id_estabelecimento, estado
      FROM aviso_compra_envio
     WHERE NOT teste AND criado_em >= date_trunc('month', NOW() AT TIME ZONE 'America/Sao_Paulo') AT TIME ZONE 'America/Sao_Paulo'
     ORDER BY id_estabelecimento, compra, criado_em DESC)
SELECT e.id AS Id, e.nome_fantasia AS Nome,
       (COUNT(*) FILTER (WHERE u.estado IN ('enviado', 'entregue')))::int AS Enviadas,
       (COUNT(*) FILTER (WHERE u.estado = 'falhou'))::int AS Falhas,
       (COUNT(*) FILTER (WHERE u.estado = 'incerto'))::int AS Duvidas,
       EXISTS (SELECT 1 FROM aviso_compra_loja_parada p WHERE p.id_estabelecimento = e.id) AS Parada
  FROM estabelecimentos e LEFT JOIN ultimo u ON u.id_estabelecimento = e.id
 WHERE e.id = ANY(@Lojas) OR u.estado IS NOT NULL
 GROUP BY e.id, e.nome_fantasia
 ORDER BY 4 DESC, 3 DESC, 2;", new { Lojas = lojas.ToArray() }, cancellationToken: ct))).ToList();
        }

        public async Task<int> TestesNaHoraAsync(CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return await cx.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(*)::int FROM aviso_compra_envio WHERE teste AND criado_em > NOW() - INTERVAL '1 hour';", cancellationToken: ct));
        }

        public Task SalvarLigadoAsync(bool ligado, int usuario, CancellationToken ct = default) =>
            ExecutarAsync("UPDATE aviso_compra_config SET ligado = @Ligado, atualizado_por = @Usuario, atualizado_em = NOW() WHERE id = 1;", new { Ligado = ligado, Usuario = usuario }, ct);

        public Task SalvarCanalAsync(Guid canal, int usuario, CancellationToken ct = default) =>
            ExecutarAsync("UPDATE aviso_compra_config SET id_canal = @Canal, atualizado_por = @Usuario, atualizado_em = NOW() WHERE id = 1;", new { Canal = canal, Usuario = usuario }, ct);

        public Task SalvarParadaAsync(Guid loja, bool parada, int usuario, CancellationToken ct = default) => ExecutarAsync(parada
            ? "INSERT INTO aviso_compra_loja_parada (id_estabelecimento, parada_por) VALUES (@Loja, @Usuario) ON CONFLICT (id_estabelecimento) DO NOTHING;"
            : "DELETE FROM aviso_compra_loja_parada WHERE id_estabelecimento = @Loja;", new { Loja = loja, Usuario = usuario }, ct);

        private async Task ExecutarAsync(string sql, object args, CancellationToken ct)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            await cx.ExecuteAsync(new CommandDefinition(sql, args, cancellationToken: ct));
        }
    }

    /// <summary>O numero que pode mandar o aviso: oficial da propria Zippy e em uso. Numero de teste, central ou de uma loja nunca serve.</summary>
    public static class AvisoCompraNumero
    {
        public static bool Serve(CanalWhatsapp? c) => c != null && c.IdEstabelecimento == PlatformAdministration.EstablishmentId && c.Status == StatusCanal.Ativo &&
            !c.SemBarreiraDeServico && !string.IsNullOrWhiteSpace(c.PhoneNumberId);
    }

    // ---- recibos da Meta ----------------------------------------------------------------------------------------

    /// <summary>Ponte do webhook. false = o recibo nao e de um aviso de compra. Nunca derruba o processamento dos outros recibos.</summary>
    public interface IAvisoCompraRecibos
    {
        Task<bool> AplicarAsync(string wamid, string? marca, string status, string? codigo);
    }

    public sealed class AvisoCompraRecibos(IAvisoCompraStore store, ILogger<AvisoCompraRecibos> log) : IAvisoCompraRecibos
    {
        public const string Marca = "aviso_compra:";

        public async Task<bool> AplicarAsync(string wamid, string? marca, string status, string? codigo)
        {
            Guid? envio = marca != null && marca.StartsWith(Marca, StringComparison.Ordinal) && Guid.TryParse(marca[Marca.Length..], out var id) ? id : null;
            try { return await store.AplicarReciboAsync(wamid, envio, status, AvisoMotivo.De(codigo)); }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
            {
                log.LogWarning(ex, "[apps.msg] ev=recibo_nao_aplicado wa={Wa}", wamid);
                return false;
            }
        }
    }

    // ---- Gestao da Zippy > Plataforma ---------------------------------------------------------------------------

    public sealed record AvisoItem(bool Ok, string Texto);
    public sealed record AvisoNumeroView(Guid Id, string Numero, string? Nome);
    public sealed record AvisoPreviaView(string Corpo, string Rodape, string Botao);
    public sealed record AvisoLojaView(Guid Id, string Nome, int Enviadas, int Falhas, int Duvidas, bool Parada);
    public sealed record AvisoCompraPainel(bool Ligado, bool Pronto, AvisoItem Endereco, AvisoItem Numero, AvisoItem Mensagem, Guid? CanalId,
        IReadOnlyList<AvisoNumeroView> Numeros, AvisoPreviaView Previa, int Enviadas, int Falhas, int Duvidas, IReadOnlyList<AvisoLojaView> Lojas);

    public interface IAvisoCompraPainelService
    {
        Task<AvisoCompraPainel> ObterAsync(CancellationToken ct);
        Task<AvisoCompraPainel> LigarAsync(bool ligado, int usuario, CancellationToken ct);
        Task<AvisoCompraPainel> EscolherNumeroAsync(Guid canal, int usuario, CancellationToken ct);
        Task<AvisoCompraPainel> PararLojaAsync(Guid loja, bool parada, int usuario, CancellationToken ct);
        Task<AppsAvisoCompraDto> TestarAsync(string? telefone, Guid referencia, int usuario, CancellationToken ct);
    }

    public sealed class AvisoCompraPainelService(IAvisoCompraStore store, ICanalRepository canais, ITemplatesWhatsappService modelos, IHttpClientFactory http,
        AvisoCompraEnvio envio, IOptions<AvisoCompraOptions> opcoes, IOptions<AppsPagamentosOptions> apps, ILogger<AvisoCompraPainelService> log,
        ILojasZippyClickService? liberadas = null) : IAvisoCompraPainelService
    {
        /// <summary>A loja que ja vendia e as que a Gestao liberou.</summary>
        private async Task<List<Guid>> LojasAsync(CancellationToken ct) =>
            apps.Value.Ligados.Select(s => s.IdEstabelecimento).Union(liberadas == null ? Array.Empty<Guid>() : await liberadas.LiberadasAsync(ct)).ToList();

        public const string Cliente = "aviso-compra-endereco";
        /// <summary>A pagina do link traz esta marca (compra/index.html, no servidor dos produtos). Outra pagina no ar nao vale.</summary>
        public const string MarcaDaPagina = "name=\"zippy-pagina\" content=\"compra\"";
        public const int TestesPorHora = 10;

        public async Task<AvisoCompraPainel> ObterAsync(CancellationToken ct)
        {
            var cfg = await store.ConfigAsync(null, ct);
            var numeros = (await canais.ListarPorLojaAsync(PlatformAdministration.EstablishmentId)).Where(AvisoCompraNumero.Serve).ToList();
            var escolhido = numeros.FirstOrDefault(c => c.Id == cfg.IdCanal);
            var endereco = EnderecoAsync(ct);
            var mensagem = MensagemAsync(escolhido);
            var lojas = await store.MesAsync(await LojasAsync(ct), ct);
            await Task.WhenAll(endereco, mensagem);
            var numero = escolhido != null ? new AvisoItem(true, escolhido.NumeroE164)
                : new AvisoItem(false, cfg.IdCanal != null ? "O número escolhido não está mais em uso." : numeros.Count == 0 ? "A Zippy ainda não tem um número oficial em uso." : "Escolha o número que vai enviar.");
            return new AvisoCompraPainel(cfg.Ligado, endereco.Result.Ok && numero.Ok && mensagem.Result.Ok, endereco.Result, numero, mensagem.Result, escolhido?.Id,
                numeros.Select(c => new AvisoNumeroView(c.Id, c.NumeroE164, c.Nome)).ToList(),
                new AvisoPreviaView(AvisoCompraTexto.Corpo, AvisoCompraTexto.Rodape, AvisoCompraTexto.Botao),
                lojas.Sum(l => l.Enviadas), lojas.Sum(l => l.Falhas), lojas.Sum(l => l.Duvidas),
                lojas.Select(l => new AvisoLojaView(l.Id, string.IsNullOrWhiteSpace(l.Nome) ? "Loja sem nome" : l.Nome, l.Enviadas, l.Falhas, l.Duvidas, l.Parada)).ToList());
        }

        public async Task<AvisoCompraPainel> LigarAsync(bool ligado, int usuario, CancellationToken ct)
        {
            if (ligado && !(await ObterAsync(ct)).Pronto) throw PagamentoException.Estado("Ainda falta algo para ligar. Veja a lista.");
            await store.SalvarLigadoAsync(ligado, usuario, ct);
            log.LogInformation("[apps.msg] ev=aviso_ligado valor={Ligado} usuario={Usuario}", ligado, usuario);
            return await ObterAsync(ct);
        }

        public async Task<AvisoCompraPainel> EscolherNumeroAsync(Guid canal, int usuario, CancellationToken ct)
        {
            if (!AvisoCompraNumero.Serve(await canais.ObterAsync(canal))) throw PagamentoException.Invalida("Escolha um número oficial da Zippy que esteja em uso.", "canalId");
            if ((await store.ConfigAsync(null, ct)).Ligado) throw PagamentoException.Estado("Desligue o aviso antes de trocar o número.");
            await store.SalvarCanalAsync(canal, usuario, ct);
            log.LogInformation("[apps.msg] ev=aviso_numero canal={Canal} usuario={Usuario}", canal, usuario);
            return await ObterAsync(ct);
        }

        public async Task<AvisoCompraPainel> PararLojaAsync(Guid loja, bool parada, int usuario, CancellationToken ct)
        {
            if (parada && !(await LojasAsync(ct)).Contains(loja)) throw PagamentoException.NaoEncontrado("Loja não encontrada.");
            await store.SalvarParadaAsync(loja, parada, usuario, ct);
            log.LogInformation("[apps.msg] ev=aviso_loja_parada loja={Loja} parada={Parada} usuario={Usuario}", loja, parada, usuario);
            return await ObterAsync(ct);
        }

        /// <summary>Dados inventados: o botao abre "Este link nao abre mais". Nao precisa do aviso ligado nem do endereco no ar.</summary>
        public async Task<AppsAvisoCompraDto> TestarAsync(string? telefone, Guid referencia, int usuario, CancellationToken ct)
        {
            var cfg = await store.ConfigAsync(null, ct);
            var canal = cfg.IdCanal is { } id ? await canais.ObterAsync(id) : null;
            if (!AvisoCompraNumero.Serve(canal)) throw PagamentoException.Estado("Escolha antes o número que vai enviar.");
            var mensagem = await MensagemAsync(canal);
            if (!mensagem.Ok) throw PagamentoException.Estado(mensagem.Texto);
            if (await store.TestesNaHoraAsync(ct) >= TestesPorHora) throw PagamentoException.Estado("Já foram muitos testes nesta hora. Tente mais tarde.");
            log.LogInformation("[apps.msg] ev=aviso_teste usuario={Usuario}", usuario);
            return await envio.EnviarAsync(PlatformAdministration.EstablishmentId, referencia, referencia, canal!, telefone, "exemplo" + new string('0', 41), "Maria", "Curso de Bolos", "Doces da Ana", true, ct);
        }

        private async Task<AvisoItem> EnderecoAsync(CancellationToken ct)
        {
            var mostra = opcoes.Value.Endereco.Replace("https://", string.Empty).TrimEnd('/');
            try
            {
                using var r = await http.CreateClient(Cliente).GetAsync(opcoes.Value.Endereco, ct);
                if (r.IsSuccessStatusCode && (await r.Content.ReadAsStringAsync(ct)).Contains(MarcaDaPagina, StringComparison.Ordinal)) return new AvisoItem(true, mostra);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested)) { }
            return new AvisoItem(false, mostra + " ainda não abre a página da compra.");
        }

        private async Task<AvisoItem> MensagemAsync(CanalWhatsapp? canal)
        {
            if (canal == null) return new AvisoItem(false, "Escolha o número para conferir a mensagem na Meta.");
            MetaTemplate? t;
            try { t = await modelos.ConsultarNaMetaAsync(canal, opcoes.Value.Modelo, IdiomaTemplate.PortuguesBrasil); }
            catch (Exception ex) when (ex is WhatsappException or HttpRequestException or OperationCanceledException)
            {
                log.LogWarning("[apps.msg] ev=mensagem_nao_conferida canal={Canal} erro={Erro}", canal.Id, ex.GetType().Name);
                return new AvisoItem(false, "Não deu para conferir a mensagem na Meta agora.");
            }
            return AvaliarMensagem(t, opcoes.Value.BotaoUrl);
        }

        internal static AvisoItem AvaliarMensagem(MetaTemplate? t, string botaoUrl)
        {
            if (t == null) return new AvisoItem(false, "A mensagem ainda não foi enviada para a Meta por este número.");
            var status = t.Status?.ToUpperInvariant();
            if (status is StatusMeta.Pendente or StatusMeta.EmRecurso) return new AvisoItem(false, "A Meta ainda está analisando a mensagem.");
            if (status == StatusMeta.Rejeitado) return new AvisoItem(false, "A Meta não aprovou a mensagem.");
            if (status != StatusMeta.Aprovado) return new AvisoItem(false, "A mensagem não está liberada na Meta.");
            if (!string.Equals(t.Categoria, CategoriaTemplate.Utilidade, StringComparison.OrdinalIgnoreCase)) return new AvisoItem(false, "A Meta aprovou como Marketing, que custa mais. Peça a revisão para Utilidade.");
            return MesmoTexto(t.Componentes, botaoUrl) ? new AvisoItem(true, "Aprovada como Utilidade") : new AvisoItem(false, "O texto ou o link aprovado na Meta é diferente do combinado.");
        }

        private static bool MesmoTexto(JsonElement? componentes, string botaoUrl)
        {
            if (componentes is not { ValueKind: JsonValueKind.Array } lista) return false;
            static string? T(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            static string Junto(string? s) => Regex.Replace(s ?? string.Empty, @"\s+", " ").Trim();
            var corpo = lista.EnumerateArray().FirstOrDefault(c => T(c, "type") == "BODY");
            var botoes = lista.EnumerateArray().FirstOrDefault(c => T(c, "type") == "BUTTONS");
            return Junto(T(corpo, "text")) == Junto(AvisoCompraTexto.Corpo) && botoes.ValueKind == JsonValueKind.Object && botoes.TryGetProperty("buttons", out var bs) &&
                   bs.ValueKind == JsonValueKind.Array && bs.GetArrayLength() == 1 && T(bs[0], "type") == TipoBotao.Url && T(bs[0], "url") == botaoUrl;
        }
    }
}
