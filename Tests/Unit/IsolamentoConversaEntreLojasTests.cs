using APIBack.Atendimento;
using APIBack.Automation.Dtos;
using APIBack.Automation.Infra;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>
/// P4.5 · Isolamento da Central de Chats (Clientes): a loja vem SEMPRE do token (controller) e o serviço só age se a
/// conversa existir para aquela loja. Loja B trocando o id da conversa da loja A recebe 404 e nada é gravado.
/// O filtro no SQL (`ObterControleConversaAsync`/`MarcarComoLidaAsync`/`ObterHistoricoConversaAsync` por
/// id_estabelecimento) é a outra metade, lida no código e coberta em ChatNovoDatabaseTests.
/// </summary>
public sealed class IsolamentoConversaEntreLojasTests
{
    private static readonly Guid LojaA = Guid.NewGuid();
    private static readonly Guid LojaB = Guid.NewGuid();
    private static readonly Guid ConversaDaLojaA = Guid.NewGuid();

    private readonly Mock<IConversationRepository> _conversas = new(MockBehavior.Loose);

    private ConversationManagementService Servico()
    {
        // A conversa só existe para a loja A; para qualquer outra loja o repositório não acha nada.
        _conversas.Setup(c => c.ObterControleConversaAsync(ConversaDaLojaA, LojaA))
            .ReturnsAsync(new ConversationControlDto { ConversationId = ConversaDaLojaA, Status = "em_andamento" });
        _conversas.Setup(c => c.ObterControleConversaAsync(ConversaDaLojaA, It.Is<Guid>(g => g != LojaA)))
            .ReturnsAsync((ConversationControlDto?)null);
        _conversas.Setup(c => c.MarcarComoLidaAsync(ConversaDaLojaA, It.Is<Guid>(g => g != LojaA))).ReturnsAsync(false);
        return new ConversationManagementService(_conversas.Object, Mock.Of<IMessageService>(), Mock.Of<IClienteRepository>(),
            Mock.Of<IWabaPhoneRepository>(), Mock.Of<ICanalRepository>(), Mock.Of<IChatRealtimePublisher>(), null!,
            new AgenteService(Mock.Of<IAgenteRepository>(), Microsoft.Extensions.Options.Options.Create(new AutomationOptions())),
            new ConfigurationBuilder().Build(), NullLogger<ConversationManagementService>.Instance);
    }

    private static async Task Recusa404(Func<Task> acao)
    {
        var erro = await Assert.ThrowsAsync<ConversationManagementException>(acao);
        Assert.Equal(404, erro.StatusCode);
    }

    [Fact]
    public async Task LojaBNaoEnviaMensagemNaConversaDaLojaA()
    {
        await Recusa404(() => Servico().SendMessageAsync(ConversaDaLojaA, LojaB, 9, "Intruso", new SendConversationMessageRequest { Mensagem = "oi" }));
    }

    [Fact]
    public async Task LojaBNaoMarcaComoLidaNemAssumeNemFechaNemReabre()
    {
        var s = Servico();
        await Recusa404(() => s.MarkAsReadAsync(ConversaDaLojaA, LojaB));
        // Reação: mesma guarda (EnsureControlAsync) depois de conferir o serviço do chat novo; coberta em ChatNovoDatabaseTests.
        await Recusa404(() => s.AssignAsync(ConversaDaLojaA, LojaB, 9, "Intruso", new AssignConversationRequest()));
        await Recusa404(() => s.BackToBotAsync(ConversaDaLojaA, LojaB, 9, "Intruso"));
        await Recusa404(() => s.CloseAsync(ConversaDaLojaA, LojaB, 9, "Intruso", new CloseConversationRequest { Tipo = "manual" }));
        await Recusa404(() => s.ReopenAsync(ConversaDaLojaA, LojaB, 9, "Intruso", new ReopenConversationRequest()));
        _conversas.Verify(c => c.AtribuirConversaSeAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<Guid>()), Times.Never);
        _conversas.Verify(c => c.VoltarParaBotAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _conversas.Verify(c => c.FecharConversaAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<Guid>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task OServicoSempreConsultaComALojaRecebidaNuncaComADaConversa()
    {
        await Recusa404(() => Servico().SendMessageAsync(ConversaDaLojaA, LojaB, 9, "Intruso", new SendConversationMessageRequest { Mensagem = "oi" }));
        _conversas.Verify(c => c.ObterControleConversaAsync(ConversaDaLojaA, LojaB), Times.Once);
        _conversas.Verify(c => c.ObterControleConversaAsync(ConversaDaLojaA, LojaA), Times.Never);
    }
}
