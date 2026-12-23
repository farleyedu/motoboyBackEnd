namespace APIBack.Mesas.Conta;

// P14 (CONTRATO-API §2.7, §5): o motor de dinheiro da mesa, puro e sem banco, igual ao store.js do protótipo
// (contaMesa, contaComanda, taxasMesa, recebimento). Testado pesado em Tests/Unit/Mesas/Conta.

/// <summary>Um item da mesa com as frações de cada comanda. Cortesia/incluso/cancelado/rascunho não entram na conta (valor 0).</summary>
public sealed record ItemConta(decimal Preco, decimal Qtd, string Estado, bool Incluso, bool Cortesia, IReadOnlyList<ParteItem> Partes);

/// <summary>Fração (0–100) de um item numa comanda.</summary>
public sealed record ParteItem(Guid ComandaId, decimal Percentual);

/// <summary>Comanda da conta (coletiva = a da mesa, recebe o rodízio).</summary>
public sealed record ComandaConta(Guid Id, string Tipo, bool Aberta, bool Fechada);

/// <summary>Taxa configurada na loja (§5 `taxas[]`). Percentual em pontos (10 = 10%); valor em R$.</summary>
public sealed record TaxaCfg(string Id, string Tipo, string Rotulo, decimal? Percentual, decimal? Valor, bool PorPessoa, bool Ativa, string QuemLibera);

/// <summary>Desconto da mesa (percentual em fração 0–1 OU valor em R$).</summary>
public sealed record DescontoConta(Guid? ComandaId, decimal? Percentual, decimal? Valor);

/// <summary>Isenção de uma taxa: da mesa toda (ComandaId null) ou de uma comanda.</summary>
public sealed record IsencaoConta(Guid? ComandaId, string TaxaId, string? Por, string? Motivo);

/// <summary>Crédito de "pagar a mais" que abateu outras contas.</summary>
public sealed record CreditoConta(decimal Valor, bool Estornado, IReadOnlyList<DistribuicaoCredito> Distribuicao);

public sealed record DistribuicaoCredito(Guid ComandaId, decimal Valor);

/// <summary>Pagamento manual já registrado (live = estorna_id null e recebimento não estornado).</summary>
public sealed record PagamentoConta(Guid Id, Guid? ComandaId, decimal Valor, Guid RecebimentoId, bool Live);

/// <summary>Uma taxa calculada da conta.</summary>
public sealed record TaxaCalculada(string Id, string Tipo, string Rotulo, decimal Bruto, decimal Valor, bool Isenta, bool Parcial,
    string? Por, string? Motivo);

/// <summary>Conta da mesa inteira.</summary>
public sealed record ContaMesa(decimal Subtotal, decimal Desconto, decimal Taxa, decimal Total, decimal Pago, decimal Saldo,
    decimal Rodizio, decimal Credito, IReadOnlyList<TaxaCalculada> Taxas);

/// <summary>Conta de uma comanda.</summary>
public sealed record ContaComanda(Guid ComandaId, decimal Subtotal, decimal Desconto, decimal Taxa, decimal Total, decimal Pago,
    decimal Abatido, decimal Saldo, bool Fechada, string Situacao, IReadOnlyList<TaxaCalculada> Taxas);

/// <summary>Resultado de receber pagamentos (pagar / fecharComanda): o que vira pagamento, crédito, gorjeta ou troco.</summary>
public sealed record Recebimento(decimal Excesso, decimal Credito, decimal Gorjeta, decimal Troco,
    IReadOnlyList<DistribuicaoCredito> Abatido, IReadOnlyList<PagamentoAplicado> Pagamentos);

/// <summary>Um pagamento a gravar (valor já aparado do excedente; troco só na última linha de dinheiro).</summary>
public sealed record PagamentoAplicado(decimal Valor, string Forma, decimal Troco);

/// <summary>Uma comanda aberta com saldo, para ratear o excedente.</summary>
public sealed record ComandaSaldo(Guid Id, decimal Saldo);

/// <summary>Erro de regra do dinheiro (vira MesasException no serviço).</summary>
public sealed class ContaRegraException(string codigo, string mensagem, int status, object? detalhes = null) : Exception(mensagem)
{
    public string Codigo { get; } = codigo;
    public int Status { get; } = status;
    public object? Detalhes { get; } = detalhes;
}

