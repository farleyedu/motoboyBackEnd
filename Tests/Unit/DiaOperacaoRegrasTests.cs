using System;
using System.Collections.Generic;
using APIBack.Acompanhamento.Dias;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>Estado de cada dia da loja (ficha da loja, fase 1).</summary>
    public sealed class DiaOperacaoRegrasTests
    {
        private static readonly DateOnly Dia = new(2026, 11, 20); // sexta
        private static readonly HorarioDia Turno18a23 = new(false, new TimeSpan(18, 0, 0), new TimeSpan(23, 0, 0));
        private static readonly HorarioDia Turno18a02 = new(false, new TimeSpan(18, 0, 0), new TimeSpan(2, 0, 0));
        private static readonly IReadOnlyList<FalhaZippyLocal> SemFalha = Array.Empty<FalhaZippyLocal>();
        private static readonly DateTime Depois = new(2026, 11, 25, 12, 0, 0);

        private static DateTime Hora(int h, int m = 0, int dias = 0) => Dia.ToDateTime(new TimeOnly(h, m)).AddDays(dias);

        private static AberturaDoDia Abriu(DateTime em, TimeSpan? previsto = null) => new(em, previsto, "Ana", OrigensAbertura.AbrirLoja);

        private static string Estado(HorarioDia? horario, AberturaDoDia? abertura, int pedidos = 0, bool estimado = false,
            IReadOnlyList<FalhaZippyLocal>? falhas = null, DateTime? agora = null) =>
            DiaOperacaoRegras.Avaliar(new EntradaDia(Dia, horario, abertura, pedidos, 0m, estimado), falhas ?? SemFalha, agora ?? Depois).Estado;

        [Fact]
        public void Folga_quando_o_dia_nao_tem_expediente()
        {
            Assert.Equal(EstadosDia.Folga, Estado(null, null));
            Assert.Equal(EstadosDia.Folga, Estado(new HorarioDia(true, null, null), null));
        }

        [Fact]
        public void Dia_com_pedido_e_dia_operado_mesmo_sem_horario_ou_sem_abertura()
        {
            // P35: no 1º dia do teste, com pedidos feitos, o calendario dizia "nenhum dia com horario".
            Assert.Equal(EstadosDia.Operou, Estado(null, null, pedidos: 1));
            Assert.Equal(EstadosDia.Operou, Estado(new HorarioDia(true, null, null), null, pedidos: 3));
            Assert.Equal(EstadosDia.Operou, Estado(Turno18a23, null, pedidos: 2));
            Assert.Equal(EstadosDia.NaoAbriu, Estado(Turno18a23, null, pedidos: 0));
        }

        [Fact]
        public void Nao_abriu_quando_tinha_expediente_e_nao_ha_abertura()
        {
            Assert.Equal(EstadosDia.NaoAbriu, Estado(Turno18a23, null));
        }

        [Fact]
        public void Atrasou_so_depois_da_tolerancia()
        {
            Assert.Equal(EstadosDia.Operou, Estado(Turno18a23, Abriu(Hora(18, 30))));
            var d = DiaOperacaoRegras.Avaliar(new EntradaDia(Dia, Turno18a23, Abriu(Hora(18, 31)), 4, 120m, false), SemFalha, Depois);
            Assert.Equal(EstadosDia.Atrasou, d.Estado);
            Assert.Equal(31, d.MinutosAtraso);
            Assert.Equal("Ana", d.QuemAbriu);
            // Tolerancia e parametro.
            Assert.Equal(EstadosDia.Operou, DiaOperacaoRegras.Avaliar(new EntradaDia(Dia, Turno18a23, Abriu(Hora(18, 31)), 0, 0m, false), SemFalha, Depois, 45).Estado);
        }

        [Fact]
        public void Operou_no_prazo_e_abrir_antes_nao_da_atraso_negativo()
        {
            var d = DiaOperacaoRegras.Avaliar(new EntradaDia(Dia, Turno18a23, Abriu(Hora(17, 40)), 0, 0m, false), SemFalha, Depois);
            Assert.Equal(EstadosDia.Operou, d.Estado);
            Assert.Equal(0, d.MinutosAtraso);
        }

        [Fact]
        public void Atraso_usa_o_inicio_previsto_de_antes_do_clique()
        {
            // Abrir-hoje reescreve o dia com abre = hora do clique; o previsto gravado na abertura e o que vale.
            var reescrito = new HorarioDia(false, new TimeSpan(19, 10, 0), new TimeSpan(23, 0, 0));
            Assert.Equal(EstadosDia.Atrasou, Estado(reescrito, Abriu(Hora(19, 10), new TimeSpan(18, 0, 0))));
        }

        [Fact]
        public void Falha_zippy_prevalece_e_nao_conta_contra_a_loja()
        {
            var falha = new[] { new FalhaZippyLocal(Hora(17), Hora(20)) };
            Assert.Equal(EstadosDia.FalhaZippy, Estado(Turno18a23, null, falhas: falha));
            Assert.Equal(EstadosDia.FalhaZippy, Estado(Turno18a23, Abriu(Hora(21)), falhas: falha));
            // Falha aberta (sem fim) cobre o turno; falha fora do turno nao.
            Assert.Equal(EstadosDia.FalhaZippy, Estado(Turno18a23, null, falhas: new[] { new FalhaZippyLocal(Hora(10, dias: -2), null) }));
            Assert.Equal(EstadosDia.NaoAbriu, Estado(Turno18a23, null, falhas: new[] { new FalhaZippyLocal(Hora(8), Hora(12)) }));
            var resumo = DiaOperacaoRegras.Resumir(new[]
            {
                DiaOperacaoRegras.Avaliar(new EntradaDia(Dia, Turno18a23, null, 0, 0m, false), falha, Depois)
            });
            Assert.Equal(0, resumo.DiasComExpediente);
            Assert.Equal(0, resumo.DiasSemAbrir);
            Assert.Equal(1, resumo.DiasFalhaZippy);
        }

        [Fact]
        public void Estimado_usa_teve_pedido_e_nunca_atrasou()
        {
            var operou = DiaOperacaoRegras.Avaliar(new EntradaDia(Dia, Turno18a23, null, 5, 200m, true), SemFalha, Depois);
            Assert.Equal(EstadosDia.Operou, operou.Estado);
            Assert.True(operou.Estimado);
            Assert.Null(operou.MinutosAtraso);
            Assert.Equal(EstadosDia.NaoAbriu, Estado(Turno18a23, null, pedidos: 0, estimado: true));
        }

        [Fact]
        public void Hoje_antes_do_prazo_fica_aguardando()
        {
            Assert.Equal(EstadosDia.Aguardando, Estado(Turno18a23, null, agora: Hora(18, 10)));
            Assert.Equal(EstadosDia.NaoAbriu, Estado(Turno18a23, null, agora: Hora(18, 31)));
        }

        [Fact]
        public void Turno_que_vira_a_meia_noite_pertence_ao_dia_em_que_comecou()
        {
            var semana = new HorarioSemana
            {
                TemSemanal = true,
                Semanal = new Dictionary<DayOfWeek, HorarioDia> { [DayOfWeek.Friday] = Turno18a02, [DayOfWeek.Saturday] = Turno18a02 }
            };
            // 00:30 de sabado ainda e o turno de sexta.
            Assert.Equal(Dia, DiaOperacaoRegras.DiaOperacional(semana, Hora(0, 30, dias: 1)));
            // 18:05 de sabado ja e o turno de sabado.
            Assert.Equal(Dia.AddDays(1), DiaOperacaoRegras.DiaOperacional(semana, Hora(18, 5, dias: 1)));
            // 03:00 de sabado (depois do fechamento) e sabado.
            Assert.Equal(Dia.AddDays(1), DiaOperacaoRegras.DiaOperacional(semana, Hora(3, dias: 1)));
        }

        [Fact]
        public void Dois_turnos_no_mesmo_dia_contam_separados()
        {
            // Sabado de calendario tem a madrugada de sexta (ate 2h) e o proprio turno (18h). Abrir a 00:30 conta para sexta;
            // a falha nossa da madrugada de sabado cobre o turno de sexta, nao o de sabado.
            var sexta = DiaOperacaoRegras.Avaliar(new EntradaDia(Dia, Turno18a02, Abriu(Hora(0, 30, dias: 1)), 0, 0m, false), SemFalha, Depois);
            Assert.Equal(EstadosDia.Atrasou, sexta.Estado);
            Assert.Equal(390, sexta.MinutosAtraso);

            var falhaMadrugada = new[] { new FalhaZippyLocal(Hora(1, dias: 1), Hora(1, 30, dias: 1)) };
            Assert.Equal(EstadosDia.FalhaZippy, Estado(Turno18a02, null, falhas: falhaMadrugada));
            var sabado = DiaOperacaoRegras.Avaliar(new EntradaDia(Dia.AddDays(1), Turno18a02, null, 0, 0m, false), falhaMadrugada, Depois);
            Assert.Equal(EstadosDia.NaoAbriu, sabado.Estado);
        }

        [Fact]
        public void Fuso_da_loja_define_o_dia()
        {
            // 01:30 UTC de sabado = 22:30 de sexta em Sao Paulo e 21:30 de sexta em Manaus.
            var utc = new DateTime(2026, 11, 21, 1, 30, 0, DateTimeKind.Utc);
            var sp = HorarioRegras.ParaHorarioLocal(utc, "America/Sao_Paulo");
            var manaus = HorarioRegras.ParaHorarioLocal(utc, "America/Manaus");
            Assert.Equal(Dia, DiaOperacaoRegras.DiaOperacional(null, sp));
            Assert.Equal(new TimeSpan(21, 30, 0), manaus.TimeOfDay);
            // Abrir 21:30 em Manaus num turno das 18h e atraso; o mesmo instante em UTC seria outro dia.
            Assert.Equal(EstadosDia.Atrasou, Estado(Turno18a23, Abriu(manaus)));
        }

        [Fact]
        public void Resumo_conta_sequencia_atual_pulando_folgas()
        {
            DiaOperacaoDto D(int dia, string estado) => new(Dia.AddDays(dia), estado, 0, 0m, null, null, null, null, false);
            var dias = new[]
            {
                D(0, EstadosDia.Operou), D(1, EstadosDia.NaoAbriu), D(2, EstadosDia.Operou), D(3, EstadosDia.Folga),
                D(4, EstadosDia.Atrasou), D(5, EstadosDia.FalhaZippy), D(6, EstadosDia.Operou), D(7, EstadosDia.Aguardando)
            };
            var r = DiaOperacaoRegras.Resumir(dias);
            Assert.Equal(5, r.DiasComExpediente);
            Assert.Equal(4, r.DiasOperados);
            Assert.Equal(1, r.DiasSemAbrir);
            Assert.Equal(1, r.DiasAtrasados);
            Assert.Equal(3, r.SequenciaAtual);
        }
    }
}
