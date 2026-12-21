using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using APIBack.DTOs.Atendimento;
using APIBack.Model.Cardapio;
using APIBack.Repository.Interface;
using APIBack.Service;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>Etapa 2 do cardapio web: "Aberto ate", tempo de entrega do painel e o "Ver mais" (endereco, horarios, telefone).</summary>
    public class CardapioLojaPublicaTests
    {
        private static readonly Guid Loja = Guid.NewGuid();

        // 07/10/2026 e uma quarta-feira (dia 3).
        private static DateTime Quarta(string hora) => DateTime.Parse($"2026-10-07 {hora}");

        private static HorarioAtendimentoDto Horario(params (int Dia, string Abre, string Fecha)[] dias) => new()
        {
            Dias = dias.Select(d => new HorarioDiaDto { Dia = d.Dia, Abre = d.Abre, Fecha = d.Fecha }).ToList()
        };

        [Fact]
        public void Aberta_diz_ate_que_horas_vai_o_turno()
        {
            Assert.Equal("23:00", PedidosAbertosRules.Avaliar(true, Horario((3, "18:00", "23:00")), Quarta("20:00")).FechaAs);
            // Turno que vira a noite: na madrugada de quinta ainda vale o de quarta.
            Assert.Equal("02:00", PedidosAbertosRules.Avaliar(true, Horario((3, "18:00", "02:00")), DateTime.Parse("2026-10-08 01:00")).FechaAs);
            Assert.Equal("02:00", PedidosAbertosRules.Avaliar(true, Horario((3, "18:00", "02:00")), Quarta("22:00")).FechaAs);
        }

        [Fact]
        public void Fechada_ou_pausada_nao_tem_hora_de_fechar()
        {
            Assert.Null(PedidosAbertosRules.Avaliar(true, Horario((3, "18:00", "23:00")), Quarta("12:00")).FechaAs);
            Assert.Null(PedidosAbertosRules.Avaliar(false, Horario((3, "18:00", "23:00")), Quarta("20:00")).FechaAs);
            Assert.Null(HorarioRegras.FechamentoDoTurno(null, Quarta("20:00")));
        }

        [Fact]
        public void Endereco_em_uma_linha_sem_partes_vazias()
        {
            Assert.Equal("Rua A, 10 - Centro, Uberlândia/MG", CardapioLojaPublicaRules.Endereco(new CardapioEstabelecimentoPublico
            {
                Logradouro = " Rua A ", Numero = "10", Bairro = "Centro", Cidade = "Uberlândia", Uf = "mg"
            }));
            Assert.Equal("Rua A - Centro", CardapioLojaPublicaRules.Endereco(new CardapioEstabelecimentoPublico { Logradouro = "Rua A", Bairro = "Centro" }));
            Assert.Equal("Uberlândia", CardapioLojaPublicaRules.Endereco(new CardapioEstabelecimentoPublico { Cidade = "Uberlândia", Numero = "" }));
            Assert.Null(CardapioLojaPublicaRules.Endereco(new CardapioEstabelecimentoPublico { Bairro = "Centro", Numero = "10" }));
        }

        [Fact]
        public void Horarios_so_os_dias_abertos_em_ordem()
        {
            var horarios = CardapioLojaPublicaRules.Horarios(Horario((6, "08:00", "12:00"), (1, "07:00", "19:00"), (9, "07:00", "19:00"), (2, "x", "19:00")));
            Assert.Equal(new[] { 1, 6 }, horarios.Select(h => h.Dia));
            Assert.Equal("07:00", horarios[0].Abre);
            Assert.Empty(CardapioLojaPublicaRules.Horarios(null));
            Assert.Empty(CardapioLojaPublicaRules.Horarios(new HorarioAtendimentoDto { SemHorarioSemanal = true, Dias = Horario((1, "07:00", "19:00")).Dias }));
        }

        [Fact]
        public async Task Vitrine_traz_tempo_do_painel_endereco_telefone_e_horarios()
        {
            var repository = new Mock<ICardapioRepository>();
            repository.Setup(r => r.ObterEstabelecimentoPublicoAsync(Loja, null)).ReturnsAsync(new CardapioEstabelecimentoPublico
            {
                Id = Loja, Publicado = true, AceitaPedidos = true, ModulosAtivosRaw = new[] { "cardapio", "cardapioweb" },
                DeliveryTimeLabel = " 30-40 min ", Telefone = "(34) 3333-0000", Logradouro = "Rua A", Numero = "10", Cidade = "Uberlândia", Uf = "MG"
            });
            repository.Setup(r => r.ListarCategoriasAsync(Loja, It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>()))
                .ReturnsAsync(((IReadOnlyCollection<CardapioCategoria>)Array.Empty<CardapioCategoria>(), 0));
            repository.Setup(r => r.ListarProdutosPublicosAsync(Loja, It.IsAny<string?>())).ReturnsAsync(Array.Empty<CardapioProduto>());
            var abertos = new Mock<IPedidosAbertosService>();
            abertos.Setup(a => a.AvaliarAsync(Loja, true)).ReturnsAsync(new SituacaoPedidos(true, null, null, "22:00"));
            abertos.Setup(a => a.ObterHorarioAsync(Loja)).ReturnsAsync(Horario((1, "18:00", "22:00")));

            var snapshot = await new CardapioContractService(repository.Object, abertos.Object).ObterSnapshotPublicoAsync(Loja);

            Assert.Equal("30-40 min", snapshot.DeliveryTimeLabel);
            Assert.Equal("22:00", snapshot.FechaAs);
            Assert.Equal("Rua A, 10, Uberlândia/MG", snapshot.Endereco);
            Assert.Equal("(34) 3333-0000", snapshot.Telefone);
            Assert.Single(snapshot.Horarios);
        }

        [Fact]
        public async Task Vitrine_sem_horario_lido_nao_quebra()
        {
            var repository = new Mock<ICardapioRepository>();
            repository.Setup(r => r.ObterEstabelecimentoPublicoAsync(Loja, null)).ReturnsAsync(new CardapioEstabelecimentoPublico
            {
                Id = Loja, Publicado = true, AceitaPedidos = true, ModulosAtivosRaw = new[] { "cardapio", "cardapioweb" }
            });
            repository.Setup(r => r.ListarCategoriasAsync(Loja, It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>()))
                .ReturnsAsync(((IReadOnlyCollection<CardapioCategoria>)Array.Empty<CardapioCategoria>(), 0));
            repository.Setup(r => r.ListarProdutosPublicosAsync(Loja, It.IsAny<string?>())).ReturnsAsync(Array.Empty<CardapioProduto>());
            var abertos = new Mock<IPedidosAbertosService>();
            abertos.Setup(a => a.AvaliarAsync(Loja, true)).ReturnsAsync(new SituacaoPedidos(false, PedidosAbertosRules.SemHorario, null));

            var snapshot = await new CardapioContractService(repository.Object, abertos.Object).ObterSnapshotPublicoAsync(Loja);

            Assert.Null(snapshot.DeliveryTimeLabel);
            Assert.Null(snapshot.FechaAs);
            Assert.Null(snapshot.Endereco);
            Assert.Null(snapshot.Telefone);
            Assert.Empty(snapshot.Horarios);
        }
    }
}