public static class ContaRegras
{
    public static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static bool EntraNaConta(ItemConta it) =>
        it.Estado is not ("cancelado" or "rascunho") && !it.Incluso && !it.Cortesia;

    /// <summary>Valor do item na conta (0 para cortesia, incluso, cancelado, rascunho).</summary>
    public static decimal ValorItem(ItemConta it) => EntraNaConta(it) ? R2(it.Preco * it.Qtd) : 0m;

    /// <summary>Soma do item nas partes de uma comanda (fração em pontos / 100). Coletiva também soma o rodízio.</summary>
    public static decimal TotalComanda(Guid comandaId, string tipo, IReadOnlyList<ItemConta> itens, decimal rodizio)
    {
        var baseItens = itens.Sum(it =>
        {
            var p = it.Partes.FirstOrDefault(x => x.ComandaId == comandaId);
            return p is null ? 0m : ValorItem(it) * (p.Percentual / 100m);
        });
        return R2(baseItens + (tipo == "coletiva" ? rodizio : 0m));
    }

    public static decimal DescontoTotal(decimal subtotal, IReadOnlyList<DescontoConta> descontos) =>
        R2(descontos.Sum(d => d.Percentual is { } pct ? subtotal * pct : d.Valor ?? 0m));

    /// <summary>Taxas da mesa (§5). base = subtotal − desconto; n = pessoas; rolhas = garrafas.</summary>
    public static IReadOnlyList<TaxaCalculada> TaxasMesa(decimal subtotal, decimal desconto, int nPessoas, int rolhas,
        IReadOnlyList<TaxaCfg> config, IReadOnlyList<IsencaoConta> isencoes, IReadOnlyList<ItemConta> itens,
        IReadOnlyList<ComandaConta> comandas)
    {
        var baseValor = subtotal - desconto;
        var lista = new List<TaxaCalculada>();
        foreach (var t in config.Where(x => x.Ativa))
        {
            var bruto = t.Tipo switch
            {
                "rolha" => (t.Valor ?? 0m) * rolhas,
                "consumacaoMinima" => Math.Max(0m, (t.Valor ?? 0m) * nPessoas - baseValor),
                _ when t.Percentual is { } pct => baseValor * pct / 100m,
                _ => (t.Valor ?? 0m) * (t.PorPessoa ? nPessoas : 1),
            };
            bruto = R2(Math.Max(0m, bruto));
            var iso = isencoes.Where(x => x.TaxaId == t.Id).ToList();
            var daMesa = iso.FirstOrDefault(x => x.ComandaId is null);
            decimal fr;
            if (daMesa is not null) fr = 1m;
            else fr = subtotal > 0
                ? Math.Min(1m, iso.Sum(x =>
                {
                    var c = comandas.FirstOrDefault(k => k.Id == x.ComandaId);
                    return c is null ? 0m : TotalComanda(c.Id, c.Tipo, itens, 0m) / subtotal;
                }))
                : 0m;
            var primeira = daMesa ?? iso.FirstOrDefault();
            lista.Add(new TaxaCalculada(t.Id, t.Tipo, t.Rotulo, bruto, R2(bruto * (1 - fr)), fr >= 0.999m, fr > 0 && fr < 0.999m,
                primeira?.Por, primeira?.Motivo));
        }
        return lista;
    }

    public static ContaMesa Mesa(IReadOnlyList<ItemConta> itens, decimal rodizio, int nPessoas, int rolhas,
        IReadOnlyList<DescontoConta> descontos, IReadOnlyList<TaxaCfg> config, IReadOnlyList<IsencaoConta> isencoes,
        IReadOnlyList<ComandaConta> comandas, IReadOnlyList<CreditoConta> creditos, IReadOnlyList<PagamentoConta> pagamentos)
    {
        var subtotal = R2(rodizio + itens.Sum(ValorItem));
        var desconto = DescontoTotal(subtotal, descontos);
        var taxas = TaxasMesa(subtotal, desconto, nPessoas, rolhas, config, isencoes, itens, comandas);
        var taxa = R2(taxas.Sum(t => t.Valor));
        var total = R2(Math.Max(0m, subtotal - desconto + taxa));
        var credito = R2(creditos.Where(c => !c.Estornado).Sum(c => c.Valor));
        var pago = R2(credito + pagamentos.Where(p => p.Live).Sum(p => p.Valor));
        return new ContaMesa(subtotal, desconto, taxa, total, pago, R2(total - pago), R2(rodizio), credito, taxas);
    }

