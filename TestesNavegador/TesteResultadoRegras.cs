using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace APIBack.TestesNavegador;

/// <summary>Um caminho testado no navegador: o que aconteceu, a prova de cada passo e o que o dono anotou ou aprovou.</summary>
public sealed class TesteResultadoDto
{
    public string Modulo { get; set; } = "";
    public string Caminho { get; set; } = "";
    public string Situacao { get; set; } = "";
    public DateTimeOffset? Quando { get; set; }
    public string? Versao { get; set; }
    public string? Loja { get; set; }
    public JsonElement Passos { get; set; }
    public string? Defeito { get; set; }
    public string? Observacao { get; set; }
    public DateTimeOffset? OkDoDonoEm { get; set; }
    public int? OkDoDonoPor { get; set; }
    public string Origem { get; set; } = "dono";
    public DateTimeOffset AtualizadoEm { get; set; }
    public int? AtualizadoPor { get; set; }
}

/// <summary>
/// Gravar um caminho. Campo nulo mantém o que já está gravado; texto vazio apaga (defeito, observação, versão, loja).
/// Assim a IA pode regravar o teste sem apagar a observação do dono, e o dono pode mudar a situação sem apagar os passos.
/// </summary>
public sealed class SalvarTesteResultadoRequest
{
    public string? Situacao { get; set; }
    public DateTimeOffset? Quando { get; set; }
    public string? Versao { get; set; }
    public string? Loja { get; set; }
    public JsonElement? Passos { get; set; }
    public string? Defeito { get; set; }
    public string? Observacao { get; set; }
    /// <summary>
    /// "ia" quando vem do teste no navegador; "dono" quando é edição na tela. "recado" (envio sem login) só é gravado pelo
    /// POST api/testes/recado: aqui é recusado.
    /// </summary>
    public string? Origem { get; set; }
}

public sealed class SalvarLoteRequest
{
    public Dictionary<string, SalvarTesteResultadoRequest>? Caminhos { get; set; }
}

public sealed class DarOkRequest
{
    public bool Ok { get; set; } = true;
}

public sealed class TesteResultadoException : Exception
{
    public TesteResultadoException(string message, int status = 400) : base(message) => Status = status;
    public int Status { get; }
}

/// <summary>Validação pura (sem banco) do que chega na Gestão > Testes.</summary>
public static class TesteResultadoRegras
{
    public static readonly IReadOnlySet<string> Situacoes = new HashSet<string>(StringComparer.Ordinal) { "passou", "defeito", "testando", "bloqueado" };
    public const int MaxTexto = 4000;
    public const int MaxPassos = 100;
    public const int MaxPassosBytes = 64 * 1024;
    public const int MaxLote = 500;

    private static readonly Regex Id = new("^[a-z0-9][a-z0-9-]{0,79}$", RegexOptions.CultureInvariant);
    private static readonly Regex Versao = new("^[0-9a-f]{4,40}$", RegexOptions.CultureInvariant);

    public static bool IdValido(string? valor) => valor is not null && Id.IsMatch(valor);

    public static void ValidarIds(string modulo, string caminho)
    {
        if (!IdValido(modulo)) throw new TesteResultadoException("Módulo inválido.");
        if (!IdValido(caminho)) throw new TesteResultadoException("Caminho inválido.");
    }

    /// <summary>Confere o pedido e devolve os passos já em JSON (ou nulo para manter os gravados).</summary>
    public static string? Validar(SalvarTesteResultadoRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Situacao) || !Situacoes.Contains(req.Situacao))
            throw new TesteResultadoException("Situação inválida: use passou, defeito, testando ou bloqueado.");
        if (req.Origem is not null && req.Origem is not ("ia" or "dono"))
            throw new TesteResultadoException("Origem inválida: use ia ou dono.");
        if (req.Defeito?.Length > MaxTexto) throw new TesteResultadoException($"O defeito passa de {MaxTexto} caracteres.");
        if (req.Observacao?.Length > MaxTexto) throw new TesteResultadoException($"A observação passa de {MaxTexto} caracteres.");
        if (req.Loja?.Length > 200) throw new TesteResultadoException("Nome da loja longo demais.");
        if (!string.IsNullOrEmpty(req.Versao) && !Versao.IsMatch(req.Versao)) throw new TesteResultadoException("Versão inválida: use o hash do commit.");
        if (req.Passos is not { } passos || passos.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (passos.ValueKind != JsonValueKind.Array) throw new TesteResultadoException("Passos precisa ser uma lista.");
        if (passos.GetArrayLength() > MaxPassos) throw new TesteResultadoException($"Mais de {MaxPassos} passos.");
        var json = passos.GetRawText();
        if (json.Length > MaxPassosBytes) throw new TesteResultadoException("Passos grandes demais.");
        return json;
    }

    /// <summary>Texto opcional: nulo mantém, vazio apaga. Devolve (manter, valor).</summary>
    public static (bool Manter, string? Valor) Texto(string? valor) =>
        valor is null ? (true, null) : (false, string.IsNullOrWhiteSpace(valor) ? null : valor.Trim());

    /// <summary>
    /// O ok do dono vale para o teste que ele viu: cai se o caminho deixa de ter passado ou se foi testado de novo em outra versão.
    /// </summary>
    public static bool MantemOk(string situacaoAntes, string? versaoAntes, string situacaoNova, string? versaoNova) =>
        situacaoAntes == "passou" && situacaoNova == "passou" && string.Equals(versaoAntes, versaoNova, StringComparison.Ordinal);
}
