using APIBack.Acontecimentos;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Eixo financeiro do pedido ainda em operação (independente de estar na cozinha, em rota ou na retirada). <c>pago</c>: o pedido diz que
/// foi pago (online, balcão pago na hora…); <c>a_receber</c>: falta cobrar; <c>recebivel_externo</c>: o iFood cobrou e repassa à loja.
/// </summary>
public static class PagamentoDoPedido
{
    public const string Pago = "pago", AReceber = "a_receber", RecebivelExterno = "recebivel_externo";
    /// <summary>
    /// Conciliação é outro eixo, independente de dever ou não ao cliente: <c>pendente</c> = o cliente já pagou em Pix/cartão e a loja ainda não
    /// tem conta de maquininha para conciliar com a adquirente. Nunca faz o pedido voltar a ser <c>a_receber</c>.
    /// </summary>
    public const string ConciliacaoPendente = "pendente";
    public const string ResponsavelCaixa = "caixa", ResponsavelMotoboy = "motoboy", ResponsavelIfood = "ifood";
}

/// <summary>Regras puras do caixa (as mesmas do caixaModelo.ts do Painel): contagem, diferença, troco que fica e movimentos.</summary>
public static class CaixaRegras
{
    /// <summary>Venda nova só entra em caixa aberto e que não espera o gerente.</summary>
    public static void ExigirCaixaParaVender(bool aberto, bool aguardando)
    {
        if (aguardando)
            throw new GestaoException("AGUARDANDO_APROVACAO", "O fechamento do caixa espera a aprovação do gerente: não dá para vender agora.", 409);
        if (!aberto) throw new GestaoException("SEM_CAIXA", "Abra o caixa antes de vender no balcão.", 409);
    }

