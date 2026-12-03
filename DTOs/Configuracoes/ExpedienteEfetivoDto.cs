namespace APIBack.DTOs.Configuracoes;

/// <summary>
/// O expediente efetivo da loja agora: a leitura unica que Caixa, Delivery, Pedidos, Modo Comando e prontidao usam para saber
/// em que dia operacional estamos. Datas e horas em hora local da loja (<c>Timezone</c>); <c>Dia</c> no formato AAAA-MM-DD, instantes
/// AAAA-MM-DDTHH:mm.
/// </summary>
public sealed class ExpedienteEfetivoDto
{
    public string Timezone { get; set; } = "America/Sao_Paulo";
    /// <summary>Dia operacional agora: a data do expediente em andamento ou, fora dele, a data pela virada.</summary>
    public string DiaOperacional { get; set; } = "";
    /// <summary>Virada configurada ("HH:mm"): 00:00, 03:00, 05:00 (padrao) ou 06:00. So separa dias; nunca fecha nada.</summary>
    public string Virada { get; set; } = "05:00";
    /// <summary>Verdadeiro quando a virada gravada e antiga e nao esta entre as quatro opcoes (continua valendo).</summary>
    public bool ViradaPersonalizada { get; set; }
    /// <summary>Ha expediente em andamento (inclui a madrugada de um turno que virou a meia-noite).</summary>
    public bool EmAndamento { get; set; }
    /// <summary>Data (AAAA-MM-DD) do expediente em andamento, a mesma do dia operacional dele.</summary>
    public string? Dia { get; set; }
    public string? InicioLocal { get; set; }
    /// <summary>Fim previsto pelo horario (ou pela excecao/fechamento do dia). Pode cair no dia seguinte.</summary>
    public string? FimPrevistoLocal { get; set; }
    /// <summary>Fim efetivo: o previsto ou, havendo prorrogacao autorizada do Caixa, o instante prorrogado.</summary>
    public string? FimEfetivoLocal { get; set; }
    /// <summary>Prorrogacao autorizada ainda valendo (do Caixa aberto): ate quando. Nulo sem prorrogacao.</summary>
    public string? ProrrogadoAteLocal { get; set; }
    public string? ProximoInicioLocal { get; set; }
    /// <summary>Quando o dia operacional vira a seguir (hora local), se a virada ainda vai mudar o dia hoje ou amanha.</summary>
    public string? ProximaViradaLocal { get; set; }
    /// <summary>"semanal", "especial" ou "sem_horario".</summary>
    public string Origem { get; set; } = "sem_horario";
}
