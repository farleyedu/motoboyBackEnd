using System;
using System.Collections.Generic;
using System.Linq;
using APIBack.Acompanhamento.Dias;
using APIBack.Acompanhamento.Resumo;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>Resumo da loja operando (ficha da loja, fase 4): alerta so com evidencia.</summary>
    public sealed class ResumoLojaRegrasTests
    {
        private static readonly DateOnly Hoje = new(2026, 11, 27);

        private static List<DiaOperacaoDto> Dias(Func<int, (string Estado, int Pedidos)> de, bool estimado = false) =>
            Enumerable.Range(0, 28).Select(i => 27 - i).Select(atras =>
            {
                var (estado, pedidos) = de(atras);
                return new DiaOperacaoDto(Hoje.AddDays(-atras), estado, pedidos, pedidos * 50m, null, null, null, null, estimado);
            }).ToList();

        [Fact]
        public void Semana_normal_nao_tem_alerta() =>
            Assert.Null(ResumoLojaRegras.Alerta(Dias(_ => (EstadosDia.Operou, 4)), Hoje));

        [Fact]
        public void Queda_sem_causa_registrada_diz_sem_motivo_claro()
        {
            var a = ResumoLojaRegras.Alerta(Dias(atras => (EstadosDia.Operou, atras <= 7 ? 1 : 6)), Hoje);
            Assert.NotNull(a);
            Assert.Equal("sem_motivo_claro", a!.Motivo);
            Assert.StartsWith("Pedidos caíram", a.Titulo);
        }

        [Fact]
        public void Falha_nossa_vem_antes_de_culpar_a_loja()
        {
            var a = ResumoLojaRegras.Alerta(Dias(atras => atras == 1 ? (EstadosDia.FalhaZippy, 0) : atras == 2 ? (EstadosDia.NaoAbriu, 0) : (EstadosDia.Operou, 4)), Hoje);
            Assert.Equal(EstadosDia.FalhaZippy, a!.Motivo);
        }

        [Fact]
        public void Um_atraso_so_nao_alerta_dois_alertam()
        {
            Assert.Null(ResumoLojaRegras.Alerta(Dias(atras => (atras == 1 ? EstadosDia.Atrasou : EstadosDia.Operou, 4)), Hoje));
            Assert.Equal(EstadosDia.Atrasou, ResumoLojaRegras.Alerta(Dias(atras => (atras is 1 or 2 ? EstadosDia.Atrasou : EstadosDia.Operou, 4)), Hoje)!.Motivo);
        }

        [Fact]
        public void Dia_estimado_sem_pedido_nao_prova_que_a_loja_nao_abriu() =>
            Assert.Null(ResumoLojaRegras.Alerta(Dias(atras => atras == 2 ? (EstadosDia.NaoAbriu, 0) : (EstadosDia.Operou, 1), estimado: true), Hoje));

        [Fact]
        public void Sem_base_nao_ha_variacao_nem_ticket()
        {
            Assert.Null(ResumoLojaRegras.Variacao(10, 0));
            Assert.Null(ResumoLojaRegras.Ticket(0, 0));
            Assert.Null(ResumoLojaRegras.SemanaContraMedia(Dias(_ => (EstadosDia.Operou, 0)), Hoje).VariacaoPct);
        }
    }
}