    /// <summary>Id estável a partir de uma chave de idempotência: o reenvio da mesma tentativa acha o mesmo registro.</summary>
    public static Guid IdDaChave(string chave) =>
        new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(chave)));

    /// <summary>
    /// Situação financeira de um pedido que ainda não foi concluído (não existe venda no livro): só o que o pedido afirma. A forma
    /// combinada nunca prova recebimento; ausência de informação vira "a receber", nunca "pago". iFood: o que o app cobrou é recebível
    /// externo; sobra a cobrar na entrega (<paramref name="ifoodPendente"/> &gt; 0) quando o cliente paga parte à loja.
    /// </summary>
    public static (string Pagamento, string? FormaPrevista, string? Responsavel) SituacaoDoPagamento(string? statusPagamento,
        string? tipoPagamento, bool ifood, decimal? ifoodPendente, bool comMotoboy)
    {
        var forma = APIBack.GestaoLogica.Vendas.VendaRegras.Forma(tipoPagamento).Forma;
        if (ifood)
            return ifoodPendente is > 0
                ? (PagamentoDoPedido.AReceber, forma, comMotoboy ? PagamentoDoPedido.ResponsavelMotoboy : PagamentoDoPedido.ResponsavelCaixa)
                : (PagamentoDoPedido.RecebivelExterno, null, PagamentoDoPedido.ResponsavelIfood);
        // "Pago online" no texto da forma vale como pago, igual à venda (VendaRegras.Composicao): o cliente já pagou, não se cobra de novo.
        if (APIBack.Service.DeliveryCompletionRules.IsPaid(statusPagamento) || APIBack.GestaoLogica.Vendas.VendaRegras.PagoOnline(tipoPagamento))
            return (PagamentoDoPedido.Pago, forma, null);
        return (PagamentoDoPedido.AReceber, forma, comMotoboy ? PagamentoDoPedido.ResponsavelMotoboy : PagamentoDoPedido.ResponsavelCaixa);
    }

    /// <summary>
    /// "Cliente pagou, conciliação pendente": pedido pago em Pix/débito/crédito (não online, não iFood) e a loja sem conta de maquininha.
    /// Só descreve a pendência da loja; quem decide se o cliente deve é <see cref="SituacaoDoPagamento"/>. Nulo = nada a conciliar.
    /// </summary>
    public static string? Conciliacao(string pagamento, string? forma, bool ifood, string? tipoPagamento, bool contaMaquininha) =>
        pagamento == PagamentoDoPedido.Pago && !ifood && !contaMaquininha && !APIBack.GestaoLogica.Vendas.VendaRegras.PagoOnline(tipoPagamento)
        && forma is APIBack.GestaoLogica.Vendas.VendaRegras.Pix or APIBack.GestaoLogica.Vendas.VendaRegras.Deb or APIBack.GestaoLogica.Vendas.VendaRegras.Cre
            ? PagamentoDoPedido.ConciliacaoPendente : null;

    public static readonly int[] Notas = { 200, 100, 50, 20, 10, 5, 2 };

    public static decimal TotalContado(ContagemCaixa c)
    {
        if (c.Moedas < 0 || (c.Notas ?? new Dictionary<int, int>()).Any(n => n.Value < 0)) throw Invalido("Contagem não pode ser negativa.");
        if ((c.Notas ?? new Dictionary<int, int>()).Keys.Any(k => !Notas.Contains(k))) throw Invalido("Cédula desconhecida.");
        return R2(Notas.Sum(v => v * (c.Notas?.GetValueOrDefault(v) ?? 0)) + c.Moedas);
    }

    /// <summary>
    /// Por que o caixa não abre com a loja fechada e o que fazer (o estado oficial da loja vem de <c>HorarioOperacaoRepository</c>:
    /// <c>SEM_HORARIO</c>, <c>FORA_HORARIO</c> ou <c>PAUSADA</c>). O texto orienta a abrir a loja primeiro.
    /// </summary>
    public static string MensagemLojaFechada(string? motivo, string? proximaAbertura) => motivo switch
    {
        "PAUSADA" => "A loja está pausada (não aceita pedidos). Reative a loja em Configurações antes de abrir o caixa.",
        "SEM_HORARIO" => "A loja ainda não tem horário de funcionamento. Cadastre o horário ou abra a loja em Configurações antes de abrir o caixa.",
        _ => string.IsNullOrWhiteSpace(proximaAbertura)
            ? "A loja está fechada. Abra a loja antes de abrir o caixa."
            : $"A loja está fechada (abre {proximaAbertura}). Abra a loja agora, em Configurações, para abrir o caixa antes disso.",
    };

    /// <summary>
    /// A forma de UMA linha da fita vem da conta onde o dinheiro entrou, não da forma principal da venda: venda dividida (R$ 66 em
    /// dinheiro e R$ 20 em Pix) tem uma linha na gaveta e outra na maquininha, e só a primeira é dinheiro físico.
    /// </summary>
    public static string FormaDaLinha(string destino, string? principal, IReadOnlyList<(string? Forma, decimal Valor)> partes, decimal valor)
    {
        if (destino == FormaDestino.Gaveta) return FormaCaixa.Dinheiro;
        if (destino == FormaDestino.Ifood) return FormaCaixa.Ifood;
        if (destino == FormaDestino.Adiantamento) return principal ?? FormaCaixa.Dinheiro;
        var daParte = partes.FirstOrDefault(x => x.Forma is not null && FormaCaixa.Maquininha.Contains(x.Forma) && x.Valor == valor).Forma;
        if (daParte is not null) return daParte;
        // Sem forma conhecida a linha NÃO vira Pix: fica "outro" (não conta em nenhuma forma conferida) e o chamador registra a pendência.
        return principal is not null && FormaCaixa.Maquininha.Contains(principal) ? principal : FormaCaixa.Outro;
    }

    /// <summary>
    /// O que a maquininha deve mostrar nesta forma: vendas e adiantamentos do turno, menos o adiantamento devolvido. A venda que veio de um
    /// adiantamento não conta: o dinheiro já tinha entrado.
    /// </summary>
    public static decimal MaquininhaEsperada(IEnumerable<LinhaFita> fita, string forma) =>
        R2(LinhasDigitais(fita, forma, online: false).Sum(l => l.Valor));

    /// <summary>
    /// Linhas que compõem o esperado digital de uma forma: venda/adiantamento e o estorno/ajuste (<c>canc</c>/<c>corr</c>, valor negativo) que
    /// caiu na maquininha. <paramref name="online"/>: false = maquininha física; true = Pix/cartão pago por link, integração ou chat (informativo).
    /// </summary>
    public static IEnumerable<LinhaFita> LinhasDigitais(IEnumerable<LinhaFita> fita, string forma, bool online) => fita.Where(l =>
        l.Forma == forma && (l.Canal == CanalDaLinha.Online) == online && (
            (l.Tipo == "venda" && l.Destino != FormaDestino.Adiantamento)
            || l.Tipo == "adiant"
            || (l.Tipo is "canc" or "corr" && l.Destino == FormaDestino.Maquininha)));

    /// <summary>Esperado digital por forma (deb, cre, pix, pixOnline, cartaoOnline) com os pedidos, e o iFood online (só informativo).</summary>
    public static (IReadOnlyDictionary<string, FormaDigitalDaContagem> Formas, decimal IfoodOnline) DigitalDaFita(IReadOnlyList<LinhaFita> fita)
    {
        FormaDigitalDaContagem De(IEnumerable<LinhaFita> linhas)
        {
            var lista = linhas.ToList();
            var pedidos = lista.Where(l => l.PedidoId.HasValue).GroupBy(l => l.PedidoId!.Value).Select(g => new PedidoDaConferencia(g.Key,
                g.Key.ToString(), R2(g.Sum(x => x.Valor)), g.First().Hora, g.Any(x => x.ComMotoboy))).Where(p => p.Valor != 0).ToList();
            return new FormaDigitalDaContagem(R2(lista.Sum(l => l.Valor)), pedidos);
        }
        var formas = new Dictionary<string, FormaDigitalDaContagem>();
        foreach (var f in FormaCaixa.Maquininha) formas[f] = De(LinhasDigitais(fita, f, online: false));
        formas["pixOnline"] = De(LinhasDigitais(fita, FormaCaixa.Pix, online: true));
        formas["cartaoOnline"] = De(LinhasDigitais(fita, FormaCaixa.Debito, online: true).Concat(LinhasDigitais(fita, FormaCaixa.Credito, online: true)));
        var ifood = R2(fita.Where(l => l.Tipo == "venda" && l.Destino == FormaDestino.Ifood).Sum(l => l.Valor));
        return (formas, ifood);
    }

    /// <summary>
    /// Situação de uma forma digital: <c>bate</c> (|dif| &lt; 0,01), <c>sem_movimento</c> (nada esperado e nada informado) ou <c>divergente</c>.
    /// Vazio nunca é zero: sem <paramref name="informado"/> e sem <paramref name="semMovimento"/> é <c>CONFERENCIA_INCOMPLETA</c> (422).
    /// </summary>
    public static (string Situacao, decimal Informado, decimal Diferenca) SituacaoDaForma(string forma, decimal esperado, decimal? informado, bool semMovimento)
    {
        if (informado is null && !semMovimento)
            throw new GestaoException("CONFERENCIA_INCOMPLETA", $"Falta conferir {NomeDaForma(forma)}: informe o valor ou marque \"sem movimento\".", 422);
        var valor = semMovimento ? 0m : R2(informado!.Value);
        if (valor < 0) throw Invalido("Valor da maquininha não pode ser negativo.");
        var dif = R2(valor - esperado);
        var situacao = Math.Abs(dif) >= 0.01m ? SituacaoDigital.Divergente : esperado == 0 && valor == 0 ? SituacaoDigital.SemMovimento : SituacaoDigital.Bate;
        return (situacao, valor, dif);
    }

    public static string NomeDaForma(string forma) => forma switch { FormaCaixa.Debito => "o débito", FormaCaixa.Credito => "o crédito", FormaCaixa.Pix => "o Pix", _ => forma };

    /// <summary>
    /// Confere as três formas digitais. Divergente exige justificativa (≥ 3 letras) daquela forma. <paramref name="informado"/> ausente
    /// (cliente antigo) cai em <paramref name="legado"/> (<c>maquininha</c> numérica); sem a forma em nenhum dos dois, é incompleto.
    /// </summary>
    public static Dictionary<string, ConferenciaDigitalForma> ConferirDigital(IReadOnlyDictionary<string, FormaDigitalDaContagem> esperado,
        IReadOnlyDictionary<string, DigitalInformadoRequest>? informado, IReadOnlyDictionary<string, decimal>? legado, string? justificativaLegado = null)
    {
        var resultado = new Dictionary<string, ConferenciaDigitalForma>();
        foreach (var forma in FormaCaixa.Maquininha)
        {
            DigitalInformadoRequest? dado = informado?.GetValueOrDefault(forma);
            if (dado is null && legado is not null && legado.TryGetValue(forma, out var antigo))
                dado = new DigitalInformadoRequest(antigo, false, justificativaLegado);
            var esp = esperado[forma];
            var (situacao, valor, dif) = SituacaoDaForma(forma, esp.Esperado, dado?.Informado, dado?.SemMovimento ?? false);
            var justificativa = dado?.Justificativa?.Trim();
            if (situacao == SituacaoDigital.Divergente && !MotivoCompleto(justificativa))
                throw new GestaoException("CAMPO_INVALIDO", $"{char.ToUpper(NomeDaForma(forma)[0])}{NomeDaForma(forma)[1..]} não bateu: diga o que aconteceu antes de fechar.", 422);
            resultado[forma] = new ConferenciaDigitalForma(esp.Esperado, valor, dado?.SemMovimento ?? false, dif, situacao,
                situacao == SituacaoDigital.Divergente ? justificativa![..Math.Min(justificativa.Length, 300)] : justificativa is { Length: > 0 } ? justificativa[..Math.Min(justificativa.Length, 300)] : null,
                esp.Pedidos.Select(p => p.PedidoId).ToList());
        }
        return resultado;
    }

    /// <summary>O operador envia ao gerente quando a gaveta passa da tolerância ou qualquer forma digital divergiu.</summary>
    public static bool PrecisaDoGerente(decimal diferencaGaveta, decimal tolerancia, IEnumerable<ConferenciaDigitalForma> digital) =>
        Math.Abs(diferencaGaveta) > tolerancia || digital.Any(d => d.Situacao == SituacaoDigital.Divergente);

    /// <summary>Contado − esperado: negativo = faltou, positivo = sobrou.</summary>
    public static decimal Diferenca(decimal esperado, decimal contado) => R2(contado - esperado);

    /// <summary>Motivo vale com 3 ou mais caracteres e sem terminar em ":" (frase pronta tocada na tela, sem o complemento).</summary>
    public static bool MotivoCompleto(string? motivo) { var t = motivo?.Trim() ?? ""; return t.Length >= 3 && !t.EndsWith(':'); }

    /// <summary>Fechar exige justificativa quando a gaveta não bateu.</summary>
    public static void ExigirJustificativa(decimal diferenca, string? justificativa)
    {
        if (diferenca != 0 && !MotivoCompleto(justificativa))
            throw new GestaoException("CAMPO_INVALIDO", "A gaveta não bateu: diga o que aconteceu antes de fechar.", 422);
    }

    /// <summary>Quanto fica de troco (nunca mais do que há na gaveta) e quanto vai para o cofre.</summary>
    public static (decimal Fica, decimal Cofre) Repartir(decimal contado, decimal fica)
    {
        var trocoFica = R2(Math.Min(Math.Max(fica, 0), contado));
        return (trocoFica, R2(Math.Max(contado - trocoFica, 0)));
    }

    /// <summary>Sinal na gaveta: sangria, pagamento e devolução tiram; suprimento põe. Saída maior que a gaveta é recusada.</summary>
    public static int Sinal(string tipo) => tipo switch
    {
        MovimentoCaixa.Suprimento => 1,
        MovimentoCaixa.Sangria or MovimentoCaixa.Pagamento or MovimentoCaixa.Devolucao => -1,
        _ => throw Invalido("Movimento deve ser sang, sup, pag ou ret."),
    };

    public static void ValidarMovimento(string tipo, decimal valor, decimal gaveta)
    {
        if (valor <= 0 || decimal.Round(valor, 2) != valor) throw Invalido("Informe o valor (maior que zero, até 2 casas).");
        if (gaveta + Sinal(tipo) * valor < 0)
            throw new GestaoException("SEM_SALDO", $"Não há esse valor na gaveta. Hoje ela tem R$ {gaveta:N2}.", 422);
    }

    /// <summary>Maquininha "bate" quando o digitado é igual ao que as vendas somam (tolerância de 1 centavo).</summary>
    public static bool MaquininhaConfere(decimal digitado, decimal esperado) => Math.Abs(digitado - esperado) < 0.01m;

    public static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Data da sobra ou quebra da recontagem: o dia do fechamento, para a quebra daquele dia sair corrigida no Financeiro.
    /// Se o mês do fechamento já foi fechado (só aceita estorno ou ajuste), cai no dia de hoje.
    /// </summary>
    public static DateOnly DataDaRecontagem(DateOnly diaDoFechamento, DateOnly hoje, IEnumerable<DateOnly> mesesFechados) =>
        mesesFechados.Contains(new DateOnly(diaDoFechamento.Year, diaDoFechamento.Month, 1)) ? hoje : diaDoFechamento;

    /// <summary>O que ainda falta numa linha de venda: o valor líquido menos o que já entrou. Nunca negativo.</summary>
    public static decimal SaldoDaLinha(decimal liquido, decimal jaLiquidado) => Math.Max(0m, R2(liquido - jaLiquidado));

    private static GestaoException Invalido(string m) => new("CAMPO_INVALIDO", m, 422);
}

