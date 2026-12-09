using System;
using System.Collections.Generic;
using System.Linq;
using APIBack.Service;

namespace APIBack.Acompanhamento.Dias
{
    public static class EstadosDia
    {
        /// <summary>O dia nao tem expediente.</summary>
        public const string Folga = "folga";
        /// <summary>Tinha expediente e ninguem abriu.</summary>
        public const string NaoAbriu = "nao_abriu";
        /// <summary>Abriu mais de <see cref="DiaOperacaoRegras.ToleranciaPadraoMinutos"/> min depois do inicio do horario.</summary>
        public const string Atrasou = "atrasou";
        public const string Operou = "operou";
        /// <summary>Falha nossa cobriu o horario. Prevalece e nunca conta contra a loja.</summary>
        public const string FalhaZippy = "falha_zippy";
        /// <summary>Hoje, ainda dentro da tolerancia, sem abertura: cedo demais para dizer que nao abriu. Nao entra no resumo.</summary>
        public const string Aguardando = "aguardando";
    }

    public static class OrigensAbertura
    {
        public const string AbrirLoja = "abrir_loja";
        public const string Pedido = "pedido";
    }

    /// <summary>Primeira abertura do dia, em hora local da loja. <see cref="InicioPrevisto"/> e o horario antes de abrir (abrir-hoje reescreve o dia).</summary>
    public sealed record AberturaDoDia(DateTime AbertaEmLocal, TimeSpan? InicioPrevisto, string? QuemAbriu, string Origem);

    /// <summary>Falha da Zippy em hora local da loja. Fim nulo = ainda aberta.</summary>
    public sealed record FalhaZippyLocal(DateTime InicioLocal, DateTime? FimLocal);

    public sealed record EntradaDia(DateOnly Data, HorarioDia? Horario, AberturaDoDia? Abertura, int Pedidos, decimal Vendas, bool Estimado);

    public sealed record DiaOperacaoDto(DateOnly Data, string Estado, int Pedidos, decimal Vendas, DateTime? PrimeiraAbertura, string? QuemAbriu,
        string? Origem, int? MinutosAtraso, bool Estimado);

    public sealed record ResumoDiasDto(int DiasComExpediente, int DiasOperados, int DiasSemAbrir, int DiasAtrasados, int DiasFalhaZippy, int SequenciaAtual);

    /// <summary>
    /// A regra unica do estado de cada dia (endpoint de dias e fim do teste). Tudo em hora local da loja; quem chama converte do UTC.
    /// Dias anteriores ao registro de aberturas sao estimados por "teve pedido" (nunca "atrasou").
    /// </summary>
    public static class DiaOperacaoRegras
    {
        public const int ToleranciaPadraoMinutos = 30;
        public const int MaximoDias = 90;

        /// <summary>
        /// Dia de operacao a que pertence um instante local: a madrugada de um turno que vira a meia-noite e do dia anterior.
        /// Assim, quem abre a 00:30 um turno das 18h as 2h abre o turno de ontem, nao o de hoje.
        /// </summary>
        public static DateOnly DiaOperacional(HorarioSemana? semana, DateTime local)
        {
            var data = DateOnly.FromDateTime(local);
            var ontem = HorarioRegras.DiaEfetivo(semana, data.AddDays(-1));
            var hoje = HorarioRegras.DiaEfetivo(semana, data);
            var antesDeAbrirHoje = hoje is not { Aberto: true } || local.TimeOfDay < hoje.Abre;
            return ontem is { Aberto: true } && ontem.Fecha < ontem.Abre && local.TimeOfDay < ontem.Fecha && antesDeAbrirHoje ? data.AddDays(-1) : data;
        }

        /// <summary>Inicio e fim do turno do dia (o fim pode cair no dia seguinte). Nulo = sem expediente.</summary>
        public static (DateTime Inicio, DateTime Fim)? Turno(HorarioDia? dia, DateOnly data)
        {
            if (dia is not { Aberto: true }) return null;
            var inicio = data.ToDateTime(TimeOnly.MinValue) + dia.Abre!.Value;
            var fim = data.ToDateTime(TimeOnly.MinValue) + dia.Fecha!.Value;
            if (fim <= inicio) fim = fim.AddDays(1);
            return (inicio, fim);
        }

        public static DiaOperacaoDto Avaliar(EntradaDia e, IReadOnlyList<FalhaZippyLocal> falhas, DateTime agoraLocal, int toleranciaMinutos = ToleranciaPadraoMinutos)
        {
            var a = e.Abertura;
            DiaOperacaoDto Dia(string estado, int? atraso = null) =>
                new(e.Data, estado, e.Pedidos, e.Vendas, a?.AbertaEmLocal, a?.QuemAbriu, a?.Origem, atraso, e.Estimado);

            var turno = Turno(e.Horario, e.Data);
            // Dia com pedido é dia operado, mesmo fora do horário cadastrado ou sem abertura registrada (P35: no 1º dia do teste,
            // com pedidos feitos, o calendário dizia "0/0, nenhum dia com horário").
            if (turno is not { } t) return e.Pedidos > 0 ? Dia(EstadosDia.Operou) : Dia(EstadosDia.Folga);
            if (falhas.Any(f => f.InicioLocal < t.Fim && (f.FimLocal ?? DateTime.MaxValue) > t.Inicio)) return Dia(EstadosDia.FalhaZippy);

            var prazo = t.Inicio.AddMinutes(toleranciaMinutos);
            if (e.Estimado)
                return e.Pedidos > 0 ? Dia(EstadosDia.Operou) : agoraLocal < prazo ? Dia(EstadosDia.Aguardando) : Dia(EstadosDia.NaoAbriu);
            if (a == null) return e.Pedidos > 0 ? Dia(EstadosDia.Operou) : agoraLocal < prazo ? Dia(EstadosDia.Aguardando) : Dia(EstadosDia.NaoAbriu);

            var previsto = a.InicioPrevisto is { } p ? e.Data.ToDateTime(TimeOnly.MinValue) + p : t.Inicio;
            var atraso = Math.Max(0, (int)Math.Floor((a.AbertaEmLocal - previsto).TotalMinutes));
            return Dia(atraso > toleranciaMinutos ? EstadosDia.Atrasou : EstadosDia.Operou, atraso);
        }

        /// <summary>Falha nossa e "aguardando" ficam fora da conta. Sequencia: dias operados seguidos ate o mais recente, pulando folgas.</summary>
        public static ResumoDiasDto Resumir(IReadOnlyList<DiaOperacaoDto> dias)
        {
            static bool Operado(string s) => s is EstadosDia.Operou or EstadosDia.Atrasou;
            var sequencia = 0;
            foreach (var d in dias.OrderByDescending(d => d.Data))
            {
                if (d.Estado is EstadosDia.Folga or EstadosDia.FalhaZippy or EstadosDia.Aguardando) continue;
                if (!Operado(d.Estado)) break;
                sequencia++;
            }
            return new ResumoDiasDto(
                dias.Count(d => d.Estado is EstadosDia.Operou or EstadosDia.Atrasou or EstadosDia.NaoAbriu),
                dias.Count(d => Operado(d.Estado)),
                dias.Count(d => d.Estado == EstadosDia.NaoAbriu),
                dias.Count(d => d.Estado == EstadosDia.Atrasou),
                dias.Count(d => d.Estado == EstadosDia.FalhaZippy),
                sequencia);
        }
    }
}
