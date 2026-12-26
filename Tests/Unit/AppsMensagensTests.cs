using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Services;
using APIBack.Payments.Apps;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

public class AppsMensagensTests
{
    private const string Codigo = "0123456789abcdef0123456789abcdef0123456789abcdef";

    private sealed class Meta(Func<HttpResponseMessage> resposta) : HttpMessageHandler
    {
        public string? Corpo;
        public string? Url;
        public int Chamadas;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Chamadas++;
            Url = request.RequestUri!.ToString();
            Corpo = await request.Content!.ReadAsStringAsync(ct);
            return resposta();
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string corpo) => new(status) { Content = new StringContent(corpo) };

    private static AppsMensagensService Servico(Meta meta, string? modelo = "compra_cartinhas", bool comCanal = true)
    {
        var canais = new Mock<ICanalRepository>();
        if (comCanal) canais.Setup(c => c.ObterCentralAsync()).ReturnsAsync(new CanalWhatsapp { Id = Guid.NewGuid(), PhoneNumberId = "821317791056700" });
        var http = new Mock<IHttpClientFactory>();
        http.Setup(h => h.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(meta, false));
        var token = new Mock<IWhatsAppTokenProvider> { DefaultValue = DefaultValue.Empty };
        token.Setup(t => t.GetAccessToken()).Returns("token-de-teste");
        var sender = new WhatsAppSender(http.Object, token.Object, canais.Object, Mock.Of<ITokenProtector>(), Mock.Of<IMessageService>(),
            new ConfigurationBuilder().Build(), NullLogger<WhatsAppSender>.Instance, Mock.Of<ISimulatedCustomerGuard>());
        return new AppsMensagensService(new AppSistemaAtual { Sistema = new AppSistema { ModeloCompra = modelo } }, canais.Object, sender, NullLogger<AppsMensagensService>.Instance);
    }

    private static AppsAvisoCompraRequest Pedido(string? telefone = "34998210112", string? codigo = Codigo) => new() { Telefone = telefone, Codigo = codigo };

    [Fact]
    public async Task Envia_o_modelo_pelo_numero_central_com_o_codigo_no_botao()
    {
        var meta = new Meta(() => Json(HttpStatusCode.OK, "{\"messages\":[{\"id\":\"wamid.1\"}]}"));
        Assert.Equal("enviado", (await Servico(meta).AvisarCompraAsync(Pedido())).Estado);
        Assert.Contains("/821317791056700/messages", meta.Url);
        using var d = JsonDocument.Parse(meta.Corpo!);
        Assert.StartsWith("55", d.RootElement.GetProperty("to").GetString());
        var t = d.RootElement.GetProperty("template");
        Assert.Equal("compra_cartinhas", t.GetProperty("name").GetString());
        Assert.Equal("pt_BR", t.GetProperty("language").GetProperty("code").GetString());
        var c = Assert.Single(t.GetProperty("components").EnumerateArray());
        Assert.Equal("url", c.GetProperty("sub_type").GetString());
        Assert.Equal(Codigo, c.GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("compra_cartinhas", false)]
    public async Task Sem_modelo_ou_sem_numero_central_nada_sai(string? modelo, bool comCanal)
    {
        var meta = new Meta(() => throw new InvalidOperationException());
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => Servico(meta, modelo, comCanal).AvisarCompraAsync(Pedido()));
        Assert.Equal(503, ex.Http);
        Assert.Equal(0, meta.Chamadas);
    }

    [Theory]
    [InlineData("123", Codigo)]
    [InlineData(null, Codigo)]
    [InlineData("5534998210112", Codigo)]
    [InlineData("34998210112", "curto")]
    [InlineData("34998210112", "0123456789abcdef0123456789abcdef/../../outro")]
    [InlineData("34998210112", null)]
    public async Task Telefone_ou_codigo_ruim_e_recusado(string? telefone, string? codigo)
    {
        var meta = new Meta(() => throw new InvalidOperationException());
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => Servico(meta).AvisarCompraAsync(Pedido(telefone, codigo)));
        Assert.Equal(400, ex.Http);
        Assert.Equal(0, meta.Chamadas);
    }

    [Fact]
    public async Task Recusa_da_Meta_vira_erro_e_nao_repete()
    {
        var meta = new Meta(() => Json(HttpStatusCode.BadRequest, "{\"error\":{\"code\":132001,\"message\":\"modelo nao existe\"}}"));
        var ex = await Assert.ThrowsAsync<PagamentoException>(() => Servico(meta).AvisarCompraAsync(Pedido()));
        Assert.Equal((502, PagamentoCodigos.AvisoNaoEnviado), (ex.Http, ex.Codigo));
        Assert.Equal(1, meta.Chamadas);
    }

    [Fact]
    public async Task Meta_sem_resposta_fica_incerto()
    {
        var meta = new Meta(() => throw new TaskCanceledException());
        Assert.Equal("incerto", (await Servico(meta).AvisarCompraAsync(Pedido())).Estado);
    }
}