/// <summary>Regras puras do acerto do motoboy (6C5): de onde vem cada parte, o que se espera em dinheiro e quando o lote fecha.</summary>
public static class AcertoRegras
{
    /// <summary>
    /// Parte da venda pela conta do livro: dinheiro a receber na conta "com motoboys" se conta e devolve; Pix recebido na maquininha veio
    /// da integração; cartão a receber na maquininha precisa da conferência do caixa; recebível do iFood não passa pela gaveta.
    /// </summary>
    public static string Classificar(string? contaTipo, string? contaSubtipo, string status) => (contaTipo, contaSubtipo, status) switch
    {
        (TipoConta.Recebivel, APIBack.GestaoLogica.Vendas.VendaDoPedido.SubtipoMotoboys, StatusLancamento.AReceber) => ParteAcerto.Dinheiro,
        (TipoConta.Recebivel, "ifood", _) => ParteAcerto.Ifood,
        (TipoConta.Recebivel, "maquininha" or APIBack.GestaoLogica.Vendas.VendaDoPedido.SubtipoAConciliar, StatusLancamento.AReceber) => ParteAcerto.CartaoManual,
        (TipoConta.Recebivel, "maquininha" or APIBack.GestaoLogica.Vendas.VendaDoPedido.SubtipoAConciliar, _) => ParteAcerto.Integracao,
        _ => ParteAcerto.Outro,
    };

