using System.Text.Json;
using APIBack.Social.Nucleo;

namespace APIBack.Social.Processamento;

/// <summary>Espelho do JSON Schema gerado de dados-corte.ts. Retorna o primeiro campo inválido.</summary>
public static class DadosCorteValidador
{
    public static void Validar(JsonElement d)
    {
        Objeto(d, "$", ["id", "dur", "ext", "marks", "falas"]);
        Texto(d.GetProperty("id"), "$.id", vazio: false);
        Numero(d.GetProperty("dur"), "$.dur", positivo: true);
        var ext = d.GetProperty("ext"); Objeto(ext, "$.ext", ["antes", "depois"]);
        Numero(ext.GetProperty("antes"), "$.ext.antes"); Numero(ext.GetProperty("depois"), "$.ext.depois");
        Array(d.GetProperty("marks"), "$.marks", (x, p) => { Objeto(x, p, ["k", "s"]); Texto(x.GetProperty("k"), p + ".k", false); Numero(x.GetProperty("s"), p + ".s"); });
        Array(d.GetProperty("falas"), "$.falas", (x, p) =>
        {
            Objeto(x, p, ["s0", "s1", "txt", "quem"]); Numero(x.GetProperty("s0"), p + ".s0"); Numero(x.GetProperty("s1"), p + ".s1");
            if (x.GetProperty("s1").GetDecimal() < x.GetProperty("s0").GetDecimal()) Erro(p + ".s1", "deve ser maior ou igual a s0");
            Texto(x.GetProperty("txt"), p + ".txt"); Texto(x.GetProperty("quem"), p + ".quem", false);
        });
        OpcionalNumero(d, "forte", "$.forte");
        if (d.TryGetProperty("radio", out var radio) && radio.ValueKind != JsonValueKind.Null)
        {
            if (radio.ValueKind != JsonValueKind.Array || radio.GetArrayLength() != 2) Erro("$.radio", "deve conter dois números");
            Numero(radio[0], "$.radio[0]"); Numero(radio[1], "$.radio[1]");
        }
        if (d.TryGetProperty("paradas", out var paradas)) Array(paradas, "$.paradas", (x, p) =>
        {
            Objeto(x, p, ["a", "b", "m"]); Numero(x.GetProperty("a"), p + ".a"); Numero(x.GetProperty("b"), p + ".b"); Texto(x.GetProperty("m"), p + ".m");
            if (x.GetProperty("b").GetDecimal() < x.GetProperty("a").GetDecimal()) Erro(p + ".b", "deve ser maior ou igual a a");
        });
    }

    private static void Objeto(JsonElement x, string p, string[] obrigatorios)
    { if (x.ValueKind != JsonValueKind.Object) Erro(p, "deve ser um objeto"); foreach (var n in obrigatorios) if (!x.TryGetProperty(n, out _)) Erro(p + "." + n, "é obrigatório"); }
    private static void Array(JsonElement x, string p, Action<JsonElement, string> item)
    { if (x.ValueKind != JsonValueKind.Array) Erro(p, "deve ser uma lista"); var i = 0; foreach (var v in x.EnumerateArray()) item(v, $"{p}[{i++}]"); }
    private static void Texto(JsonElement x, string p, bool vazio = true)
    { if (x.ValueKind != JsonValueKind.String || (!vazio && string.IsNullOrWhiteSpace(x.GetString()))) Erro(p, "deve ser texto válido"); }
    private static void Numero(JsonElement x, string p, bool positivo = false)
    { if (x.ValueKind != JsonValueKind.Number || !x.TryGetDecimal(out var n) || n < 0 || (positivo && n <= 0)) Erro(p, positivo ? "deve ser maior que zero" : "deve ser número não negativo"); }
    private static void OpcionalNumero(JsonElement d, string n, string p)
    { if (d.TryGetProperty(n, out var x) && x.ValueKind != JsonValueKind.Null) Numero(x, p); }
    private static void Erro(string campo, string mensagem) => throw new SocialException("DADOS_CORTE_INVALIDOS", $"{campo}: {mensagem}.", 400) { Detalhes = new { campo, mensagem } };
}
