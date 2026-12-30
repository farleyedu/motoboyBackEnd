using System.Text.Json;
using APIBack.Service;

namespace APIBack.GestaoProdutos
{
    /// <summary>
    /// "Para operar" pergunta ao servidor dos produtos sobre UMA loja. Compra de teste = uma compra do proprio checkout da loja, paga e com o produto liberado,
    /// seja quem for que pagou. O que o servidor nao souber responder fica nulo ("ainda nao da para conferir"), nunca feito.
    /// </summary>
    public sealed class FatosZippyClickLeitor(IProdutosDigitaisService produtos) : IFatosZippyClickLeitor
    {
        public async Task<FatosZippyClick> LerAsync(Guid loja, CancellationToken ct = default)
        {
            var r = await produtos.FatosAsync(loja, ct);
            if (!r.Ok || r.Dados is not { ValueKind: JsonValueKind.Object } d) return new FatosZippyClick();
            bool? Ler(string nome) => !d.TryGetProperty(nome, out var v) ? null : v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
            return new FatosZippyClick(Ler("produtoPublicado"), Ler("compraDeTeste"), Ler("paginaPublicada"), Ler("pixelLigado"));
        }
    }
}
