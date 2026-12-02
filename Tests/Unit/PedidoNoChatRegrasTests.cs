using System;
using System.Collections.Generic;
using APIBack.Assistente;
using APIBack.Atendimento.Chat;
using APIBack.DTOs.Delivery;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit;

public sealed class TrocaDeEnderecoRegrasTests
{
    // Loja em (0.0, -45.0): 1 grau de latitude ~ 111 km, então 0.01 ~ 1,1 km.
    private static RestaurantSettingsDto Loja(decimal? raio = 5m) => new()
    {
        Latitude = -0.0001, Longitude = -45.0, RaioEntregaKm = raio, TaxaEntregaFixa = 4m, TaxaEntregaPorKm = 1m, AceitaPedidos = false, PedidoMinimo = 999m
    };
    private static readonly IReadOnlyList<DeliveryZonaDto> SemZona = Array.Empty<DeliveryZonaDto>();
    private static IReadOnlyList<DeliveryZonaDto> Zonas() => new[]
    {
        new DeliveryZonaDto { RaioAteKm = 2m, Taxa = 5m, Ativo = true },
        new DeliveryZonaDto { RaioAteKm = 4m, Taxa = 8m, Ativo = true },
    };

    [Fact]
    public void TaxaQueMudaPedeConfirmacaoESoTrocaComAceite()
    {
        Assert.Equal(new DecisaoDaTaxa(true, false, null), TrocaDeEnderecoRegras.Decidir(5m, 8m, pagoOuPix: false, aceitarTaxa: false));
        Assert.Equal(new DecisaoDaTaxa(false, true, null), TrocaDeEnderecoRegras.Decidir(5m, 8m, pagoOuPix: false, aceitarTaxa: true));
        Assert.Equal(new DecisaoDaTaxa(false, false, null), TrocaDeEnderecoRegras.Decidir(5m, 5.001m, pagoOuPix: false, aceitarTaxa: false));
    }

    [Fact]
    public void PagoOuPixAbertoGravaEnderecoSemCobrarADiferenca()
    {
        // Ainda pergunta (o 409 diz pagoOuPix), mas aceitar não troca taxa nem total: só devolve o aviso.
        Assert.True(TrocaDeEnderecoRegras.Decidir(5m, 8m, pagoOuPix: true, aceitarTaxa: false).PedirConfirmacao);
        var aceito = TrocaDeEnderecoRegras.Decidir(5m, 8m, pagoOuPix: true, aceitarTaxa: true);
        Assert.False(aceito.TrocaTaxa);
        Assert.Equal(TrocaDeEnderecoRegras.AvisoTaxaMantida, aceito.Aviso);
        Assert.False(TrocaDeEnderecoRegras.Decidir(8m, 5m, pagoOuPix: true, aceitarTaxa: true).TrocaTaxa); // nem devolve sozinho
    }

    [Fact]
    public void TaxaVemDaZonaEAreaDoRaio()
    {
        var perto = TrocaDeEnderecoRegras.Avaliar(Loja(), Zonas(), 50m, 0.0136, -45.0); // ~1,5 km
        Assert.Equal(5m, perto.TaxaNova);
        Assert.False(perto.ForaDaArea);
        var meio = TrocaDeEnderecoRegras.Avaliar(Loja(), Zonas(), 50m, 0.0315, -45.0); // ~3,5 km
        Assert.Equal(8m, meio.TaxaNova);
        var alemDasZonas = TrocaDeEnderecoRegras.Avaliar(Loja(), Zonas(), 50m, 0.0405, -45.0); // ~4,5 km: dentro do raio, taxa fixa + km
        Assert.False(alemDasZonas.ForaDaArea);
        Assert.Equal(decimal.Round(4m + (decimal)alemDasZonas.DistanciaKm!.Value, 2), alemDasZonas.TaxaNova);
        var longe = TrocaDeEnderecoRegras.Avaliar(Loja(), Zonas(), 50m, 0.09, -45.0); // ~10 km
        Assert.True(longe.ForaDaArea);
        Assert.Equal(5m, longe.RaioKm);
    }

