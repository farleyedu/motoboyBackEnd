using System.Text.Json;
using System.Text.Json.Nodes;
using APIBack.Acontecimentos;
using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Sessao;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Ganhos;

/// <summary>
/// Gorjeta, avaliação, repasse e ganhos do garçom (P15, CONTRATO-API §3.7, §4.1). A gorjeta grava a regra de repasse vigente (D14)
/// e lança o repasse a pagar no livro e em Equipe e remuneração (tipo <c>saldo_remuneracao</c>, uma linha por pessoa), ligado ao ponto.
/// Dinheiro na mão 'ficou' fica 100% com o garçom (só aparece nos ganhos, já pago). Avaliação anônima entra só no total.
/// </summary>
public sealed class GanhosService(MesasComandos comandos, NpgsqlDataSource source, IAcontecimentosService livro)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ================================================================ comandos

    public Task<GorjetaFeitaDto> DeixarGorjetaAsync(MesasContexto ctx, DeixarGorjetaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "deixarGorjeta", req.Chave, req, async op =>
        {
            var garcomId = req.GarcomId ?? throw MesasException.Validacao("Escolha o garçom.");
            var forma = (req.Forma ?? "pix").Trim().ToLowerInvariant();
            if (forma is not ("pix" or "cartao" or "dinheiro" or "vr" or "dinheiro_mao")) throw MesasException.Validacao("Forma inválida.");
            string? dinheiroMao = null;
            if (forma == "dinheiro_mao")
            {
                if (ctx.Papel != MesasPermissoes.PapelGarcom) throw MesasException.Validacao("Dinheiro na mão é o garçom que registra.");
                dinheiroMao = (req.DinheiroMao ?? "devolveu").Trim().ToLowerInvariant();
                if (dinheiroMao is not ("ficou" or "devolveu")) throw MesasException.Validacao("Diga se o dinheiro ficou com você ou foi devolvido.");
            }
            var valor = GanhosRegras.R2(req.Valor ?? 0m);
            if (valor <= 0) throw MesasException.Validacao("Informe o valor da gorjeta.");
            if (!await GorjetaAtiva(op)) throw MesasException.Validacao("A casa não recebe gorjeta pelo celular.");

            var garcom = await GarcomDaEquipe(op, garcomId);
            var sessaoId = req.MesaId is Guid mesaId ? await SessaoDaMesa(op, mesaId) : null;
            await op.ExigirPontoSeGarcom();

            var (gorjetaId, direto, fundo) = await GravarGorjeta(op, ctx, sessaoId, null, req.PessoaId, garcom, valor, forma, dinheiroMao, null);
            if (sessaoId is Guid s) await TocarSessao(op, s);
            var loja = ctx.Loja; var mid = req.MesaId;
            var eventoId = await op.Evento("deixarGorjeta", "garcom", garcomId, garcom.Nome,
                depois: $"Gorjeta R$ {valor:0.00}" + (req.Anonimo == true ? " · anônima" : ""), mesaId: req.MesaId, sessaoId: sessaoId);
            op.Avisar(t => t.Aviso(loja, "gorjeta", gorjetaId, mid, garcomId));
            return new GorjetaFeitaDto(eventoId, op.Versoes, gorjetaId, valor, direto, fundo);
        }, ct);

    public Task<AvaliacaoFeitaDto> AvaliarAsync(MesasContexto ctx, AvaliarRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "avaliar", req.Chave, req, async op =>
        {
            var comandaId = req.ComandaId ?? throw MesasException.Validacao("Escolha a comanda.");
            var estrelas = req.Estrelas ?? 0;
            if (estrelas is < 1 or > 5) throw MesasException.Validacao("Escolha de 1 a 5 estrelas.");
            var anon = req.Anonimo == true;

            var cmd = await op.C.QueryFirstOrDefaultAsync<ComandaMini>(op.Sql("""
                SELECT c.id AS id, c.sessao_id AS sessaoId, c.pessoa_id AS pessoaId, c.avaliada AS avaliada,
                       s.garcom_id AS garcomId, sm.mesa_id AS mesaId
                  FROM mesa_comanda c
                  JOIN mesa_sessao s ON s.id = c.sessao_id
                  LEFT JOIN mesa_sessao_mesa sm ON sm.sessao_id = s.id AND sm.ate IS NULL
                 WHERE c.id = @c AND c.estabelecimento_id = @loja
                 LIMIT 1
                """, new { c = comandaId, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Comanda não encontrada.");
            if (cmd.Avaliada) throw JaFeito("Esse atendimento já foi avaliado.");
            var garcomId = req.GarcomId ?? cmd.GarcomId ?? throw MesasException.Validacao("Escolha o garçom que atendeu.");
            var garcom = await GarcomDaEquipe(op, garcomId);

            // Anônima: a gorjeta não entra (só o total da avaliação, sem autor nem mesa) — fiel ao protótipo.
            var gorjeta = anon ? 0m : GanhosRegras.R2(req.Gorjeta ?? 0m);
            Guid? gorjetaId = null; decimal direto = 0, fundo = 0;
            if (gorjeta > 0 && await GorjetaAtiva(op))
            {
                var forma = (req.FormaGorjeta ?? "pix").Trim().ToLowerInvariant();
                if (forma is not ("pix" or "cartao")) forma = "pix";
                (gorjetaId, direto, fundo) = await GravarGorjeta(op, ctx, cmd.SessaoId, comandaId, cmd.PessoaId, garcom, gorjeta, forma, null, null);
            }

            var id = Guid.NewGuid();
            var elogios = (req.Elogios ?? new List<string>()).Select(e => (e ?? "").Trim()).Where(e => e.Length is > 0 and <= 40).Take(8).ToArray();
            var texto = string.IsNullOrWhiteSpace(req.Texto) ? null : req.Texto.Trim();
            if (texto is { Length: > 280 }) texto = texto[..280];
            var nome = anon ? null : await op.C.QueryFirstOrDefaultAsync<string?>(op.Sql(
                "SELECT nome::text FROM mesa_pessoa WHERE id = @p", new { p = cmd.PessoaId }));
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_avaliacao (id, estabelecimento_id, garcom_id, estrelas, elogios, texto, anonima, sessao_id, comanda_id, pessoa_id, nome, gorjeta_id, criado_em)
                VALUES (@id, @loja, @g, @estrelas, @elogios, @texto, @anon, @sessao, @comanda, @pessoa, @nome, @gorjeta, @agora)
                """, new
            {
                id, loja = ctx.Loja, g = garcomId, estrelas = (short)estrelas, elogios, texto, anon = anon,
                sessao = anon ? (Guid?)null : cmd.SessaoId, comanda = anon ? (Guid?)null : comandaId,
                pessoa = anon ? (Guid?)null : cmd.PessoaId, nome, gorjeta = gorjetaId, agora = op.Agora
            }));
            await op.C.ExecuteAsync(op.Sql("UPDATE mesa_comanda SET avaliada = TRUE WHERE id = @c", new { c = comandaId }));

            // Avaliação ruim (≤ 2★) vira aviso para o gerente (CONTRATO §3.7, mesa_aviso_gestor tipo 'avaliacao').
            if (estrelas <= 2)
                await op.C.ExecuteAsync(op.Sql("""
                    INSERT INTO mesa_aviso_gestor (id, estabelecimento_id, tipo, mesa_id, valor, motivo, por, texto, lido, criado_em)
                    VALUES (@id, @loja, 'avaliacao', @mesa, 0, @motivo, @por, @txt, FALSE, @agora)
                    """, new
                {
                    id = Guid.NewGuid(), loja = ctx.Loja, mesa = anon ? (Guid?)null : cmd.MesaId,
                    motivo = texto ?? (elogios.Length > 0 ? string.Join(", ", elogios) : "sem comentário"),
                    por = anon ? "Cliente (anônimo)" : (nome ?? "Cliente"),
                    txt = $"Avaliação {estrelas} ★ de {SessaoRegras.PrimeiroNome(garcom.Nome)}", agora = op.Agora
                }));

            var loja2 = ctx.Loja; var mid = anon ? (Guid?)null : cmd.MesaId; var gid = garcomId;
            var eventoId = await op.Evento("avaliar", "garcom", garcomId, garcom.Nome,
                depois: $"{estrelas} ★" + (anon ? " · anônima" : gorjeta > 0 ? $" · gorjeta R$ {gorjeta:0.00}" : ""),
                mesaId: anon ? null : cmd.MesaId, sessaoId: anon ? null : cmd.SessaoId);
            op.Avisar(t => t.Aviso(loja2, "gorjeta", id, mid, gid));
            return new AvaliacaoFeitaDto(eventoId, op.Versoes, id, gorjetaId, gorjeta);
        }, ct);

    // ================================================================ gravar gorjeta + repasse

    /// <summary>Grava a gorjeta com a regra vigente congelada, as linhas de repasse (direto + fundo) e lança o repasse a pagar.</summary>
    private async Task<(Guid GorjetaId, decimal Direto, decimal Fundo)> GravarGorjeta(MesasOperacao op, MesasContexto ctx, Guid? sessaoId,
        Guid? comandaId, Guid? pessoaId, GarcomEquipe garcom, decimal valor, string forma, string? dinheiroMao, Guid? recebimentoId)
    {
        var regra = await LerRegra(op);
        var pontoGarcom = await PontoAbertoDe(op, garcom.Id);

        Repasse repasse;
        bool jaPago;
        if (dinheiroMao == "ficou")
        {
            // 100% do garçom, já na mão: uma linha direta, sem lançar no livro.
            repasse = new Repasse(valor, 0m, new[] { new LinhaRepasse(garcom.Id, GanhosRegras.Direto, valor, pontoGarcom) });
            jaPago = true;
        }
        else
        {
            var candidatos = await Candidatos(op, regra.Funcoes);
            repasse = GanhosRegras.Repartir(valor, regra, garcom.Id, pontoGarcom, candidatos);
            jaPago = false;
        }

        var gorjetaId = Guid.NewGuid();
        var regraJson = JsonSerializer.Serialize(new { diretoPct = regra.DiretoPct, fundo = new { funcoes = regra.Funcoes, soComPonto = regra.SoComPonto, divisao = regra.Divisao } }, Json);
        await op.C.ExecuteAsync(op.Sql("""
            INSERT INTO mesa_gorjeta (id, estabelecimento_id, sessao_id, comanda_id, garcom_id, valor, forma, recebimento_id, regra, direto, fundo, estornada, dinheiro_mao, quando)
            VALUES (@id, @loja, @sessao, @comanda, @g, @valor, @forma, @rec, CAST(@regra AS jsonb), @direto, @fundo, FALSE, @dm, @agora)
            """, new
        {
            id = gorjetaId, loja = ctx.Loja, sessao = sessaoId, comanda = comandaId, g = garcom.Id, valor, forma,
            rec = recebimentoId ?? Guid.NewGuid(), regra = regraJson, direto = repasse.Direto, fundo = repasse.Fundo, dm = dinheiroMao, agora = op.Agora
        }));

        foreach (var linha in repasse.Linhas)
        {
            var repasseId = Guid.NewGuid();
            Guid? acontecimentoId = null;
            if (!jaPago)
                acontecimentoId = await LancarRepasse(op, ctx, gorjetaId, repasseId, linha);
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_repasse (id, estabelecimento_id, gorjeta_id, pessoa_id, valor, tipo, ponto_id, pago, acontecimento_id, criado_em)
                VALUES (@id, @loja, @gorjeta, @pessoa, @valor, @tipo, @ponto, @pago, @acontecimento, @agora)
                """, new
            {
                id = repasseId, loja = ctx.Loja, gorjeta = gorjetaId, pessoa = linha.PessoaId, valor = linha.Valor, tipo = linha.Tipo,
                ponto = linha.PontoId, pago = jaPago, acontecimento = acontecimentoId, agora = op.Agora
            }));
        }
        return (gorjetaId, repasse.Direto, repasse.Fundo);
    }

    /// <summary>Lança uma linha de repasse como despesa a pagar no livro — aparece em Equipe e remuneração (tipo saldo_remuneracao, por pessoaId).</summary>
    private async Task<Guid> LancarRepasse(MesasOperacao op, MesasContexto ctx, Guid gorjetaId, Guid repasseId, LinhaRepasse linha)
    {
        var nome = await op.C.QueryFirstOrDefaultAsync<string?>(op.Sql(
            "SELECT nome::text FROM gestao_pessoas WHERE id = @p AND estabelecimento_id = @loja", new { p = linha.PessoaId, loja = ctx.Loja })) ?? "Equipe";
        var descricao = $"Gorjeta ({(linha.Tipo == GanhosRegras.Fundo ? "fundo" : "direto")}) · {nome}";
        var r = await livro.Publicar(op.C, op.Tx, ctx.Loja, ctx.Usuario, new PublicarAcontecimentoRequest
        {
            ChaveIdempotencia = $"mesas:gorjeta:{gorjetaId}:{repasseId}",
            Tipo = "saldo_remuneracao",
            Modulo = ModuloGestao.Equipe,
            DataFato = new DateTimeOffset(DateTime.SpecifyKind(op.Agora, DateTimeKind.Utc)),
            Descricao = descricao,
            Origem = new OrigemRef { Tipo = "mesa_repasse", Id = repasseId.ToString() },
            Dados = JsonSerializer.SerializeToElement(new { pessoaId = linha.PessoaId, pessoaNome = nome, gorjetaId, tipo = linha.Tipo, pontoId = linha.PontoId }, Json),
            Lancamentos = new()
            {
                new LancamentoRequest
                {
                    Natureza = Natureza.Despesa, Valor = linha.Valor, Status = StatusLancamento.APagar,
                    Categoria = "equipe", Finalidade = "gorjeta", Descricao = descricao,
                },
            },
        }, op.Ct);
        return r.Id;
    }

    // ================================================================ leituras

    public async Task<GanhosDto> GanhosAsync(MesasContexto ctx, Guid garcomId, DateOnly? dia, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        await MesasEscopo.ExigirProprio(c, null, ctx, garcomId, "Você só vê os seus ganhos.", ct);
        var tz = await livro.Fuso(ctx.Loja, ct);
        var d = dia ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).DateTime);
        var inicioLocal = d.ToDateTime(TimeOnly.MinValue);
        var de = new DateTimeOffset(inicioLocal, tz.GetUtcOffset(inicioLocal)).UtcDateTime;
        var ate = de.AddDays(1);

        var config = await Config(c, ctx.Loja, ct);
        var rem = LerNode(config, "remuneracaoGarcom", "padrao");

        // Vendas e mesas atendidas do garçom no dia (itens não cancelados das sessões que ele atende).
        var venda = await c.QueryFirstOrDefaultAsync<(decimal Vendas, int Mesas, int Pessoas)>(new CommandDefinition("""
            WITH sess AS (
                SELECT DISTINCT s.id, sm.mesa_id
                  FROM mesa_sessao s
                  JOIN mesa_sessao_mesa sm ON sm.sessao_id = s.id AND sm.ate IS NULL
                 WHERE s.estabelecimento_id = @loja AND s.garcom_id = @g AND s.aberta_em >= @de AND s.aberta_em < @ate
            )
            SELECT
              COALESCE((SELECT SUM(i.preco * i.qtd) FROM mesa_item i
                         WHERE i.sessao_id IN (SELECT id FROM sess) AND i.estado NOT IN ('cancelado', 'rascunho')), 0) AS Vendas,
              (SELECT COUNT(DISTINCT mesa_id)::int FROM sess) AS Mesas,
              COALESCE((SELECT COUNT(*)::int FROM mesa_pessoa p WHERE p.sessao_id IN (SELECT id FROM sess)), 0) AS Pessoas
            """, new { loja = ctx.Loja, g = garcomId, de, ate }, cancellationToken: ct));

        // Gorjetas do garçom (o que lhe cabe: as linhas de repasse para ele, de gorjetas não estornadas no dia).
        var gj = await c.QueryFirstOrDefaultAsync<(int Qtd, decimal Total, decimal Direto, decimal Fundo)>(new CommandDefinition("""
            SELECT COUNT(DISTINCT g.id)::int AS Qtd,
                   COALESCE(SUM(r.valor), 0) AS Total,
                   COALESCE(SUM(r.valor) FILTER (WHERE r.tipo = 'direto'), 0) AS Direto,
                   COALESCE(SUM(r.valor) FILTER (WHERE r.tipo = 'fundo'), 0) AS Fundo
              FROM mesa_repasse r
              JOIN mesa_gorjeta g ON g.id = r.gorjeta_id
             WHERE r.estabelecimento_id = @loja AND r.pessoa_id = @g AND NOT g.estornada AND g.quando >= @de AND g.quando < @ate
            """, new { loja = ctx.Loja, g = garcomId, de, ate }, cancellationToken: ct));

        var linhas = new List<LinhaGanhoDto>();
        decimal diariaV = Num(rem, "diaria", "valor"), atendV = Num(rem, "atendimento", "valor"), comPct = Num(rem, "comissao", "percentual");
        var trabalhou = venda.Mesas > 0 || gj.Qtd > 0;
        if (Bool(rem, "diaria", "ativa") && trabalhou)
            linhas.Add(new("diaria", "Diária", GanhosRegras.R2(diariaV), "Valor fixo por turno trabalhado."));
        if (Bool(rem, "atendimento", "ativa"))
        {
            var porPessoa = (Texto(rem, "atendimento", "por") ?? "mesa") == "pessoa";
            var n = porPessoa ? venda.Pessoas : venda.Mesas;
            linhas.Add(new("atendimento", $"Por atendimento ({n})", GanhosRegras.R2(n * atendV), $"R$ {atendV:0.00} por {(porPessoa ? "pessoa" : "mesa")} atendida."));
        }
        if (Bool(rem, "comissao", "ativa"))
            linhas.Add(new("comissao", $"Comissão ({comPct:0.##}% de R$ {venda.Vendas:0.00})", GanhosRegras.R2(venda.Vendas * comPct / 100m), $"{comPct:0.##}% do que você vendeu, sem a taxa de serviço."));
        if (Bool(rem, "gorjeta", "ativa") && gj.Total > 0)
            linhas.Add(new("gorjeta", $"Gorjetas ({gj.Qtd})", GanhosRegras.R2(gj.Total), "A sua parte das gorjetas do dia."));

        var metas = Metas(config, venda.Mesas);
        if (Bool(rem, "metas", "ativa"))
        {
            var batidas = metas.Where(m => m.Ok && m.Premio > 0).ToList();
            if (batidas.Count > 0)
                linhas.Add(new("metas", $"Metas batidas ({batidas.Count})", GanhosRegras.R2(batidas.Sum(m => m.Premio)),
                    string.Join(" · ", batidas.Select(m => $"{m.Rotulo} {m.Feito:0.##}/{m.Alvo:0.##}"))));
        }

        return new GanhosDto(garcomId, d, GanhosRegras.R2(linhas.Sum(l => l.Valor)), linhas, venda.Mesas, venda.Pessoas,
            GanhosRegras.R2(venda.Vendas), new GorjetasResumoDto(gj.Qtd, GanhosRegras.R2(gj.Total), GanhosRegras.R2(gj.Direto), GanhosRegras.R2(gj.Fundo)), metas);
    }

    public async Task<AvaliacoesDto> AvaliacoesAsync(MesasContexto ctx, Guid garcomId, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        await MesasEscopo.ExigirProprio(c, null, ctx, garcomId, "Você só vê as suas avaliações.", ct);
        var rows = (await c.QueryAsync<AvaliacaoRow>(new CommandDefinition("""
            SELECT id, estrelas, elogios, texto, anonima AS anon, nome, sessao_id AS sessaoId, comanda_id AS comandaId,
                   (SELECT sm.mesa_id FROM mesa_sessao_mesa sm WHERE sm.sessao_id = a.sessao_id AND sm.ate IS NULL LIMIT 1) AS mesaId, criado_em AS quando
              FROM mesa_avaliacao a WHERE estabelecimento_id = @loja AND garcom_id = @g ORDER BY criado_em DESC
            """, new { loja = ctx.Loja, g = garcomId }, cancellationToken: ct))).ToList();
        var gj = await c.QueryFirstOrDefaultAsync<(int Qtd, decimal Total, decimal Direto, decimal Fundo)>(new CommandDefinition("""
            SELECT COUNT(DISTINCT g.id)::int AS Qtd, COALESCE(SUM(r.valor), 0) AS Total,
                   COALESCE(SUM(r.valor) FILTER (WHERE r.tipo = 'direto'), 0) AS Direto,
                   COALESCE(SUM(r.valor) FILTER (WHERE r.tipo = 'fundo'), 0) AS Fundo
              FROM mesa_repasse r JOIN mesa_gorjeta g ON g.id = r.gorjeta_id
             WHERE r.estabelecimento_id = @loja AND r.pessoa_id = @g AND NOT g.estornada
            """, new { loja = ctx.Loja, g = garcomId }, cancellationToken: ct));

        decimal Media(IEnumerable<AvaliacaoRow> a) { var l = a.ToList(); return l.Count == 0 ? 0 : Math.Round((decimal)l.Sum(x => x.Estrelas) / l.Count, 1); }
        Dictionary<string, int> Elog(IEnumerable<AvaliacaoRow> a) { var o = new Dictionary<string, int>(); foreach (var x in a) foreach (var e in x.Elogios) o[e] = o.GetValueOrDefault(e) + 1; return o; }
        var pub = rows.Where(x => !x.Anon).ToList();
        var an = rows.Where(x => x.Anon).ToList();
        return new AvaliacoesDto(garcomId, rows.Count, Media(rows), Elog(rows),
            pub.Select(x => new AvaliacaoPublicaDto(x.Id, x.Estrelas, x.Elogios, x.Texto, x.Nome, x.MesaId, x.Quando)).ToList(),
            new AvaliacoesAnonimasDto(an.Count, Media(an), Elog(an), an.Select(x => new AvaliacaoAnonimaDto(x.Estrelas, x.Elogios, x.Texto, x.Quando)).ToList()),
            new GorjetasResumoDto(gj.Qtd, GanhosRegras.R2(gj.Total), GanhosRegras.R2(gj.Direto), GanhosRegras.R2(gj.Fundo)));
    }

    // ================================================================ helpers

    private static IReadOnlyList<MetaDto> Metas(JsonObject config, int mesas)
    {
        var mg = LerNode(config, "metasGarcom");
        if (mg is null || mg["ativa"]?.GetValue<bool>() != true || mg["metas"] is not JsonArray arr) return Array.Empty<MetaDto>();
        var lista = new List<MetaDto>();
        foreach (var m in arr.OfType<JsonObject>())
        {
            var id = m["id"]?.GetValue<string>() ?? "";
            var rotulo = m["rotulo"]?.GetValue<string>() ?? id;
            var alvo = NumNode(m["alvo"]);
            var premio = NumNode(m["premio"]);
            decimal feito = id == "mesas" ? mesas : 0m;   // metas por categoria dependem do cardápio (P16/P20 refinam); "mesas" já dá para testar
            lista.Add(new MetaDto(id, rotulo, feito, alvo, premio, feito >= alvo && alvo > 0));
        }
        return lista;
    }

    private async Task<RegraRepasse> LerRegra(MesasOperacao op)
    {
        var repasse = LerNode(await op.Config(), "gorjeta", "repasse");
        if (repasse is null) return RegraRepasse.Padrao;
        var diretoPct = NumNode(repasse["diretoPct"]);
        var fundo = repasse["fundo"] as JsonObject;
        var funcoes = (fundo?["funcoes"] as JsonArray)?.Select(n => n?.GetValue<string>() ?? "").Where(s => s.Length > 0).ToList() ?? new List<string> { "garcom" };
        var soComPonto = fundo?["soComPonto"]?.GetValue<bool>() ?? true;
        var divisao = fundo?["divisao"]?.GetValue<string>() ?? "igual";
        return new RegraRepasse(diretoPct == 0 && repasse["diretoPct"] is null ? 100m : diretoPct, funcoes, soComPonto, divisao);
    }

    private async Task<IReadOnlyList<CandidatoFundo>> Candidatos(MesasOperacao op, IReadOnlyList<string> funcoes)
    {
        if (funcoes.Count == 0) return Array.Empty<CandidatoFundo>();
        var pontos = LerNode(await op.Config(), "servico", "pontos") as JsonObject;
        var rows = await op.C.QueryAsync<(Guid PessoaId, string Funcao, Guid? PontoId)>(op.Sql("""
            SELECT p.id AS PessoaId, p.funcao_codigo AS Funcao,
                   (SELECT gp.id FROM gestao_ponto gp
                     WHERE gp.estabelecimento_id = p.estabelecimento_id AND gp.pessoa_id = p.id AND gp.saida IS NULL
                     ORDER BY gp.entrada DESC LIMIT 1) AS PontoId
              FROM gestao_pessoas p
             WHERE p.estabelecimento_id = @loja AND p.ativo AND p.funcao_codigo = ANY(@funcoes)
            """, new { loja = op.Ctx.Loja, funcoes = funcoes.ToArray() }));
        return rows.Select(r => new CandidatoFundo(r.PessoaId, r.Funcao ?? "", r.PontoId,
            pontos?[r.PessoaId.ToString()] is JsonValue v && v.TryGetValue<double>(out var p) ? (decimal)p : 1m)).ToList();
    }

    private static Task<Guid?> PontoAbertoDe(MesasOperacao op, Guid pessoaId) => op.C.QueryFirstOrDefaultAsync<Guid?>(op.Sql("""
        SELECT id FROM gestao_ponto WHERE estabelecimento_id = @loja AND pessoa_id = @p AND saida IS NULL ORDER BY entrada DESC LIMIT 1
        """, new { loja = op.Ctx.Loja, p = pessoaId }));

    private async Task<bool> GorjetaAtiva(MesasOperacao op) => LerNode(await op.Config(), "gorjeta")?["ativa"]?.GetValue<bool>() ?? true;

    private static async Task<GarcomEquipe> GarcomDaEquipe(MesasOperacao op, Guid garcomId)
    {
        var g = await op.C.QueryFirstOrDefaultAsync<(string Nome, string? Funcao)>(op.Sql(
            "SELECT nome::text AS Nome, funcao_codigo AS Funcao FROM gestao_pessoas WHERE id = @id AND estabelecimento_id = @loja AND ativo",
            new { id = garcomId, loja = op.Ctx.Loja }));
        if (g.Nome is null) throw MesasException.NaoEncontrado("Garçom não encontrado.");
        if (g.Funcao is not ("garcom" or "gerente_salao")) throw MesasException.Validacao($"{SessaoRegras.PrimeiroNome(g.Nome)} não é garçom.");
        return new GarcomEquipe(garcomId, g.Nome);
    }

    private static Task<Guid?> SessaoDaMesa(MesasOperacao op, Guid mesaId) => op.C.QueryFirstOrDefaultAsync<Guid?>(op.Sql(
        "SELECT sessao_id FROM mesa_estado WHERE mesa_id = @m AND estabelecimento_id = @loja", new { m = mesaId, loja = op.Ctx.Loja }));

    private static async Task TocarSessao(MesasOperacao op, Guid sessaoId)
    {
        var mesas = await op.TravarSessao(sessaoId);
        if (mesas.Count > 0) await op.TocarTodas(mesas);
    }

    private static async Task<JsonObject> Config(NpgsqlConnection c, Guid loja, CancellationToken ct)
    {
        var dados = await c.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT dados::text FROM mesas_config WHERE estabelecimento_id = @loja", new { loja }, cancellationToken: ct));
        return MesasConfigRegras.Efetiva(dados is null ? null : JsonNode.Parse(dados) as JsonObject);
    }

    private static JsonObject? LerNode(JsonObject config, params string[] caminho)
    {
        JsonNode? n = config;
        foreach (var p in caminho) n = (n as JsonObject)?[p];
        return n as JsonObject;
    }

    private static bool Bool(JsonObject? o, string a, string b) => (o?[a] as JsonObject)?[b]?.GetValue<bool>() ?? false;
    private static string? Texto(JsonObject? o, string a, string b) => (o?[a] as JsonObject)?[b]?.GetValue<string>();
    private static decimal Num(JsonObject? o, string a, string b) => NumNode((o?[a] as JsonObject)?[b]);
    private static decimal NumNode(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? (decimal)d : 0m;

    private static MesasException JaFeito(string mensagem) => new("JA_FEITO", mensagem, 409) { Detalhes = new { conflito = true } };

    private sealed record GarcomEquipe(Guid Id, string Nome);
    private sealed class ComandaMini { public Guid Id { get; set; } public Guid SessaoId { get; set; } public Guid? PessoaId { get; set; } public bool Avaliada { get; set; } public Guid? GarcomId { get; set; } public Guid? MesaId { get; set; } }
    private sealed class AvaliacaoRow { public Guid Id { get; set; } public short Estrelas { get; set; } public string[] Elogios { get; set; } = Array.Empty<string>(); public string? Texto { get; set; } public bool Anon { get; set; } public string? Nome { get; set; } public Guid? SessaoId { get; set; } public Guid? ComandaId { get; set; } public Guid? MesaId { get; set; } public DateTime Quando { get; set; } }
}
