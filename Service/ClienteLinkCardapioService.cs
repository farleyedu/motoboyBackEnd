using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using APIBack.Repository.Interface;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace APIBack.Service;

/// <summary>Regras do link do cardápio com código (P36): prazos, formato do código e onde ele entra no texto.</summary>
public static class ClienteLinkCardapioRules
{
    /// <summary>O link abre sessão por 24 h, quantas vezes o cliente quiser (navegador do WhatsApp, Chrome, à noite).</summary>
    public static readonly TimeSpan ValidadeDoLink = TimeSpan.FromHours(24);
    /// <summary>Código vencido ainda diz de quem é (para "receber um novo" com um toque) por 30 dias; depois, desconhecido.</summary>
    public static readonly TimeSpan ReconhecerVencidoPor = TimeSpan.FromDays(30);
    /// <summary>Pedidos de link por telefone (site): no máximo 3 a cada 10 minutos, além do limite por IP.</summary>
    public const int LimitePorTelefone = 3;
    public static readonly TimeSpan JanelaDoLimite = TimeSpan.FromMinutes(10);
    /// <summary>Pediu o link fora da janela do WhatsApp: se escrever para a loja nesse prazo, o robô responde com o link.</summary>
    public static readonly TimeSpan EsperaPelaMensagem = TimeSpan.FromHours(1);

    /// <summary>A tela que pediu o link espera a liberação pelo mesmo prazo do pedido de link pendente.</summary>
    public static readonly TimeSpan ValidadeDaEspera = EsperaPelaMensagem;
    /// <summary>Sem 0/O, 1/I/L: o cliente confere de olho entre duas telas.</summary>
    private const string AlfabetoConferencia = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string GerarConferencia() => string.Concat(Enumerable.Range(0, 4).Select(_ => AlfabetoConferencia[RandomNumberGenerator.GetInt32(AlfabetoConferencia.Length)]));

    public static bool ConferenciaValida(string? conferencia) => conferencia is { Length: 4 } && conferencia.All(AlfabetoConferencia.Contains);

    public const string TextoDoPedidoPeloWhatsapp = "Olá! Quero receber o link do cardápio.";

    /// <summary>32 bytes aleatórios em base64url (43 caracteres): vai no link, nunca é gravado.</summary>
    public static string GerarCodigo() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool FormatoValido(string? codigo) => codigo is { Length: 43 } && codigo.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static string Hash(string valor) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(valor)));

    public static string? UrlDoCardapio(string? baseUrl, Guid loja) =>
        string.IsNullOrWhiteSpace(baseUrl) || baseUrl.StartsWith("__", StringComparison.Ordinal) ? null : $"{baseUrl.TrimEnd('/')}/cardapio/{loja}";

    public static string ComCodigo(string urlDoCardapio, string codigo) => $"{urlDoCardapio}?c={codigo}";

    /// <summary>Troca o link sem código pelo link com código, só onde ele aparece inteiro (não mexe em link que já tem parâmetros ou caminho a mais).</summary>
    public static string TrocarNoTexto(string texto, string urlDoCardapio, string urlComCodigo) =>
        Regex.Replace(texto, Regex.Escape(urlDoCardapio) + @"(?![\w/?#&=%-])", urlComCodigo.Replace("$", "$$"));

    public static string MensagemComLink(string url) => $"Toque aqui para continuar seu pedido: {url}";

    /// <summary>O que o painel vê no lugar do código do cliente.</summary>
    public const string CodigoOculto = "oculto";

    /// <summary>
    /// Esconde o código de acesso do cliente (o parâmetro ?c=… do link do cardápio) de qualquer texto antes de
    /// gravá-lo ou mostrá-lo no painel. O código tem 43 caracteres base64url e nunca deveria ser gravado (segue só
    /// no link enviado ao WhatsApp); um atendente que o visse poderia abrir o cardápio como o cliente. Preserva nulo
    /// e não toca em nada além do valor do c= (o resto do link e do texto fica igual).
    /// </summary>
    public static string? MascararCodigo(string? texto) =>
        string.IsNullOrEmpty(texto) ? texto : Regex.Replace(texto, @"(?<=[?&]c=)[A-Za-z0-9_-]{20,}", CodigoOculto);
}

public interface IClienteLinkCardapioService
{
    /// <summary>Endereço do cardápio da loja sem código (nulo sem Atendimento:CardapioBaseUrl).</summary>
    string? UrlDoCardapio(Guid loja);

    /// <summary>Gera um código novo do cliente da conversa e devolve o link com ele; nulo se não houver cliente ou endereço configurado.</summary>
    Task<string?> GerarLinkParaConversaAsync(Guid loja, Guid conversaId, string origem = "robo");

    /// <summary>Manda "Toque aqui para continuar seu pedido" na conversa. Falso se não foi possível (sem cliente, sem endereço, envio recusado).</summary>
    Task<bool> EnviarNaConversaAsync(Guid loja, Guid conversaId);

    /// <summary>O número pediu o link pelo site há pouco e ainda não recebeu: devolve o texto com o link para o robô mandar agora.</summary>
    Task<string?> TextoDoLinkPendenteAsync(Guid loja, Guid conversaId, string telefone);
}

public sealed class ClienteLinkCardapioService(IClienteLinkCardapioRepository links, ITrackingNoticeSender sender, IConfiguration configuration,
    ILogger<ClienteLinkCardapioService> logger) : IClienteLinkCardapioService
{
    public string? UrlDoCardapio(Guid loja) => ClienteLinkCardapioRules.UrlDoCardapio(configuration["Atendimento:CardapioBaseUrl"], loja);

    public async Task<string?> GerarLinkParaConversaAsync(Guid loja, Guid conversaId, string origem = "robo")
    {
        var url = UrlDoCardapio(loja);
        if (url == null) return null;
        // Toda conversa já tem cadastro mínimo (o ingresso cria o cliente pelo telefone): o código fica ligado a ele.
        var cliente = await links.ObterClienteDaConversaAsync(loja, conversaId);
        if (cliente == null) return null;
        var codigo = ClienteLinkCardapioRules.GerarCodigo();
        await links.CriarAsync(loja, cliente.Value, conversaId, ClienteLinkCardapioRules.Hash(codigo), origem,
            DateTimeOffset.UtcNow.Add(ClienteLinkCardapioRules.ValidadeDoLink), ClienteLinkCardapioRules.ReconhecerVencidoPor);
        return ClienteLinkCardapioRules.ComCodigo(url, codigo);
    }

    public async Task<bool> EnviarNaConversaAsync(Guid loja, Guid conversaId)
    {
        try
        {
            var link = await GerarLinkParaConversaAsync(loja, conversaId, "site");
            if (link == null) return false;
            await sender.SendAsync(conversaId, loja, ClienteLinkCardapioRules.MensagemComLink(link));
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[cardapio] ev=link_nao_enviado conversa={Conversa} loja={Loja}", conversaId, loja);
            return false;
        }
    }

    public async Task<string?> TextoDoLinkPendenteAsync(Guid loja, Guid conversaId, string telefone)
    {
        var variantes = CardapioConfirmacaoRules.VariantesTelefone(telefone);
        if (!await links.ConsumirPendenteAsync(loja, variantes, ClienteLinkCardapioRules.EsperaPelaMensagem)) return null;
        var link = await GerarLinkParaConversaAsync(loja, conversaId, "site");
        return link == null ? null : ClienteLinkCardapioRules.MensagemComLink(link);
    }
}
