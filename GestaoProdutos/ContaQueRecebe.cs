using System.Text.Json;
using APIBack.Payments.Conexao;
using APIBack.Payments.MercadoPago;
using Dapper;
using Npgsql;

namespace APIBack.GestaoProdutos
{
    /// <summary>Pergunta ao servidor dos produtos quantas assinaturas ainda cobram. Loja sem produtos nao tem nenhuma.</summary>
    public sealed class AssinaturasDosProdutos(IProdutosDigitaisService produtos) : IAssinaturasDaConta
    {
        private static readonly JsonElement Vazio = JsonDocument.Parse("{}").RootElement.Clone();

        public async Task<int?> AtivasAsync(Guid loja, CancellationToken ct = default)
        {
            if (!await produtos.AtendeAsync(loja, ct)) return 0;
            var r = await produtos.AcaoAsync(loja, "conta/assinaturas", Vazio, 0, ct);
            return r.Ok && r.Dados is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("ativas", out var n) && n.TryGetInt32(out var ativas) ? ativas : null;
        }
    }

    public sealed class ContaQueRecebeDto
    {
        public bool Disponivel { get; set; }
        public bool Conectada { get; set; }
        /// <summary>nao_conectada | ativa | expirada | erro | revogada | desconectada.</summary>
        public string Estado { get; set; } = string.Empty;
        public string? Conta { get; set; }
        public bool Teste { get; set; }
        public DateTime? ConectadaEm { get; set; }
        public string? ConectadaPor { get; set; }
        public DateTime? ConferidaEm { get; set; }
        /// <summary>Dono e gerentes. Quem so ve a tela, e o suporte da Zippy, confere mas nao troca.</summary>
        public bool PodeTrocar { get; set; }
        /// <summary>Ao trocar, elas continuam cobrando na conta de agora: a tela avisa e pede para confirmar. Null = nao deu para saber.</summary>
        public int? Assinaturas { get; set; }
    }

    public sealed record ContaConferidaDto(bool Ok, IReadOnlyList<EtapaVerificacao> Etapas, /* A tela dos produtos ja sabe do resultado. */ bool Atualizada);

    /// <summary>A conta do Mercado Pago que recebe as vendas dos produtos. E a mesma conexao de Integracoes, com o usuario de verdade no registro.</summary>
    public sealed class ContaQueRecebeService(IMercadoPagoConexaoLojaService conexao, IAssinaturasDaConta assinaturas, IProdutosDigitaisService produtos, NpgsqlDataSource db)
    {
        public async Task<ContaQueRecebeDto> VerAsync(Guid loja, bool podeTrocar, CancellationToken ct)
        {
            var c = await conexao.EstadoAsync(loja, ct);
            await using var cx = await db.OpenConnectionAsync(ct);
            var quem = !c.Conectada ? null : await cx.ExecuteScalarAsync<string?>(new CommandDefinition(@"
SELECT NULLIF(COALESCE(u.nome, u.email, ''), '') FROM mp_conta_loja c JOIN usuario u ON u.id = c.conectado_por
 WHERE c.id_estabelecimento = @Loja AND c.ambiente = @Amb AND c.estado IN ('ativa', 'expirada', 'erro') LIMIT 1", new { Loja = loja, Amb = c.Ambiente }, cancellationToken: ct));
            return new ContaQueRecebeDto
            {
                Disponivel = c.ConexaoDisponivel, Conectada = c.Conectada, Estado = c.Estado, Conta = c.MpUserIdMascarado, Teste = c.LiveMode == false, ConectadaEm = c.ConectadoEm,
                ConectadaPor = quem, ConferidaEm = c.UltimaVerificacaoEm, PodeTrocar = podeTrocar, Assinaturas = await assinaturas.AtivasAsync(loja, ct)
            };
        }

        public Task<ConectarResultado> ConectarAsync(Guid loja, int usuario, bool trocarComAssinaturas, CancellationToken ct) =>
            conexao.ConectarAsync(loja, usuario, true, ct, IMercadoPagoConexaoLojaService.OrigemProdutos, trocarComAssinaturas);

        /// <summary>Desliga a conta (as vendas ja feitas ficam) e avisa o servidor dos produtos, que fecha as vendas.</summary>
        public async Task<DesconectarResultado> ExcluirAsync(Guid loja, int usuario, bool confirmar, CancellationToken ct)
        {
            var r = await conexao.DesconectarAsync(loja, usuario, confirmar, ct);
            // A conta ja saiu: o aviso vai mesmo que a pessoa feche a tela.
            await produtos.AcaoAsync(loja, "conferir-conta", JsonDocument.Parse("{}").RootElement.Clone(), usuario, CancellationToken.None);
            return r;
        }

        public Task<TentativaDto> TentativaAsync(Guid loja, Guid id, CancellationToken ct) => conexao.TentativaAsync(loja, id, ct);

        /// <summary>Pergunta ao Mercado Pago e avisa o servidor dos produtos, que abre ou fecha as vendas conforme a conta.</summary>
        public async Task<ContaConferidaDto> ConferirAsync(Guid loja, int usuario, CancellationToken ct)
        {
            var v = await conexao.VerificarAsync(loja, usuario, ct);
            var r = await produtos.AcaoAsync(loja, "conferir-conta", JsonDocument.Parse("{}").RootElement.Clone(), usuario, ct);
            return new(v.Ok, v.Etapas, r.Ok);
        }
    }
}
