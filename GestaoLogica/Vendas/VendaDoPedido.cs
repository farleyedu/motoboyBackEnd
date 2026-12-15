using System.Globalization;
using System.Text;
using System.Text.Json;
using APIBack.Acontecimentos;
using APIBack.DTOs.Delivery;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Vendas;

// 6C1-A: a conclusao do pedido publica a venda no livro, na mesma transacao. docs/zippy-gestao/6c1-a-relatorio.md.

public static class ModalidadeVenda
{
    public const string Salao = "salao", Retirada = "retirada", Delivery = "delivery";
}

/// <summary>
/// Parte do pagamento. <c>Forma</c> null = forma desconhecida (fica a receber, sem conta). <c>Recebida</c> = alguém afirma que o dinheiro
/// entrou (pagamento conferido no app, pedido pago ou pago online); false = só a forma combinada, que não prova recebimento.
/// </summary>
public sealed record ParcelaVenda(string? Forma, decimal Valor, bool FormaConfirmada, bool Recebida = true, bool Adiantada = false);

/// <summary>Regras puras da venda: forma de pagamento e composicao.</summary>
public static class VendaRegras
{
    public const string Din = "din", Pix = "pix", Deb = "deb", Cre = "cre", Ifood = "ifood";

    /// <summary>
    /// Texto gravado no pedido (ou metodo do app) para a forma do livro. Cartao sem dizer se e debito ou credito vira "cre" nao
    /// confirmado (os dois caem na maquininha); o resto que nao se reconhece (link, outro, legado) fica null.
    /// </summary>
    public static (string? Forma, bool Confirmada) Forma(string? texto)
    {
        var t = Chave(texto);
        return t switch
        {
            "" => (null, false),
            "dinheiro" or "din" or "cash" => (Din, true),
            "pix" or "pix_online" or "pago_online_-_pix" or "pago_online_pix" => (Pix, true),
            "debito" or "deb" or "cartao_de_debito" => (Deb, true),
            "credito" or "cre" or "cartao_de_credito" or "cartao_online" or "credito_online" or "pago_online_-_cartao"
                or "pago_online_cartao" => (Cre, true),
            "cartao_entrega" or "cartao" or "cartao_na_entrega" => (Cre, false),
            _ => (null, false),
        };
    }

    /// <summary>O texto do pedido diz que o cliente pagou antes, online ("Pago online - Pix", "pix_online", "cartão online"…).</summary>
    public static bool PagoOnline(string? texto) => Chave(texto).Contains("online");

    /// <summary>
    /// Pendência da venda cujo dinheiro entrou na gaveta antes da conclusão, com o caixa fechado na hora de publicar: o cliente já pagou,
    /// então a linha não pode voltar a "A receber" (seria cobrar de novo). Fica fora da cobrança até alguém reconciliar.
    /// </summary>
    public const string PagoAntesSemCaixa = "pago_antes_sem_caixa";

    /// <summary>
    /// Venda de pedido pago antes da entrega: o que foi adiantado já entrou na gaveta ou na maquininha, então a parcela só tira o valor de
    /// "Adiantamentos de clientes" e vira faturamento. Se o pedido cresceu depois, a diferença fica a receber; se diminuiu, a venda vale o
    /// total do pedido e a sobra continua devida ao cliente na conta de adiantamentos.
    /// </summary>
    public static IReadOnlyList<ParcelaVenda> ComAdiantamento(decimal total, string? forma, decimal adiantado)
    {
        var partes = new List<ParcelaVenda> { new(forma, Math.Min(total, adiantado), true, true, true) };
        if (total > adiantado) partes.Add(new ParcelaVenda(forma, total - adiantado, true, false));
        return partes;
    }

    /// <summary>
    /// O pedido chegou à conclusão já pago e ninguém recebeu nada na entrega: quem entrega não está com esse dinheiro, nem presta contas
    /// dele. (Quem cobra na entrega manda <paramref name="conferidos"/>; iFood tem regra própria.)
    /// </summary>
    public static bool PagoAntesDaEntrega(string? statusPagamento, IReadOnlyList<DeliveryPaymentPart>? conferidos, bool ifood) =>
        !ifood && DeliveryCompletionRules.IsPaid(statusPagamento) && conferidos is not { Count: > 0 };

