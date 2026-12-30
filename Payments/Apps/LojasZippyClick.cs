using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Model.Gestao;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.Payments.Apps
{
    /// <summary>Uma loja que a Gestao liberou para ter os proprios produtos. A loja que ja vendia (Payments:Apps:Sistemas) nao aparece aqui.</summary>
    public sealed class LojaZippyClick
    {
        public Guid Id { get; set; }
        public string? Nome { get; set; }
        /// <summary>Falso = parada pela Zippy: nao cria nem vende, mas o que ja vendeu continua.</summary>
        public bool Ligada { get; set; }
        public decimal TaxaPercentual { get; set; }
        /// <summary>Modulo Checkout valendo agora.</summary>
        public bool TemCheckout { get; set; }
        /// <summary>Modulo Pagina de vendas valendo agora.</summary>
        public bool TemPagina { get; set; }
        /// <summary>Modulo Assinaturas valendo agora.</summary>
        public bool TemAssinaturas { get; set; }
        public bool Vende => Ligada && TemCheckout;
        /// <summary>Pode fazer assinatura nova. As que ja existem continuam sem ele.</summary>
        public bool Assina => Vende && TemAssinaturas;
        /// <summary>Pode criar e mudar produtos e paginas.</summary>
        public bool Cria => Ligada && (TemCheckout || TemPagina);
    }

    public sealed class LojaZippyClickView
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        /// <summary>A loja que ja vendia: vem da configuracao, sempre liberada, e nao se mexe por aqui.</summary>
        public bool Principal { get; set; }
        public bool Liberada { get; set; }
        public bool Ligada { get; set; }
        public DateTime? LiberadaEm { get; set; }
        public bool Checkout { get; set; }
        public bool Pagina { get; set; }
        public bool Assinaturas { get; set; }
        public bool MercadoPago { get; set; }
        public decimal TaxaPercentual { get; set; }
    }

    public interface ILojasZippyClickService
    {
        /// <summary>Nulo = a loja nunca foi liberada (ou a tabela ainda nao existe).</summary>
        Task<LojaZippyClick?> ObterAsync(Guid loja, CancellationToken ct = default);
        /// <summary>A loja tem algum modulo do ZippyClick que permite vender ou publicar.</summary>
        Task<bool> TemModuloAsync(Guid loja, CancellationToken ct = default);
        Task<IReadOnlyList<Guid>> LiberadasAsync(CancellationToken ct = default);
        Task<IReadOnlyList<LojaZippyClickView>> ListarAsync(CancellationToken ct = default);
        /// <summary>Lanca o motivo quando a loja nao pode ser liberada.</summary>
        Task ConferirAsync(Guid loja, CancellationToken ct = default);
        Task DefinirAsync(Guid loja, bool ligada, int usuario, CancellationToken ct = default);
    }

    public sealed class LojasZippyClickService(NpgsqlDataSource db, IServiceProvider servicos, IOptions<AppsPagamentosOptions> apps,
        IMercadoPagoAmbienteAtivo ambiente, ILogger<LojasZippyClickService> log) : ILojasZippyClickService
    {
        public async Task<LojaZippyClick?> ObterAsync(Guid loja, CancellationToken ct = default)
        {
            if (loja == Guid.Empty) return null;
            LojaZippyClick? l;
            try
            {
                await using var cx = await db.OpenConnectionAsync(ct);
                l = await cx.QueryFirstOrDefaultAsync<LojaZippyClick>(new CommandDefinition(@"
SELECT z.id_estabelecimento AS Id, e.nome_fantasia AS Nome, z.ligada AS Ligada, z.taxa_percentual AS TaxaPercentual
  FROM zippyclick_loja z JOIN estabelecimentos e ON e.id = z.id_estabelecimento WHERE z.id_estabelecimento = @Loja", new { Loja = loja }, cancellationToken: ct));
            }
            // Codigo publicado antes da migracao: nenhuma loja esta liberada, e a que ja vendia nem passa por aqui.
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { return null; }
            if (l == null) return null;
            l.TemCheckout = await ModuloAsync(loja, ZippyClickModulos.Checkout, ct);
            l.TemPagina = await ModuloAsync(loja, ZippyClickModulos.Pagina, ct);
            l.TemAssinaturas = await ModuloAsync(loja, ZippyClickModulos.Assinaturas, ct);
            return l;
        }

        public async Task<bool> TemModuloAsync(Guid loja, CancellationToken ct = default) =>
            loja != Guid.Empty && (await ModuloAsync(loja, ZippyClickModulos.Checkout, ct) || await ModuloAsync(loja, ZippyClickModulos.Pagina, ct));

        /// <summary>Modulo que o banco ainda nao conhece conta como "nao tem". Pedido na hora, e nao no construtor: a prontidao tambem chega aqui.</summary>
        private async Task<bool> ModuloAsync(Guid loja, string modulo, CancellationToken ct)
        {
            if (servicos.GetService(typeof(ISituacaoComercialService)) is not ISituacaoComercialService situacao) return false;
            try { return await situacao.TemModuloAsync(loja, modulo, ct); }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedColumn or PostgresErrorCodes.UndefinedTable
                                                   or PostgresErrorCodes.UndefinedObject or PostgresErrorCodes.InvalidTextRepresentation)
            {
                return false;
            }
        }

        public async Task<IReadOnlyList<Guid>> LiberadasAsync(CancellationToken ct = default)
        {
            try
            {
                await using var cx = await db.OpenConnectionAsync(ct);
                return (await cx.QueryAsync<Guid>(new CommandDefinition("SELECT id_estabelecimento FROM zippyclick_loja", cancellationToken: ct))).ToList();
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { return Array.Empty<Guid>(); }
        }

        public async Task<IReadOnlyList<LojaZippyClickView>> ListarAsync(CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<LojaZippyClickView>(new CommandDefinition(@"
SELECT * FROM (
SELECT e.id AS Id, COALESCE(NULLIF(e.nome_fantasia, ''), 'Loja sem nome') AS Nome, e.id = ANY(@Principais) AS Principal,
       z.id_estabelecimento IS NOT NULL OR e.id = ANY(@Principais) AS Liberada, COALESCE(z.ligada, FALSE) OR e.id = ANY(@Principais) AS Ligada,
       z.liberada_em AS LiberadaEm, COALESCE(z.taxa_percentual, 0) AS TaxaPercentual,
       COALESCE(@Checkout = ANY (" + ModulosVigentes.Sql("e") + @"::text[]), FALSE) AS Checkout,
       COALESCE(@Pagina = ANY (" + ModulosVigentes.Sql("e") + @"::text[]), FALSE) AS Pagina,
       COALESCE(@Assinaturas = ANY (" + ModulosVigentes.Sql("e") + @"::text[]), FALSE) AS Assinaturas,
       EXISTS (SELECT 1 FROM mp_conta_loja c WHERE c.id_estabelecimento = e.id AND c.ambiente = @Amb AND c.estado = 'ativa') AS MercadoPago
  FROM estabelecimentos e LEFT JOIN zippyclick_loja z ON z.id_estabelecimento = e.id) l
 WHERE l.Liberada OR l.Checkout OR l.Pagina ORDER BY l.Principal DESC, l.Nome",
                new { Principais = Principais, Amb = ambiente.Atual, ZippyClickModulos.Checkout, ZippyClickModulos.Pagina, ZippyClickModulos.Assinaturas }, cancellationToken: ct))).ToList();
        }

        private Guid[] Principais => apps.Value.Ligados.Select(s => s.IdEstabelecimento).ToArray();

        public async Task ConferirAsync(Guid loja, CancellationToken ct = default)
        {
            if (Principais.Contains(loja)) throw PagamentoException.Estado("Esta é a loja principal: ela já vende e não muda por aqui.");
            await using (var cx = await db.OpenConnectionAsync(ct))
                if (!await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS (SELECT 1 FROM estabelecimentos WHERE id = @Loja)", new { Loja = loja }, cancellationToken: ct)))
                    throw PagamentoException.NaoEncontrado("Loja não encontrada.");
            if (!await TemModuloAsync(loja, ct)) throw PagamentoException.Estado("Ligue antes o Checkout ou a Página de vendas nos módulos desta loja.");
        }

        public async Task DefinirAsync(Guid loja, bool ligada, int usuario, CancellationToken ct = default)
        {
            if (ligada) await ConferirAsync(loja, ct);
            await using var cx = await db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            // Parar uma loja que nunca foi liberada nao a libera.
            var mudou = await cx.ExecuteAsync(new CommandDefinition(ligada ? @"
INSERT INTO zippyclick_loja (id_estabelecimento, ligada, liberada_por, alterada_por) VALUES (@Loja, TRUE, @Usuario, @Usuario)
ON CONFLICT (id_estabelecimento) DO UPDATE SET ligada = TRUE, alterada_por = @Usuario, alterada_em = NOW()"
                : "UPDATE zippyclick_loja SET ligada = FALSE, alterada_por = @Usuario, alterada_em = NOW() WHERE id_estabelecimento = @Loja",
                new { Loja = loja, Usuario = usuario }, tx, cancellationToken: ct));
            if (mudou == 0) throw PagamentoException.NaoEncontrado("Esta loja ainda não foi liberada.");
            await PagamentoAuditoria.RegistrarAsync(cx, tx, loja, "zippyclick_loja", loja.ToString(), ligada ? "loja_ligada" : "loja_parada", "usuario", usuario, null, ct);
            await tx.CommitAsync(ct);
            log.LogInformation("[zippyclick] ev=loja_{Acao} loja={Loja} usuario={Usuario}", ligada ? "ligada" : "parada", loja, usuario);
        }
    }
}
