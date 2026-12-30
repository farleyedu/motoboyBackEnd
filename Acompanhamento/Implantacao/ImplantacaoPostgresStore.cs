using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Fases;
using APIBack.Service;
using Dapper;
using Npgsql;
using I = APIBack.Acompanhamento.Implantacao.ItensImplantacao;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>Implantacao no PostgreSQL. Tabela ou coluna que nao existe no ambiente vale como "nao feito".</summary>
    public sealed class ImplantacaoPostgresStore : IImplantacaoStore
    {
        private readonly NpgsqlDataSource _db;

        public ImplantacaoPostgresStore(NpgsqlDataSource db) => _db = db;

        private const string UsuariosFrom = @"
  FROM usuario_estabelecimentos ue
  JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
  JOIN usuario u ON u.id = ue.id_usuario AND u.deleted_at IS NULL
  LEFT JOIN usuario_empresas uemp ON uemp.id_empresa = e.id_empresa AND uemp.id_usuario = u.id
                                 AND COALESCE(uemp.ativo, TRUE) = TRUE AND COALESCE(uemp.status, 'ativo') = 'ativo'
 WHERE ue.id_estabelecimento = @Loja AND COALESCE(ue.ativo, TRUE) = TRUE AND COALESCE(ue.status, 'ativo') = 'ativo'
   AND COALESCE(u.is_super_admin, FALSE) = FALSE AND ue.tipo_acesso::text <> 'motoboy'";

        public async Task<FatosImplantacao> FatosAsync(AcompanhamentoEstado estado, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var fatos = new FatosImplantacao();

            fatos.Inicio = Utc(await cx.ExecuteScalarAsync<DateTime?>(Cmd(
                "SELECT MAX(em) FROM acompanhamento_historico WHERE acompanhamento_id = @Id AND tipo = 'fase' AND para = 'implantacao';",
                new { estado.Id }, ct)));
            if (fatos.Inicio is { } inicio && estado.Fase != FasesAcompanhamento.Implantacao)
                fatos.Fim = Utc(await cx.ExecuteScalarAsync<DateTime?>(Cmd(@"
SELECT MIN(em) FROM acompanhamento_historico WHERE acompanhamento_id = @Id AND tipo = 'fase' AND de = 'implantacao' AND em >= @Inicio;",
                    new { estado.Id, Inicio = inicio.UtcDateTime }, ct)));

            await Tentar(async () =>
            {
                var rows = await cx.QueryAsync<(string Chave, DateTime? Espera, DateTime? Feito, int? Por)>(Cmd(
                    "SELECT chave, esperando_desde, feito_em, feito_por FROM acompanhamento_implantacao_item WHERE acompanhamento_id = @Id;",
                    new { estado.Id }, ct));
                fatos.Registros = rows.ToDictionary(r => r.Chave, r => new RegistroItem(r.Chave, Utc(r.Espera), Utc(r.Feito), r.Por));
            });
            await Tentar(async () => fatos.UltimoMovimento = Utc(await cx.ExecuteScalarAsync<DateTime?>(Cmd(
                "SELECT MAX(em) FROM acompanhamento_evento WHERE acompanhamento_id = @Id;", new { estado.Id }, ct))));
            await Tentar(async () =>
            {
                var pausa = await cx.QuerySingleOrDefaultAsync<(DateTime? Ate, string? Motivo)>(Cmd(
                    "SELECT implantacao_pausa_ate::timestamp, implantacao_pausa_motivo FROM acompanhamento WHERE id = @Id;", new { estado.Id }, ct));
                fatos.PausaAte = pausa.Ate is { } ate ? DateOnly.FromDateTime(ate) : null;
                fatos.PausaMotivo = pausa.Motivo;
            });
            await Tentar(async () =>
            {
                // Contato do lead: quem decide (acompanhamento) ou o contato da oportunidade, e o telefone dela.
                var c = await cx.QuerySingleOrDefaultAsync<(string? Nome, string? Whatsapp)>(Cmd(@"
SELECT COALESCE(NULLIF(BTRIM(a.quem_decide), ''), NULLIF(BTRIM(o.nome_contato), '')),
       NULLIF(BTRIM(o.telefone), '')
  FROM acompanhamento a
  LEFT JOIN crm_oportunidade o ON o.id = a.oportunidade_id
 WHERE a.id = @Id;", new { estado.Id }, ct));
                fatos.ContatoNome = c.Nome;
                fatos.ContatoWhatsapp = c.Whatsapp;
            });

            if (estado.EstabelecimentoId is not { } loja) return fatos;
            var p = new { Loja = loja, estado.Id, Desde = (fatos.Inicio ?? DateTimeOffset.UnixEpoch).UtcDateTime };

            await Tentar(async () => fatos.Modulos = await cx.ExecuteScalarAsync<string[]?>(Cmd(
                "SELECT " + ModulosVigentes.Sql("e") + "::text[] FROM estabelecimentos e WHERE e.id = @Loja;", p, ct)) ?? Array.Empty<string>());
            fatos.Feitos[I.Loja] = new FatoItem(null, null, await cx.ExecuteScalarAsync<string?>(Cmd(
                "SELECT nome_fantasia FROM estabelecimentos WHERE id = @Loja;", p, ct)));

            await Item(fatos, I.UsuarioDono, async () =>
            {
                var u = await cx.QueryFirstOrDefaultAsync<(string? Nome, DateTime? Em, int? Por)?>(Cmd(
                    "SELECT u.nome::text, ue.created_at, ue.convidado_por" + UsuariosFrom + " ORDER BY ue.created_at LIMIT 1;", p, ct));
                fatos.DonoNome = u?.Nome;
                return u is { } x ? new FatoItem(Utc(x.Em), x.Por, x.Nome) : null;
            });
            await Item(fatos, I.DonoEntrou, async () =>
            {
                // O primeiro login (ou renovacao de sessao) de alguem da loja grava um refresh token.
                var em = await cx.ExecuteScalarAsync<DateTime?>(Cmd(
                    "SELECT MIN(t.created_at) FROM usuario_refresh_tokens t WHERE t.id_usuario IN (SELECT u.id" + UsuariosFrom + ");", p, ct));
                return em is null ? null : new FatoItem(Utc(em), null);
            });
            await Item(fatos, I.Cardapio, () => Contagem(cx, @"
SELECT COUNT(*)::int FROM cardapio_produto
 WHERE id_estabelecimento = @Loja AND deleted_at IS NULL AND ativo = TRUE AND disponivel = TRUE AND preco_base > 0;", p, n => $"{n} itens", ct));
            await Item(fatos, I.AreaEntrega, async () =>
            {
                var raio = await cx.ExecuteScalarAsync<decimal?>(Cmd("SELECT raio_entrega_km FROM estabelecimentos WHERE id = @Loja;", p, ct));
                if (raio is > 0) return new FatoItem(null, null, $"Até {raio:0.##} km");
                return await Contagem(cx, "SELECT COUNT(*)::int FROM delivery_zona WHERE estabelecimento_id = @Loja AND ativo = TRUE;", p, n => $"{n} zona(s)", ct);
            });
            await Item(fatos, I.Whatsapp, () => Contagem(cx,
                "SELECT COUNT(*)::int FROM canal_whatsapp WHERE id_estabelecimento = @Loja AND status = 'ativo';", p, _ => null, ct));
            await Item(fatos, I.PedidoTeste, async () =>
            {
                var t = await cx.QueryFirstOrDefaultAsync<(DateTime? Em, int? Por)?>(Cmd(@"
SELECT t.entregue_em, t.criado_por FROM acompanhamento_pedido_teste t
 WHERE t.acompanhamento_id = @Id AND t.cancelado_em IS NULL AND t.entregue_em IS NOT NULL AND t.criado_em >= @Desde
 ORDER BY t.entregue_em LIMIT 1;", p, ct));
                return t is { } x ? new FatoItem(Utc(x.Em), x.Por) : null;
            });
            await Item(fatos, I.Motoboy, () => Contagem(cx, @"
SELECT COUNT(*)::int FROM motoboy_estabelecimento me JOIN motoboy m ON m.id = me.motoboy_id
 WHERE me.estabelecimento_id = @Loja AND me.ativo = TRUE AND COALESCE(m.is_simulated, FALSE) = FALSE;", p, n => $"{n} motoboy(s)", ct));
            await Item(fatos, I.Impressora, () => Contagem(cx,
                "SELECT COUNT(*)::int FROM impressao_estacao WHERE estabelecimento_id = @Loja AND ativa = TRUE AND revogada_em IS NULL;", p, _ => null, ct));

            await Tentar(async () => fatos.FalhasNossas = await cx.ExecuteScalarAsync<int>(Cmd(
                "SELECT COUNT(*)::int FROM acompanhamento_falha WHERE loja_id = @Loja AND executor = 'zippy' AND inicio >= @Desde;", p, ct)));
            return fatos;
        }

        public async Task SalvarItensAsync(Guid acompanhamentoId, IReadOnlyList<RegistroItem> registros, IReadOnlyList<EventoNovo> eventos, CancellationToken ct)
        {
            try
            {
                await EmTransacao(async (cx, tx) =>
                {
                    foreach (var r in registros)
                        await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO acompanhamento_implantacao_item (acompanhamento_id, chave, esperando_desde, feito_em, feito_por)
VALUES (@Id, @Chave, @Espera, @Feito, @Por)
ON CONFLICT (acompanhamento_id, chave) DO UPDATE SET esperando_desde = EXCLUDED.esperando_desde, feito_em = EXCLUDED.feito_em, feito_por = EXCLUDED.feito_por;",
                            new { Id = acompanhamentoId, r.Chave, Espera = r.EsperandoDesde?.UtcDateTime, Feito = r.FeitoEm?.UtcDateTime, Por = r.FeitoPor },
                            tx, cancellationToken: ct));
                    foreach (var e in eventos) await InserirEventoAsync(cx, tx, acompanhamentoId, e, ct);
                    return true;
                }, ct);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // Migracao pendente: o checklist continua sendo lido; so nao guarda "desde quando".
            }
        }

        public Task RegistrarEventoAsync(Guid acompanhamentoId, EventoNovo evento, CancellationToken ct) =>
            EmTransacao(async (cx, tx) => { await InserirEventoAsync(cx, tx, acompanhamentoId, evento, ct); return true; }, ct);

        public Task<bool> DefinirCaminhoAsync(Guid acompanhamentoId, string caminho, EventoNovo evento, CancellationToken ct) =>
            EmTransacao(async (cx, tx) =>
            {
                var n = await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE acompanhamento SET caminho = @Caminho, teste_quando_pronta = teste_quando_pronta AND @Caminho = 'teste', versao = versao + 1, atualizado_em = NOW()
 WHERE id = @Id AND fase = 'implantacao';", new { Id = acompanhamentoId, Caminho = caminho }, tx, cancellationToken: ct));
                if (n == 0) return false;
                await SeguirCaminhoNosModulosAsync(cx, tx, acompanhamentoId, caminho, ct);
                await InserirEventoAsync(cx, tx, acompanhamentoId, evento, ct);
                return true;
            }, ct);

        /// <summary>
        /// Caminho direto = sem plano de teste, quando a loja ja tem um plano (sem plano ela ficaria sem modulo para configurar).
        /// Voltar ao teste volta a seguir a fase, com a lista do plano de teste se a loja nunca teve uma.
        /// </summary>
        private static async Task SeguirCaminhoNosModulosAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid acompanhamentoId,
            string caminho, CancellationToken ct)
        {
            var padrao = await PlanoDeTeste.LerAsync(cx, tx, ct);
            if (padrao == null) return;
            var sql = caminho == Caminhos.Direto
                ? @"
UPDATE estabelecimentos SET plano_teste_uso = 'sem', data_atualizacao = NOW()
 WHERE id = (SELECT estabelecimento_id FROM acompanhamento WHERE id = @Id) AND COALESCE(plano_comercial, '') <> ''"
                : @"
UPDATE estabelecimentos
   SET plano_teste_uso = NULL, modulos_teste = COALESCE(modulos_teste, CAST(@Teste AS text[])::modulo_enum[]), data_atualizacao = NOW()
 WHERE id = (SELECT estabelecimento_id FROM acompanhamento WHERE id = @Id) AND plano_teste_uso = 'sem'";
            await cx.ExecuteAsync(new CommandDefinition(sql,
                new { Id = acompanhamentoId, Teste = PlanoDeTeste.Completar(padrao) }, tx, cancellationToken: ct));
        }

        public Task<bool> PausarAsync(Guid acompanhamentoId, DateOnly? ate, string? motivo, EventoNovo evento, CancellationToken ct) =>
            EmTransacao(async (cx, tx) =>
            {
                var n = await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE acompanhamento SET implantacao_pausa_ate = @Ate, implantacao_pausa_motivo = @Motivo, versao = versao + 1, atualizado_em = NOW()
 WHERE id = @Id AND fase = 'implantacao';",
                    new { Id = acompanhamentoId, Ate = ate?.ToDateTime(TimeOnly.MinValue), Motivo = motivo }, tx, cancellationToken: ct));
                if (n == 0) return false;
                await InserirEventoAsync(cx, tx, acompanhamentoId, evento, ct);
                return true;
            }, ct);

        public async Task<IReadOnlyList<UsuarioLoja>> UsuariosAsync(Guid estabelecimentoId, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var rows = await cx.QueryAsync<(int Id, string? Nome, string? Email, string? Telefone, string Tipo, string? TipoEmpresa)>(Cmd(
                "SELECT u.id, u.nome::text, u.email::text, u.telefone_e164::text, ue.tipo_acesso::text, uemp.tipo_acesso::text" + UsuariosFrom + @"
 ORDER BY CASE WHEN uemp.tipo_acesso::text IN ('dono', 'gerente_empresa') THEN 0 WHEN ue.tipo_acesso::text = 'gerente_estabelecimento' THEN 1 ELSE 2 END, u.id;",
                new { Loja = estabelecimentoId }, ct));
            return rows.Select(r => new UsuarioLoja(r.Id, r.Nome ?? string.Empty, r.Email ?? string.Empty, r.Telefone,
                r.TipoEmpresa is "dono" or "gerente_empresa" ? "dono" : r.Tipo == "gerente_estabelecimento" ? "gerente" : "pedidos", false)).ToList();
        }

        private sealed class TesteRow
        {
            public Guid Id { get; set; }
            public Guid EstabelecimentoId { get; set; }
            public int? PedidoId { get; set; }
            public DateTime CriadoEm { get; set; }
            public DateTime? AceitoEm { get; set; }
            public DateTime? AvisadoEm { get; set; }
            public DateTime? SaiuEm { get; set; }
            public DateTime? EntregueEm { get; set; }
            public int? StatusPedido { get; set; }
            public DateTime? NotificadoEm { get; set; }
        }

        public async Task<PedidoTesteRegistro?> PedidoTesteAsync(Guid acompanhamentoId, DateTimeOffset? desde, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var parametros = new { Id = acompanhamentoId, Desde = (desde ?? DateTimeOffset.UnixEpoch).UtcDateTime };
            const string sql = @"
SELECT t.id AS Id, t.estabelecimento_id AS EstabelecimentoId, t.pedido_id AS PedidoId, t.criado_em AS CriadoEm, t.aceito_em AS AceitoEm,
       t.avisado_em AS AvisadoEm, t.saiu_em AS SaiuEm, t.entregue_em AS EntregueEm, p.status_pedido::int AS StatusPedido, {0} AS NotificadoEm
  FROM acompanhamento_pedido_teste t LEFT JOIN pedido p ON p.id = t.pedido_id AND p.id_estabelecimento = t.estabelecimento_id
 WHERE t.acompanhamento_id = @Id AND t.cancelado_em IS NULL AND t.criado_em >= @Desde
 ORDER BY t.criado_em DESC LIMIT 1;";
            var temAvisos = await AcompanhamentoSql.TabelaExisteAsync((NpgsqlConnection)cx, null, "pedido_notificacao", ct);
            var r = await cx.QueryFirstOrDefaultAsync<TesteRow>(Cmd(string.Format(sql, temAvisos
                ? "(SELECT MIN(n.enviada_em) FROM pedido_notificacao n WHERE n.pedido_id = t.pedido_id AND n.status = 'enviada')"
                : "NULL::timestamptz"), parametros, ct));
            return r == null ? null : new PedidoTesteRegistro
            {
                Id = r.Id, EstabelecimentoId = r.EstabelecimentoId, PedidoId = r.PedidoId, CriadoEm = Utc(r.CriadoEm)!.Value, AceitoEm = Utc(r.AceitoEm),
                AvisadoEm = Utc(r.AvisadoEm), SaiuEm = Utc(r.SaiuEm), EntregueEm = Utc(r.EntregueEm), StatusPedido = r.StatusPedido, NotificadoEm = Utc(r.NotificadoEm)
            };
        }

        public async Task<Guid?> ReservarPedidoTesteAsync(Guid acompanhamentoId, Guid estabelecimentoId, int usuarioId, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            // Um em andamento de um ciclo anterior (reimplantacao) nao trava o novo.
            await cx.ExecuteAsync(Cmd(@"
UPDATE acompanhamento_pedido_teste t SET cancelado_em = NOW()
 WHERE t.acompanhamento_id = @A AND t.entregue_em IS NULL AND t.cancelado_em IS NULL
   AND t.criado_em < COALESCE((SELECT MAX(h.em) FROM acompanhamento_historico h WHERE h.acompanhamento_id = @A AND h.tipo = 'fase' AND h.para = 'implantacao'), t.criado_em);",
                new { A = acompanhamentoId }, ct));
            return await cx.ExecuteScalarAsync<Guid?>(Cmd(@"
INSERT INTO acompanhamento_pedido_teste (acompanhamento_id, estabelecimento_id, criado_por) VALUES (@A, @E, @U)
ON CONFLICT DO NOTHING RETURNING id;", new { A = acompanhamentoId, E = estabelecimentoId, U = usuarioId }, ct));
        }

        public Task VincularPedidoTesteAsync(Guid id, int pedidoId, CancellationToken ct) =>
            ExecAsync("UPDATE acompanhamento_pedido_teste SET pedido_id = @Pedido WHERE id = @Id;", new { Id = id, Pedido = pedidoId }, ct);

        public Task MarcarEtapaAsync(Guid id, string etapa, DateTimeOffset em, CancellationToken ct)
        {
            // Lista fechada: o nome da coluna nunca vem do pedido.
            var coluna = etapa switch
            {
                EtapasPedidoTeste.Aceito => "aceito_em",
                EtapasPedidoTeste.ClienteAvisado => "avisado_em",
                EtapasPedidoTeste.Saiu => "saiu_em",
                EtapasPedidoTeste.Entregue => "entregue_em",
                _ => throw new ArgumentOutOfRangeException(nameof(etapa))
            };
            return ExecAsync($"UPDATE acompanhamento_pedido_teste SET {coluna} = COALESCE({coluna}, @Em) WHERE id = @Id;", new { Id = id, Em = em.UtcDateTime }, ct);
        }

        public Task CancelarPedidoTesteAsync(Guid id, CancellationToken ct) =>
            ExecAsync("UPDATE acompanhamento_pedido_teste SET cancelado_em = NOW() WHERE id = @Id AND entregue_em IS NULL;", new { Id = id }, ct);

        public async Task<DadosLojaPedido?> DadosPedidoAsync(Guid estabelecimentoId, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var r = await cx.QuerySingleOrDefaultAsync<LojaRow>(Cmd(@"
SELECT logradouro::text AS Rua, numero::text AS Numero, bairro::text AS Bairro, cidade::text AS Cidade, uf::text AS Uf,
       latitude::double precision AS Latitude, longitude::double precision AS Longitude, COALESCE(whatsapp_e164, telefone)::text AS Telefone
  FROM estabelecimentos WHERE id = @Id;", new { Id = estabelecimentoId }, ct));
            return r == null ? null : new DadosLojaPedido(r.Rua, r.Numero, r.Bairro, r.Cidade, r.Uf, r.Latitude, r.Longitude, r.Telefone);
        }

        private sealed class LojaRow
        {
            public string? Rua { get; set; }
            public string? Numero { get; set; }
            public string? Bairro { get; set; }
            public string? Cidade { get; set; }
            public string? Uf { get; set; }
            public double? Latitude { get; set; }
            public double? Longitude { get; set; }
            public string? Telefone { get; set; }
        }

        // ---- apoio

        private static Task InserirEventoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid id, EventoNovo e, CancellationToken ct) =>
            cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO acompanhamento_evento (acompanhamento_id, grupo, titulo, detalhe, usuario_id, em, chave)
VALUES (@Id, @Grupo, @Titulo, @Detalhe, @Usuario, @Em, @Chave) ON CONFLICT DO NOTHING;",
                new { Id = id, e.Grupo, e.Titulo, e.Detalhe, Usuario = e.UsuarioId, Em = e.Em.UtcDateTime, e.Chave }, tx, cancellationToken: ct));

        private async Task<bool> EmTransacao(Func<NpgsqlConnection, NpgsqlTransaction, Task<bool>> acao, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            var feito = await acao(cx, tx);
            await tx.CommitAsync(ct);
            return feito;
        }

        private async Task ExecAsync(string sql, object param, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            await cx.ExecuteAsync(Cmd(sql, param, ct));
        }

        private static async Task Item(FatosImplantacao fatos, string chave, Func<Task<FatoItem?>> ler) =>
            await Tentar(async () =>
            {
                if (await ler() is { } fato) fatos.Feitos[chave] = fato;
            });

        private static async Task<FatoItem?> Contagem(NpgsqlConnection cx, string sql, object p, Func<int, string?> resultado, CancellationToken ct)
        {
            var n = await cx.ExecuteScalarAsync<int>(Cmd(sql, p, ct));
            return n > 0 ? new FatoItem(null, null, resultado(n)) : null;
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

        private static CommandDefinition Cmd(string sql, object param, CancellationToken ct) => new(sql, param, cancellationToken: ct);

        private static DateTimeOffset? Utc(DateTime? valor) =>
            valor is { } v ? new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)) : null;
    }
}
