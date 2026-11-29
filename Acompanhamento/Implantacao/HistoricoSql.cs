using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>Le as fontes do historico da ficha; a montagem e de <see cref="HistoricoRegras"/>. Tabela ausente = fonte vazia.</summary>
    public static class HistoricoSql
    {
        public static async Task<IReadOnlyList<FatoHistoricoDto>> LerAsync(NpgsqlConnection cx, Guid acompanhamentoId, Guid? estabelecimentoId, CancellationToken ct)
        {
            var f = new FontesHistorico();
            var p = new { Id = acompanhamentoId, Loja = estabelecimentoId };
            CommandDefinition Cmd(string sql, object? param = null) => new(sql, param ?? p, cancellationToken: ct);

            await Tentar(async () => f.Passagens.AddRange((await cx.QueryAsync<PassagemRow>(Cmd(@"
SELECT g.id AS Id, g.nome AS Nome, g.status AS Status, g.motivo AS Motivo, g.dados::text AS Dados,
       (SELECT v.valor_mensal FROM acompanhamento_proposta_versao v WHERE v.passagem_id = g.id ORDER BY v.versao DESC LIMIT 1) AS Valor,
       g.criada_em AS Em, g.autor_usuario_id AS Usuario
  FROM acompanhamento_passagem g WHERE g.acompanhamento_id = @Id ORDER BY g.criada_em DESC LIMIT 100;")))
                .Select(r => new PassagemFonte(r.Id, r.Nome, r.Status, r.Motivo, r.Dados, r.Valor, Utc(r.Em), r.Usuario))));

            await Tentar(async () => f.Fases.AddRange((await cx.QueryAsync<(long Id, string? De, string Para, string? Motivo, DateTime Em, int? Usuario)>(Cmd(@"
SELECT id, de, para, motivo, em, autor_usuario_id FROM acompanhamento_historico
 WHERE acompanhamento_id = @Id AND tipo = 'fase' AND passagem_id IS NULL ORDER BY em DESC LIMIT 100;")))
                .Select(r => new FaseFonte(r.Id, r.De, r.Para, r.Motivo, Utc(r.Em), r.Usuario))));

            await Tentar(async () => f.Relacionamento.AddRange((await cx.QueryAsync<(long Id, string Tipo, string? Detalhe, DateTime Em, int? Usuario)>(Cmd(@"
SELECT id, tipo, detalhe::text, em, usuario_id FROM acompanhamento_relacionamento_evento
 WHERE acompanhamento_id = @Id ORDER BY em DESC LIMIT 100;")))
                .Select(r => new RelacionamentoFonte(r.Id, r.Tipo, r.Detalhe, Utc(r.Em), r.Usuario))));

            await Tentar(async () => f.Eventos.AddRange((await cx.QueryAsync<(long Id, string Grupo, string Titulo, string? Detalhe, DateTime Em, int? Usuario)>(Cmd(@"
SELECT id, grupo, titulo, detalhe, em, usuario_id FROM acompanhamento_evento WHERE acompanhamento_id = @Id ORDER BY em DESC LIMIT 100;")))
                .Select(r => new EventoFonte(r.Id, r.Grupo, r.Titulo, r.Detalhe, Utc(r.Em), r.Usuario))));

            if (estabelecimentoId.HasValue)
            {
                await Tentar(async () => f.Notas.AddRange((await cx.QueryAsync<(string Id, string Texto, DateTime Em, int? Usuario)>(Cmd(
                        "SELECT id::text, texto, criado_em, autor_id FROM gestao_nota WHERE estabelecimento_id = @Loja ORDER BY criado_em DESC LIMIT 50;")))
                    .Select(r => new NotaFonte(r.Id, r.Texto, Utc(r.Em), r.Usuario))));
                await Tentar(async () => f.Pagamentos.AddRange((await cx.QueryAsync<(string Id, string Descricao, decimal Valor, DateTime Em)>(Cmd(@"
SELECT id::text, descricao, COALESCE(valor_pago, valor), pago_em FROM comercial_cobranca
 WHERE id_estabelecimento = @Loja AND status = 'paga' AND pago_em IS NOT NULL ORDER BY pago_em DESC LIMIT 50;")))
                    .Select(r => new PagamentoFonte(r.Id, r.Descricao, r.Valor, Utc(r.Em)))));
            }

            var ids = f.Passagens.Select(x => x.UsuarioId).Concat(f.Fases.Select(x => x.UsuarioId)).Concat(f.Relacionamento.Select(x => x.UsuarioId))
                .Concat(f.Eventos.Select(x => x.UsuarioId)).Concat(f.Notas.Select(x => x.UsuarioId))
                .Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToArray();
            // "Passada para Fulano": o destino tambem precisa do nome, entao vem a equipe toda junto.
            await Tentar(async () =>
            {
                foreach (var (id, nome) in await cx.QueryAsync<(int, string)>(Cmd(
                    "SELECT id, COALESCE(nome, email, '')::text FROM usuario WHERE id = ANY(@Ids) OR is_super_admin = TRUE;", new { Ids = ids })))
                    f.Nomes[id] = nome;
            });
            return HistoricoRegras.Montar(f);
        }

        private sealed class PassagemRow
        {
            public Guid Id { get; set; }
            public string Nome { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public string? Motivo { get; set; }
            public string? Dados { get; set; }
            public decimal? Valor { get; set; }
            public DateTime Em { get; set; }
            public int? Usuario { get; set; }
        }

        private static async Task Tentar(Func<Task> acao)
        {
            try
            {
                await acao();
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn)
            {
            }
        }

        private static DateTimeOffset Utc(DateTime valor) => new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));
    }
}
