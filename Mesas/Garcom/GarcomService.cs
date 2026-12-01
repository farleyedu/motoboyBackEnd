using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Sessao;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Garcom;

/// <summary>Resumo do app do garçom (P12). O garçom só vê o que é das mesas dele; gerente e dono veem a loja.</summary>
public sealed class GarcomService(NpgsqlDataSource source)
{
    private sealed class EuRow
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = "";
    }

    private sealed class FeitoRow
    {
        public DateTime Quando { get; set; }
        public string Acao { get; set; } = "";
        public string? Alvo { get; set; }
    }

    public async Task<GarcomResumoDto> ResumoAsync(MesasContexto ctx, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        CommandDefinition Sql(string sql, object? args = null) => new(sql, args, cancellationToken: ct);

        var eu = await c.QueryFirstOrDefaultAsync<EuRow>(Sql("""
            SELECT id, nome::text AS nome FROM gestao_pessoas WHERE estabelecimento_id = @loja AND usuario_id = @u AND ativo ORDER BY atualizado_em DESC LIMIT 1
            """, new { loja = ctx.Loja, u = ctx.Usuario }));
        var agora = await c.ExecuteScalarAsync<DateTime>(Sql("SELECT NOW()"));
        var nome = eu?.Nome ?? await c.ExecuteScalarAsync<string?>(Sql("SELECT nome::text FROM usuario WHERE id = @u", new { u = ctx.Usuario })) ?? "Equipe";
        // Gestor vê tudo; garçom sem cadastro não vê nada de ninguém.
        var gestor = ctx.Papel is MesasPermissoes.PapelDono or MesasPermissoes.PapelGerente;
        Guid? so = gestor ? null : eu?.Id ?? Guid.Empty;

        var mesas = (await c.QueryAsync<GarcomMesaDto>(Sql("""
            SELECT m.id AS "MesaId", s.conta_pedida_em AS "ContaPedidaEm", s.ultimo_pedido_em AS "UltimoPedidoEm",
                   u.encerrada_em AS "LimparDesde", u.garcom_id AS "LimparGarcomId"
              FROM mesa m
              JOIN mesa_estado e ON e.mesa_id = m.id
              LEFT JOIN mesa_sessao s ON s.id = e.sessao_id
              LEFT JOIN LATERAL (
                   SELECT x.encerrada_em, x.garcom_id FROM mesa_sessao_mesa sm JOIN mesa_sessao x ON x.id = sm.sessao_id
                    WHERE sm.mesa_id = m.id ORDER BY sm.ate DESC NULLS LAST LIMIT 1) u ON e.status = 'aguardando_limpeza'
             WHERE m.estabelecimento_id = @loja AND m.ativa AND (s.id IS NOT NULL OR e.status = 'aguardando_limpeza')
               AND (CAST(@so AS uuid) IS NULL OR COALESCE(s.garcom_id, u.garcom_id) = @so OR (s.id IS NOT NULL AND s.garcom_id IS NULL))
            """, new { loja = ctx.Loja, so }))).ToList();

        var chamados = (await c.QueryAsync<GarcomChamadoDto>(Sql("""
            SELECT ch.id AS "Id", s.mesa_id AS "MesaId", ch.tipo AS "Tipo", ch.motivo AS "Motivo", p.nome::text AS "PessoaNome", ch.estado AS "Estado",
                   ch.garcom_id AS "GarcomId", ch.a_caminho_por AS "ACaminhoPor",
                   (ch.estado = 'a_caminho' AND CAST(@eu AS uuid) IS NOT NULL AND ch.garcom_id = @eu) IS TRUE AS "ACaminhoMeu", ch.criado_em AS "CriadoEm"
              FROM mesa_chamado ch
              JOIN mesa_sessao s ON s.id = ch.sessao_id
              LEFT JOIN mesa_pessoa p ON p.id = ch.pessoa_id
             WHERE ch.estabelecimento_id = @loja AND ch.estado IN ('aberto', 'a_caminho') AND s.estado = 'aberta'
               AND (CAST(@so AS uuid) IS NULL OR COALESCE(ch.garcom_id, s.garcom_id) = @so OR COALESCE(ch.garcom_id, s.garcom_id) IS NULL)
             ORDER BY ch.criado_em
            """, new { loja = ctx.Loja, so, eu = eu?.Id }))).ToList();

        var colegas = (await c.QueryAsync<GarcomColegaDto>(Sql("""
            SELECT g.id AS "PessoaId", g.nome::text AS "Nome",
                   EXISTS (SELECT 1 FROM gestao_ponto_pausa pa WHERE pa.ponto_id = po.id AND pa.fim IS NULL) AS "Pausa",
                   (SELECT count(*) FROM mesa_sessao s WHERE s.estabelecimento_id = @loja AND s.estado = 'aberta' AND s.garcom_id = g.id)::int AS "Mesas"
              FROM gestao_ponto po
              JOIN gestao_pessoas g ON g.id = po.pessoa_id
             WHERE po.estabelecimento_id = @loja AND po.saida IS NULL AND g.ativo AND g.funcao_codigo IN ('garcom', 'gerente_salao')
               AND g.id IS DISTINCT FROM CAST(@eu AS uuid)
             ORDER BY 2
            """, new { loja = ctx.Loja, eu = eu?.Id }))).ToList();

        return new GarcomResumoDto(eu?.Id, nome, ctx.Papel, agora, mesas, chamados, colegas, await Feitos(c, ctx, eu?.Id, ct), await Solicitacoes(c, ctx, ct));
    }

    /// <summary>O que a pessoa fez desde que bateu o ponto (o aberto, ou o último das últimas 16 h).</summary>
    private static async Task<GarcomFeitosDto> Feitos(NpgsqlConnection c, MesasContexto ctx, Guid? eu, CancellationToken ct)
    {
        CommandDefinition Sql(string sql, object? args = null) => new(sql, args, cancellationToken: ct);
        var desde = eu is null ? null : await c.ExecuteScalarAsync<DateTime?>(Sql("""
            SELECT entrada FROM gestao_ponto WHERE estabelecimento_id = @loja AND pessoa_id = @eu AND (saida IS NULL OR entrada > NOW() - INTERVAL '16 hours')
             ORDER BY (saida IS NULL) DESC, entrada DESC LIMIT 1
            """, new { loja = ctx.Loja, eu }));
        if (desde is null) return new GarcomFeitosDto(0, null, 0, Array.Empty<GarcomFeitoDto>());
        var args = new { loja = ctx.Loja, ator = ctx.Usuario.ToString(), desde, eu };
        var linhas = (await c.QueryAsync<FeitoRow>(Sql("""
            SELECT quando, acao, alvo_rotulo AS alvo FROM mesa_evento
             WHERE estabelecimento_id = @loja AND ator_id = @ator AND quando >= @desde
               AND acao IN ('entregar', 'atenderChamado', 'aprovarPedido', 'liberarLimpeza')
             ORDER BY quando DESC
            """, args))).ToList();
        var media = await c.ExecuteScalarAsync<double?>(Sql("""
            SELECT avg(EXTRACT(EPOCH FROM (i.t_entregue - i.t_pronto)))::float8
              FROM mesa_evento e JOIN mesa_item i ON i.id = e.alvo_id
             WHERE e.estabelecimento_id = @loja AND e.ator_id = @ator AND e.quando >= @desde AND e.acao = 'entregar'
               AND i.t_pronto IS NOT NULL AND i.t_entregue >= i.t_pronto AND NOT i.entrega_presumida
            """, args));
        var atendidas = await c.ExecuteScalarAsync<int>(Sql("""
            SELECT count(*)::int FROM mesa_sessao WHERE estabelecimento_id = @loja AND garcom_id = @eu AND (estado = 'aberta' OR encerrada_em >= @desde)
            """, args));
        return new GarcomFeitosDto(linhas.Count, media is double s ? (int)Math.Round(s) : null, atendidas,
            linhas.Take(8).Select(l => new GarcomFeitoDto(l.Quando, Rotulo(l.Acao) + (string.IsNullOrWhiteSpace(l.Alvo) ? "" : " · " + l.Alvo))).ToList());
    }

    private static string Rotulo(string acao) => acao == "aprovarPedido" ? "Aprovou pedido" : SessaoRegras.RotuloAcao(acao);

    private static async Task<IReadOnlyList<GarcomSolicitacaoDto>> Solicitacoes(NpgsqlConnection c, MesasContexto ctx, CancellationToken ct) =>
        (await c.QueryAsync<GarcomSolicitacaoDto>(new CommandDefinition("""
            SELECT so.id AS "Id", so.tipo AS "Tipo", so.detalhe AS "Detalhe", so.estado AS "Estado", u.nome::text AS "RespondidaPor", so.criado_em AS "CriadoEm"
              FROM mesa_solicitacao so
              LEFT JOIN usuario u ON u.id::text = so.respondida_por
             WHERE so.estabelecimento_id = @loja AND so.pedido_por = @por AND so.criado_em > NOW() - INTERVAL '16 hours'
             ORDER BY so.criado_em DESC LIMIT 5
            """, new { loja = ctx.Loja, por = ctx.Usuario.ToString() }, cancellationToken: ct))).ToList();
}
