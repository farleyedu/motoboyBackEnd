using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Atendimento.Motor;
using APIBack.Automation.Interfaces;
using APIBack.Repository.Interface;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>
    /// A saudacao da loja sai na primeira resposta do robo, mesmo quando a 1ª mensagem do cliente chegou com a loja em
    /// implantacao (ficou so gravada, sem resposta e sem estado salvo).
    /// </summary>
    public class AtendimentoExecutorSaudacaoTests
    {
        private static readonly Guid Loja = Guid.NewGuid();
        private static readonly Guid Conversa = Guid.NewGuid();

        private static (ExecutorDeAtendimento Executor, List<AcaoMotor> Enviadas) Montar(EstadoFluxo? estadoSalvo)
        {
            var estados = new Mock<IFluxoEstadoRepository>();
            estados.Setup(e => e.ObterAsync(Conversa)).ReturnsAsync(estadoSalvo);

            var lojas = new Mock<IEstabelecimentoRepository>();
            lojas.Setup(l => l.ObterNomeFantasiaAsync(Loja)).ReturnsAsync("Padaria Nova QA Centro");

            var enviadas = new List<AcaoMotor>();
            var enviador = new Mock<IEnviadorDeRespostas>();
            enviador.Setup(e => e.EnviarAsync(It.IsAny<Guid>(), It.IsAny<CanalWhatsapp>(), It.IsAny<string>(), It.IsAny<AcaoMotor>()))
                .Callback<Guid, CanalWhatsapp, string, AcaoMotor>((_, _, _, acao) => enviadas.Add(acao))
                .ReturnsAsync(true);

            var motor = new AtendimentoMotor(new IFluxoDeServico[] { new FluxoCardapioWeb(), new FluxoDelivery(), new FluxoAgendamento() });
            var executor = new ExecutorDeAtendimento(
                motor, estados.Object, enviador.Object, lojas.Object, new Mock<IAtendimentoRepository>().Object,
                new Mock<IConversationRepository>().Object, new Mock<IChatRealtimePublisher>().Object,
                new ConfigurationBuilder().Build(), NullLogger<ExecutorDeAtendimento>.Instance);
            return (executor, enviadas);
        }

        private static MensagemRecebida Mensagem(bool primeira, string texto = "Aoba") => new(
            Conversa,
            new CanalWhatsapp { Id = Guid.NewGuid(), IdEstabelecimento = Loja, ModoAtendimento = ModoAtendimento.Bot, Servicos = new List<string> { "cardapio_web", "agendamento" } },
            "+5534999990000", texto, texto, primeira, DateTime.UtcNow);

        private static string TextoEnviado(IEnumerable<AcaoMotor> acoes) =>
            string.Join("\n", acoes.OfType<AcaoBotoes>().Select(b => b.Mensagem).Concat(acoes.OfType<AcaoResponder>().Select(r => r.Mensagem)));

        [Fact]
        public async Task Conversa_que_o_robo_nunca_respondeu_recebe_a_saudacao_mesmo_sem_ser_nova()
        {
            // 1ª mensagem ("Olá") ficou sem resposta (loja em implantação); a 2ª ("Aoba") chega com a conversa já existente.
            var (executor, enviadas) = Montar(estadoSalvo: null);

            await executor.ExecutarAsync(Mensagem(primeira: false));

            Assert.Contains("Olá! 👋 Aqui é a *Padaria Nova QA Centro*.", TextoEnviado(enviadas));
        }

        [Fact]
        public async Task Conversa_que_o_robo_ja_respondeu_nao_repete_a_saudacao()
        {
            var (executor, enviadas) = Montar(estadoSalvo: new EstadoFluxo());

            await executor.ExecutarAsync(Mensagem(primeira: false));

            Assert.DoesNotContain("Aqui é a", TextoEnviado(enviadas));
        }
    }
}
