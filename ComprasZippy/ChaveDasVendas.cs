using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.AtendimentoZippy;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.ComprasZippy
{
    /// <summary>O liga/desliga das vendas da Zippy. Lido do banco a cada uso: mudar no painel vale na hora, sem reiniciar. Nasce desligado.</summary>
    public interface IChaveDasVendas
    {
        Task<bool> LigadaAsync(CancellationToken ct = default);
    }

    public sealed record MudancaDaChave(bool Ligado, DateTimeOffset Em, string? Por);

    public sealed class ChaveDasVendas(NpgsqlDataSource db) : IChaveDasVendas
    {
        public async Task<bool> LigadaAsync(CancellationToken ct = default)
        {
            try
            {
                await using var cx = await db.OpenConnectionAsync(ct);
                return await cx.ExecuteScalarAsync<bool?>(new CommandDefinition("SELECT ligado FROM compra_zippy_chave ORDER BY id DESC LIMIT 1", cancellationToken: ct)) == true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { return false; } // a migracao ainda nao rodou: desligado
        }

        public async Task<MudancaDaChave?> UltimaAsync(CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            var l = await cx.QuerySingleOrDefaultAsync<(bool Ligado, DateTime Em, string? Por)?>(new CommandDefinition(
                "SELECT c.ligado, c.em, u.nome FROM compra_zippy_chave c LEFT JOIN usuario u ON u.id = c.usuario_id ORDER BY c.id DESC LIMIT 1", cancellationToken: ct));
            return l is not { } m ? null : new(m.Ligado, new DateTimeOffset(DateTime.SpecifyKind(m.Em, DateTimeKind.Utc)), m.Por);
        }

        /// <summary>Só grava quando muda: cada linha é uma pessoa que ligou ou desligou, e quando.</summary>
        public async Task MudarAsync(bool ligado, int usuarioId, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            await cx.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(hashtextextended('compra_zippy_chave', 0))", transaction: tx, cancellationToken: ct));
            await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO compra_zippy_chave (ligado, usuario_id)
SELECT @Ligado, @Usuario WHERE @Ligado <> COALESCE((SELECT ligado FROM compra_zippy_chave ORDER BY id DESC LIMIT 1), FALSE)",
                new { Ligado = ligado, Usuario = usuarioId }, tx, cancellationToken: ct));
            await tx.CommitAsync(ct);
        }
    }

    /// <summary>O que a tela mostra antes de ligar. Pagamento: a conta do Mercado Pago da Zippy. Loja: a que o sistema das vendas usa.</summary>
    public sealed record ChaveDasVendasDto(bool Ligado, MudancaDaChave? Ultima, bool PagamentoPronto, bool PagamentoDeTeste, bool LojaDefinida, string? Loja);

    public sealed class PainelDaChave(ChaveDasVendas chave, IMercadoPagoCredencialResolver credenciais, LojaDaZippy zippy, IOptions<AppsPagamentosOptions> apps,
        NpgsqlDataSource db)
    {
        public async Task<ChaveDasVendasDto> VerAsync(CancellationToken ct = default)
        {
            CredencialRecebedora? cred = null;
            try { cred = await credenciais.RecebedorZippyAsync(null, ct); } catch (PagamentoException) { }
            var id = zippy.Id;
            string? nome = null;
            var definida = apps.Value.Ligados.Any(s => s.IdEstabelecimento == id);
            if (definida)
            {
                await using var cx = await db.OpenConnectionAsync(ct);
                nome = await cx.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT nome_fantasia FROM estabelecimentos WHERE id = @id", new { id }, cancellationToken: ct));
            }
            return new(await chave.LigadaAsync(ct), await chave.UltimaAsync(ct), !string.IsNullOrWhiteSpace(cred?.PublicKey),
                cred?.Ambiente == Ambientes.Sandbox, definida && nome != null, nome);
        }

        public async Task<ChaveDasVendasDto> MudarAsync(bool ligado, int usuarioId, CancellationToken ct = default)
        {
            // Desligar vale sempre; ligar só com tudo no lugar.
            if (ligado && await VerAsync(ct) is var agora && !(agora.PagamentoPronto && agora.LojaDefinida))
                throw PagamentoException.Estado(!agora.PagamentoPronto ? "Falta configurar o pagamento da Zippy." : "Falta definir a loja da Zippy.");
            await chave.MudarAsync(ligado, usuarioId, ct);
            return await VerAsync(ct);
        }
    }
}