    /// <summary>
    /// Partes da venda. iFood: o pre-pago e recebivel iFood e o cobrado na entrega segue a forma conferida. Pagamentos conferidos
    /// (app do motoboy) valem sobre o texto do pedido. Mesma forma soma; nada se perde nem duplica. Sem pagamento conferido, a forma
    /// do pedido só vale como recebida se o pedido está pago (<paramref name="pedidoPago"/>) ou foi pago online; fora isso é só a
    /// forma combinada e a parte fica <c>Recebida</c> = false (a receber no Caixa).
    /// </summary>
    public static IReadOnlyList<ParcelaVenda> Composicao(decimal total, string? tipoPagamento,
        IReadOnlyList<DeliveryPaymentPart>? conferidos, decimal? prepagoIfood, bool pedidoPago = true)
    {
        var partes = new List<ParcelaVenda>();
        if (prepagoIfood is > 0) partes.Add(new ParcelaVenda(Ifood, prepagoIfood.Value, true));
        if (conferidos is { Count: > 0 })
            partes.AddRange(conferidos.Where(p => p.Amount > 0).Select(p =>
            {
                var (forma, ok) = Forma(p.Method);
                return new ParcelaVenda(forma, p.Amount, ok);
            }));
        else
        {
            var resto = total - (prepagoIfood ?? 0);
            if (resto > 0)
            {
                var (forma, ok) = prepagoIfood.HasValue ? ((string?)null, false) : Forma(tipoPagamento);
                partes.Add(new ParcelaVenda(forma, resto, ok, pedidoPago || PagoOnline(tipoPagamento)));
            }
        }
        return partes.GroupBy(p => (p.Forma, p.FormaConfirmada, p.Recebida))
            .Select(g => new ParcelaVenda(g.Key.Forma, g.Sum(p => p.Valor), g.Key.FormaConfirmada, g.Key.Recebida)).ToList();
    }

    /// <summary>
    /// Conta, recebimento e pendência de uma parte Pix/débito/crédito que o cliente pagou. Pix com conta cai recebido; cartão fica a receber
    /// da operadora (não do cliente). Sem conta de maquininha: "Maquininha a conciliar" (recebido, salvo cartão que o motoboy ainda confere no
    /// acerto) e a pendência <see cref="VendaDoPedido.PendenciaSemContaMaquininha"/>; sem nenhuma conta, só a pendência. Nunca "falta cobrar".
    /// </summary>
    public static (Guid? Conta, bool Recebido, string? Pendencia) ContaDigital(string forma, Guid? maquininha, Guid? aConciliar, bool comMotoboy)
    {
        var pendencia = maquininha == null ? VendaDoPedido.PendenciaSemContaMaquininha : null;
        var conta = maquininha ?? aConciliar;
        var recebido = forma == Pix ? conta.HasValue : maquininha == null && aConciliar.HasValue && !comMotoboy;
        return (conta, recebido, pendencia);
    }

    private static string Chave(string? texto)
    {
        var t = (texto ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(t.Length);
        foreach (var ch in t)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch == ' ' ? '_' : ch);
        return sb.ToString();
    }
}

/// <summary>Ponto unico onde a conclusao do pedido vira venda (e o cancelamento autorizado vira estorno) no livro.</summary>
public static class VendaDoPedido
{
    public static string Chave(int pedidoId) => $"venda:pedido:{pedidoId}";

