using System;
using System.Collections.Generic;
using System.Linq;

namespace APIBack.TestesNavegador;

/// <summary>Uma rodada de testes de um módulo que já acabou (Gestão > Testes > "nova bateria"). A cópia dos resultados fica no banco.</summary>
public sealed class TesteBateriaDto
{
    public string Modulo { get; set; } = "";
    public int Numero { get; set; }
    public DateTimeOffset? IniciadaEm { get; set; }
    public DateTimeOffset EncerradaEm { get; set; }
    public int Total { get; set; }
    public int ComOk { get; set; }
}

public sealed class NovaBateriaRequest
{
    /// <summary>Quantos caminhos o plano do módulo tem hoje (o plano mora no repositório do painel, não aqui).</summary>
    public int Total { get; set; }
}

/// <summary>Regra pura (sem banco) de quando uma bateria pode ser encerrada.</summary>
public static class TesteBateriaRegras
{
    public const int MaxCaminhos = 500;

    /// <summary>
    /// Só abre uma bateria nova quando o módulo está inteiro testado e passando: todos os caminhos do plano têm resultado
    /// e todos estão como "passou". Devolve a mensagem de recusa, ou nulo se pode.
    /// </summary>
    public static string? MotivoDeRecusa(int totalDoPlano, IReadOnlyCollection<string> situacoes)
    {
        if (totalDoPlano < 1 || totalDoPlano > MaxCaminhos) return "Total de caminhos inválido.";
        if (situacoes.Count < totalDoPlano) return $"Faltam {totalDoPlano - situacoes.Count} caminho(s) sem teste: termine a bateria atual antes de abrir outra.";
        if (situacoes.Count > totalDoPlano) return "O módulo tem mais resultados do que caminhos no plano. Atualize a tela e tente de novo.";
        var ruins = situacoes.Count(s => s != "passou");
        return ruins == 0 ? null : $"{ruins} caminho(s) ainda não passaram: só dá para abrir outra bateria quando todos passam.";
    }
}
