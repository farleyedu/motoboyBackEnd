using System.Text.Json;
using System.Text.Json.Nodes;
using APIBack.Mesas.Nucleo;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Sessao;

public sealed record ResponderAutorizacaoRequest(Guid? Chave, Guid? SolicitacaoId, bool? Aprovar, string? Motivo);
public sealed record AutorizacaoDto(Guid Id, string Tipo, Guid? MesaId, string? Detalhe, string? Motivo, string? PedidoPorNome, Guid? GarcomId, DateTime CriadoEm);
public sealed record AutorizacaoRespondidaDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, string Estado);

/// <summary>
/// O gerente responde o que o garçom pediu (<c>mesa_solicitacao</c>). Aprovar roda o comando guardado, em nome do gerente, pelo
/// <see cref="IMesasAcaoExecutor"/> que o atende; se o comando recusar (item já cancelado, mesa mudou), o pedido continua pendente.
/// </summary>
public sealed class AutorizacaoService(NpgsqlDataSource source, MesasComandos comandos, IEnumerable<IMesasAcaoExecutor> executores)
{
    private sealed class SolicitacaoRow
    {
        public string Estado { get; set; } = "";
        public string? Acao { get; set; }
        public string? Detalhe { get; set; }
        public Guid? MesaId { get; set; }
        public Guid? SessaoId { get; set; }
        public string? RespondidaPor { get; set; }
        public DateTime? RespondidaEm { get; set; }
    }

    public async Task<IReadOnlyList<AutorizacaoDto>> PendentesAsync(Guid loja, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        return (await c.QueryAsync<AutorizacaoDto>(new CommandDefinition("""
            SELECT so.id AS "Id", so.tipo AS "Tipo", so.mesa_id AS "MesaId", so.detalhe AS "Detalhe", so.motivo AS "Motivo",
                   so.pedido_por_nome AS "PedidoPorNome", s.garcom_id AS "GarcomId", so.criado_em AS "CriadoEm"
              FROM mesa_solicitacao so
              LEFT JOIN mesa_sessao s ON s.id = so.sessao_id
             WHERE so.estabelecimento_id = @loja AND so.estado = 'pendente'
             ORDER BY so.criado_em
            """, new { loja }, cancellationToken: ct))).ToList();
    }

    public Task<AutorizacaoRespondidaDto> ResponderAsync(MesasContexto ctx, ResponderAutorizacaoRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "responderAutorizacao", req.Chave, req, async op =>
        {
            if (ctx.Papel is not (MesasPermissoes.PapelDono or MesasPermissoes.PapelGerente)) throw MesasException.SemPermissao();
            var id = req.SolicitacaoId ?? throw MesasException.Validacao("Escolha o pedido.");
            var aprovar = req.Aprovar ?? throw MesasException.Validacao("Diga se autoriza ou não.");
            var motivo = string.IsNullOrWhiteSpace(req.Motivo) ? null : req.Motivo.Trim();
            if (motivo is { Length: > 280 }) throw MesasException.Validacao("Motivo grande demais.");

            // A trava na solicitação segura o segundo gerente até este terminar.
            var s = await op.C.QueryFirstOrDefaultAsync<SolicitacaoRow>(op.Sql("""
                SELECT so.estado, so.acao::text AS acao, so.detalhe, so.mesa_id AS mesaId, so.sessao_id AS sessaoId,
                       u.nome::text AS respondidaPor, so.respondida_em AS respondidaEm
                  FROM mesa_solicitacao so LEFT JOIN usuario u ON u.id::text = so.respondida_por
                 WHERE so.id = @id AND so.estabelecimento_id = @loja
                   FOR UPDATE OF so
                """, new { id, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Pedido não encontrado.");
            if (s.Estado != "pendente")
                throw new MesasException("JA_FEITO", "Esse pedido já foi respondido.", 409)
                { Detalhes = new { conflito = true, porQuem = s.RespondidaPor, quando = s.RespondidaEm } };

            object? resultado = null;
            if (aprovar) resultado = await Rodar(ctx, id, s.Acao, ct);

            var estado = aprovar ? "aprovada" : "recusada";
            await op.C.ExecuteAsync(op.Sql("""
                UPDATE mesa_solicitacao SET estado = @estado, respondida_por = @por, respondida_em = @agora,
                       resultado = CAST(@resultado AS jsonb) WHERE id = @id
                """, new { id, estado, por = ctx.Usuario.ToString(), agora = op.Agora,
                resultado = resultado is null ? null : JsonSerializer.Serialize(resultado, resultado.GetType(), MesasComandos.Json) }));
            var eventoId = await op.Evento(aprovar ? "autorizar" : "negarAutorizacao", "solicitacao", id, s.Detalhe,
                depois: aprovar ? "Autorizado" : "Negado", motivo: motivo, mesaId: s.MesaId, sessaoId: s.SessaoId);

            // A mesa perde o cadeado: sobe a versão para as telas relerem.
            if (s.MesaId is Guid mesa &&
                await op.C.ExecuteScalarAsync<bool>(op.Sql("SELECT EXISTS (SELECT 1 FROM mesa WHERE id = @mesa AND ativa)", new { mesa })))
                await op.Tocar(await op.Travar(mesa));
            var loja = ctx.Loja;
            op.Avisar(t => t.SolicitacaoMudou(loja, id, estado));
            op.Avisar(t => t.PendenciasMudou(loja, "autorizacao", null));
            return new AutorizacaoRespondidaDto(eventoId, op.Versoes, estado);
        }, ct);

    private async Task<object?> Rodar(MesasContexto ctx, Guid solicitacaoId, string? acaoJson, CancellationToken ct)
    {
        var acao = acaoJson is null ? null : JsonNode.Parse(acaoJson) as JsonObject;
        if (acao?["comando"]?.GetValue<string>() is not { } comando || acao["corpo"] is not JsonObject corpo)
            throw MesasException.Validacao("Pedido de autorização inválido.");
        var executor = executores.FirstOrDefault(x => x.Atende(comando)) ?? throw MesasException.Validacao("Esse pedido não pode ser autorizado.");
        await VersoesDeAgora(ctx.Loja, corpo, ct);
        try
        {
            // Chave = a própria solicitação: ela nunca é executada duas vezes.
            return await executor.Executar(ctx, comando, JsonSerializer.SerializeToElement(corpo), solicitacaoId, ct);
        }
        catch (MesasException ex) when (ex.Codigo == "CHAVE_REUSADA")
        {
            return null; // já tinha rodado numa tentativa que caiu antes de marcar a resposta
        }
    }

    /// <summary>As mesas podem ter mudado enquanto o gerente pensava: a aprovação usa as versões atuais.</summary>
    private async Task VersoesDeAgora(Guid loja, JsonObject corpo, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        async Task<int?> Versao(Guid mesa) => await c.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
            "SELECT versao FROM mesa_estado WHERE mesa_id = @mesa AND estabelecimento_id = @loja", new { mesa, loja }, cancellationToken: ct));

        if (corpo["mesaIds"] is JsonArray varias)
        {
            var versoes = new JsonObject();
            foreach (var n in varias)
                if (n is not null && Guid.TryParse(n.GetValue<string>(), out var m) && await Versao(m) is int v) versoes[m.ToString()] = v;
            corpo["versoes"] = versoes;
        }
        else if (corpo["mesaId"] is JsonValue um && Guid.TryParse(um.GetValue<string>(), out var mesa) && corpo.ContainsKey("versaoMesa"))
            corpo["versaoMesa"] = await Versao(mesa);
    }
}