    public static ContaComanda Comanda(ComandaConta c, IReadOnlyList<ItemConta> itens, decimal rodizio, ContaMesa mesa,
        IReadOnlyList<IsencaoConta> isencoes, IReadOnlyList<PagamentoConta> pagamentos, IReadOnlyList<CreditoConta> creditos)
    {
        var sub = TotalComanda(c.Id, c.Tipo, itens, rodizio);
        var f = mesa.Subtotal > 0 ? sub / mesa.Subtotal : 0m;
        var desc = R2(mesa.Desconto * f);
        var taxas = mesa.Taxas.Select(t =>
        {
            var isenta = isencoes.Any(x => x.TaxaId == t.Id && (x.ComandaId is null || x.ComandaId == c.Id));
            var brutoC = R2(t.Bruto * f);
            return new TaxaCalculada(t.Id, t.Tipo, t.Rotulo, brutoC, isenta ? 0m : brutoC, isenta, false, t.Por, t.Motivo);
        }).ToList();
        var taxa = R2(taxas.Sum(t => t.Valor));
        var total = R2(Math.Max(0m, sub - desc + taxa));
        var pago = R2(pagamentos.Where(p => p.Live && p.ComandaId == c.Id).Sum(p => p.Valor));
        var abatido = R2(creditos.Where(k => !k.Estornado).Sum(k => k.Distribuicao.Where(d => d.ComandaId == c.Id).Sum(d => d.Valor)));
        var saldo = R2(total - pago - abatido);
        var situacao = c.Fechada ? "paga" : pago + abatido > 0 ? "parcial" : "aberta";
        return new ContaComanda(c.Id, sub, desc, taxa, total, pago, abatido, saldo, c.Fechada, situacao, taxas);
    }

    /// <summary>
    /// Recebe pagamentos de uma comanda (ou da mesa, comanda null). O que passa de <paramref name="saldoRef"/> abate as outras
    /// contas abertas (<paramref name="outras"/>) na proporção do saldo; a sobra exige <paramref name="excedente"/> 'gorjeta' ou 'troco'.
    /// Pagamentos entram só até o saldo; o resto vira crédito, gorjeta (P15 grava) ou troco (devolvido).
    /// </summary>
    public static Recebimento Receber(IReadOnlyList<(decimal Valor, string Forma)> lista, decimal saldoRef, string? excedente,
        IReadOnlyList<ComandaSaldo> outras)
    {
        var soma = R2(lista.Sum(x => x.Valor));
        var ref0 = Math.Max(0m, saldoRef);
        var excesso = R2(soma - ref0);
        decimal credito = 0m, resto = 0m;
        var abertas = excesso > 0.009m ? outras.Where(o => o.Saldo > 0.009m).ToList() : new List<ComandaSaldo>();
        var cap = R2(abertas.Sum(o => o.Saldo));
        if (excesso > 0.009m)
        {
            credito = R2(Math.Min(excesso, cap));
            resto = R2(excesso - credito);
            if (resto > 0.009m && excedente is not ("gorjeta" or "troco"))
                throw new ContaRegraException("EXIGE_EXCEDENTE",
                    $"Sobraram R$ {resto:0.00}" + (credito > 0.009m ? " depois de abater as outras contas" : " e não há conta para abater") +
                    ". Escolha gorjeta ou troco.", 422, new { exigeExcedente = true, sobra = resto, abate = credito });
        }

        // Tira o excesso dos últimos pagamentos; só o que cabe no saldo vira pagamento.
        var ajust = lista.Select(x => new { x.Valor, x.Forma }).ToList();
        var pagamentos = new List<PagamentoAplicado>();
        var sobra = excesso > 0.009m ? excesso : 0m;
        var valores = ajust.Select(x => x.Valor).ToArray();
        for (var i = valores.Length - 1; i >= 0 && sobra > 0.009m; i--)
        {
            var corta = Math.Min(sobra, valores[i]);
            valores[i] = R2(valores[i] - corta);
            sobra = R2(sobra - corta);
        }
        for (var i = 0; i < ajust.Count; i++)
            if (valores[i] > 0.004m) pagamentos.Add(new PagamentoAplicado(valores[i], ajust[i].Forma, 0m));

        var distribuicao = new List<DistribuicaoCredito>();
        if (credito > 0.009m && cap > 0)
        {
            var falta = credito;
            for (var k = 0; k < abertas.Count; k++)
            {
                var v = k == abertas.Count - 1 ? falta : R2(credito * abertas[k].Saldo / cap);
                v = Math.Min(Math.Min(v, abertas[k].Saldo), falta);
                falta = R2(falta - v);
                if (v > 0.004m) distribuicao.Add(new DistribuicaoCredito(abertas[k].Id, v));
            }
        }

        decimal gorjeta = 0m, troco = 0m;
        if (resto > 0.009m)
        {
            if (excedente == "gorjeta") gorjeta = resto;           // P15 registra a gorjeta; aqui só informa.
            else { troco = resto; if (pagamentos.Count > 0) pagamentos[^1] = pagamentos[^1] with { Troco = resto }; }
        }
        return new Recebimento(excesso > 0.009m ? excesso : 0m, credito, gorjeta, troco, distribuicao, pagamentos);
    }

