using System;
using System.Threading;
using System.Threading.Tasks;

namespace APIBack.Service
{
    /// <summary>O que a prontidao precisa saber da venda pela internet. Nulo = ainda nao da para conferir (nunca vale como feito).</summary>
    public sealed record FatosZippyClick(
        bool? ProdutoPublicado = null, bool? CompraDeTeste = null, bool? PaginaPublicada = null, bool? PixelLigado = null);

    /// <summary>
    /// Leitura dos produtos de UMA loja para o "Para operar". Quem cuida dos produtos por loja registra a implementacao; sem ela, os
    /// itens ficam como "ainda nao da para conferir".
    /// </summary>
    public interface IFatosZippyClickLeitor
    {
        Task<FatosZippyClick> LerAsync(Guid loja, CancellationToken ct = default);
    }
}
