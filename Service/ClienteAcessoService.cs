using System.Security.Cryptography;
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
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await enderecos.CreateSessionAsync(estabelecimentoId, link.ClienteId, Hash(token), DateTimeOffset.UtcNow.Add(ValidadeDaSessao));
        var profile = await ProfileAsync(estabelecimentoId, token);
        profile.Token = token;
        return profile;
    }

    public async Task<ClienteSessaoDto> PedirLinkAsync(Guid estabelecimentoId, string telefone)
    {
        await ExigirLojaAsync(estabelecimentoId);
        var variantes = CardapioConfirmacaoRules.VariantesTelefone(telefone);
        if (variantes.Count == 0) throw new DeliveryDomainException(422, "INVALID_PHONE", "Informe seu WhatsApp com DDD.");
        return await EnviarLinkAsync(estabelecimentoId, variantes);
    }

    public async Task<ClienteSessaoDto> ReenviarLinkAsync(Guid estabelecimentoId, string? codigoVencido)
    {
        await ExigirLojaAsync(estabelecimentoId);
        var link = await ObterLinkAsync(estabelecimentoId, codigoVencido);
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
        return new ClienteSessaoDto { LinkEnviado = true, WhatsappUrl = await LinkParaEscreverALojaAsync(estabelecimentoId) };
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
