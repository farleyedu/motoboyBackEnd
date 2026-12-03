using APIBack.Service;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Caixa atrasado = Caixa ainda aberto de um expediente (dia operacional) que já passou. Regras puras, sem banco: o serviço só lê
/// o horário, a virada e a prorrogação e pergunta aqui. Horas em hora local da loja.
/// </summary>
public static class CaixaAtrasoRegras
{
    /// <summary>409: o Caixa é de um expediente anterior; não recebe venda nem movimento novo até ser fechado (regularizado).</summary>
    public const string CaixaAtrasado = "CAIXA_ATRASADO";
    /// <summary>409: prorrogação de Caixa que já atrasou, fechou ou espera o gerente (não serve para contornar o fechamento).</summary>
    public const string ProrrogacaoNaoPermitida = "PRORROGACAO_NAO_PERMITIDA";
    /// <summary>422: prazo ou justificativa da prorrogação inválidos.</summary>
    public const string ProrrogacaoInvalida = "PRORROGACAO_INVALIDA";
    public const string CaixaNaoAtrasado = "CAIXA_NAO_ATRASADO";

    /// <summary>Quanto o expediente pode passar do fim previsto com prorrogação (prazo definido, sem renovação infinita).</summary>
    public static readonly TimeSpan PrazoMaximoAposOFim = TimeSpan.FromHours(6);
    public const int JustificativaMinima = 5;

    /// <summary>As quatro formas de "abrir de novo" ficam separadas no modelo: nenhuma se confunde com a outra.</summary>
    public const string NovoExpediente = "novo_expediente", NovoTurno = "novo_turno", Reabertura = "reabertura", Prorrogacao = "prorrogacao";

    /// <summary>
    /// O instante em que o Caixa do <paramref name="dia"/> deixa de ser o do expediente em curso. É o mais tarde entre a virada do dia
    /// seguinte e o fim efetivo do turno daquele dia (que pode virar a madrugada e inclui a prorrogação); se o próximo expediente
    /// começar antes disso, vale o começo dele depois do fim efetivo. Antes disso o Caixa aberto é o do dia, mesmo depois da meia-noite.
    /// </summary>
    public static DateTime AtrasadoDesdeLocal(HorarioSemana? semana, DateOnly dia, TimeSpan virada, DateTime? prorrogadoAteLocal)
    {
        var viradaSeguinte = dia.AddDays(1).ToDateTime(TimeOnly.MinValue) + virada;
        var piso = dia.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var limite = viradaSeguinte;
        var turno = semana is null ? null : ExpedienteRegras.TurnoDaData(semana, dia);
        if (turno is not null)
        {
            var fim = ExpedienteRegras.FimEfetivo(turno, prorrogadoAteLocal);
            limite = fim > limite ? fim : limite;
            piso = fim;
        }
        else if (prorrogadoAteLocal is { } ate && ate > limite)
            limite = ate;

        if (semana is not null)
            for (var i = 1; i <= 7; i++)
                if (ExpedienteRegras.TurnoDaData(semana, dia.AddDays(i)) is { } proximo)
                {
                    if (proximo.InicioLocal < limite) limite = proximo.InicioLocal > piso ? proximo.InicioLocal : piso;
                    break;
                }
        return limite;
    }

    /// <summary>Fim previsto do expediente do dia (sem prorrogação): o do turno cadastrado ou a virada do dia seguinte.</summary>
    public static DateTime FimPrevistoLocal(HorarioSemana? semana, DateOnly dia, TimeSpan virada) =>
        (semana is null ? null : ExpedienteRegras.TurnoDaData(semana, dia))?.FimLocal
        ?? dia.AddDays(1).ToDateTime(TimeOnly.MinValue) + virada;

    public static bool Atrasado(DateTime agoraLocal, DateTime atrasadoDesdeLocal) => agoraLocal >= atrasadoDesdeLocal;

    /// <summary>
    /// Valida o pedido de prorrogação. Nulo = pode. Exige autorização (quem chama já é gerente), justificativa e prazo definido: depois do
    /// que já vale, depois de agora e no máximo <see cref="PrazoMaximoAposOFim"/> após o fim previsto. Caixa que já atrasou não prorroga.
    /// </summary>
    public static (string Codigo, string Mensagem, int Status)? ValidarProrrogacao(DateTime agoraLocal, DateTime atrasadoDesdeLocal,
        DateTime fimPrevistoLocal, DateTime? prorrogadoAteLocal, DateTime ateLocal, string? motivo)
    {
        if (Atrasado(agoraLocal, atrasadoDesdeLocal))
            return (ProrrogacaoNaoPermitida, "Este caixa já passou do expediente: não dá para prorrogar. Confira e feche o caixa.", 409);
        if (motivo is null || motivo.Trim().Length < JustificativaMinima)
            return (ProrrogacaoInvalida, $"Diga por que o expediente vai passar do horário (mínimo de {JustificativaMinima} letras).", 422);
        if (ateLocal <= agoraLocal)
            return (ProrrogacaoInvalida, "O novo prazo precisa ser depois de agora.", 422);
        if (ateLocal <= fimPrevistoLocal || (prorrogadoAteLocal is { } atual && ateLocal <= atual))
            return (ProrrogacaoInvalida, "O novo prazo precisa ser depois do fim do expediente que já vale.", 422);
        if (ateLocal > fimPrevistoLocal + PrazoMaximoAposOFim)
            return (ProrrogacaoInvalida, $"A prorrogação vai até {PrazoMaximoAposOFim.TotalHours:0} horas depois do fim previsto ({fimPrevistoLocal:HH:mm}).", 422);
        return null;
    }
}
