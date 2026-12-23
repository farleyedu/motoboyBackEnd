namespace APIBack.Mesas.Ganhos;

/// <summary>Regra de repasse vigente (D14, CONTRATO-API §5 <c>gorjeta.repasse</c>), congelada em cada gorjeta.</summary>
public sealed record RegraRepasse(decimal DiretoPct, IReadOnlyList<string> Funcoes, bool SoComPonto, string Divisao)
{
    /// <summary>Padrão de fábrica: 100% direto ao garçom da mesa; fundo com os garçons de ponto batido, por igual.</summary>
    public static RegraRepasse Padrao { get; } = new(100m, new[] { "garcom" }, true, "igual");
}

/// <summary>Quem pode entrar no fundo: função canônica, o ponto do turno (null = sem ponto) e o peso (modo 'pontos').</summary>
public sealed record CandidatoFundo(Guid PessoaId, string Funcao, Guid? PontoId, decimal Peso = 1m);

/// <summary>Uma linha de repasse: quanto vai para quem, direto ou do fundo, ligada ao ponto.</summary>
public sealed record LinhaRepasse(Guid PessoaId, string Tipo, decimal Valor, Guid? PontoId);

/// <summary>Resultado da quebra da gorjeta: parte direta, parte de fundo e as linhas por pessoa (somam o valor).</summary>
public sealed record Repasse(decimal Direto, decimal Fundo, IReadOnlyList<LinhaRepasse> Linhas);

/// <summary>
/// Repasse da gorjeta (P15, D14): regras puras, sem banco, para testar. Percentual direto ao garçom da mesa (0–100) e o resto
/// num fundo dividido entre as funções que a loja marcou. Com <c>soComPonto</c> (padrão), só quem tem ponto batido entra no fundo.
/// Fundo sem ninguém elegível volta ao garçom da mesa (quem está presente), para a soma por gorjeta nunca sair do valor.
/// </summary>
public static class GanhosRegras
{
    public const string Direto = "direto", Fundo = "fundo";

    public static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static Repasse Repartir(decimal valor, RegraRepasse regra, Guid garcomDaMesa, Guid? pontoGarcom, IReadOnlyList<CandidatoFundo> candidatos)
    {
        valor = R2(valor);
        if (valor <= 0) return new Repasse(0, 0, Array.Empty<LinhaRepasse>());

        var pct = Math.Clamp(regra.DiretoPct, 0m, 100m);
        var direto = R2(valor * pct / 100m);
        if (direto > valor) direto = valor;
        var fundo = valor - direto;                 // exato: direto + fundo = valor

        var linhas = new List<LinhaRepasse>();
        if (direto > 0) linhas.Add(new LinhaRepasse(garcomDaMesa, Direto, direto, pontoGarcom));

        if (fundo > 0)
        {
            var elegiveis = candidatos
                .Where(c => regra.Funcoes.Contains(c.Funcao, StringComparer.Ordinal) && (!regra.SoComPonto || c.PontoId is not null))
                .ToList();

            if (elegiveis.Count == 0)
            {
                // Ninguém no fundo (ex.: ninguém de ponto batido): o fundo fica com o garçom da mesa, que está presente.
                linhas.Add(new LinhaRepasse(garcomDaMesa, Fundo, fundo, pontoGarcom));
            }
            else
            {
                var usaPontos = regra.Divisao == "pontos";
                var pesos = elegiveis.Select(c => usaPontos ? (c.Peso > 0 ? c.Peso : 1m) : 1m).ToList();
                var partes = RepartirCentavos(fundo, pesos);
                for (var i = 0; i < elegiveis.Count; i++)
                    if (partes[i] > 0) linhas.Add(new LinhaRepasse(elegiveis[i].PessoaId, Fundo, partes[i], elegiveis[i].PontoId));
            }
        }
        return new Repasse(direto, fundo, linhas);
    }

    /// <summary>Divide <paramref name="total"/> (em R$) pelos pesos, em centavos, com sobra para os maiores restos (maior-resto). Soma = total.</summary>
    public static IReadOnlyList<decimal> RepartirCentavos(decimal total, IReadOnlyList<decimal> pesos)
    {
        var n = pesos.Count;
        var fora = new decimal[n];
        if (n == 0) return fora;
        var somaPesos = pesos.Sum();
        var centavosTotal = (long)Math.Round(total * 100m, MidpointRounding.AwayFromZero);
        if (somaPesos <= 0)
        {
            // Sem pesos válidos: tudo para o primeiro (não deveria acontecer; guarda a soma).
            fora[0] = centavosTotal / 100m;
            return fora;
        }
        var base_ = new long[n];
        var restos = new (int Idx, decimal Resto)[n];
        long atribuido = 0;
        for (var i = 0; i < n; i++)
        {
            var exato = centavosTotal * pesos[i] / somaPesos;
            var piso = (long)Math.Floor(exato);
            base_[i] = piso;
            restos[i] = (i, exato - piso);
            atribuido += piso;
        }
        var sobra = centavosTotal - atribuido;
        foreach (var r in restos.OrderByDescending(x => x.Resto).ThenBy(x => x.Idx))
        {
            if (sobra <= 0) break;
            base_[r.Idx] += 1;
            sobra--;
        }
        for (var i = 0; i < n; i++) fora[i] = base_[i] / 100m;
        return fora;
    }
}
