using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace APIBack.Atendimento.Chat;

/// <summary>O que a Meta contou sobre a mídia, a localização ou o contato que chegou. Só metadado: o arquivo é copiado depois.</summary>
public sealed record MidiaRecebida(
    string Tipo, string? Mime, string? Nome, int? DuracaoSegundos, string? Legenda, string? ProvedorMidiaId, string? DadosJson)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly Regex TextoAntigo = new(
        @"^\[(?<tipo>[a-z_]+) recebida: o atendimento automatico ainda nao le este tipo\]$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Texto guardado na conversa: a legenda, quando há, ou a reserva curta ("Foto", "Áudio"...).</summary>
    public string TextoGravado => Legenda ?? TiposDeMidia.Reserva(Tipo);

    /// <summary>Lê a mensagem do webhook (objeto <c>message</c>). Nulo quando não é mídia, localização nem contato.</summary>
    public static MidiaRecebida? Extrair(JsonElement mensagem)
    {
        if (mensagem.ValueKind != JsonValueKind.Object) return null;
        var tipo = Texto(mensagem, "type")?.ToLowerInvariant();
        if (tipo == null) return null;
        if (tipo == "location") return Localizacao(mensagem);
        if (tipo is "contacts" or "contact") return Contatos(mensagem);
        var nosso = tipo switch
        {
            "image" => TiposDeMidia.Imagem,
            "audio" or "voice" => TiposDeMidia.Audio,
            "video" => TiposDeMidia.Video,
            "document" => TiposDeMidia.Arquivo,
            "sticker" => TiposDeMidia.Figurinha,
            _ => null,
        };
        if (nosso == null || !mensagem.TryGetProperty(tipo, out var midia) || midia.ValueKind != JsonValueKind.Object) return null;

        var id = Texto(midia, "id");
        int? duracao = midia.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var s) && s is > 0 and < 86_400 ? s : null;
        return new MidiaRecebida(nosso, LimparMime(Texto(midia, "mime_type")), LimparNome(Texto(midia, "filename")), duracao,
            Cortar(Texto(midia, "caption"), 4000), id, null);
    }

    /// <summary>Mensagem antiga ("[audio recebida: ...]") continua legível; as demais passam iguais.</summary>
    public static string TextoLegivel(string? conteudo)
    {
        if (string.IsNullOrEmpty(conteudo)) return string.Empty;
        var achou = TextoAntigo.Match(conteudo);
        if (!achou.Success) return conteudo;
        return achou.Groups["tipo"].Value switch
        {
            "image" => TiposDeMidia.Reserva(TiposDeMidia.Imagem),
            "audio" or "voice" => TiposDeMidia.Reserva(TiposDeMidia.Audio),
            "video" => TiposDeMidia.Reserva(TiposDeMidia.Video),
            "document" => TiposDeMidia.Reserva(TiposDeMidia.Arquivo),
            "sticker" => TiposDeMidia.Reserva(TiposDeMidia.Figurinha),
            "location" => TiposDeMidia.Reserva(TiposDeMidia.Local),
            "contacts" or "contact" => TiposDeMidia.Reserva(TiposDeMidia.Contato),
            "reaction" => "Reação",
            _ => "Mensagem que o WhatsApp não mostra aqui",
        };
    }

    public static LocalDto? Local(string? dadosJson)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dadosJson)) return null;
            using var doc = JsonDocument.Parse(dadosJson);
            var r = doc.RootElement;
            return Numero(r, "lat") is { } lat && Numero(r, "lng") is { } lng ? new LocalDto(lat, lng, Texto(r, "nome"), Texto(r, "endereco")) : null;
        }
        catch (JsonException) { return null; }
    }

    public static ContatoDto? Contato(string? dadosJson)
    {
        try { return string.IsNullOrWhiteSpace(dadosJson) ? null : JsonSerializer.Deserialize<ContatoDto>(dadosJson, Json); }
        catch (JsonException) { return null; }
    }

    private static MidiaRecebida? Localizacao(JsonElement mensagem)
    {
        if (!mensagem.TryGetProperty("location", out var l) || l.ValueKind != JsonValueKind.Object) return null;
        if (Numero(l, "latitude") is not { } lat || Numero(l, "longitude") is not { } lng || lat is < -90 or > 90 || lng is < -180 or > 180) return null;
        var dados = JsonSerializer.Serialize(new LocalDto(lat, lng, Cortar(Texto(l, "name"), 200), Cortar(Texto(l, "address"), 300)), Json);
        return new MidiaRecebida(TiposDeMidia.Local, null, null, null, null, null, dados);
    }

    private static MidiaRecebida? Contatos(JsonElement mensagem)
    {
        if (!mensagem.TryGetProperty("contacts", out var lista) || lista.ValueKind != JsonValueKind.Array || lista.GetArrayLength() == 0) return null;
        var primeiro = lista[0];
        var nome = primeiro.ValueKind == JsonValueKind.Object && primeiro.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.Object
            ? Texto(n, "formatted_name") ?? Texto(n, "first_name") : null;
        var telefones = new List<string>();
        if (primeiro.ValueKind == JsonValueKind.Object && primeiro.TryGetProperty("phones", out var fones) && fones.ValueKind == JsonValueKind.Array)
            telefones.AddRange(fones.EnumerateArray().Select(f => Cortar(Texto(f, "phone") ?? Texto(f, "wa_id"), 40)).OfType<string>().Distinct().Take(5));
        if (nome == null && telefones.Count == 0) return null;
        return new MidiaRecebida(TiposDeMidia.Contato, null, null, null, null, null, JsonSerializer.Serialize(new ContatoDto(Cortar(nome, 120), telefones), Json));
    }

    // "audio/ogg; codecs=opus" vira "audio/ogg".
    private static string? LimparMime(string? valor)
    {
        var limpo = valor?.Split(';')[0].Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(limpo) || limpo.Length > 100 || !limpo.Contains('/') ? null : limpo;
    }

    private static string? LimparNome(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = new string(valor.Replace('\\', '/').Split('/')[^1].Where(c => !char.IsControl(c)).ToArray()).Trim();
        return limpo.Length == 0 ? null : limpo.Length <= 160 ? limpo : limpo[^160..];
    }

    private static string? Cortar(string? texto, int max)
    {
        var limpo = texto?.Trim();
        return string.IsNullOrEmpty(limpo) ? null : limpo.Length <= max ? limpo : limpo[..max];
    }

    private static string? Texto(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Numero(JsonElement e, string nome)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nome, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d)) return d;
        return v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && double.IsFinite(d) ? d : null;
    }
}

