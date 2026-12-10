using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace APIBack.TestesNavegador;

/// <summary>Um caminho do bloco já conferido, pronto para gravar (origem "recado").</summary>
public sealed record TesteRecadoItem(string Modulo, string Caminho, SalvarTesteResultadoRequest Req, string? Passos);

/// <summary>Caminho que não entrou e por quê. Status 409 = tem o ok do dono; 400 = o bloco veio errado.</summary>
public sealed record TesteRecadoRecusa(string? Modulo, string? Caminho, string Motivo, int Status = 400);

/// <summary>
/// Resposta do recado: só quantos gravou e quais recusou. Nunca devolve o que está guardado (o envio não tem login).
/// </summary>
public sealed record TesteRecadoResposta(int Gravados, IReadOnlyList<string> Caminhos, IReadOnlyList<TesteRecadoRecusa> Recusados);

/// <summary>
/// POST api/testes/recado (sem login): lê o bloco <c>zippy_resultado</c> (formato em zippy-admin/testes/TESTAR.md,
/// "No fim: o resultado para colar") e decide o que grava. Puro: sem banco.
/// </summary>
public static class TesteRecadoRegras
{
    public const int MaxBytes = 256 * 1024;
    public const int MaxCaminhos = 100;
    /// <summary>A observação vai crescendo a cada envio; acima disto o dono resume pela tela.</summary>
    public const int MaxObservacaoAcumulada = TesteResultadoRegras.MaxTexto * 4;
    public const string Origem = "recado";
    public const string MotivoOk = "O caminho tem o ok do dono: um envio sem login não altera. Peça ao dono para tirar o ok, se for o caso.";

    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    /// <summary>
    /// Lê o bloco inteiro. Erro no bloco (não é o resultado, passa do limite) lança <see cref="TesteResultadoException"/>;
    /// erro num caminho só recusa aquele caminho.
    /// </summary>
    public static (List<TesteRecadoItem> Itens, List<TesteRecadoRecusa> Recusados) Ler(JsonElement raiz)
    {
        if (raiz.ValueKind != JsonValueKind.Object) throw new TesteResultadoException("O corpo precisa ser o bloco zippy_resultado (um objeto JSON).");
        if (!raiz.TryGetProperty("zippy_resultado", out var marca) || marca.ValueKind != JsonValueKind.Number || !marca.TryGetInt32(out var v) || v != 1)
            throw new TesteResultadoException("Falta \"zippy_resultado\": 1. Este bloco não é o resultado de um teste do ZippyGo.");
        if (!raiz.TryGetProperty("modulos", out var modulos) || modulos.ValueKind != JsonValueKind.Object)
            throw new TesteResultadoException("Falta \"modulos\" com os caminhos testados.");

        var total = 0;
        foreach (var m in modulos.EnumerateObject())
            if (m.Value.ValueKind == JsonValueKind.Object) foreach (var _ in m.Value.EnumerateObject()) total++;
        if (total == 0) throw new TesteResultadoException("O bloco não tem nenhum caminho.");
        if (total > MaxCaminhos) throw new TesteResultadoException($"O bloco tem {total} caminhos; o limite é {MaxCaminhos} por envio.");

        var geral = (Quando: Lido(() => Data(raiz, "quando")), Versao: Lido(() => Texto(raiz, "versao")), Loja: Lido(() => Texto(raiz, "loja")));
        var itens = new List<TesteRecadoItem>();
        var recusados = new List<TesteRecadoRecusa>();
        foreach (var m in modulos.EnumerateObject())
        {
            if (!TesteResultadoRegras.IdValido(m.Name)) { recusados.Add(new(m.Name, null, "Módulo inválido.")); continue; }
            if (m.Value.ValueKind != JsonValueKind.Object) { recusados.Add(new(m.Name, null, "O módulo precisa ser um objeto com os caminhos.")); continue; }
            foreach (var c in m.Value.EnumerateObject())
            {
                try
                {
                    if (!TesteResultadoRegras.IdValido(c.Name)) throw new TesteResultadoException("Caminho inválido.");
                    if (c.Value.ValueKind != JsonValueKind.Object) throw new TesteResultadoException("O caminho precisa ser um objeto.");
                    var o = c.Value;
                    var req = new SalvarTesteResultadoRequest
                    {
                        Situacao = Texto(o, "situacao"),
                        Quando = Tem(o, "quando") ? Data(o, "quando") : geral.Quando.Valor(),
                        Versao = Tem(o, "versao") ? Texto(o, "versao") : geral.Versao.Valor(),
                        Loja = Tem(o, "loja") ? Texto(o, "loja") : geral.Loja.Valor(),
                        Passos = o.TryGetProperty("passos", out var p) ? p.Clone() : null,
                        Defeito = Texto(o, "defeito"),
                        // Vazio não apaga: a observação do recado só acrescenta.
                        Observacao = string.IsNullOrWhiteSpace(Texto(o, "observacao")) ? null : Texto(o, "observacao")!.Trim(),
                    };
                    var passos = TesteResultadoRegras.Validar(req);
                    req.Origem = Origem;
                    itens.Add(new(m.Name, c.Name, req, passos));
                }
                catch (TesteResultadoException ex)
                {
                    recusados.Add(new(m.Name, c.Name, ex.Message));
                }
            }
        }
        return (itens, recusados);
    }