    /// <summary>Divisão de um item em partes (% ou R$). Devolve as frações normalizadas (soma = 100), a última fecha a conta.</summary>
    public static IReadOnlyList<ParteItem> DividirItem(decimal total, IReadOnlyList<(Guid ComandaId, decimal? Percentual, decimal? Valor)> partes)
    {
        if (partes.Count < 1) throw new ContaRegraException("VALIDACAO", "Escolha com quem dividir.", 422);
        var vistos = new HashSet<Guid>();
        var pcs = new List<(Guid Id, decimal Pc)>();
        foreach (var x in partes)
        {
            if (!vistos.Add(x.ComandaId)) throw new ContaRegraException("VALIDACAO", "A mesma pessoa aparece duas vezes.", 422);
            var pc = x.Percentual ?? (x.Valor is { } v && total > 0 ? v / total * 100m : decimal.MinValue);
            if (pc < 0) throw new ContaRegraException("VALIDACAO", "Informe percentual ou valor de cada parte.", 422);
            pcs.Add((x.ComandaId, pc));
        }
        var soma = pcs.Sum(x => x.Pc);
        if (soma > 0 && soma < 1.5m && pcs.All(x => x.Pc <= 1m)) { pcs = pcs.Select(x => (x.Id, x.Pc * 100m)).ToList(); soma *= 100m; } // aceita fração 0–1
        if (Math.Abs(soma - 100m) > 0.05m)
            throw new ContaRegraException("VALIDACAO", $"A soma precisa fechar 100% do item (está em {Math.Round(soma, 1)}%).", 422, new { soma });
        var usados = pcs.Where(x => x.Pc > 0).ToList();
        var acum = 0m;
        var res = new List<ParteItem>();
        for (var i = 0; i < usados.Count; i++)
        {
            var frac = i == usados.Count - 1 ? 1m - acum : Math.Round(usados[i].Pc / 100m, 4, MidpointRounding.AwayFromZero);
            acum += frac;
            res.Add(new ParteItem(usados[i].Id, R2(frac * 100m)));
        }
        return res;
    }

    /// <summary>Reparte um item igualmente entre comandas (como o P08), frações em pontos que fecham 100.</summary>
    public static IReadOnlyList<ParteItem> Repartir(IReadOnlyList<Guid> comandaIds)
    {
        var n = comandaIds.Count;
        var acum = 0m;
        var res = new List<ParteItem>();
        for (var i = 0; i < n; i++)
        {
            var frac = i == n - 1 ? 1m - acum : Math.Round(1m / n, 4, MidpointRounding.AwayFromZero);
            acum += frac;
            res.Add(new ParteItem(comandaIds[i], R2(frac * 100m)));
        }
        return res;
    }
}
