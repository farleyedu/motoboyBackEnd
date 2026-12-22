using System.Security.Cryptography;
using System.Text.RegularExpressions;
using APIBack.Automation.Interfaces;
using APIBack.DTOs.Clientes;
using APIBack.Repository.Interface;
using APIBack.Service.Interface;

namespace APIBack.Service;

/// <summary>
/// Identificação do cliente no cardápio web (P36). O cliente entra pelo link com código que o robô manda no WhatsApp:
/// o código vira uma sessão sem ele digitar nada. Quem digita o telefone no site não vê dado nenhum: o link vai para
/// aquele WhatsApp, e só quem tem o aparelho entra.
/// </summary>
public sealed class ClienteAcessoService(IClienteEnderecoRepository enderecos, ICardapioPedidoWebRepository pedidos, ICardapioRepository cardapio,
    IWabaPhoneRepository waba, IClienteLinkCardapioRepository links, IClienteLinkCardapioService envio) : IClienteAcessoService
{
    /// <summary>A sessão fica no aparelho por 7 dias: abrir o cardápio (com ou sem o link) nesse prazo continua identificado.</summary>
    public static readonly TimeSpan ValidadeDaSessao = TimeSpan.FromDays(7);

    private static string Hash(string token) => ClienteLinkCardapioRules.Hash(token);

    private static DeliveryDomainException LinkInvalido() => new(404, "LINK_INVALID", "Este link não é válido. Peça um novo no WhatsApp da loja.");

    private async Task ExigirLojaAsync(Guid estabelecimentoId)
    {
        var loja = await cardapio.ObterEstabelecimentoPublicoAsync(estabelecimentoId, null);
        if (loja == null || !loja.Publicado) throw new DeliveryDomainException(404, "STORE_NOT_FOUND", "Cardápio não encontrado.");
    }

    /// <summary>P44: sem número que atenda o cardápio, o link não teria como sair; recusa com o motivo.</summary>
    private async Task ExigirNumeroDaLojaAsync(Guid estabelecimentoId)
    {
        if (string.IsNullOrWhiteSpace(await waba.ObterDisplayPhoneParaServicoAsync(estabelecimentoId, "cardapio_web")))
            throw ErrosOperacionais.Excecao(ErrosOperacionais.CardapioSemWhatsapp);
    }

    private async Task<LinkCardapioCliente> ObterLinkAsync(Guid estabelecimentoId, string? codigo)
    {
        var link = ClienteLinkCardapioRules.FormatoValido(codigo)
            ? await links.ObterAsync(estabelecimentoId, Hash(codigo!), ClienteLinkCardapioRules.ReconhecerVencidoPor)
            : null;
        return link ?? throw LinkInvalido();
    }

    public async Task<ClienteSessaoDto> TrocarCodigoAsync(Guid estabelecimentoId, string? codigo)
    {
        await ExigirLojaAsync(estabelecimentoId);
        var link = await ObterLinkAsync(estabelecimentoId, codigo);
        // Vencido: não abre dados, mas o site oferece "receber um novo" com um toque (o código ainda diz de quem é).
        if (!link.Valido) return new ClienteSessaoDto { LinkVencido = true };
        var profile = await AbrirSessaoAsync(estabelecimentoId, link.ClienteId);
        // Outra tela (o computador do QR code) pediu este link: pergunta se libera. Abrir o link sozinho não libera nada.
        profile.OutraTelaAguardando = await links.ConferenciaAguardandoAsync(estabelecimentoId, CardapioConfirmacaoRules.VariantesTelefone(link.Telefone));
        return profile;
    }

    private async Task<ClienteSessaoDto> AbrirSessaoAsync(Guid estabelecimentoId, Guid clienteId)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await enderecos.CreateSessionAsync(estabelecimentoId, clienteId, Hash(token), DateTimeOffset.UtcNow.Add(ValidadeDaSessao));
        var profile = await ProfileAsync(estabelecimentoId, token);
        profile.Token = token;
        return profile;
    }

    /// <summary>
    /// P47: a tela que pediu o link (computador, outro navegador) pergunta se o dono do WhatsApp já liberou. Só depois do
    /// "Liberar" no aparelho que abriu o link ela recebe uma sessão, uma única vez e dentro do prazo. Token desconhecido,
    /// de outra loja, vencido, recusado ou já usado: "encerrada", sem dado nenhum.
    /// </summary>
    public async Task<ClienteSessaoDto> ConsultarEsperaAsync(Guid estabelecimentoId, string? espera)
    {
        var encerrada = new ClienteSessaoDto { SituacaoDaEspera = "encerrada" };
        if (!ClienteLinkCardapioRules.FormatoValido(espera)) return encerrada;
        var hash = Hash(espera!);
        var cliente = await links.EntregarEsperaAsync(estabelecimentoId, hash);
        if (cliente is { } id)
        {
            var sessao = await AbrirSessaoAsync(estabelecimentoId, id);
            sessao.SituacaoDaEspera = "confirmada";
            return sessao;
        }
        var situacao = await links.ObterEsperaAsync(estabelecimentoId, hash);
        return situacao is { Aguardando: true } ? new ClienteSessaoDto { SituacaoDaEspera = "aguardando", EsperaExpiraEm = situacao.ExpiraEm } : encerrada;
    }

    /// <summary>Quem abriu o link (sessão deste WhatsApp) libera a tela que mostra o mesmo código. Só esperas deste número.</summary>
    public async Task<bool> LiberarOutraTelaAsync(Guid estabelecimentoId, string? token, string? conferencia)
    {
        var sessao = await RequireAsync(estabelecimentoId, token);
        if (!ClienteLinkCardapioRules.ConferenciaValida(conferencia)) return false;
        return await links.LiberarEsperaAsync(estabelecimentoId, CardapioConfirmacaoRules.VariantesTelefone(sessao.Telefone), conferencia!, sessao.ClienteId);
    }

    /// <summary>"Não fui eu": a tela com este código para de esperar e nunca recebe a sessão.</summary>
    public async Task<bool> RecusarOutraTelaAsync(Guid estabelecimentoId, string? token, string? conferencia)
    {
        var sessao = await RequireAsync(estabelecimentoId, token);
        if (!ClienteLinkCardapioRules.ConferenciaValida(conferencia)) return false;
        return await links.RecusarEsperaAsync(estabelecimentoId, CardapioConfirmacaoRules.VariantesTelefone(sessao.Telefone), conferencia!);
    }

    public const string RespostaDoCodigoDeConferencia =
        "Não precisa enviar o código. 😉\n\nÉ só *tocar no link* que mandamos aqui na conversa e conferir se o código é o mesmo da outra tela.";

    private static readonly Regex CodigoNaMensagem = new(@"^\s*(?:c[oó]digo[\s:]*)?([a-z0-9]{4})\s*[.!]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public async Task<string?> RespostaAoCodigoDeConferenciaAsync(Guid estabelecimentoId, string telefone, string? texto)
    {
        var match = CodigoNaMensagem.Match(texto ?? "");
        if (!match.Success) return null;
        var codigo = match.Groups[1].Value.ToUpperInvariant();
        if (!ClienteLinkCardapioRules.ConferenciaValida(codigo)) return null;
        // "Oito" ou "casa" também têm 4 letras: só vale o código que está mesmo esperando para este WhatsApp.
        var aguardando = await links.ConferenciaAguardandoAsync(estabelecimentoId, CardapioConfirmacaoRules.VariantesTelefone(telefone));
        return aguardando == codigo ? RespostaDoCodigoDeConferencia : null;
    }

    public async Task<ClienteSessaoDto> PedirLinkAsync(Guid estabelecimentoId, string telefone)
    {
        await ExigirLojaAsync(estabelecimentoId);
        await ExigirNumeroDaLojaAsync(estabelecimentoId);
        var variantes = CardapioConfirmacaoRules.VariantesTelefone(telefone);
        if (variantes.Count == 0) throw new DeliveryDomainException(422, "INVALID_PHONE", "Informe seu WhatsApp com DDD.");
        return await EnviarLinkAsync(estabelecimentoId, variantes);
    }

    public async Task<ClienteSessaoDto> ReenviarLinkAsync(Guid estabelecimentoId, string? codigoVencido)
    {
        await ExigirLojaAsync(estabelecimentoId);
        var link = await ObterLinkAsync(estabelecimentoId, codigoVencido);
        await ExigirNumeroDaLojaAsync(estabelecimentoId);
        // O link novo vai para o WhatsApp do dono do código, nunca para um número informado agora.
        var variantes = CardapioConfirmacaoRules.VariantesTelefone(link.Telefone);
        if (variantes.Count == 0) throw LinkInvalido();
        return await EnviarLinkAsync(estabelecimentoId, variantes);
    }

    /// <summary>
    /// Mesma resposta para todo número (com ou sem cadastro, com ou sem conversa): "mandamos um link no seu WhatsApp" e,
    /// para o caso de não chegar, o atalho para escrever à loja. Com a janela de 24 h aberta o link sai na hora; senão,
    /// o pedido fica guardado e o robô responde com o link quando a pessoa escrever.
    /// </summary>
    private async Task<ClienteSessaoDto> EnviarLinkAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes)
    {
        if (!await links.RegistrarPedidoAsync(estabelecimentoId, variantes[0], ClienteLinkCardapioRules.LimitePorTelefone, ClienteLinkCardapioRules.JanelaDoLimite))
            throw new DeliveryDomainException(429, "LINK_RATE_LIMIT", "Já mandamos o link para este WhatsApp. Confira suas mensagens ou aguarde alguns minutos.");
        var conversa = await pedidos.ObterConversaPorTelefoneAsync(estabelecimentoId, variantes);
        if (conversa is { JanelaAberta: true } && await envio.EnviarNaConversaAsync(estabelecimentoId, conversa.ConversaId))
            await links.MarcarAtendidoAsync(estabelecimentoId, variantes);
        // A tela que pediu fica esperando a liberação do dono do WhatsApp (P47). Todo número recebe espera: não revela cadastro.
        var espera = ClienteLinkCardapioRules.GerarCodigo();
        var conferencia = ClienteLinkCardapioRules.GerarConferencia();
        var expira = DateTimeOffset.UtcNow.Add(ClienteLinkCardapioRules.ValidadeDaEspera);
        await links.CriarEsperaAsync(estabelecimentoId, Hash(espera), variantes[0], conferencia, expira);
        return new ClienteSessaoDto { LinkEnviado = true, WhatsappUrl = await LinkParaEscreverALojaAsync(estabelecimentoId),
            Espera = espera, Conferencia = conferencia, EsperaExpiraEm = expira, SituacaoDaEspera = "aguardando" };
    }

    private async Task<string?> LinkParaEscreverALojaAsync(Guid estabelecimentoId)
    {
        var numeroLoja = await waba.ObterDisplayPhoneParaServicoAsync(estabelecimentoId, "cardapio_web");
        var digits = new string((numeroLoja ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length is 10 or 11) digits = "55" + digits;
        return digits.Length >= 12 ? $"https://wa.me/{digits}?text={Uri.EscapeDataString(ClienteLinkCardapioRules.TextoDoPedidoPeloWhatsapp)}" : null;
    }

    public async Task<ClienteSessao> RequireAsync(Guid estabelecimentoId, string? token, string? telefone = null)
    {
        var session = string.IsNullOrEmpty(token) || token.Length != 64 ? null : await enderecos.GetSessionAsync(estabelecimentoId, Hash(token));
        if (session == null) throw new DeliveryDomainException(403, "CLIENT_UNAUTHENTICATED", "Toque no link que a loja mandou no seu WhatsApp para continuar.");
        if (telefone != null && !CardapioConfirmacaoRules.VariantesTelefone(telefone).Intersect(CardapioConfirmacaoRules.VariantesTelefone(session.Telefone)).Any())
            throw new DeliveryDomainException(403, "CLIENT_PHONE_MISMATCH", "O número do pedido deve ser o da sua sessão. Saia e entre pelo link do outro WhatsApp para trocar.");
        return session;
    }

    public async Task<ClienteSessaoDto> ProfileAsync(Guid estabelecimentoId, string? token)
    {
        var session = await RequireAsync(estabelecimentoId, token);
        return new ClienteSessaoDto { Autenticado = true, ClienteId = session.ClienteId, Nome = session.Nome, Telefone = session.Telefone,
            ExpiraEm = session.ExpiraEm, Enderecos = await enderecos.ListAsync(estabelecimentoId, session.ClienteId) };
    }

    public Task LogoutAsync(Guid estabelecimentoId, string? token) => string.IsNullOrEmpty(token) ? Task.CompletedTask : enderecos.RevokeSessionAsync(estabelecimentoId, Hash(token));
}
