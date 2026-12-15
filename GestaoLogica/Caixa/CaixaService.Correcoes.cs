using System.Text.Json;
using APIBack.Acontecimentos;
using APIBack.Security;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Correções do Caixa sem apagar histórico (6C2-B). Movimento errado: o operador pede, o gerente estorna direto ou aprova o pedido
/// (estorno do livro, o original fica). Fundo de troco errado: transferência cofre ↔ gaveta da diferença (tipo próprio, nunca
/// sangria/suprimento), com antes → depois e motivo; o fundo original não é alterado. Pedido não mexe em dinheiro.
/// </summary>
public sealed partial class CaixaService
{
    public const string TipoCorrecaoFundo = "correcao_fundo_caixa", SolicEstorno = "estorno_movimento", SolicFundo = "corrigir_fundo",
        SolicForma = "trocar_forma";
    private const string Pendente = "pendente", Aprovada = "aprovada", Rejeitada = "rejeitada";
    private static readonly string[] TiposEstornaveis = { TipoSangria, TipoSuprimento, TipoPagamento, TipoDevolucao };

    private sealed class SolicitacaoRow
    {
        public Guid Id { get; set; }
        public DateTime Dia { get; set; }
        public string Tipo { get; set; } = "";
        public Guid? AcontecimentoId { get; set; }
        public decimal? FundoAnterior { get; set; }
        public decimal? FundoNovo { get; set; }
        public string Motivo { get; set; } = "";
        public string Status { get; set; } = "";
        public int SolicitadoPor { get; set; }
        public DateTime SolicitadoEm { get; set; }
        public int? DecididoPor { get; set; }
        public DateTime? DecididoEm { get; set; }
        public string? MotivoDecisao { get; set; }
        public Guid? CorrecaoId { get; set; }
        public string? SolicitadoPorNome { get; set; }
        public string? DecididoPorNome { get; set; }
        public string Chave { get; set; } = "";
        public string? Linha { get; set; }
        public string? FormaAnterior { get; set; }
        public string? FormaNova { get; set; }
    }

    private const string ColunasSolicitacao = @"s.id, s.dia, s.tipo, s.acontecimento_id, s.fundo_anterior, s.fundo_novo, s.motivo, s.status,
       s.solicitado_por, s.solicitado_em, s.decidido_por, s.decidido_em, s.motivo_decisao, s.correcao_id, s.chave, s.linha, s.forma_anterior, s.forma_nova,
       (SELECT u.nome::text FROM usuario u WHERE u.id = s.solicitado_por) AS solicitado_por_nome,
       (SELECT u.nome::text FROM usuario u WHERE u.id = s.decidido_por) AS decidido_por_nome";

    // ---------------------------------------------------------------- pedido, estorno direto, lista e decisão