    /// <summary>Entregue − esperado (negativo = faltou). Não bateu exige motivo de pelo menos 3 letras.</summary>
    public static decimal Diferenca(decimal esperado, decimal entregue, string? motivo)
    {
        if (entregue < 0 || decimal.Round(entregue, 2) != entregue)
            throw new GestaoException("CAMPO_INVALIDO", "Valor entregue: zero ou mais, até 2 casas.", 422);
        var dif = CaixaRegras.R2(entregue - esperado);
        if (dif != 0 && !CaixaRegras.MotivoCompleto(motivo))
            throw new GestaoException("CAMPO_INVALIDO", "O valor não bateu: diga o motivo antes de confirmar.", 422);
        return dif;
    }

    /// <summary>conferido quando não sobra nada com o motoboy; parcial quando algum pedido ficou para outro lote.</summary>
    public static string Situacao(int pendentesDepois) => pendentesDepois == 0 ? "conferido" : "parcial";

    public static string Numero(int n) => $"L-{n:0000}";
}

/// <summary>Regras puras da venda de balcão pelo Caixa (6C5).</summary>
public static class BalcaoRegras
{
    /// <summary>
    /// Texto da forma gravado no pedido: é o que a venda do livro lê (VendaRegras.Forma). <paramref name="pixNaConta"/>: o Pix caiu direto
    /// na conta/QR da loja, não na maquininha — grava "Pix online" para o fechamento não o esperar na maquininha física (#43).
    /// </summary>
    public static string TipoPagamento(string? forma, bool pixNaConta = false) => forma?.Trim() switch
    {
        FormaCaixa.Dinheiro => "Dinheiro",
        FormaCaixa.Pix => pixNaConta ? "Pix online" : "Pix",
        FormaCaixa.Debito => "Débito",
        FormaCaixa.Credito => "Crédito",
        _ => throw new GestaoException("CAMPO_INVALIDO", "Forma: din, pix, deb ou cre.", 422),
    };

