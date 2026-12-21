using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace APIBack.Service
{
    /// <summary>Um campo a gravar e a linha que entra no histórico.</summary>
    public sealed record MudancaManual(string Chave, string ValorJson, string Titulo, string? Detalhe, string Tipo);

    public sealed record ErroDeCampoDto(string Campo, string Mensagem);

    /// <summary>O corpo do PUT /api/gestao/app-motoboy/manual: só os campos que mudaram.</summary>
    public static partial class AppMotoboyRegras
    {
        public const int LimiteDeNovidades = 500;

        private static readonly string[] Fases = { "Desenvolvimento", "Teste interno", "Teste fechado", "Pedido de produção", "Na Play Store" };

        private static readonly Dictionary<string, string> NomesDosLugares = new(StringComparer.Ordinal)
        {
            ["expo"] = "no Expo", ["interno"] = "no teste interno", ["fechado"] = "no teste fechado",
            ["producao"] = "na produção", ["web"] = "na web",
        };

        private sealed class CampoInvalido(string campo, string mensagem) : Exception(mensagem)
        {
            public string Campo { get; } = campo;
        }

        public static (IReadOnlyList<MudancaManual> Mudancas, ErroDeCampoDto? Erro) LerManual(JsonElement corpo, DateOnly hoje)
        {
            var mudancas = new List<MudancaManual>();
            try
            {
                Objeto(corpo, "corpo");
                foreach (var campo in corpo.EnumerateObject())
                    Ler(campo.Name, campo.Value, hoje, mudancas);
                if (mudancas.Count == 0) throw new CampoInvalido("corpo", "Nada para salvar.");
                return (mudancas, null);
            }
            catch (CampoInvalido ex)
            {
                return (Array.Empty<MudancaManual>(), new ErroDeCampoDto(ex.Campo, ex.Message));
            }
        }

        private static void Ler(string campo, JsonElement v, DateOnly hoje, List<MudancaManual> saida)
        {
            void Gravar(string chave, object? valor, string titulo, string? detalhe = null, string tipo = "manual") =>
                saida.Add(new(chave, JsonSerializer.Serialize(valor), titulo, detalhe, tipo));

            switch (campo)
            {
                case "fase":
                {
                    var fase = Inteiro(v, campo, 1, 5, "A fase vai de 1 a 5.") ?? throw new CampoInvalido(campo, "A fase vai de 1 a 5.");
                    Gravar(campo, fase, $"Fase: {Fases[fase - 1]}", tipo: "fase");
                    break;
                }
                case "testadores":
                {
                    var n = Inteiro(v, campo, 0, 10000, "Diga um número de pessoas, de 0 em diante.");
                    Gravar(campo, n, $"Testadores no teste fechado: {Ou(n)}");
                    break;
                }
                case "diasSeguidos":
                {
                    var n = Inteiro(v, campo, 0, 10000, "Diga um número de dias, de 0 em diante.");
                    Gravar(campo, n, $"Dias seguidos com 12 ou mais: {Ou(n)}");
                    break;
                }
                case "dataDoDecimoSegundo":
                {
                    var dia = Dia(v, campo, hoje);
                    Gravar(campo, dia?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        $"Dia em que a 12ª pessoa entrou: {(dia is { } d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "apagado")}");
                    break;
                }
                case "versaoPorLugar":
                {
                    Objeto(v, campo);
                    foreach (var lugar in v.EnumerateObject())
                    {
                        var onde = $"{campo}.{lugar.Name}";
                        if (!NomesDosLugares.TryGetValue(lugar.Name, out var nome)) throw new CampoInvalido(onde, "Lugar desconhecido.");
                        Objeto(lugar.Value, onde);
                        var versao = lugar.Value.TryGetProperty("versao", out var pv) ? Texto(pv, $"{onde}.versao", 20) : null;
                        versao = string.IsNullOrWhiteSpace(versao) ? null : versao.Trim();
                        if (versao != null && lugar.Name != "web" && !NumeroDeVersao().IsMatch(versao))
                            throw new CampoInvalido($"{onde}.versao", "Use o número da versão, como 9 (ou 8? se não tiver certeza).");
                        var data = lugar.Value.TryGetProperty("data", out var pd) ? Dia(pd, $"{onde}.data", hoje) : null;
                        Gravar($"versao:{lugar.Name}",
                            new { versao, data = data?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                            versao == null ? $"Versão {nome}: apagada" : $"Versão {nome}: {versao}",
                            data is { } d ? $"Desde {d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}." : null);
                    }
                    break;
                }
                case "passoDoDonoFeito":
                {
                    Objeto(v, campo);
                    if (!v.TryGetProperty("indice", out var i) || i.ValueKind != JsonValueKind.Number || !i.TryGetInt32(out var indice)
                        || indice < 0 || indice >= PassosDoDono.Length)
                        throw new CampoInvalido($"{campo}.indice", "Passo desconhecido.");
                    var feito = v.TryGetProperty("feito", out var f) ? Sim(f, $"{campo}.feito") : throw new CampoInvalido($"{campo}.feito", "Diga sim ou não.");
                    Gravar($"passo:{indice}", feito, $"{(feito ? "Passo feito" : "Passo reaberto")}: {PassosDoDono[indice].Titulo}");
                    break;
                }
                case "pendenciasPlayConsole":
                {
                    if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() > 30)
                        throw new CampoInvalido(campo, "Mande a lista de pendências (até 30).");
                    var lista = new List<object>();
                    var abertas = new List<string>();
                    foreach (var item in v.EnumerateArray())
                    {
                        Objeto(item, campo);
                        var titulo = item.TryGetProperty("titulo", out var t) ? Texto(t, $"{campo}.titulo", 120)?.Trim() : null;
                        if (string.IsNullOrEmpty(titulo)) throw new CampoInvalido($"{campo}.titulo", "Escreva qual é a pendência.");
                        var resolvida = item.TryGetProperty("resolvida", out var r) ? Sim(r, $"{campo}.resolvida")
                            : throw new CampoInvalido($"{campo}.resolvida", "Diga sim ou não.");
                        lista.Add(new { titulo, resolvida });
                        if (!resolvida) abertas.Add(titulo);
                    }
                    Gravar("pendencias", lista, $"Pendências do Play Console: {abertas.Count} em aberto",
                        abertas.Count == 0 ? null : string.Join("; ", abertas));
                    break;
                }
                case "textoNovidades":
                {
                    var texto = Texto(v, campo, int.MaxValue) ?? "";
                    // Conta letras como a tela conta (um emoji é uma só).
                    if (texto.EnumerateRunes().Count() > LimiteDeNovidades)
                        throw new CampoInvalido(campo, $"O texto passa de {LimiteDeNovidades} letras.");
                    Gravar(campo, texto, "Texto de novidades editado");
                    break;
                }
                case "versaoMinima":
                {
                    var versao = Texto(v, campo, 6)?.Trim();
                    if (string.IsNullOrEmpty(versao)) versao = null;
                    else if (LerVersao(versao) is not { Incerta: false }) throw new CampoInvalido(campo, "Use o número da versão, como 9.");
                    Gravar(campo, versao, versao == null ? "Versão mínima apagada" : $"Versão mínima: {versao}");
                    break;
                }
                case "producaoLiberada":
                {
                    var sim = Sim(v, campo);
                    Gravar(campo, sim, sim ? "Produção marcada como liberada" : "Produção marcada como não liberada");
                    break;
                }
                case "envioDestino":
                {
                    var destino = Texto(v, campo, 20);
                    var nome = destino switch
                    {
                        null => "não informado", "internal" => "teste interno", "alpha" => "teste fechado", "production" => "produção",
                        _ => throw new CampoInvalido(campo, "O destino é internal, alpha ou production."),
                    };
                    Gravar(campo, destino, $"Destino do envio de versões: {nome}");
                    break;
                }
                case "avisos":
                {
                    Objeto(v, campo);
                    if (v.TryGetProperty("regras", out var regras))
                    {
                        if (regras.ValueKind != JsonValueKind.Array) throw new CampoInvalido($"{campo}.regras", "Mande a lista de regras.");
                        foreach (var item in regras.EnumerateArray())
                        {
                            Objeto(item, $"{campo}.regras");
                            var id = item.TryGetProperty("id", out var i) ? Texto(i, $"{campo}.regras.id", 40) : null;
                            var regra = RegrasDeAviso.FirstOrDefault(r => r.Id == id);
                            if (regra.Id == null) throw new CampoInvalido($"{campo}.regras.id", "Regra de aviso desconhecida.");
                            var ligado = item.TryGetProperty("ligado", out var l) ? Sim(l, $"{campo}.regras.ligado")
                                : throw new CampoInvalido($"{campo}.regras.ligado", "Diga sim ou não.");
                            Gravar($"aviso:{regra.Id}", ligado, $"Aviso {(ligado ? "ligado" : "desligado")}: {regra.Titulo}");
                        }
                    }
                    if (v.TryGetProperty("canal", out var c))
                    {
                        var canal = Texto(c, $"{campo}.canal", 20);
                        if (canal == null || !Canais.Contains(canal)) throw new CampoInvalido($"{campo}.canal", "Canal de aviso desconhecido.");
                        Gravar("avisoCanal", canal, "Canal dos avisos: " + (canal == "painel" ? "só no painel"
                            : canal == "painelWhatsapp" ? "painel e WhatsApp" : "painel e e-mail"));
                    }
                    break;
                }
                default:
                    throw new CampoInvalido(campo, "Campo desconhecido.");
            }
        }

        private static string Ou(int? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "não informado";

        private static void Objeto(JsonElement v, string campo)
        {
            if (v.ValueKind != JsonValueKind.Object) throw new CampoInvalido(campo, "Formato inválido.");
        }

        private static int? Inteiro(JsonElement v, string campo, int minimo, int maximo, string mensagem)
        {
            if (v.ValueKind == JsonValueKind.Null) return null;
            return v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n >= minimo && n <= maximo
                ? n : throw new CampoInvalido(campo, mensagem);
        }

        private static string? Texto(JsonElement v, string campo, int maximo)
        {
            if (v.ValueKind == JsonValueKind.Null) return null;
            if (v.ValueKind != JsonValueKind.String) throw new CampoInvalido(campo, "Mande um texto.");
            var texto = v.GetString()!;
            return texto.Length <= maximo ? texto : throw new CampoInvalido(campo, $"Texto grande demais (até {maximo} letras).");
        }

        private static bool Sim(JsonElement v, string campo) => v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new CampoInvalido(campo, "Diga sim ou não."),
        };

        /// <summary>Aceita "2026-12-20" ou uma data ISO com hora (vale o dia no fuso da loja). Nunca no futuro.</summary>
        private static DateOnly? Dia(JsonElement v, string campo, DateOnly hoje)
        {
            var texto = Texto(v, campo, 40);
            if (string.IsNullOrWhiteSpace(texto)) return null;
            DateOnly dia;
            if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dia))
            {
                if (!DataComHora().IsMatch(texto)
                    || !DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instante))
                    throw new CampoInvalido(campo, "Data inválida.");
                dia = DiaEm(instante, HorarioRegras.ResolverFuso(null));
            }
            return dia <= hoje ? dia : throw new CampoInvalido(campo, "A data não pode ser no futuro.");
        }

        [GeneratedRegex(@"^\d{1,6}\??$")]
        private static partial Regex NumeroDeVersao();

        [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T")]
        private static partial Regex DataComHora();
    }
}