    /// <summary>
    /// O que de fato vai para o banco, dado o que já está gravado. Caminho com o ok do dono é recusado (409); a observação
    /// é acrescentada com a data, nunca substitui. Devolve o pedido ajustado ou a recusa.
    /// </summary>
    public static (SalvarTesteResultadoRequest? Req, TesteRecadoRecusa? Recusa) Decidir(TesteRecadoItem item, DateTimeOffset? okDoDonoEm, string? observacaoAntes, DateTimeOffset agora)
    {
        if (okDoDonoEm is not null) return (null, new(item.Modulo, item.Caminho, MotivoOk, 409));
        var req = item.Req;
        // null mantém a observação gravada (regra da store); só muda quando o recado traz uma.
        var observacao = req.Observacao is null ? null : Acrescentar(observacaoAntes, req.Observacao, agora);
        if (observacao?.Length > MaxObservacaoAcumulada)
            return (null, new(item.Modulo, item.Caminho, $"A observação acumulada passaria de {MaxObservacaoAcumulada} caracteres; o dono precisa resumir pela tela."));
        return (new SalvarTesteResultadoRequest
        {
            Situacao = req.Situacao, Quando = req.Quando, Versao = req.Versao, Loja = req.Loja, Passos = req.Passos,
            Defeito = req.Defeito, Observacao = observacao, Origem = Origem,
        }, null);
    }

    /// <summary>"antes" + nova linha "[10/12/2026 14:32] texto" (horário de Brasília).</summary>
    public static string Acrescentar(string? antes, string nova, DateTimeOffset agora)
    {
        var linha = $"[{agora.ToOffset(Brasilia).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}] {nova.Trim()}";
        return string.IsNullOrWhiteSpace(antes) ? linha : $"{antes.TrimEnd()}\n{linha}";
    }

    private static bool Tem(JsonElement o, string nome) => o.TryGetProperty(nome, out var v) && v.ValueKind != JsonValueKind.Null;

    private static string? Texto(JsonElement o, string nome)
    {
        if (!o.TryGetProperty(nome, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind != JsonValueKind.String) throw new TesteResultadoException($"\"{nome}\" precisa ser texto.");
        return v.GetString();
    }

    private static DateTimeOffset? Data(JsonElement o, string nome)
    {
        var s = Texto(o, nome);
        if (s is null) return null;
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
            ? d : throw new TesteResultadoException($"\"{nome}\" precisa ser data e hora (ex.: 2026-12-10T14:32:00-03:00).");
    }

    /// <summary>Campo geral (vale para todos os caminhos): se veio errado, só os caminhos que dependem dele são recusados.</summary>
    private static Geral<T> Lido<T>(Func<T> ler)
    {
        try { return new(ler(), null); }
        catch (TesteResultadoException ex) { return new(default, ex.Message); }
    }

    private readonly record struct Geral<T>(T? Lido, string? Erro)
    {
        public T? Valor() => Erro is null ? Lido : throw new TesteResultadoException(Erro);
    }
}