    [Fact]
    public void SemRaioQuemDizAAreaSaoAsZonas()
    {
        Assert.True(TrocaDeEnderecoRegras.Avaliar(Loja(raio: null), Zonas(), 50m, 0.0405, -45.0).ForaDaArea);
        Assert.False(TrocaDeEnderecoRegras.Avaliar(Loja(raio: null), Zonas(), 50m, 0.0315, -45.0).ForaDaArea);
        Assert.False(TrocaDeEnderecoRegras.Avaliar(Loja(raio: null), SemZona, 50m, 0.5, -45.0).ForaDaArea);
    }

    [Fact]
    public void EntregaGratisAcimaDoValorContinuaValendo()
    {
        var loja = Loja();
        loja.EntregaGratisAcimaDe = 40m;
        Assert.Equal(0m, TrocaDeEnderecoRegras.Avaliar(loja, Zonas(), 50m, 0.0136, -45.0).TaxaNova);
    }

    [Theory]
    [InlineData("pendente", false, false, null)]
    [InlineData("atribuido", false, false, null)]
    [InlineData("aguardando_motoboy", false, false, null)]
    [InlineData("rascunho", false, false, null)]
    [InlineData("atribuido", true, false, "PEDIDO_JA_SAIU")]
    [InlineData("em_rota", false, false, "PEDIDO_JA_SAIU")]
    [InlineData("concluido", false, false, "PEDIDO_ENCERRADO")]
    [InlineData("cancelado", false, false, "PEDIDO_ENCERRADO")]
    [InlineData("pendente", false, true, "RETIRADA_SEM_ENDERECO")]
    public void SoAntesDeSairEForaDeRetirada(string status, bool coletado, bool retirada, string? motivo) =>
        Assert.Equal(motivo, TrocaDeEnderecoRegras.MotivoParaRecusar(status, coletado, retirada));

    [Fact]
    public void CoordenadaEObrigatoria()
    {
        var sem = new TrocaDeEnderecoRequest { Rua = "Rua A", Numero = "1", Bairro = "Centro", Cidade = "Lavras" };
        Assert.Equal("COORDENADA_OBRIGATORIA", Assert.Throws<DeliveryDomainException>(() => TrocaDeEnderecoRegras.Validar(sem)).Code);
        sem.Latitude = 0; sem.Longitude = 0;
        Assert.Equal("COORDENADA_OBRIGATORIA", Assert.Throws<DeliveryDomainException>(() => TrocaDeEnderecoRegras.Validar(sem)).Code);
        sem.Latitude = -21.2; sem.Longitude = -45.0; sem.Complemento = "ap 2"; sem.Cep = "37200000"; sem.Estado = "mg";
        var ok = TrocaDeEnderecoRegras.Validar(sem);
        Assert.Equal("Rua A, 1 (ap 2) – Centro", ok.EnderecoEntrega);
        Assert.Equal(("37200-000", "MG"), (ok.Cep, ok.Estado));
    }
}

public sealed class VersaoDoPedidoTests
{
    [Fact]
    public void MudaQuandoQualquerCampoMudaENaoConfundeNuloComVazio()
    {
        var a = VersaoDoPedido.Calcular("1", null, "Rua A", "5.00");
        Assert.Equal(a, VersaoDoPedido.Calcular("1", null, "Rua A", "5.00"));
        Assert.NotEqual(a, VersaoDoPedido.Calcular("5", null, "Rua A", "5.00"));
        Assert.NotEqual(a, VersaoDoPedido.Calcular("1", "7", "Rua A", "5.00"));
        Assert.NotEqual(a, VersaoDoPedido.Calcular("1", null, "Rua B", "5.00"));
        Assert.NotEqual(a, VersaoDoPedido.Calcular("1", null, "Rua A", "8.00"));
        Assert.NotEqual(VersaoDoPedido.Calcular("1", null), VersaoDoPedido.Calcular("1", ""));
        Assert.NotEqual(VersaoDoPedido.Calcular("ab", "c"), VersaoDoPedido.Calcular("a", "bc"));
        Assert.Equal(16, a.Length);
    }
}

