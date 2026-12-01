using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using APIBack.Service;

namespace APIBack.Mesas.Garcom;

/// <summary>O que o aviso diz, para quem e como vibra. Puro, sem banco.</summary>
public static partial class GarcomPushRegras
{
    /// <summary>Tipos que viram push; os outros só mudam a tela.</summary>
    public static readonly string[] Tipos = { "pronto", "chamado", "pedido", "conta", "autorizacao" };

    /// <summary>Tipos com vibração própria que a pessoa liga e desliga em Eu.</summary>
    public static readonly string[] ComVibracao = { "pronto", "chamado", "pedido" };

    /// <summary>Prato pronto: 2 curtas · cliente chamou: 1 longa · pedido do celular: 3 curtas (igual ao app).</summary>
    public static int[] Vibracao(string tipo) => tipo switch
    {
        "pronto" => new[] { 110, 90, 110 },
        "chamado" => new[] { 650 },
        "pedido" => new[] { 110, 80, 110, 80, 110 },
        _ => new[] { 110 }
    };

    /// <summary>Canal do Android: um por tipo, com e sem vibração (o app cria os mesmos nomes).</summary>
    public static string Canal(string tipo, bool vibra) =>
        $"garcom-{(ComVibracao.Contains(tipo) ? tipo : "geral")}-{(vibra ? "vibra" : "quieto")}-v1";

    public static (string Titulo, string Texto) Mensagem(string tipo, string? mesa, string? detalhe)
    {
        var m = string.IsNullOrWhiteSpace(mesa) ? "Sua mesa" : "Mesa " + mesa;
        var tem = !string.IsNullOrWhiteSpace(detalhe);
        return tipo switch
        {
            "pronto" => ($"{m}: {(tem ? detalhe : "prato")} pronto", "Toque para ver o que levar."),
            "chamado" => ($"{m} chamou", tem ? detalhe! : "Toque para atender."),
            "pedido" => ($"{m}: pedido novo", "Toque para conferir."),
            "conta" => ($"{m} pediu a conta", "Toque para ver a mesa."),
            _ => ("Pedido de autorização", tem ? detalhe! : "A equipe espera a sua resposta.")
        };
    }

    /// <summary>Em pausa só chega o que é urgente: cliente chamando, pedido e conta.</summary>
    public static bool ChegaEmPausa(string tipo) => tipo is "chamado" or "pedido" or "conta";

    [GeneratedRegex(@"^(ExponentPushToken|ExpoPushToken)\[[A-Za-z0-9_-]{10,200}\]$")]
    private static partial Regex TokenExpo();

    public static bool TokenExpoValido(string? token) => token is not null && TokenExpo().IsMatch(token);

    public static string TokenWeb(string endpoint) => "web:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));

    /// <summary>Chave da linha, ou null se o aparelho não é válido.</summary>
    public static string? Token(GarcomPushRequest req)
    {
        if (TokenExpoValido(req.Token)) return req.Token;
        if (string.IsNullOrWhiteSpace(req.Endpoint) || req.Keys is not { P256dh: { } p, Auth: { } a }) return null;
        return WebOfferPushService.ValidSubscription(new WebPushRegistration(req.Endpoint, new WebPushKeys(p, a))) ? TokenWeb(req.Endpoint) : null;
    }
}
