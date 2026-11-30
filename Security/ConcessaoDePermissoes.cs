using System;
using System.Collections.Generic;
using System.Linq;

namespace APIBack.Security;

/// <summary>
/// Limite do que um gerente de loja pode entregar a outra pessoa no cadastro de usuarios.
/// So acoes cobradas pelo servidor (<see cref="EstablishmentPermissions.Catalog"/>) precisam de uma fonte; marcas que
/// nenhuma rota confere passam como vieram, para nao quebrar os modelos prontos do painel.
/// </summary>
public static class ConcessaoDePermissoes
{
    public static Dictionary<string, List<string>> Limitar(
        IReadOnlyDictionary<string, List<string>> pedidas,
        IReadOnlyCollection<IReadOnlyDictionary<string, List<string>>> concediveis)
    {
        var catalogo = EstablishmentPermissions.Catalog();
        var resultado = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (modulo, acoes) in pedidas)
        {
            var cobradas = catalogo.TryGetValue(modulo, out var lista) ? lista : Array.Empty<string>();
            var mantidas = (acoes ?? new List<string>())
                .Where(acao => !cobradas.Contains(acao, StringComparer.OrdinalIgnoreCase)
                    || concediveis.Any(fonte => Contem(fonte, modulo, acao)))
                .ToList();

            // Modulo vazio fica gravado: e o que impede a ponte antiga do cardapio de devolver acoes retiradas.
            resultado[modulo] = mantidas;
        }

        return resultado;
    }

    private static bool Contem(IReadOnlyDictionary<string, List<string>> fonte, string modulo, string acao) =>
        fonte.Any(item => string.Equals(item.Key, modulo, StringComparison.OrdinalIgnoreCase)
            && item.Value != null && item.Value.Contains(acao, StringComparer.OrdinalIgnoreCase));
}