public sealed class ProntoEEtapaTests
{
    [Theory]
    [InlineData("pendente", true)]
    [InlineData("atribuido", true)]
    [InlineData("aguardando_motoboy", true)]
    [InlineData("rascunho", false)]
    [InlineData("em_rota", false)]
    [InlineData("concluido", false)]
    [InlineData("cancelado", false)]
    [InlineData("encerrado_auto", false)]
    public void MarcaSoEnquantoPrepara(string status, bool pode) => Assert.Equal(pode, ProntoRegras.PodeMarcar(status));

    [Fact]
    public void DesmarcaEnquantoNaoSaiu()
    {
        Assert.True(ProntoRegras.PodeDesmarcar("atribuido", coletado: false));
        Assert.False(ProntoRegras.PodeDesmarcar("atribuido", coletado: true));
        Assert.False(ProntoRegras.PodeDesmarcar("em_rota", coletado: false));
    }

    [Fact]
    public void EtapaSegueOPronto()
    {
        var agora = DateTimeOffset.UtcNow;
        Assert.Equal(EtapaDoPedido.Preparo, EtapaDoPedido.Calcular("pendente", null));
        Assert.Equal(EtapaDoPedido.Pronto, EtapaDoPedido.Calcular("pendente", agora));
        Assert.Equal(EtapaDoPedido.Pronto, EtapaDoPedido.Calcular("aguardando_motoboy", agora));
        Assert.Equal(EtapaDoPedido.Preparo, EtapaDoPedido.Calcular("atribuido", null));
        Assert.Equal(EtapaDoPedido.NaRua, EtapaDoPedido.Calcular("em_rota", agora));
        Assert.Equal(EtapaDoPedido.Recebido, EtapaDoPedido.Calcular("rascunho", agora));
        Assert.Null(EtapaDoPedido.Calcular("cancelado", agora));
    }
}

public sealed class ConversasDoAssistenteRegrasTests
{
    [Fact]
    public void TituloEPrimeiraPerguntaNumaLinhaCortadaNaPalavra()
    {
        Assert.Equal("Conversa", ConversasDoAssistente.Titulo("   "));
        Assert.Equal("Como mudo a taxa?", ConversasDoAssistente.Titulo("  Como mudo\n a   taxa?  "));
        var longo = ConversasDoAssistente.Titulo("Quero entender por que o pedido do cliente ficou parado tanto tempo na fila do motoboy hoje");
        Assert.EndsWith("…", longo);
        Assert.True(longo.Length <= ConversasDoAssistente.TamanhoDoTitulo + 1);
        Assert.DoesNotContain(" …", longo);
    }

    [Fact]
    public void CursorIdaEVoltaECursorEstragadoRecusa()
    {
        var em = new DateTimeOffset(2026, 12, 2, 10, 30, 15, 123, TimeSpan.Zero).AddTicks(4560);
        var id = Guid.NewGuid();
        Assert.Equal((em, id), ConversasDoAssistente.LerCursor(ConversasDoAssistente.EscreverCursor(em, id)));
        Assert.Null(ConversasDoAssistente.LerCursor(null));
        Assert.Equal("CURSOR_INVALIDO", Assert.Throws<AssistenteException>(() => ConversasDoAssistente.LerCursor("nao-e-cursor")).Codigo);
        Assert.Equal("CURSOR_INVALIDO", Assert.Throws<AssistenteException>(() => ConversasDoAssistente.LerCursor("%%%")).Codigo);
    }
}