/// <summary>Reação que o cliente mandou: emoji vazio = ele tirou.</summary>
public sealed record ReacaoRecebida(string ProvedorMensagemId, string Emoji)
{
    public static ReacaoRecebida? Extrair(JsonElement mensagem)
    {
        if (mensagem.ValueKind != JsonValueKind.Object || !mensagem.TryGetProperty("type", out var tipo) || tipo.ValueKind != JsonValueKind.String || tipo.GetString() != "reaction") return null;
        if (!mensagem.TryGetProperty("reaction", out var r) || r.ValueKind != JsonValueKind.Object) return null;
        if (!r.TryGetProperty("message_id", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString())) return null;
        var emoji = r.TryGetProperty("emoji", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()!.Trim() : string.Empty;
        return new ReacaoRecebida(id.GetString()!, emoji.Length <= ReacaoRegras.MaximoDeCaracteres ? emoji : string.Empty);
    }

    /// <summary>Id (da Meta) da mensagem que o cliente citou ao responder.</summary>
    public static string? Citada(JsonElement mensagem) =>
        mensagem.ValueKind == JsonValueKind.Object && mensagem.TryGetProperty("context", out var c) && c.ValueKind == JsonValueKind.Object
        && c.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(id.GetString()) && id.GetString()!.Length <= 400
            ? id.GetString() : null;
}
