using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using APIBack.Acompanhamento.Dias;

namespace APIBack.Service
{
    /// <summary>
    /// Virada operacional: a UNICA regra configuravel por estabelecimento. So separa dias operacionais; nunca fecha loja, Caixa nem pedido.
    /// Opcoes: 00:00, 03:00, 05:00 (padrao das configuracoes novas) e 06:00. Uma configuracao antiga fora dessas opcoes continua valendo
    /// ate alguem escolher uma opcao nova (nada e reescrito sozinho).
    /// </summary>
    public static class ViradaOperacional
    {
        public static readonly TimeSpan Padrao = TimeSpan.FromHours(5);
        public static readonly IReadOnlyList<TimeSpan> Opcoes = new[]
        {
            TimeSpan.Zero, TimeSpan.FromHours(3), TimeSpan.FromHours(5), TimeSpan.FromHours(6)
        };

        public static string Texto(TimeSpan virada) => virada.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

        public static IReadOnlyList<string> OpcoesTexto => Opcoes.Select(Texto).ToList();

        public static bool EhOpcao(TimeSpan virada) => Opcoes.Contains(virada);

        /// <summary>"HH:mm" valido (00:00 a 23:59, sem segundos); texto invalido = nulo.</summary>
        public static TimeSpan? Ler(string? texto) =>
            TimeSpan.TryParseExact(texto?.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var valor) ? valor : null;

        public const string MensagemOpcoes = "Virada do dia: escolha 00:00, 03:00, 05:00 ou 06:00.";

        /// <summary>
        /// Valor a gravar quando a pessoa escolhe uma virada. So as quatro opcoes entram; reenviar o valor que ja esta gravado (mesmo antigo)
        /// e aceito, para salvar outras configuracoes sem mexer na virada. Falso = valor invalido.
        /// </summary>
        public static bool TryEscolher(string? escolhida, TimeSpan atual, out TimeSpan valor)
        {
            valor = atual;
            if (Ler(escolhida) is not { } v || !(EhOpcao(v) || v == atual)) return false;
            valor = v;
            return true;
        }

        /// <summary>Dia operacional so pela virada: ate a virada ainda e o dia anterior.</summary>
        public static DateOnly DiaPelaVirada(DateTime local, TimeSpan virada) => DateOnly.FromDateTime(local - virada);
    }

    /// <summary>Um expediente (turno de funcionamento) com inicio e fim em hora local da loja. O fim pode cair no dia seguinte.</summary>
    public sealed record TurnoDeExpediente(DateOnly Data, DateTime InicioLocal, DateTime FimLocal)
    {
        public bool Contem(DateTime local) => local >= InicioLocal && local < FimLocal;
    }

    /// <summary>
    /// O expediente efetivo da loja num instante: o que vale agora (horario semanal, excecoes, abertura antecipada ou fechamento
    /// feito pelo painel e prorrogacao). <see cref="DiaOperacional"/> e a data a que o dinheiro e o pedido pertencem.
    /// </summary>
    /// <param name="Atual">Expediente em andamento, se houver (inclui a madrugada de um turno que virou a meia-noite).</param>
    /// <param name="Proximo">Proximo inicio de expediente depois de agora, se houver.</param>
    public sealed record ExpedienteCalculado(TurnoDeExpediente? Atual, TurnoDeExpediente? Proximo, DateOnly DiaOperacional, TimeSpan Virada);

    public static class ExpedienteRegras
    {
        /// <summary>O turno de uma data (cadastrado para a data, ja considerando excecoes); nulo = sem expediente.</summary>
        public static TurnoDeExpediente? TurnoDaData(HorarioSemana? semana, DateOnly data)
        {
            if (DiaOperacaoRegras.Turno(HorarioRegras.DiaEfetivo(semana, data), data) is not { } t) return null;
            return new TurnoDeExpediente(data, t.Inicio, t.Fim);
        }

        /// <summary>
        /// O expediente em andamento: o turno de hoje ou o de ontem que ainda nao acabou (virou a meia-noite). Se os dois valem
        /// (um turno longo que invade o seguinte), vale o que comecou por ultimo.
        /// </summary>
        public static TurnoDeExpediente? Atual(HorarioSemana? semana, DateTime local)
        {
            var data = DateOnly.FromDateTime(local);
            return new[] { TurnoDaData(semana, data), TurnoDaData(semana, data.AddDays(-1)) }
                .OfType<TurnoDeExpediente>().Where(t => t.Contem(local)).OrderByDescending(t => t.InicioLocal).FirstOrDefault();
        }

        public static TurnoDeExpediente? Proximo(HorarioSemana? semana, DateTime local, int diasAdiante = 7)
        {
            var data = DateOnly.FromDateTime(local);
            for (var i = 0; i <= diasAdiante; i++)
                if (TurnoDaData(semana, data.AddDays(i)) is { } t && t.InicioLocal > local) return t;
            return null;
        }

        /// <summary>
        /// Dia operacional de um instante. Em expediente em andamento vale a data do expediente (o turno que atravessa a meia-noite, ou a
        /// virada, continua sendo o mesmo dia); fora dele, a virada. Nunca decide pela data de calendario sozinha.
        /// </summary>
        public static DateOnly DiaOperacional(HorarioSemana? semana, DateTime local, TimeSpan virada) =>
            Atual(semana, local)?.Data ?? ViradaOperacional.DiaPelaVirada(local, virada);

        public static ExpedienteCalculado Calcular(HorarioSemana? semana, DateTime local, TimeSpan virada) =>
            new(Atual(semana, local), Proximo(semana, local), DiaOperacional(semana, local, virada), virada);

        /// <summary>
        /// Fim efetivo do expediente: o previsto, ou a prorrogacao autorizada quando for depois dele.
        /// </summary>
        public static DateTime FimEfetivo(TurnoDeExpediente turno, DateTime? prorrogadoAteLocal) =>
            prorrogadoAteLocal is { } ate && ate > turno.FimLocal ? ate : turno.FimLocal;

        /// <summary>
        /// Instante (UTC) do ultimo fechamento de expediente que ja passou das <paramref name="horasApos"/> horas de tolerancia, ou nulo.
        /// Considera o fim real de cada turno: o que comeca de tarde e termina de madrugada fecha NO DIA SEGUINTE, nao na data em que abriu.
        /// </summary>
        public static DateTimeOffset? UltimoFechamentoElegivel(Func<DateOnly, HorarioDia?> horarioDoDia, DateTimeOffset agoraUtc, TimeZoneInfo tz,
            int horasApos, int diasParaTras = 3)
        {
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agoraUtc, tz).DateTime);
            DateTimeOffset? melhor = null;
            for (var recuo = 0; recuo <= diasParaTras; recuo++)
            {
                var dia = hoje.AddDays(-recuo);
                if (DiaOperacaoRegras.Turno(horarioDoDia(dia), dia) is not { } turno) continue;
                // Hora que nao existe (salto do horario de verao): ignora o turno em vez de chutar.
                if (tz.IsInvalidTime(turno.Fim)) continue;
                var fechamento = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(turno.Fim, DateTimeKind.Unspecified), tz), TimeSpan.Zero);
                if (fechamento.AddHours(horasApos) > agoraUtc) continue;
                if (melhor is null || fechamento > melhor) melhor = fechamento;
            }
            return melhor;
        }
    }
}