    public static string Chave(string? chave)
    {
        var limpa = chave?.Trim();
        if (string.IsNullOrEmpty(limpa) || limpa.Length > 100) throw new GestaoException("CAMPO_INVALIDO", "Envie a chave de idempotência.", 422);
        return limpa;
    }

    /// <summary>Dinheiro: informe quanto recebeu (o troco sai da diferença). Outras formas não levam valor recebido.</summary>
    public static decimal? ValorRecebido(string forma, decimal? valor)
    {
        if (forma.Trim() != FormaCaixa.Dinheiro) return null;
        if (valor is not { } v || v <= 0 || decimal.Round(v, 2) != v)
            throw new GestaoException("CAMPO_INVALIDO", "Informe quanto recebeu em dinheiro (até 2 casas).", 422);
        return v;
    }

    /// <summary>
    /// Venda paga em mais de uma forma: confere as partes ANTES de criar o pedido, para uma divisão inválida nunca deixar pedido pela metade.
    /// Nulo = venda de uma forma só. Devolve a soma (o total que a tela mostrou) e o troco da parte em dinheiro.
    /// </summary>
    public static (decimal Soma, decimal Troco)? Partes(IReadOnlyList<ParteDoRecebimento>? partes, bool concluir)
    {
        if (partes is not { Count: > 0 }) return null;
        static GestaoException Invalido(string m) => new("CAMPO_INVALIDO", m, 422);
        if (!concluir) throw Invalido("Dividir o pagamento vale só para a venda entregue na hora.");
        if (partes.Count is < 2 or > 4 || partes.Select(p => p.Forma?.Trim()).Distinct().Count() != partes.Count)
            throw Invalido("Uma parte por forma de pagamento (de 2 a 4).");
        var troco = 0m;
        foreach (var p in partes)
        {
            TipoPagamento(p.Forma);
            if (p.Valor <= 0 || decimal.Round(p.Valor, 2) != p.Valor) throw Invalido("Cada parte: valor maior que zero, até 2 casas.");
            if (p.Forma!.Trim() != FormaCaixa.Dinheiro || p.ValorRecebido is not { } recebido) continue;
            if (recebido < p.Valor) throw Invalido($"Dinheiro: recebeu menos que a parte de R$ {p.Valor:N2}.");
            troco = CaixaRegras.R2(recebido - p.Valor);
        }
        return (CaixaRegras.R2(partes.Sum(p => p.Valor)), troco);
    }
}
