using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Infra;
using APIBack.Automation.Interfaces;
using APIBack.Model.Cardapio;
using APIBack.Repository.Interface;
using APIBack.Service;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>P44: loja sem WhatsApp conectado não recebe pedido online nem pega emprestado o número de outra loja.</summary>
    public class LojaSemWhatsappTests
    {
        private static readonly Guid Loja = Guid.NewGuid();
        private static readonly DateTimeOffset Agora = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public async Task Loja_sem_numero_nao_recebe_o_numero_de_teste_que_esta_em_outra_loja()
        {
            var canais = new Mock<ICanalRepository>(MockBehavior.Strict);
            canais.Setup(c => c.ObterParaServicoAsync(Loja, "cardapio_web")).ReturnsAsync((CanalWhatsapp?)null);
            canais.Setup(c => c.ListarPorLojaAsync(Loja)).ReturnsAsync(Array.Empty<CanalWhatsapp>());
            var repo = new SqlWabaPhoneRepository(canais.Object, Mock.Of<ICatalogoRepository>(), Mock.Of<ITokenProtector>());

            // Strict: qualquer busca fora da loja (o antigo atalho) faria o teste falhar.
            Assert.Null(await repo.ObterDisplayPhoneParaServicoAsync(Loja, "cardapio_web"));
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("+5534991480112", true)]
        public async Task Cardapio_publico_diz_se_a_loja_recebe_pedido_online(string? numero, bool aceita)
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
            abertos.Setup(a => a.AvaliarAsync(Loja, true)).ReturnsAsync(new SituacaoPedidos(true, null, null));
            var waba = new Mock<IWabaPhoneRepository>();
            waba.Setup(w => w.ObterDisplayPhoneParaServicoAsync(Loja, "cardapio_web")).ReturnsAsync(numero);

            var snapshot = await new CardapioContractService(repository.Object, abertos.Object, waba: waba.Object).ObterSnapshotPublicoAsync(Loja);

            Assert.Equal(aceita, snapshot.AceitaPedidoOnline);
            Assert.Equal(aceita ? null : ErrosOperacionais.CardapioSemWhatsapp, snapshot.MotivoSemPedidoOnline);
            Assert.True(snapshot.AceitaPedidos);
        }

        [Fact]
        public async Task Pedir_link_sem_numero_falha_com_o_motivo_sem_enviar_nada()
        {
            var cardapio = new Mock<ICardapioRepository>();
            cardapio.Setup(m => m.ObterEstabelecimentoPublicoAsync(Loja, null)).ReturnsAsync(new CardapioEstabelecimentoPublico { Id = Loja, Publicado = true });
            // Strict: so a leitura do codigo e permitida; registrar pedido ou criar espera falharia.
            var codigo = ClienteLinkCardapioRules.GerarCodigo();
            var links = new Mock<IClienteLinkCardapioRepository>(MockBehavior.Strict);
            links.Setup(l => l.ObterAsync(Loja, ClienteLinkCardapioRules.Hash(codigo), ClienteLinkCardapioRules.ReconhecerVencidoPor))
                .ReturnsAsync(new LinkCardapioCliente(Guid.NewGuid(), "+5534991230001", DateTimeOffset.UtcNow.AddHours(1)));
            var envio = new Mock<IClienteLinkCardapioService>(MockBehavior.Strict);
            var service = new ClienteAcessoService(Mock.Of<IClienteEnderecoRepository>(), Mock.Of<ICardapioPedidoWebRepository>(),
                cardapio.Object, Mock.Of<IWabaPhoneRepository>(), links.Object, envio.Object);

            var pedir = await Assert.ThrowsAsync<DeliveryDomainException>(() => service.PedirLinkAsync(Loja, "34991230001"));
            var reenviar = await Assert.ThrowsAsync<DeliveryDomainException>(() => service.ReenviarLinkAsync(Loja, codigo));

            Assert.Equal(ErrosOperacionais.CardapioSemWhatsapp, pedir.Code);
            Assert.Equal(ErrosOperacionais.CardapioSemWhatsapp, reenviar.Code);
        }

        [Fact]
        public void Sem_numero_para_o_cardapio_a_loja_nao_fica_pronta_mesmo_com_outro_numero_recebendo()
        {
            var dados = ProntidaoRegrasTests.Pronta(d => d.NumeroNoCardapio = false);

            var pronto = ProntidaoRegras.Avaliar(dados, false, Agora);

            Assert.True(pronto.SemPedidoOnline);
            Assert.False(pronto.PodeComecarAOperar);
            var item = pronto.Itens.Single(i => i.Codigo == ProntidaoRegras.WhatsappRecebendo);
            Assert.Equal("pendente", item.Status);
            Assert.Contains("não recebe pedidos", item.Mensagem);
        }

        [Fact]
        public void Com_numero_ou_sem_cardapio_web_nada_muda()
        {
            Assert.False(ProntidaoRegras.Avaliar(ProntidaoRegrasTests.Pronta(d => d.NumeroNoCardapio = true), false, Agora).SemPedidoOnline);

            // Balcao, Atendente e iFood nao dependem do numero do cardapio.
            var semCardapio = ProntidaoRegrasTests.Pronta(d => { d.Modulos = new[] { "DELIVERY" }; d.NumeroNoCardapio = false; });
            Assert.False(ProntidaoRegras.Avaliar(semCardapio, false, Agora).SemPedidoOnline);
        }
    }
}
