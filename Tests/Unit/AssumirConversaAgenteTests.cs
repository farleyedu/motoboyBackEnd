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

/// <summary>Quem pode assumir e decidido pela permissao na rota; o registro em agentes nasce quando a pessoa assume.</summary>
public sealed class AssumirConversaAgenteTests
{
    private const int Usuario = 7;
    private static readonly Guid Loja = Guid.NewGuid();
    private static readonly Guid Conversa = Guid.NewGuid();

    private readonly Mock<IConversationRepository> _conversas = new();
    private readonly Mock<IAgenteRepository> _agentes = new();

    private ConversationManagementService Servico(string status = "com_bot")
    {
        _conversas.Setup(c => c.ObterControleConversaAsync(Conversa, Loja))
            .ReturnsAsync(new ConversationControlDto { ConversationId = Conversa, Status = status });
        _conversas.Setup(c => c.AtribuirConversaSeAsync(Conversa, It.IsAny<int>(), It.IsAny<int?>(), Loja)).ReturnsAsync(true);
        _conversas.Setup(c => c.AtualizarStatusAtendimentoAsync(Conversa, It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<string?>(), Loja)).ReturnsAsync(true);
        _conversas.Setup(c => c.FecharConversaAsync(Conversa, It.IsAny<int?>(), It.IsAny<string?>(), Loja, It.IsAny<string?>())).ReturnsAsync(true);
        _agentes.Setup(a => a.GarantirAgenteAsync(Usuario)).ReturnsAsync(new HandoverAgentDto { Id = 70, Nome = "Gerente" });
        return new ConversationManagementService(_conversas.Object, Mock.Of<IMessageService>(), Mock.Of<IClienteRepository>(),
            Mock.Of<IWabaPhoneRepository>(), Mock.Of<ICanalRepository>(), Mock.Of<IChatRealtimePublisher>(), null!,
            new AgenteService(_agentes.Object, Microsoft.Extensions.Options.Options.Create(new AutomationOptions())),
            new ConfigurationBuilder().Build(), NullLogger<ConversationManagementService>.Instance);
    }

    [Fact]
    public async Task AssumirSemAgenteCriaOAgenteDeQuemEstaLogado()
    {
        await Servico().AssignAsync(Conversa, Loja, Usuario, "Gerente", new AssignConversationRequest());
        _agentes.Verify(a => a.GarantirAgenteAsync(Usuario), Times.Once);
        _conversas.Verify(c => c.AtribuirConversaSeAsync(Conversa, 70, It.IsAny<int?>(), Loja), Times.Once);
    }

    [Fact]
    public async Task MudarParaStatusHumanoTambemCria()
    {
        await Servico().UpdateStatusAsync(Conversa, Loja, Usuario, "Gerente", new UpdateConversationStatusRequest { Status = "em_andamento" });
        _conversas.Verify(c => c.AtualizarStatusAtendimentoAsync(Conversa, "em_andamento", 70, "Gerente", Loja), Times.Once);
    }

    [Fact]
    public async Task AgenteDeOutraLojaERecusado()
    {
        _agentes.Setup(a => a.ObterAgentePorUsuarioIdAsync(Usuario)).ReturnsAsync(new HandoverAgentDto { Id = 70 });
        var erro = await Assert.ThrowsAsync<ConversationManagementException>(() =>
            Servico().AssignAsync(Conversa, Loja, Usuario, "Gerente", new AssignConversationRequest { IdAgente = 99 }));
        Assert.Equal(422, erro.StatusCode);
        _conversas.Verify(c => c.AtribuirConversaSeAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task AgenteDaLojaEAceito()
    {
        _agentes.Setup(a => a.ObterAgenteDaLojaAsync(80, Loja)).ReturnsAsync(new HandoverAgentDto { Id = 80, Nome = "Atendente" });
        await Servico().AssignAsync(Conversa, Loja, Usuario, "Gerente", new AssignConversationRequest { IdAgente = 80 });
        _conversas.Verify(c => c.AtribuirConversaSeAsync(Conversa, 80, It.IsAny<int?>(), Loja), Times.Once);
    }

    [Fact]
    public async Task SuperAdminSemVinculoUsaOProprioAgente()
    {
        _agentes.Setup(a => a.ObterAgentePorUsuarioIdAsync(Usuario)).ReturnsAsync(new HandoverAgentDto { Id = 70 });
        await Servico().AssignAsync(Conversa, Loja, Usuario, "Zippy", new AssignConversationRequest { IdAgente = 70 });
        _conversas.Verify(c => c.AtribuirConversaSeAsync(Conversa, 70, It.IsAny<int?>(), Loja), Times.Once);
    }

    [Fact]
    public async Task EncerrarNaoCriaAgente()
    {
        await Servico("em_andamento").CloseAsync(Conversa, Loja, Usuario, "Atendente", new CloseConversationRequest { Tipo = "manual" });
        _agentes.Verify(a => a.GarantirAgenteAsync(It.IsAny<int>()), Times.Never);
        _conversas.Verify(c => c.FecharConversaAsync(Conversa, null, null, Loja, "manual"), Times.Once);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task ListaSoCriaOAgenteDeQuemPodeAssumir(bool podeAssumir, int vezes)
    {
        await Servico().ListarAgentesAsync(Loja, Usuario, podeAssumir);
        _agentes.Verify(a => a.GarantirAgenteAsync(Usuario), Times.Exactly(vezes));
        _agentes.Verify(a => a.ListarAgentesDaLojaAsync(Loja, Usuario), Times.Once);
    }
}
