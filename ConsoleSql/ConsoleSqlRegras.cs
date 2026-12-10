using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace APIBack.ConsoleSql;

/// <summary>Configuração do recurso Gestão > Banco. Desligado por padrão.</summary>
public sealed class ConsoleSqlOptions
{
    public const string Secao = "ConsoleSql";
    public const int ChaveMinima = 32;

    public bool Habilitado { get; set; }
    /// <summary>Assina número e autorizações e é exigida no primeiro cadastro do número. Nunca vai para o banco.</summary>
    public string? ChaveSeguranca { get; set; }

    public bool ChaveOk => !string.IsNullOrWhiteSpace(ChaveSeguranca) && ChaveSeguranca.Trim().Length >= ChaveMinima;
}

/// <summary>Erro com a explicação que a tela mostra: o que foi barrado, por qual regra e como liberar.</summary>
public sealed class ConsoleSqlException(string codigo, string mensagem, int status = 400) : Exception(mensagem)
{
    public string Codigo { get; } = codigo;
    public int Status { get; } = status;
}

public static partial class ConsoleSqlRegras
{
    public static readonly TimeSpan ValidadeAutorizacao = TimeSpan.FromHours(2);
    public static readonly TimeSpan ValidadeCodigo = TimeSpan.FromMinutes(5);
    public const int LinhasPadrao = 1000, LinhasMaximo = 10_000;
    public const int SegundosPadrao = 60, SegundosMaximo = 300;
    public const int ScriptMaximo = 500_000;
    public const int CelulaMaxima = 2_000_000, RespostaMaxima = 10_000_000;
    public const string PrefixoCodigo = "ZIPPY-SQL";

    [GeneratedRegex(@"(senha|passw|secret|segredo|cifrad|encrypted|api_?key|private_?key|webhook_chave|(^|_)(p256dh|auth)$|(^|_)(codigo|recuperacao|pin)_hash$|(^|_)pin$|(^|_)token($|_(?!.*(_em|_at|_at_utc)$)))", RegexOptions.IgnoreCase)]
    private static partial Regex NomeSensivel();

    /// <summary>Coluna que o modo de leitura não pode ver. Vale para o nome; o banco nega a coluna, então apelido não contorna.</summary>
    public static bool ColunaSensivel(string coluna) => NomeSensivel().IsMatch(coluna);

    public static string Hmac(string chave, params string[] partes) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(chave), Encoding.UTF8.GetBytes(string.Join('\n', partes))));

    public static bool Igual(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    public static string NovoToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public static string NovoCodigo() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static string NovaRecuperacao()
    {
        const string letras = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var c = Enumerable.Range(0, 20).Select(_ => letras[RandomNumberGenerator.GetInt32(letras.Length)]).ToArray();
        return string.Join('-', Enumerable.Range(0, 4).Select(i => new string(c, i * 5, 5)));
    }

    public static string NormalizarRecuperacao(string? codigo) =>
        new string((codigo ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>Só dígitos, com DDI 55 e sem o nono dígito: a Meta manda o remetente brasileiro das duas formas.</summary>
    public static string NormalizarTelefone(string? telefone)
    {
        var d = new string((telefone ?? "").Where(char.IsDigit).ToArray());
        if (d.Length is 10 or 11) d = "55" + d;
        if (d.Length == 13 && d.StartsWith("55", StringComparison.Ordinal) && d[4] == '9') d = d.Remove(4, 1);
        return d;
    }

    /// <summary>Número como a pessoa digitou, com DDI (mantém o nono dígito, para o envio).</summary>
    public static string TelefoneE164(string? telefone)
    {
        var d = new string((telefone ?? "").Where(char.IsDigit).ToArray());
        if (d.Length is 10 or 11) d = "55" + d;
        if (d.Length is < 12 or > 15) throw new ConsoleSqlException("TELEFONE_INVALIDO", "Informe o número com DDD, por exemplo 34 99999-0000.");
        return "+" + d;
    }

    public static string Mascarar(string telefone) =>
        telefone.Length < 8 ? "••••" : $"{telefone[..5]}•••••{telefone[^4..]}";

    [GeneratedRegex(@"^\s*(?:ZIPPY[-\s]?SQL[\s:]*)?(\d{6})\s*[.!]?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex MensagemDeCodigo();

    /// <summary>O código de 6 dígitos de uma mensagem "ZIPPY-SQL 123456" (ou só os dígitos); nulo se for outra coisa.</summary>
    public static string? CodigoDaMensagem(string? texto)
    {
        var m = MensagemDeCodigo().Match(texto ?? "");
        return m.Success ? m.Groups[1].Value : null;
    }
}
