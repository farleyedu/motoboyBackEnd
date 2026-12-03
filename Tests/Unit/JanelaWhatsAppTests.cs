using APIBack.Atendimento;
using APIBack.Atendimento.Templates;
using APIBack.Automation.Dtos;
using APIBack.Automation.Infra;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Models;
using APIBack.Automation.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

public sealed class JanelaWhatsAppTests
{
    private static readonly DateTime Agora = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void DentroDaJanelaComResponsavelEhLivre()
    {
        var r = JanelaWhatsApp.Calcular("em_andamento", true, Agora.AddHours(-1), Agora.AddHours(23), false, Agora);
        Assert.Equal(JanelaWhatsApp.Livre, r.ModoEnvio);
        Assert.True(r.JanelaAberta);
        Assert.Null(r.MotivoBloqueio);
    }

    [Fact]
    public void ForaDaJanelaSoTemplateENaoEncerra()
    {
        var r = JanelaWhatsApp.Calcular("em_andamento", true, Agora.AddHours(-25), Agora.AddHours(-1), false, Agora);
        Assert.Equal(JanelaWhatsApp.SomenteTemplate, r.ModoEnvio);
        Assert.False(r.JanelaAberta);
        Assert.Equal(JanelaWhatsApp.CodigoJanelaExpirada, r.MotivoBloqueio);
    }

    [Fact]
    public void ClienteQueNuncaEscreveuSoRecebeTemplate()
    {
        var r = JanelaWhatsApp.Calcular("em_andamento", true, null, null, false, Agora);
        Assert.Equal(JanelaWhatsApp.SomenteTemplate, r.ModoEnvio);
        Assert.True(r.ClienteNuncaEscreveu);
    }

    [Theory]
    [InlineData("com_bot", true)]
    [InlineData("em_andamento", false)]
    [InlineData("encerrada_manual", true)]
    public void SemAtendimentoHumanoComResponsavelOuEncerradaEhBloqueado(string status, bool responsavel)
    {
        var r = JanelaWhatsApp.Calcular(status, responsavel, Agora, Agora.AddHours(24), false, Agora);
        Assert.Equal(JanelaWhatsApp.Bloqueado, r.ModoEnvio);
    }

    [Fact]
    public void NovaMensagemDoClienteReabreOEnvioLivre()
    {
        var antes = JanelaWhatsApp.Calcular("aguardando_cliente", true, Agora.AddHours(-30), Agora.AddHours(-6), false, Agora);
        var depois = JanelaWhatsApp.Calcular("aguardando_cliente", true, Agora, Agora.AddHours(24), false, Agora);
        Assert.Equal(JanelaWhatsApp.SomenteTemplate, antes.ModoEnvio);
        Assert.Equal(JanelaWhatsApp.Livre, depois.ModoEnvio);
    }
}

/// <summary>Assumir e idempotente; template valida variaveis; texto livre fora da janela segue proibido.</summary>
public sealed class AtendimentoHumanoServicoTests
{
    private static readonly Guid Loja = Guid.NewGuid();
    private static readonly Guid Conversa = Guid.NewGuid();
    private readonly Mock<IConversationRepository> _conversas = new();
    private readonly Mock<IAgenteRepository> _agentes = new();
    private readonly Mock<ITemplateRepository> _templates = new();

    private ConversationManagementService Servico(ConversationControlDto controle)
    {
        controle.ConversationId = Conversa;
        _conversas.Setup(c => c.ObterControleConversaAsync(Conversa, Loja)).ReturnsAsync(controle);
        _conversas.Setup(c => c.AtribuirConversaSeAsync(Conversa, It.IsAny<int>(), It.IsAny<int?>(), Loja)).ReturnsAsync(true);
        _agentes.Setup(a => a.GarantirAgenteAsync(7)).ReturnsAsync(new HandoverAgentDto { Id = 70, Nome = "Gerente" });
        _agentes.Setup(a => a.ObterAgentePorUsuarioIdAsync(7)).ReturnsAsync(new HandoverAgentDto { Id = 70, Nome = "Gerente" });
        _agentes.Setup(a => a.ObterUsuarioDoAgenteAsync(70)).ReturnsAsync(7);
        return new ConversationManagementService(_conversas.Object, Mock.Of<IMessageService>(), Mock.Of<IClienteRepository>(),
            Mock.Of<IWabaPhoneRepository>(), Mock.Of<ICanalRepository>(), Mock.Of<IChatRealtimePublisher>(), null!,
            new AgenteService(_agentes.Object, Microsoft.Extensions.Options.Options.Create(new AutomationOptions())),
            new ConfigurationBuilder().Build(), NullLogger<ConversationManagementService>.Instance, templates: _templates.Object);
    }