    public async Task<SolicitacaoDto> Solicitar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid movimentoId, SolicitarCorrecaoRequest req,
        CancellationToken ct)
    {
        if (!acesso.PodeLancar) throw SemPermissao("Você não pode pedir correção no caixa.");
        var chave = ChaveDe(req?.ChaveIdempotencia);
        var motivo = MotivoDe(req?.Motivo);
        var hoje = await Hoje(loja, ct);
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var (alvo, dia) = await AlvoEstornavel(c, loja, movimentoId, false, ct);
        if (acesso.Papel == GestaoPapeis.OperadorCaixa && dia != hoje) throw SemPermissao("O operador de caixa corrige só o dia de hoje.");
        await using var tx = await c.BeginTransactionAsync(ct);
        await Travar(c, tx, $"caixa-solic:{loja}");
        if (await PorChave(c, tx, loja, chave) is { } repetida)
        {
            if (repetida.AcontecimentoId != alvo.Id) throw new GestaoException("IDEMPOTENCIA_CONFLITO", "Esta chave já foi usada com outro pedido.", 409);
            return await ParaDto(c, loja, repetida, ct);
        }
        if (await TemPendente(c, tx, loja, alvo.Id))
            throw new GestaoException("SOLICITACAO_DUPLICADA", "Já existe um pedido de correção pendente para isto.", 409);
        var id = Guid.NewGuid();
        await Inserir(c, tx, loja, id, chave, dia, SolicEstorno, alvo.Id, null, null, motivo, usuario);
        await GestaoTempoReal.AvisarNoCommit(c, tx, loja, id, GestaoTempoReal.Caixa);
        await tx.CommitAsync(ct);
        return await ParaDto(c, loja, (await Solicitacao(c, null, loja, id))!, ct);
    }

    public async Task<CaixaDoDia> EstornarMovimento(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid movimentoId, EstornarMovimentoRequest req,
        CancellationToken ct)
    {
        GestaoPapeis.ExigirCorrecao(acesso);
        var chave = ChaveDe(req?.ChaveIdempotencia);
        var motivo = MotivoDe(req?.Motivo);
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var (alvo, dia) = await AlvoEstornavel(c, loja, movimentoId, true, ct);
        if (await TemPendente(c, null, loja, alvo.Id)) throw new GestaoException("SOLICITACAO_DUPLICADA", "Este movimento tem um pedido de correção pendente: decida por ele.", 409);
        await livro.Estornar(loja, usuario, alvo.Id, new EstornoRequest
        {
            ChaveIdempotencia = $"caixa:estorno:{alvo.Id}:{chave}", Motivo = Cortar(motivo, 300), ConfirmacaoHumana = true,
        }, ct);
        return (await CarregarDia(loja, dia, ct))!;
    }

    public async Task<IReadOnlyList<SolicitacaoDto>> Solicitacoes(Guid loja, int usuario, GestaoPapeis.Acesso acesso, string? status, DateOnly? dia,
        CancellationToken ct)
    {
        if (acesso.Papel is null) throw SemPermissao("Você não tem acesso ao caixa.");
        if (status is not null && status is not (Pendente or Aprovada or Rejeitada)) throw Invalido("Situação inválida.");
        var operador = acesso.Papel == GestaoPapeis.OperadorCaixa;
        var dataDia = operador ? await Hoje(loja, ct) : dia;
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var linhas = await c.QueryAsync<SolicitacaoRow>($@"SELECT {ColunasSolicitacao} FROM gestao_caixa_solicitacoes s
 WHERE s.estabelecimento_id = @loja AND (CAST(@status AS text) IS NULL OR s.status = @status) AND (CAST(@dia AS date) IS NULL OR s.dia = @dia)
   AND (CAST(@so AS integer) IS NULL OR s.solicitado_por = @so)
 ORDER BY s.solicitado_em DESC, s.id LIMIT 200",
            new { loja, status, dia = dataDia?.ToDateTime(TimeOnly.MinValue), so = operador ? usuario : (int?)null });
        return await ParaDtos(c, loja, linhas.ToList(), ct);
    }

    /// <summary>
    /// Respostas do gerente aos pedidos da própria pessoa que ela ainda não leu, de qualquer dia: o pedido feito num caixa costuma ser
    /// decidido depois que ele fechou, e a lista do dia não traz mais. Só os últimos 30 dias.
    /// </summary>
    public async Task<IReadOnlyList<SolicitacaoDto>> RespostasNaoLidas(Guid loja, int usuario, GestaoPapeis.Acesso acesso, CancellationToken ct)
    {
        if (acesso.Papel is null) throw SemPermissao("Você não tem acesso ao caixa.");
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var comLidas = await Existe(c, null, TabelaRespostasLidas);
        var linhas = await c.QueryAsync<SolicitacaoRow>(new CommandDefinition($@"SELECT {ColunasSolicitacao} FROM gestao_caixa_solicitacoes s
 WHERE s.estabelecimento_id = @loja AND s.solicitado_por = @usuario AND s.status <> 'pendente' AND s.decidido_por <> @usuario AND s.decidido_em >= @desde
   {(comLidas ? $"AND NOT EXISTS (SELECT 1 FROM {TabelaRespostasLidas} l WHERE l.solicitacao_id = s.id)" : "")}
 ORDER BY s.decidido_em DESC, s.id LIMIT 20",
            new { loja, usuario, desde = _relogio.GetUtcNow().AddDays(-30) }, cancellationToken: ct));
        return await ParaDtos(c, loja, linhas.ToList(), ct);
    }

    /// <summary>A pessoa leu a resposta: não aparece mais para ela, em nenhum aparelho. Só o dono do pedido marca; repetir não muda nada.</summary>
    public async Task MarcarRespostaLida(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid solicitacaoId, CancellationToken ct)
    {
        if (acesso.Papel is null) throw SemPermissao("Você não tem acesso ao caixa.");
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var s = await Solicitacao(c, null, loja, solicitacaoId);
        if (s is null || s.SolicitadoPor != usuario) throw NaoEncontrado("Pedido de correção");
        if (s.Status == Pendente) throw new GestaoException("SEM_RESPOSTA", "Este pedido ainda espera o gerente.", 409);
        if (!await Existe(c, null, TabelaRespostasLidas)) return;
        await c.ExecuteAsync(new CommandDefinition($@"INSERT INTO {TabelaRespostasLidas} (solicitacao_id, estabelecimento_id, usuario_id, lida_em)
VALUES (@solicitacaoId, @loja, @usuario, @agora) ON CONFLICT (solicitacao_id) DO NOTHING",
            new { solicitacaoId, loja, usuario, agora = _relogio.GetUtcNow() }, cancellationToken: ct));
    }

    private const string TabelaRespostasLidas = "gestao_caixa_respostas_lidas";

    public async Task<SolicitacaoDto> Decidir(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid solicitacaoId, DecisaoRequest req,
        CancellationToken ct)
    {
        GestaoPapeis.ExigirCorrecao(acesso);
        var aprovar = req?.Decisao?.Trim().ToLowerInvariant() switch
        {
            "aprovar" => true, "rejeitar" => false, _ => throw Invalido("Decisão: aprovar ou rejeitar."),
        };
        var motivoDecisao = string.IsNullOrWhiteSpace(req!.Motivo) ? null : Cortar(req.Motivo.Trim(), 300);
        if (!aprovar && (motivoDecisao is null || motivoDecisao.Length < 3)) throw Invalido("Diga por que o pedido foi rejeitado (mínimo de 3 letras).");
        var novo = aprovar ? Aprovada : Rejeitada;

        await using var c = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        // Uma decisão por vez neste pedido: a segunda espera, vê o estado novo e não repete o efeito.
        await Travar(c, tx, $"caixa-decisao:{loja}:{solicitacaoId}");
        var s = await Solicitacao(c, tx, loja, solicitacaoId) ?? throw NaoEncontrado("Pedido de correção");
        if (s.Status != Pendente)
        {
            if (s.Status == novo) return await ParaDto(c, loja, s, ct);
            throw new GestaoException("JA_DECIDIDA", "Este pedido já foi decidido.", 409);
        }
        Guid? correcao = null;
        if (aprovar)
        {
            var dia = DateOnly.FromDateTime(s.Dia);
            // Pedido que sobrou de um caixa já fechado não vale mais sozinho: recusar tira da fila; para valer, desfaz-se aquele fechamento.
            if ((await Dia(c, loja, dia))?.FechadoEm is not null)
                throw new GestaoException("FECHADO", $"O caixa de {dia:dd/MM} já fechou: recuse este pedido ou desfaça aquele fechamento para aprovar.", 409);
            if (s.Tipo == SolicEstorno)
            {
                // O estorno é do livro (outra transação): a chave fixa do pedido garante que uma nova tentativa não duplique.
                var (alvo, _) = await AlvoEstornavel(c, loja, s.AcontecimentoId!.Value, true, ct);
                correcao = (await livro.Estornar(loja, usuario, alvo.Id, new EstornoRequest
                {
                    ChaveIdempotencia = $"caixa:correcao:{solicitacaoId}", Motivo = Cortar(s.Motivo, 300), ConfirmacaoHumana = true,
                }, ct)).Id;
            }
            else if (s.Tipo == SolicForma)
            {
                // Nada vai ao livro: a própria solicitação aprovada é a correção. A linha precisa continuar como no pedido.
                var d = await Dia(c, loja, dia);
                if (d is null || d.FechadoEm is not null) throw new GestaoException("FECHADO", "O caixa deste dia já foi fechado: não aceita correção.", 409);
                var linha = (await CarregarDia(loja, dia, ct))!.Fita.FirstOrDefault(l => l.Id == s.Linha);
                if (linha is null || linha.Estornada || linha.Forma != s.FormaAnterior)
                    throw new GestaoException("CONFLITO", "A linha mudou desde que o pedido foi feito. Rejeite e peça de novo.", 409);
                correcao = solicitacaoId;
            }
            else
                correcao = await AplicarFundo(c, tx, loja, usuario, acesso, dia, s.FundoAnterior!.Value, s.FundoNovo!.Value, s.Motivo,
                    solicitacaoId, $"solic-{solicitacaoId:N}", ct);
        }
        var n = await c.ExecuteAsync(@"
UPDATE gestao_caixa_solicitacoes SET status = @novo, decidido_por = @usuario, decidido_em = @agora, motivo_decisao = @motivoDecisao,
       correcao_id = @correcao
 WHERE estabelecimento_id = @loja AND id = @id AND status = 'pendente'",
            new { novo, usuario, agora = _relogio.GetUtcNow(), motivoDecisao, correcao, loja, id = solicitacaoId }, tx);
        if (n == 0) throw new GestaoException("JA_DECIDIDA", "Este pedido já foi decidido.", 409);
        await GestaoTempoReal.AvisarNoCommit(c, tx, loja, solicitacaoId, GestaoTempoReal.Caixa);
        await tx.CommitAsync(ct);
        return await ParaDto(c, loja, (await Solicitacao(c, null, loja, solicitacaoId))!, ct);
    }

    // ---------------------------------------------------------------- forma errada (Pix, débito, crédito)

    /// <summary>
    /// Troca a forma de uma linha entre Pix, débito e crédito. O dinheiro continua na mesma conta da maquininha, então o livro não muda
    /// e o pedido não volta a ficar a receber. O gerente aplica na hora; o operador só pede.
    /// </summary>
    public async Task<CorrigirFundoResposta> TrocarForma(Guid loja, int usuario, GestaoPapeis.Acesso acesso, DateOnly dia, TrocarFormaRequest req,
        CancellationToken ct)
    {
        if (!acesso.PodeLancar) throw SemPermissao("Você não pode corrigir o caixa.");
        var chave = ChaveDe(req?.ChaveIdempotencia);
        var motivo = MotivoDe(req?.Motivo);
        var linhaId = req!.LinhaId?.Trim() ?? "";
        var nova = req.FormaNova?.Trim() ?? "";
        if (!FormaCaixa.Maquininha.Contains(nova)) throw Invalido("Forma: pix, deb ou cre. Para dinheiro, desfaça o recebimento e receba de novo.");
        if (!Guid.TryParse(linhaId.Split(':')[0], out var acontecimento)) throw Invalido("Linha inválida.");
        var hoje = await SoHoje(loja, dia, ct);
        await using var c = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Travar(c, tx, $"caixa-solic:{loja}");
        if (await PorChave(c, tx, loja, chave) is { } repetida)
        {
            if (repetida.Linha != linhaId || repetida.FormaNova != nova)
                throw new GestaoException("IDEMPOTENCIA_CONFLITO", "Esta chave já foi usada com outro pedido.", 409);
            return repetida.Status == Aprovada
                ? new CorrigirFundoResposta(true, await CarregarDia(loja, hoje, ct), null)
                : new CorrigirFundoResposta(false, null, await ParaDto(c, loja, repetida, ct));
        }
        await DiaAberto(c, loja, hoje);
        var linha = (await CarregarDia(loja, hoje, ct))!.Fita.FirstOrDefault(l => l.Id == linhaId) ?? throw NaoEncontrado("Linha da fita");
        if (linha.SolicitacaoPendente is not null || await TemPendente(c, tx, loja, acontecimento, linhaId))
            throw new GestaoException("SOLICITACAO_DUPLICADA", "Já existe um pedido de correção pendente para isto.", 409);
        if (!linha.PodeTrocarForma) throw new GestaoException("NAO_ELEGIVEL", "A forma desta linha não pode ser trocada.", 422);
        if (linha.Forma == nova) throw Invalido("A forma nova é igual à atual.");

        var id = Guid.NewGuid();
        await Inserir(c, tx, loja, id, chave, hoje, SolicForma, acontecimento, null, null, motivo, usuario, linhaId, linha.Forma, nova);
        if (acesso.PodeCorrigir)
            await c.ExecuteAsync(@"
UPDATE gestao_caixa_solicitacoes SET status = 'aprovada', decidido_por = @usuario, decidido_em = @agora, correcao_id = @id
 WHERE estabelecimento_id = @loja AND id = @id", new { usuario, agora = _relogio.GetUtcNow(), id, loja }, tx);
        await GestaoTempoReal.AvisarNoCommit(c, tx, loja, id, GestaoTempoReal.Caixa);
        await tx.CommitAsync(ct);
        return acesso.PodeCorrigir
            ? new CorrigirFundoResposta(true, await CarregarDia(loja, hoje, ct), null)
            : new CorrigirFundoResposta(false, null, await ParaDto(c, loja, (await Solicitacao(c, null, loja, id))!, ct));
    }

    /// <summary>Pedido pendente sobre o movimento. Com <paramref name="linha"/>, a troca de outra linha do mesmo movimento não conta.</summary>
    private static Task<bool> TemPendente(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, Guid acontecimento, string? linha = null) =>
        c.ExecuteScalarAsync<bool>(@"SELECT EXISTS (SELECT 1 FROM gestao_caixa_solicitacoes
 WHERE estabelecimento_id = @loja AND acontecimento_id = @acontecimento AND status = 'pendente'
   AND (CAST(@linha AS text) IS NULL OR linha IS NULL OR linha = @linha))", new { loja, acontecimento, linha }, tx);

    // ---------------------------------------------------------------- fundo de troco

    public async Task<CorrigirFundoResposta> CorrigirFundo(Guid loja, int usuario, GestaoPapeis.Acesso acesso, DateOnly dia, CorrigirFundoRequest req,
        CancellationToken ct)
    {
        if (!acesso.PodeLancar) throw SemPermissao("Você não pode corrigir o caixa.");
        var chave = ChaveDe(req?.ChaveIdempotencia);
        var motivo = MotivoDe(req?.Motivo);
        if (req!.FundoNovo < 0 || decimal.Round(req.FundoNovo, 2) != req.FundoNovo) throw Invalido("Fundo de troco: zero ou mais, até 2 casas.");
        var hoje = await SoHoje(loja, dia, ct);
        await using var c = await dataSource.OpenConnectionAsync(ct);
        await DiaAberto(c, loja, hoje);
        await using var tx = await c.BeginTransactionAsync(ct);

        if (!acesso.PodeCorrigir)
        {
            // Operador: só pede. O dinheiro não se move antes da aprovação do gerente.
            await Travar(c, tx, $"caixa-solic:{loja}");
            if (await PorChave(c, tx, loja, chave) is { } repetida)
            {
                if (repetida.Tipo != SolicFundo || repetida.FundoNovo != req.FundoNovo)
                    throw new GestaoException("IDEMPOTENCIA_CONFLITO", "Esta chave já foi usada com outro pedido.", 409);
                return new CorrigirFundoResposta(false, null, await ParaDto(c, loja, repetida, ct));
            }
            await Travar(c, tx, $"caixa-fundo:{loja}:{hoje:yyyy-MM-dd}");
            var efetivo = await FundoEfetivo(c, tx, loja, hoje);
            if (efetivo != req.FundoAtual) throw new GestaoException("CONFLITO", "O fundo mudou desde que você abriu esta tela.", 409);
            if (req.FundoNovo == efetivo) throw Invalido("O fundo novo é igual ao atual.");
            var id = Guid.NewGuid();
            await Inserir(c, tx, loja, id, chave, hoje, SolicFundo, null, efetivo, req.FundoNovo, motivo, usuario);
            await GestaoTempoReal.AvisarNoCommit(c, tx, loja, id, GestaoTempoReal.Caixa);
            await tx.CommitAsync(ct);
            return new CorrigirFundoResposta(false, null, await ParaDto(c, loja, (await Solicitacao(c, null, loja, id))!, ct));
        }

        var antes = await c.ExecuteScalarAsync<Guid?>("SELECT id FROM gestao_caixa_fundo_ajustes WHERE estabelecimento_id = @loja AND chave = @chave",
            new { loja, chave }, tx);
        if (antes is not null) return new CorrigirFundoResposta(true, await CarregarDia(loja, hoje, ct), null);
        // O gerente efetiva; pedido pendente de fundo do dia fica para ele decidir (uma correção por vez).
        if (await c.ExecuteScalarAsync<bool>(@"SELECT EXISTS (SELECT 1 FROM gestao_caixa_solicitacoes WHERE estabelecimento_id = @loja
 AND dia = @dia AND tipo = 'corrigir_fundo' AND status = 'pendente')", new { loja, dia = hoje.ToDateTime(TimeOnly.MinValue) }, tx))
            throw new GestaoException("SOLICITACAO_DUPLICADA", "Há um pedido de correção do fundo pendente: decida por ele.", 409);
        await AplicarFundo(c, tx, loja, usuario, acesso, hoje, req.FundoAtual, req.FundoNovo, motivo, null, chave, ct);
        await tx.CommitAsync(ct);
        return new CorrigirFundoResposta(true, await CarregarDia(loja, hoje, ct), null);
    }

    /// <summary>
    /// Grava a correção do fundo na transação de quem chama: lock do dia, confere o fundo efetivo, transfere a diferença entre cofre e
    /// gaveta (tipo próprio) e registra antes → depois. Devolve o acontecimento criado.
    /// </summary>
    private async Task<Guid> AplicarFundo(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, int usuario, GestaoPapeis.Acesso acesso, DateOnly dia,
        decimal fundoAtual, decimal fundoNovo, string motivo, Guid? solicitacao, string chave, CancellationToken ct)
    {
        var hoje = await Hoje(loja, ct);
        if (dia != hoje) throw new GestaoException("FECHADO", "O caixa deste dia não aceita mais correção do fundo.", 409);
        await Travar(c, tx, $"caixa-fundo:{loja}:{dia:yyyy-MM-dd}");
        var row = await c.QuerySingleOrDefaultAsync<DiaRow>(
            "SELECT dia, fundo, fechado_em FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND dia = @dia FOR UPDATE",
            new { loja, dia = dia.ToDateTime(TimeOnly.MinValue) }, tx);
        if (row is null) throw new GestaoException("SEM_CAIXA", "Abra o caixa antes.", 409);
        if (row.FechadoEm is not null) throw new GestaoException("FECHADO", "O caixa de hoje já foi fechado.", 409);
        var efetivo = await FundoEfetivo(c, tx, loja, dia);
        if (efetivo != fundoAtual) throw new GestaoException("CONFLITO", "O fundo mudou desde que o pedido foi feito.", 409);
        if (fundoNovo == efetivo) throw Invalido("O fundo novo é igual ao atual.");
        var diferenca = CaixaRegras.R2(fundoNovo - efetivo);
        var contas = await ContasDoCaixa(c, loja, null, ct);
        // Na transação de quem chama: a gaveta fica travada até a transferência ser confirmada.
        await Travar(c, tx, ChaveDaGaveta(loja));
        if (diferenca < 0 && await Saldo(loja, contas.Gaveta, ct) < -diferenca)
            throw new GestaoException("SALDO_INSUFICIENTE", "A gaveta não tem esse valor para voltar ao cofre.", 422);
        var ajusteId = Guid.NewGuid();
        var ordem = await c.ExecuteScalarAsync<int>("SELECT coalesce(max(ordem), 0) + 1 FROM gestao_caixa_fundo_ajustes WHERE estabelecimento_id = @loja AND dia = @dia",
            new { loja, dia = dia.ToDateTime(TimeOnly.MinValue) }, tx);
        var pedido = new PublicarAcontecimentoRequest
        {
            ChaveIdempotencia = $"caixa:fundo:{dia:yyyy-MM-dd}:{chave}", Tipo = TipoCorrecaoFundo, Modulo = ModuloGestao.Caixa,
            DataFato = _relogio.GetUtcNow(), Descricao = Cortar($"Correção do fundo de troco · R$ {efetivo:N2} → R$ {fundoNovo:N2} · {motivo}", 300),
            Origem = new OrigemRef { Tipo = "caixa_fundo", Id = ajusteId.ToString() },
            Dados = JsonSerializer.SerializeToElement(new { dia, fundoAnterior = efetivo, fundoNovo, motivo, solicitacaoId = solicitacao }, Json),
            Lancamentos = diferenca > 0
                ? Transferencia(contas.Cofre, contas.Gaveta, diferenca, dia, "Correção do fundo de troco")
                : Transferencia(contas.Gaveta, contas.Cofre, -diferenca, dia, "Correção do fundo de troco"),
        };
        GestaoPapeis.ValidarPublicacao(acesso, pedido, dia, dia);
        var r = await livro.Publicar(c, tx, loja, usuario, pedido, ct);
        await c.ExecuteAsync(@"
INSERT INTO gestao_caixa_fundo_ajustes (id, estabelecimento_id, chave, dia, ordem, por, em, fundo_anterior, fundo_novo, motivo, acontecimento_id, solicitacao_id)
VALUES (@ajusteId, @loja, @chave, @dia, @ordem, @usuario, @agora, @efetivo, @fundoNovo, @motivo, @acontecimento, @solicitacao)",
            new
            {
                ajusteId, loja, chave, dia = dia.ToDateTime(TimeOnly.MinValue), ordem, usuario, agora = _relogio.GetUtcNow(), efetivo, fundoNovo,
                motivo, acontecimento = r.Id, solicitacao,
            }, tx);
        return r.Id;
    }

    private static async Task<decimal> FundoEfetivo(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, DateOnly dia) =>
        await c.ExecuteScalarAsync<decimal>(@"
SELECT coalesce((SELECT a.fundo_novo FROM gestao_caixa_fundo_ajustes a JOIN gestao_caixa_dias d ON d.estabelecimento_id = a.estabelecimento_id AND d.dia = a.dia
                   WHERE a.estabelecimento_id = @loja AND a.dia = @dia AND (d.turno = 1 OR a.em >= d.aberto_em) ORDER BY a.ordem DESC LIMIT 1),
                (SELECT fundo FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND dia = @dia))",
            new { loja, dia = dia.ToDateTime(TimeOnly.MinValue) }, tx);

    private const string SqlCorrecoesDoFundo = @"
SELECT a.id, a.em, a.por, u.nome::text AS por_nome, a.fundo_anterior, a.fundo_novo, a.motivo
  FROM gestao_caixa_fundo_ajustes a LEFT JOIN usuario u ON u.id = a.por
  JOIN gestao_caixa_dias d ON d.estabelecimento_id = a.estabelecimento_id AND d.dia = a.dia
 WHERE a.estabelecimento_id = @loja AND a.dia = @dia AND (d.turno = 1 OR a.em >= d.aberto_em) ORDER BY a.ordem;";

    private static async Task<IReadOnlyList<CorrecaoFundoDto>> LerCorrecoesDoFundo(SqlMapper.GridReader r, DateOnly dia) =>
        (await r.ReadAsync<(Guid Id, DateTime Em, int Por, string? PorNome, decimal Anterior, decimal Novo, string Motivo)>())
            .Select(a => new CorrecaoFundoDto(a.Id, dia, Utc(a.Em), a.Por, a.PorNome, a.Anterior, a.Novo, a.Motivo)).ToList();

    private static async Task<IReadOnlyList<CorrecaoFundoDto>> CorrecoesDoFundoNoPeriodo(NpgsqlConnection c, Guid loja, DateOnly de, DateOnly ate) =>
        (await c.QueryAsync<(Guid Id, DateTime Dia, DateTime Em, int Por, string? PorNome, decimal Anterior, decimal Novo, string Motivo)>(@"
SELECT a.id, a.dia, a.em, a.por, u.nome::text AS por_nome, a.fundo_anterior, a.fundo_novo, a.motivo
  FROM gestao_caixa_fundo_ajustes a LEFT JOIN usuario u ON u.id = a.por
 WHERE a.estabelecimento_id = @loja AND a.dia >= @de AND a.dia < @ate ORDER BY a.dia, a.ordem",
            new { loja, de = de.ToDateTime(TimeOnly.MinValue), ate = ate.ToDateTime(TimeOnly.MinValue) }))
            .Select(a => new CorrecaoFundoDto(a.Id, DateOnly.FromDateTime(a.Dia), Utc(a.Em), a.Por, a.PorNome, a.Anterior, a.Novo, a.Motivo)).ToList();

    // ---------------------------------------------------------------- apoio

    private const string SqlPendentesPorMovimento = @"
SELECT id, acontecimento_id, linha FROM gestao_caixa_solicitacoes WHERE estabelecimento_id = @loja AND dia = @dia AND status = 'pendente';";

    /// <summary>
    /// Pedidos pendentes do dia: estorno por movimento (acontecimento → pedido), troca de forma por linha e o total (inclui o do fundo).
    /// </summary>
    private static async Task<(Dictionary<Guid, Guid> Movimentos, Dictionary<string, Guid> Linhas, int Total)> LerPendentesPorMovimento(SqlMapper.GridReader r)
    {
        var linhas = (await r.ReadAsync<(Guid Id, Guid? Acontecimento, string? Linha)>()).ToList();
        return (linhas.Where(l => l.Acontecimento is not null && l.Linha is null).ToDictionary(l => l.Acontecimento!.Value, l => l.Id),
            linhas.Where(l => l.Linha is not null).ToDictionary(l => l.Linha!, l => l.Id), linhas.Count);
    }

    /// <summary>
    /// Estornável: movimento de gaveta (sangria, suprimento, pagamento, devolução, ou liquidação paga pela gaveta) e o recebimento em
    /// Pix ou cartão feito no caixa. Nunca venda. O que entrou por acerto de motoboy fica de fora (quem chama confere com DeAcerto).
    /// </summary>
    private static bool Estornavel(AcontecimentoDto a, Guid gaveta) =>
        a.Correcao is null && a.CorrigeId is null && a.Modulo != ModuloGestao.Pedidos &&
        (TiposEstornaveis.Contains(a.Tipo) ||
         (a.Tipo == TipoAcontecimento.Pagamento && (a.Liquidacoes.Any(q => q.ContaId == gaveta && q.CorrigeLiquidacaoId is null) ||
                                                    RecebimentoNoCaixa(a))));

    private static bool RecebimentoNoCaixa(AcontecimentoDto a) =>
        a.Tipo == TipoAcontecimento.Pagamento && a.Descricao.Contains(" recebido no caixa · ") &&
        a.Liquidacoes.Any(q => q.CorrigeLiquidacaoId is null);

    private const string SqlDeAcerto = @"SELECT DISTINCT q FROM gestao_caixa_acerto_itens i, unnest(i.liquidacoes) AS q
 WHERE i.estabelecimento_id = @loja AND q = ANY(@ids);";

    /// <summary>Dos acontecimentos informados, os que quitaram entrega em acerto de motoboy.</summary>
    private static async Task<HashSet<Guid>> DeAcerto(NpgsqlConnection c, Guid loja, Guid[] ids)
    {
        if (ids.Length == 0 || !await Existe(c, null, "gestao_caixa_acerto_itens")) return new();
        return (await c.QueryAsync<Guid>(SqlDeAcerto, new { loja, ids })).ToHashSet();
    }

    /// <summary>
    /// O movimento a corrigir: da loja, de gaveta, não estornado e de um dia ainda aberto. <paramref name="aceitaEstornado"/> deixa a
    /// repetição de uma aprovação passar (quem decide é a chave do livro).
    /// </summary>
    private async Task<(AcontecimentoDto Alvo, DateOnly Dia)> AlvoEstornavel(NpgsqlConnection c, Guid loja, Guid id, bool aceitaEstornado,
        CancellationToken ct)
    {
        var a = await livro.Obter(loja, id, ct) ?? throw NaoEncontrado("Movimento");
        var contas = await ContasDoCaixa(c, loja, null, ct);
        // Desfazer o que veio de acerto sumiria com o pedido: ele continua marcado como acertado e não volta para nenhuma lista.
        if ((await DeAcerto(c, loja, new[] { a.Id })).Count > 0)
            throw new GestaoException("NAO_ELEGIVEL", "Este valor veio do acerto de um motoboy: não se desfaz pela fita.", 422);
        if (!Estornavel(a, contas.Gaveta))
            throw new GestaoException("NAO_ELEGIVEL", "Este lançamento não pode ser corrigido pelo caixa.", 422);
        if (a.CorrigidoPor.Count > 0 && !aceitaEstornado) throw new GestaoException("JA_ESTORNADO", "Este movimento já foi estornado.", 409);
        var dia = AcontecimentoRegras.DiaLocal(a.DataFato, await livro.Fuso(loja, ct));
        var d = await Dia(c, loja, dia) ?? throw new GestaoException("NAO_ELEGIVEL", "Este movimento não é de um dia de caixa.", 422);
        if (d.FechadoEm is not null) throw new GestaoException("FECHADO", "O caixa deste dia já foi fechado: não aceita correção.", 409);
        return (a, dia);
    }

    private static Task Inserir(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, Guid id, string chave, DateOnly dia, string tipo, Guid? alvo,
        decimal? anterior, decimal? novo, string motivo, int usuario, string? linha = null, string? formaAnterior = null, string? formaNova = null)
    {
        return Executar();
        async Task Executar()
        {
            try
            {
                await c.ExecuteAsync(@"
INSERT INTO gestao_caixa_solicitacoes (id, estabelecimento_id, chave, dia, tipo, acontecimento_id, fundo_anterior, fundo_novo, motivo, solicitado_por, solicitado_em,
       linha, forma_anterior, forma_nova)
VALUES (@id, @loja, @chave, @dia, @tipo, @alvo, @anterior, @novo, @motivo, @usuario, now(), @linha, @formaAnterior, @formaNova)",
                    new { id, loja, chave, dia = dia.ToDateTime(TimeOnly.MinValue), tipo, alvo, anterior, novo, motivo, usuario, linha, formaAnterior, formaNova }, tx);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new GestaoException("SOLICITACAO_DUPLICADA", "Já existe um pedido de correção pendente para isto.", 409);
            }
        }
    }

    private static Task<SolicitacaoRow?> Solicitacao(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, Guid id) =>
        c.QuerySingleOrDefaultAsync<SolicitacaoRow>($@"SELECT {ColunasSolicitacao} FROM gestao_caixa_solicitacoes s
 WHERE s.estabelecimento_id = @loja AND s.id = @id" + (tx is null ? "" : " FOR UPDATE OF s"), new { loja, id }, tx);

    private static Task<SolicitacaoRow?> PorChave(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, string chave) =>
        c.QuerySingleOrDefaultAsync<SolicitacaoRow>($@"SELECT {ColunasSolicitacao} FROM gestao_caixa_solicitacoes s
 WHERE s.estabelecimento_id = @loja AND s.chave = @chave", new { loja, chave }, tx);

    private static Task Travar(NpgsqlConnection c, NpgsqlTransaction tx, string chave) =>
        c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@chave, 0))", new { chave }, tx);

    private async Task<SolicitacaoDto> ParaDto(NpgsqlConnection c, Guid loja, SolicitacaoRow r, CancellationToken ct) =>
        (await ParaDtos(c, loja, new[] { r }, ct))[0];

    /// <summary>A gaveta é lida uma vez e os movimentos andam de cinco em cinco: um por um, a lista custava três idas ao banco por pedido.</summary>
    private async Task<IReadOnlyList<SolicitacaoDto>> ParaDtos(NpgsqlConnection c, Guid loja, IReadOnlyList<SolicitacaoRow> linhas, CancellationToken ct)
    {
        if (linhas.Count == 0) return Array.Empty<SolicitacaoDto>();
        var ids = linhas.Select(l => l.AcontecimentoId).OfType<Guid>().Distinct().ToList();
        Guid? gaveta = ids.Count == 0 ? null : (await ContasDoCaixa(c, loja, null, ct)).Gaveta;
        var movimentos = new Dictionary<Guid, AcontecimentoDto?>();
        foreach (var parte in ids.Chunk(5))
            foreach (var (id, a) in await Task.WhenAll(parte.Select(async id => (id, await livro.Obter(loja, id, ct))))) movimentos[id] = a;
        return linhas.Select(r => Dto(r, gaveta, r.AcontecimentoId is { } id ? movimentos[id] : null)).ToList();
    }

    private static SolicitacaoDto Dto(SolicitacaoRow r, Guid? gaveta, AcontecimentoDto? a)
    {
        MovimentoSolicitado? movimento = null;
        if (a is not null)
        {
            var valor = a.Lancamentos.Where(l => l.ContaId == gaveta).Sum(l => l.Valor);
            if (valor == 0) valor = a.Liquidacoes.Where(q => q.ContaId == gaveta).Sum(q => q.Valor);
            if (valor == 0) valor = a.Lancamentos.Where(l => l.CorrigeLancamentoId is null).Sum(l => l.Valor);
            if (valor == 0) valor = a.Liquidacoes.Where(q => q.CorrigeLiquidacaoId is null).Sum(q => q.Valor);
            // Troca de forma é sobre uma linha: o valor mostrado é o dela, não o do movimento inteiro.
            if (r.Linha is { } linha)
                valor = a.Lancamentos.Where(l => linha == $"{a.Id}:{l.Linha}").Select(l => (decimal?)l.Valor).FirstOrDefault()
                    ?? a.Liquidacoes.Where(q => linha == $"{a.Id}:q:{q.Id}").Select(q => (decimal?)q.Valor).FirstOrDefault() ?? valor;
            movimento = new MovimentoSolicitado(a.Id, a.Tipo, a.Descricao, a.DataFato, valor);
        }
        return new SolicitacaoDto(r.Id, DateOnly.FromDateTime(r.Dia), r.Tipo, r.Status, movimento, r.FundoAnterior, r.FundoNovo, r.Motivo,
            r.SolicitadoPor, r.SolicitadoPorNome, Utc(r.SolicitadoEm), r.DecididoPor, r.DecididoPorNome,
            r.DecididoEm is { } em ? Utc(em) : null, r.MotivoDecisao, r.CorrecaoId, r.FormaAnterior, r.FormaNova, r.Linha);
    }

    private static string ChaveDe(string? chave)
    {
        var limpa = chave?.Trim();
        if (string.IsNullOrEmpty(limpa)) throw Invalido("Envie a chave de idempotência.");
        if (limpa.Length > 60) throw Invalido("Chave de idempotência longa demais (até 60).");
        return limpa;
    }

    private static string MotivoDe(string? motivo)
    {
        var limpo = motivo?.Trim();
        if (limpo is null || limpo.Length < 3) throw Invalido("Diga o motivo da correção (mínimo de 3 letras).");
        return Cortar(limpo, 300);
    }

    private static GestaoException SemPermissao(string m) => new("SEM_PERMISSAO", m, 403);

    private static GestaoException NaoEncontrado(string o) => new("NAO_ENCONTRADO", $"{o} não encontrado.", 404);
}
