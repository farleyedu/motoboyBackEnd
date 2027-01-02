using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.MercadoPago;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace APIBack.ComprasZippy
{
    /// <summary>A venda da Zippy vale quando o pagamento dela está pronto. Não há botão: quem decide o que vender é a marca
    /// "Criar a loja de quem compra" no produto. Olhado a cada uso: cadastrar ou trocar a conta vale sem reiniciar.</summary>
    public interface IChaveDasVendas
    {
        Task<bool> LigadaAsync(CancellationToken ct = default);
    }

    public sealed class ChaveDasVendas(IServiceScopeFactory escopos) : IChaveDasVendas
    {
        public async Task<bool> LigadaAsync(CancellationToken ct = default) => !string.IsNullOrWhiteSpace((await ContaAsync(ct))?.PublicKey);

        /// <summary>A conta que recebe, ou null quando ainda não dá para usar.</summary>
        private async Task<CredencialRecebedora?> ContaAsync(CancellationToken ct)
        {
            using var escopo = escopos.CreateScope();
            try { return await escopo.ServiceProvider.GetRequiredService<IMercadoPagoCredencialResolver>().RecebedorZippyAsync(null, ct); }
            catch (PagamentoException) { return null; }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { return null; } // a migracao ainda nao rodou
        }

        /// <summary>O que o painel mostra antes de deixar marcar o produto.</summary>
        public async Task<PagamentoDaZippyDto> PagamentoAsync(CancellationToken ct = default)
        {
            var cred = await ContaAsync(ct);
            return new(!string.IsNullOrWhiteSpace(cred?.PublicKey), cred?.Ambiente == Ambientes.Sandbox);
        }
    }

    public sealed record PagamentoDaZippyDto(bool Pronto, bool DeTeste);
}