    [Fact]
    public async Task AssumirDeNovoPeloMesmoAtendenteNaoGravaNemRegistraEvento()
    {
        var s = Servico(new ConversationControlDto { Status = "em_andamento", AssignedAgentId = 70, AssignedUserId = 7 });
        await s.AssignAsync(Conversa, Loja, 7, "Gerente", new AssignConversationRequest());
        _conversas.Verify(c => c.AtribuirConversaSeAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<Guid>()), Times.Never);
        _conversas.Verify(c => c.RegistrarEventoAsync(It.IsAny<Guid>(), It.IsAny<ConversationEventDto>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task AssumirRegistraUmEventoComOUsuarioResponsavel()
    {
        var s = Servico(new ConversationControlDto { Status = "com_bot" });
        await s.AssignAsync(Conversa, Loja, 7, "Gerente", new AssignConversationRequest());
        _conversas.Verify(c => c.RegistrarEventoAsync(Conversa, It.Is<ConversationEventDto>(e => e.Type == "assigned" && (int?)e.Data!["assignedUserId"] == 7), Loja), Times.Once);
    }

    [Fact]
    public async Task DevolverAoRoboJaComRoboNaoRegistraEvento()
    {
        var s = Servico(new ConversationControlDto { Status = "com_bot" });
        await s.BackToBotAsync(Conversa, Loja, 7, "Gerente");
        _conversas.Verify(c => c.VoltarParaBotAsync(It.IsAny<Guid>(), It.IsAny<Guid?>()), Times.Never);
        _conversas.Verify(c => c.RegistrarEventoAsync(It.IsAny<Guid>(), It.IsAny<ConversationEventDto>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task TextoLivreForaDaJanelaEhRecusadoComCodigoDaJanela()
    {
        var s = Servico(new ConversationControlDto { Status = "em_andamento", AssignedAgentId = 70, SendMode = JanelaWhatsApp.SomenteTemplate, CanSendTemplate = true });
        var erro = await Assert.ThrowsAsync<ConversationManagementException>(() =>
            s.SendMessageAsync(Conversa, Loja, 7, "Gerente", new SendConversationMessageRequest { Mensagem = "oi" }));
        Assert.Equal(409, erro.StatusCode);
        Assert.Equal(JanelaWhatsApp.CodigoJanelaExpirada, erro.Code);
    }

    [Fact]
    public async Task TemplateComQuantidadeDeVariaveisErradaEhRecusado()
    {
        var canal = Guid.NewGuid();
        var modelo = new TemplateWhatsapp
        {
            Id = Guid.NewGuid(), IdEstabelecimento = Loja, IdCanal = canal, Nome = "retomar", Idioma = "pt_BR", Situacao = SituacaoTemplate.Enviado,
            StatusMeta = StatusMeta.Aprovado, ConteudoJson = "{\"corpo\":\"Oi {{1}}, seu pedido {{2}}\"}"
        };
        _templates.Setup(t => t.ListarAsync(Loja, canal, null)).ReturnsAsync(new[] { modelo });
        var s = Servico(new ConversationControlDto { Status = "em_andamento", AssignedAgentId = 70, SendMode = JanelaWhatsApp.SomenteTemplate, CanSendTemplate = true });
        _conversas.Setup(c => c.ObterPorIdAsync(Conversa, Loja)).ReturnsAsync(new Conversation { IdConversa = Conversa, IdEstabelecimento = Loja, IdCanal = canal });

        var lista = await s.ListarTemplatesAsync(Conversa, Loja);
        Assert.Equal(2, Assert.Single(lista).QuantidadeVariaveis);

        var erro = await Assert.ThrowsAsync<ConversationManagementException>(() =>
            s.SendTemplateAsync(Conversa, Loja, 7, "Gerente", new SendConversationTemplateRequest { TemplateId = modelo.Id, Variaveis = new() { "Ana" } }));
        Assert.Equal("TEMPLATE_VARIAVEIS", erro.Code);
    }
}