    /// <summary>
    /// Publica a venda do pedido dentro da transacao da conclusao. Sem o livro no banco, pedido do simulador ou venda ja publicada:
    /// nao grava nada. Erro do livro desfaz a conclusao (vira <see cref="DeliveryDomainException"/>).
    /// </summary>
    /// <param name="motoboyId">Quem entregou pelo app (fila). Dinheiro dessa entrega fica a receber na conta "Dinheiro com motoboys" ate o
    /// acerto no Caixa (6C5); sem a conta (caixa nunca aberto depois da 6C5), segue a regra antiga.</param>
    public static async Task<Guid?> PublicarAsync(IAcontecimentosService livro, NpgsqlConnection c, NpgsqlTransaction tx, Guid loja,
        int pedidoId, int? responsavelId, string modalidade, IReadOnlyList<DeliveryPaymentPart>? conferidos = null,
        CancellationToken ct = default, int? motoboyId = null)
    {
        if (!await Existe(c, tx, "gestao_acontecimentos")) return null;
        // Uma ida só: a trava entra antes das leituras e, em READ COMMITTED, cada instrução já enxerga o que foi gravado até ela. Em série eram
        // umas 14 idas, e cada uma custa a distância até o banco (prompt 30).
        bool temIfood = await Existe(c, tx, "ifood_order_links"), temCaixa = await Existe(c, tx, "gestao_caixas"),
            temIntencao = await Existe(c, tx, "pagamento_intent");
        var chave = Chave(pedidoId);
        PedidoVenda? pedido;
        VendaRow? existente;
        AdiantamentoRow? adiantamentoLido;
        string? fusoLido;
        List<(Guid Id, string Subtipo)> recebiveis;
        IfoodVenda? ifood = null;
        (Guid? Gaveta, bool Aberto) caixa = default;
        var pagoPorIntencao = false;
        await using (var r = await c.QueryMultipleAsync(new CommandDefinition(@"
SELECT p.id AS Id,
       CASE WHEN replace(btrim(p.value::text), ',', '.') ~ '^[0-9]+(\.[0-9]+)?$' THEN replace(btrim(p.value::text), ',', '.')::numeric END AS Total,
       p.tipo_pagamento::text AS TipoPagamento,
       to_jsonb(p)->>'origem' AS Origem, to_jsonb(p)->>'status_pagamento' AS StatusPagamento, (now() AT TIME ZONE 'UTC') AS Agora
  FROM pedido p WHERE p.id = @pedidoId AND p.id_estabelecimento = @loja;
SELECT pg_advisory_xact_lock(hashtextextended(@trava, 0))::text;" + SqlVendaAtual + SqlAdiantamentoAtual + @"
SELECT timezone_iana FROM estabelecimentos WHERE id = @loja;
SELECT id, subtipo FROM gestao_contas
 WHERE estabelecimento_id = @loja AND tipo = 'recebivel' AND subtipo = ANY(@subtipos) AND ativo ORDER BY criado_em, id;"
            + (temIfood ? @"
SELECT s.order_amount AS Total, s.prepaid_amount AS Prepago, s.order_type AS Tipo
  FROM ifood_order_links l JOIN ifood_order_snapshots s USING (merchant_id, external_order_id, estabelecimento_id)
 WHERE l.estabelecimento_id = @loja AND l.pedido_id = @pedidoId;" : "")
            // Caixa aberto é o do dia em operação: pode ter aberto ontem e passar da meia-noite (não só o do calendário de hoje).
            + (temCaixa ? @"
SELECT conta_gaveta_id, EXISTS (SELECT 1 FROM gestao_caixa_dias
 WHERE estabelecimento_id = @loja AND fechado_em IS NULL AND (to_jsonb(gestao_caixa_dias)->>'envio_em') IS NULL)
  FROM gestao_caixas WHERE estabelecimento_id = @loja;" : "")
            // Cobrança online paga (Mercado Pago: cardápio ou chat).
            + (temIntencao ? @"
SELECT EXISTS (SELECT 1 FROM pagamento_intent
 WHERE id_estabelecimento = @loja AND pedido_id = @pedidoId AND status IN ('pago', 'estornado_parcial') AND valor_pago > 0);" : ""),
            new { loja, pedidoId, id = pedidoId.ToString(), tipo = TipoAdiantamento, trava = AcontecimentoSql.TravaDaChave(loja, chave),
                subtipos = new[] { "maquininha", "ifood", SubtipoMotoboys, SubtipoAdiantamentos, SubtipoAConciliar } }, tx, cancellationToken: ct)))
        {
            pedido = await r.ReadSingleOrDefaultAsync<PedidoVenda>();
            await r.ReadAsync<string>();
            existente = await r.ReadSingleOrDefaultAsync<VendaRow>();
            adiantamentoLido = await r.ReadSingleOrDefaultAsync<AdiantamentoRow>();
            fusoLido = await r.ReadSingleOrDefaultAsync<string?>();
            recebiveis = (await r.ReadAsync<(Guid, string)>()).ToList();
            if (temIfood) ifood = await r.ReadSingleOrDefaultAsync<IfoodVenda>();
            if (temCaixa) caixa = await r.ReadSingleOrDefaultAsync<(Guid?, bool)>();
            if (temIntencao) pagoPorIntencao = await r.ReadSingleAsync<bool>();
        }
        if (pedido is null) throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido nao encontrado neste estabelecimento.");
        if (pedido.Origem == APIBack.Model.Delivery.PedidoOrigem.Simulador) return null;
        if (existente != null) return existente.Id;
        // Mais de um recebivel do mesmo subtipo: vale o primeiro criado (decisao registrada no relatorio da 6C1-A).
        Guid? Recebivel(string subtipo) => recebiveis.Where(k => k.Subtipo == subtipo).Select(k => (Guid?)k.Id).FirstOrDefault();
        var contas = (Gaveta: caixa.Gaveta, CaixaAberto: caixa.Gaveta.HasValue && caixa.Aberto, Maquininha: Recebivel("maquininha"), Ifood: Recebivel("ifood"),
            Motoboys: Recebivel(SubtipoMotoboys), Adiantamentos: Recebivel(SubtipoAdiantamentos), AConciliar: Recebivel(SubtipoAConciliar));
        var total = ifood?.Total ?? pedido.Total ?? conferidos?.Sum(p => p.Amount) ?? 0m;
        var adiantamento = ifood == null ? adiantamentoLido : null;
        var partes = adiantamento != null
            ? VendaRegras.ComAdiantamento(total, adiantamento.Forma, adiantamento.Valor)
            : VendaRegras.Composicao(total, pedido.TipoPagamento, conferidos, ifood == null ? null : ifood.Prepago ?? 0m,
                DeliveryCompletionRules.IsPaid(pedido.StatusPagamento));

        var pagoAntes = VendaRegras.PagoAntesDaEntrega(pedido.StatusPagamento, conferidos, ifood != null);
        // Dinheiro já recebido antes não está com o motoboy: não entra na conta dele nem no acerto.
        var dinheiroComMotoboy = motoboyId.HasValue && !pagoAntes;
        var agora = new DateTimeOffset(DateTime.SpecifyKind(pedido.Agora, DateTimeKind.Utc));
        var fuso = HorarioRegras.ResolverFuso(fusoLido);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, fuso).DateTime);
        // Pix/cartão pago sem nenhuma conta de maquininha: cria "Maquininha a conciliar" aqui mesmo (antes a venda ficava sem conta e o
        // pagamento sumia do esperado do fechamento). Se o banco não deixa (migração do Caixa faltando), o erro aparece no log e a pendência
        // sem_conta_maquininha continua marcando a venda (o Caixa mostra o aviso de saúde).
        var aConciliar = contas.AConciliar;
        if (contas.Maquininha == null && aConciliar == null && partes.Any(p => p.Forma is VendaRegras.Pix or VendaRegras.Deb or VendaRegras.Cre))
            aConciliar = await GarantirContaAConciliar(c, tx, loja, responsavelId);
        var pendencias = new List<string>();
        if (total <= 0) pendencias.Add("valor_desconhecido");
        if (adiantamento != null && adiantamento.Valor > total) pendencias.Add("adiantamento_a_mais");
        var lancamentos = new List<LancamentoRequest>();
        var pagamentos = new List<object>();
        foreach (var p in partes)
        {
            // Só a forma combinada (ninguém confirmou o recebimento) e sem motoboy: não entra na gaveta nem na maquininha como recebido.
            // Fica a receber, sem conta, e o Caixa recebe de verdade (CaixaService.Receber). Com motoboy vale o acerto dele.
            var semConfirmacao = !p.Recebida && !motoboyId.HasValue && p.Forma is not (null or VendaRegras.Ifood);
            var (conta, recebido, pendencia) = semConfirmacao ? ((Guid?)null, false, "pagamento_nao_confirmado")
                : p.Adiantada ? (contas.Adiantamentos, contas.Adiantamentos.HasValue, contas.Adiantamentos == null ? "sem_conta_adiantamentos" : null) : p.Forma switch
            {
                // O dinheiro esta com o motoboy, nao na gaveta: entra no acerto (CaixaService.Acertar liquida para a gaveta).
                VendaRegras.Din when dinheiroComMotoboy && contas.Motoboys is { } mb => (mb, false, (string?)null),
                VendaRegras.Din when contas.Gaveta is { } g && contas.CaixaAberto => (g, true, (string?)null),
                // Pago antes e o caixa fechou nesse meio tempo: sem conta para receber agora, mas nunca "falta cobrar".
                VendaRegras.Din when pagoAntes && contas.Gaveta != null => ((Guid?)null, false, VendaRegras.PagoAntesSemCaixa),
                VendaRegras.Din => ((Guid?)null, false, contas.Gaveta == null ? "sem_conta_caixa" : "caixa_fechado"),
                // Cliente pagou em Pix/cartão: a dívida dele acabou. Com a maquininha cadastrada o recebível é dela (a operadora deve, não o cliente).
                // Sem ela, o valor vai para "Maquininha a conciliar" (maquininha própria não vinculada); sem nem essa conta, fica a pendência
                // sem_conta_maquininha, que o Caixa não cobra do cliente (CaixaService.LinhasAReceber).
                VendaRegras.Pix or VendaRegras.Deb or VendaRegras.Cre => VendaRegras.ContaDigital(p.Forma!, contas.Maquininha, aConciliar, motoboyId.HasValue),
                VendaRegras.Ifood => (contas.Ifood, false, contas.Ifood == null ? "sem_conta_ifood" : null),
                _ => ((Guid?)null, false, "forma_desconhecida"),
            };
            if (pendencia != null && !pendencias.Contains(pendencia)) pendencias.Add(pendencia);
            lancamentos.Add(new LancamentoRequest
            {
                Natureza = Natureza.Receita, Valor = p.Valor, ContaId = conta, DataPagamento = recebido ? hoje : null,
                Descricao = $"Pagamento: {p.Forma ?? "a conferir"}",
            });
            pagamentos.Add(new { forma = p.Forma, valor = p.Valor, situacao = recebido ? StatusLancamento.Recebido : StatusLancamento.AReceber,
                formaConfirmada = p.FormaConfirmada });
        }

        var principal = partes.Where(p => p.Forma != null).OrderByDescending(p => p.Valor).FirstOrDefault()?.Forma;
        var dados = new Dictionary<string, object?>
        {
            ["modalidade"] = modalidade, ["origemPedido"] = pedido.Origem, ["total"] = total, ["pagamentos"] = pagamentos,
        };
        if (principal != null) dados["forma"] = principal;
        if (ifood != null) dados["ifoodTipo"] = ifood.Tipo;
        // Sem "motoboyId" a venda não entra nas pendências de acerto. Pago online continua lá (a integração é conferida no acerto, como sempre).
        if (motoboyId.HasValue && (!pagoAntes || VendaRegras.PagoOnline(pedido.TipoPagamento))) dados["motoboyId"] = motoboyId.Value;
        if (pendencias.Count > 0) dados["pendencias"] = pendencias;
        // Pix/cartão pago online (link, integração, Pix cobrado pelo chat) não passou pela maquininha física: o fechamento não o confere.
        if (VendaRegras.PagoOnline(pedido.TipoPagamento) || pagoPorIntencao) dados["canal"] = "online";

        try
        {
            var r = await livro.Publicar(c, tx, loja, responsavelId, new PublicarAcontecimentoRequest
            {
                ChaveIdempotencia = chave, Tipo = "venda", Modulo = ModuloGestao.Pedidos, DataFato = agora,
                Descricao = $"Pedido #{pedidoId} · {Rotulo(modalidade)}", Origem = new OrigemRef { Tipo = "pedido", Id = pedidoId.ToString() },
                Dados = JsonSerializer.SerializeToElement(dados), Lancamentos = lancamentos,
            }, ct);
            return r.Id;
        }
        catch (GestaoException ex)
        {
            throw new DeliveryDomainException(ex.Status, "VENDA_NAO_REGISTRADA", "A venda nao foi registrada no livro: " + ex.Message);
        }
    }

    /// <summary>Cancelamento autorizado de pedido concluido: estorna a venda (uma vez), com motivo e responsavel.</summary>
    public static async Task<Guid?> EstornarAsync(IAcontecimentosService livro, NpgsqlConnection c, NpgsqlTransaction tx, Guid loja,
        int pedidoId, int responsavelId, string motivo, CancellationToken ct = default)
    {
        if (!await Existe(c, tx, "gestao_acontecimentos")) return null;
        await AcontecimentoSql.TravarChave(c, tx, loja, Chave(pedidoId));
        var venda = await VendaAtual(c, tx, loja, pedidoId);
        if (venda is not { } v || v.Estornada) return null;
        try
        {
            var r = await livro.Estornar(c, tx, loja, responsavelId, v.Id, new EstornoRequest
            {
                ChaveIdempotencia = $"estorno:{Chave(pedidoId)}", Motivo = motivo, ConfirmacaoHumana = true,
            }, ct);
            return r.Id;
        }
        catch (GestaoException ex)
        {
            throw new DeliveryDomainException(ex.Status, ex.Codigo == "JA_ESTORNADO" ? "VENDA_JA_ESTORNADA" : "ESTORNO_NAO_REGISTRADO",
                "O estorno da venda nao foi registrado: " + ex.Message);
        }
    }

    /// <summary>
    /// Pedido pago antes da entrega foi cancelado: o adiantamento volta (estorno no livro), e a gaveta ou a maquininha deixam de esperar esse
    /// valor. Sem adiantamento, ou já estornado: não faz nada.
    /// </summary>
    public static async Task<Guid?> DevolverAdiantamentoAsync(IAcontecimentosService livro, NpgsqlConnection c, NpgsqlTransaction tx, Guid loja,
        int pedidoId, int responsavelId, string? motivo, CancellationToken ct = default)
    {
        if (!await Existe(c, tx, "gestao_acontecimentos")) return null;
        await AcontecimentoSql.TravarChave(c, tx, loja, ChaveAdiantamento(pedidoId));
        if (await AdiantamentoAtual(c, tx, loja, pedidoId) is not { } adiantamento) return null;
        try
        {
            var r = await livro.Estornar(c, tx, loja, responsavelId, adiantamento.Id, new EstornoRequest
            {
                ChaveIdempotencia = $"estorno:{ChaveAdiantamento(pedidoId)}", ConfirmacaoHumana = true,
                Motivo = string.IsNullOrWhiteSpace(motivo) ? "Pedido cancelado" : motivo.Trim(),
            }, ct);
            return r.Id;
        }
        catch (GestaoException ex)
        {
            throw new DeliveryDomainException(ex.Status, "DEVOLUCAO_NAO_REGISTRADA", "A devolucao do adiantamento nao foi registrada: " + ex.Message);
        }
    }

    /// <summary>O adiantamento do pedido ainda de pé (não estornado), ou nulo.</summary>
    private static Task<AdiantamentoRow?> AdiantamentoAtual(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, int pedidoId) =>
        c.QuerySingleOrDefaultAsync<AdiantamentoRow?>(SqlAdiantamentoAtual, new { loja, tipo = TipoAdiantamento, id = pedidoId.ToString() }, tx);

    private const string SqlAdiantamentoAtual = @"
SELECT a.id AS Id, a.dados->>'forma' AS Forma, (a.dados->>'valor')::numeric AS Valor
  FROM gestao_acontecimentos a
 WHERE a.estabelecimento_id = @loja AND a.tipo = @tipo AND a.origem_tipo = 'pedido' AND a.origem_id = @id AND a.corrige_id IS NULL
   AND NOT EXISTS (SELECT 1 FROM gestao_acontecimentos e WHERE e.estabelecimento_id = a.estabelecimento_id
                   AND e.corrige_id = a.id AND e.correcao = 'estorno');";

    private sealed class AdiantamentoRow
    {
        public Guid Id { get; set; }
        public string? Forma { get; set; }
        public decimal Valor { get; set; }
    }

    private static Task<VendaRow?> VendaAtual(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, int pedidoId) =>
        c.QuerySingleOrDefaultAsync<VendaRow?>(SqlVendaAtual, new { loja, id = pedidoId.ToString() }, tx);

    private const string SqlVendaAtual = @"
SELECT a.id AS Id, EXISTS (SELECT 1 FROM gestao_acontecimentos e WHERE e.estabelecimento_id = a.estabelecimento_id
                           AND e.corrige_id = a.id AND e.correcao = 'estorno') AS Estornada
  FROM gestao_acontecimentos a
 WHERE a.estabelecimento_id = @loja AND a.tipo = 'venda' AND a.origem_tipo = 'pedido' AND a.origem_id = @id AND a.corrige_id IS NULL;";

    /// <summary>Subtipo da conta recebivel onde fica o dinheiro das entregas ate o acerto do motoboy (criada na abertura do caixa).</summary>
    public const string SubtipoMotoboys = "motoboys";

    /// <summary>
    /// Conta recebível "Maquininha a conciliar": onde cai Pix/cartão pago na maquininha própria da loja quando ela ainda não cadastrou a
    /// conta <c>maquininha</c>. O cliente pagou (nada a cobrar dele); o que falta é conciliar com a adquirente. Não exige banco nem adquirente.
    /// </summary>
    public const string SubtipoAConciliar = "maquininha_pendente", NomeAConciliar = "Maquininha a conciliar";

    /// <summary>Pendência da venda: Pix/cartão pago sem conta de maquininha cadastrada. Nunca entra em "A receber" do cliente.</summary>
    public const string PendenciaSemContaMaquininha = "sem_conta_maquininha";

    /// <summary>
    /// Conta do que o cliente pagou antes da entrega. Fica negativa enquanto o pedido não conclui: é dinheiro que já entrou, mas ainda é devido
    /// ao cliente. Não é faturamento; vira venda na conclusão e volta ao cliente no cancelamento.
    /// </summary>
    public const string SubtipoAdiantamentos = "adiantamentos", TipoAdiantamento = "adiantamento_cliente";

    public static string ChaveAdiantamento(int pedidoId) => $"adiantamento:{pedidoId}";

    /// <summary>
    /// Cria a conta "Maquininha a conciliar" dentro da transação da venda, sob um savepoint (uma violação de CHECK aborta a transação inteira
    /// sem ele). Nunca engole o erro em silêncio: escreve no log do servidor e devolve nulo para a venda manter a pendência.
    /// </summary>
    private static async Task<Guid?> GarantirContaAConciliar(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, int? responsavelId)
    {
        const string chave = "caixa:maquininha-a-conciliar", ponto = "conta_a_conciliar";
        await tx.SaveAsync(ponto);
        try
        {
            await AcontecimentoSql.TravarChave(c, tx, loja, "conta:" + chave);
            var id = await AcontecimentoSql.InserirConta(c, tx, loja, responsavelId, chave, TipoConta.Recebivel, SubtipoAConciliar, NomeAConciliar, null, null);
            await tx.ReleaseAsync(ponto);
            return id;
        }
        catch (PostgresException ex)
        {
            await tx.RollbackAsync(ponto);
            Console.Error.WriteLine($"[Caixa] Loja {loja}: não foi possível criar a conta '{NomeAConciliar}' ({ex.SqlState}: {ex.MessageText}). Aplique a migração do Caixa; a venda digital fica com a pendência sem_conta_maquininha.");
            return null;
        }
    }

    private static Task<bool> Existe(NpgsqlConnection c, NpgsqlTransaction tx, string tabela) =>
        APIBack.Repository.SondaDeEsquema.TabelaAsync(c, tx, tabela).AsTask();

    private static string Rotulo(string modalidade) => modalidade switch
    {
        ModalidadeVenda.Salao => "salão",
        ModalidadeVenda.Retirada => "retirada",
        _ => "delivery",
    };

    private sealed class PedidoVenda
    {
        public int Id { get; set; }
        public decimal? Total { get; set; }
        public string? TipoPagamento { get; set; }
        public string? Origem { get; set; }
        public string? StatusPagamento { get; set; }
        public DateTime Agora { get; set; }
    }

    private sealed class VendaRow
    {
        public Guid Id { get; set; }
        public bool Estornada { get; set; }
    }

    private sealed class IfoodVenda
    {
        public decimal? Total { get; set; }
        public decimal? Prepago { get; set; }
        public string? Tipo { get; set; }
    }
}
