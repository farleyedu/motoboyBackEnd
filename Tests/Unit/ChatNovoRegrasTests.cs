using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using APIBack.Atendimento.Chat;
using APIBack.Automation.Controllers;
using APIBack.Automation.Services;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit;

public sealed class EsperaRegrasTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 13, 0, 0, DateTimeKind.Utc);
    private static DateTime Em(double segundos) => T0.AddSeconds(segundos);
    private static FatoDaConversa Cliente(double s) => new(Em(s), AutorDaMensagem.Cliente);
    private static FatoDaConversa Humano(double s, bool falhou = false) => new(Em(s), AutorDaMensagem.Humano, falhou);
    private static FatoDaConversa Robo(double s) => new(Em(s), AutorDaMensagem.Robo);
    private static FatoDaConversa Sistema(double s) => new(Em(s), AutorDaMensagem.Sistema);
    private static FatoDaConversa Motoboy(double s) => new(Em(s), AutorDaMensagem.Motoboy);

    [Fact]
    public void RoboNoMeioNaoContaComoResposta()
    {
        var espera = EsperaRegras.AguardandoDesde("em_andamento", null, false, new[] { Cliente(0), Robo(10), Cliente(20) });
        Assert.Equal(Em(0), espera);
    }

    [Fact]
    public void AvisoAutomaticoEMotoboyNaoContam()
    {
        Assert.Equal(Em(0), EsperaRegras.AguardandoDesde("em_andamento", null, false, new[] { Cliente(0), Sistema(5), Cliente(9) }));
        Assert.Equal(Em(0), EsperaRegras.AguardandoDesde("aguardando_cliente", null, false, new[] { Cliente(0), Motoboy(5), Cliente(9) }));
    }

    [Fact]
    public void RespostaHumanaZeraEAProximaEntradaRecomeca()
    {
        Assert.Null(EsperaRegras.AguardandoDesde("em_andamento", null, false, new[] { Cliente(0), Humano(30.5) }));
        Assert.Equal(Em(40), EsperaRegras.AguardandoDesde("em_andamento", null, false, new[] { Cliente(0), Humano(30.5), Cliente(40), Cliente(50) }));
    }

    [Fact]
    public void RespostaQueFalhouNaoConta()
    {
        Assert.Equal(Em(0), EsperaRegras.AguardandoDesde("em_andamento", null, false, new[] { Cliente(0), Humano(10, falhou: true) }));
    }

    [Fact]
    public void TransferidaPeloRoboSemDonoContaDesdeATransferencia()
    {
        var transferencia = Em(60);
        Assert.Equal(transferencia, EsperaRegras.AguardandoDesde("aguardando_interno", transferencia, true, new[] { Cliente(0), Robo(30) }));
        // Outra mensagem do cliente não zera o relógio.
        Assert.Equal(transferencia, EsperaRegras.AguardandoDesde("aguardando_interno", transferencia, true, new[] { Cliente(0), Robo(30), Cliente(90) }));
        // Alguém respondeu depois da transferência: recomeça na próxima entrada.
        Assert.Equal(Em(130), EsperaRegras.AguardandoDesde("aguardando_interno", transferencia, true, new[] { Cliente(0), Robo(30), Humano(120.2), Cliente(130) }));
    }

    [Fact]
    public void AssumidaContaAPrimeiraEntradaQueNemORoboRespondeu()
    {
        var assumida = Em(100);
        // O robô respondeu a de 0; a de 50 ficou sem resposta.
        Assert.Equal(Em(50), EsperaRegras.AguardandoDesde("em_andamento", assumida, false, new[] { Cliente(0), Robo(10.3), Cliente(50) }));
        // Tudo respondido antes de assumir: espera só a próxima entrada.
        Assert.Null(EsperaRegras.AguardandoDesde("em_andamento", assumida, false, new[] { Cliente(0), Robo(10.3) }));
        Assert.Equal(Em(150), EsperaRegras.AguardandoDesde("em_andamento", assumida, false, new[] { Cliente(0), Robo(10.3), Cliente(150) }));
        // Resposta humana de antes de assumir (atendimento anterior) não vale para este.
        Assert.Equal(Em(50), EsperaRegras.AguardandoDesde("em_andamento", assumida, false, new[] { Cliente(0), Humano(10.3), Cliente(50) }));
    }

    [Fact]
    public void EncerradaNaoEsperaEReabertaVoltaAContar()
    {
        var mensagens = new[] { Cliente(0), Humano(10.1), Cliente(20) };
        Assert.Null(EsperaRegras.AguardandoDesde("fechado", null, false, mensagens));
        Assert.Null(EsperaRegras.AguardandoDesde("com_bot", null, false, mensagens));

        var reaberta = Em(300);
        Assert.Equal(Em(20), EsperaRegras.AguardandoDesde("em_andamento", reaberta, false, mensagens));
        Assert.Equal(Em(20), EsperaRegras.AguardandoDesde("em_andamento", reaberta, false, mensagens.Append(Cliente(310))));
        Assert.Equal(Em(330), EsperaRegras.AguardandoDesde("em_andamento", reaberta, false, mensagens.Append(Cliente(310)).Append(Humano(320.4)).Append(Cliente(330))));
    }

    [Fact]
    public void SegundosCheiosEntradaNoMesmoSegundoDaRespostaContinuaEsperando()
    {
        // A Meta manda a hora do cliente em segundos cheios; a resposta tem milissegundos.
        Assert.Equal(Em(10), EsperaRegras.AguardandoDesde("em_andamento", null, false, new[] { Cliente(0), Humano(10.7), Cliente(10) }));
        Assert.Null(EsperaRegras.AguardandoDesde("em_andamento", null, false, new[] { Cliente(0), Cliente(9), Humano(10.7) }));
        Assert.Equal(new DateTime(2026, 12, 2, 13, 0, 10, DateTimeKind.Utc), EsperaRegras.SegundoCheio(Em(10.999)));
        Assert.Equal(DateTimeKind.Utc, EsperaRegras.SegundoCheio(Em(1.5)).Kind);
    }

    [Fact]
    public void OrdemDeEntradaNaoImporta()
    {
        var ordem = new[] { Cliente(0), Humano(10.1), Cliente(20), Robo(25) };
        Assert.Equal(EsperaRegras.AguardandoDesde("em_andamento", null, false, ordem),
            EsperaRegras.AguardandoDesde("em_andamento", null, false, ordem.Reverse()));
    }
}

public sealed class EtapaDoPedidoTests
{
    private static readonly DateTimeOffset Pronto = DateTimeOffset.UtcNow;

    [Theory]
    [InlineData("rascunho", false, EtapaDoPedido.Recebido)]
    [InlineData("pendente", false, EtapaDoPedido.Preparo)]
    [InlineData("pendente", true, EtapaDoPedido.Pronto)]
    [InlineData("atribuido", false, EtapaDoPedido.Preparo)]
    [InlineData("atribuido", true, EtapaDoPedido.Pronto)]
    [InlineData("aguardando_motoboy", true, EtapaDoPedido.Pronto)]
    [InlineData("em_rota", true, EtapaDoPedido.NaRua)]
    [InlineData("concluido", false, EtapaDoPedido.Entregue)]
    public void PedidoProprio(string status, bool pronto, int etapa) =>
        Assert.Equal(etapa, EtapaDoPedido.Calcular(status, pronto ? Pronto : null));

    [Theory]
    [InlineData("cancelado")]
    [InlineData("encerrado_auto")]
    public void CanceladoEEncerradoNaoTemTrilho(string status) => Assert.Null(EtapaDoPedido.Calcular(status, Pronto));

    [Theory]
    [InlineData("awaiting_acceptance", null, EtapaDoPedido.Recebido)]
    [InlineData("accepted", null, EtapaDoPedido.Preparo)]
    [InlineData("preparing", null, EtapaDoPedido.Preparo)]
    [InlineData("ready", null, EtapaDoPedido.Pronto)]
    [InlineData("ready", "DISPATCHED", EtapaDoPedido.NaRua)]
    [InlineData("ready", "concluded", EtapaDoPedido.Entregue)]
    public void IfoodDizAEtapa(string preparo, string? situacao, int etapa) =>
        Assert.Equal(etapa, EtapaDoPedido.Calcular("rascunho", null, preparo, situacao));

    [Fact]
    public void IfoodCanceladoNaoTemEtapaEProntoDaLojaNaoPassaNaFrente()
    {
        Assert.Null(EtapaDoPedido.Calcular("rascunho", null, "preparing", "CANCELLED"));
        Assert.Equal(EtapaDoPedido.Preparo, EtapaDoPedido.Calcular("rascunho", Pronto, "preparing"));
    }
}

public sealed class ReacaoRegrasTests
{
    [Theory]
    [InlineData("👍")]
    [InlineData("❤️")]
    [InlineData("👍🏽")]
    [InlineData("👨‍👩‍👧")]
    [InlineData("🇧🇷")]
    [InlineData("1️⃣")]
    [InlineData("©")]
    public void EmojiPassa(string emoji) => Assert.Equal(emoji, ReacaoRegras.Normalizar(emoji));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void VazioTira(string? emoji) => Assert.Equal(string.Empty, ReacaoRegras.Normalizar(emoji));

    [Theory]
    [InlineData("a")]
    [InlineData("ok")]
    [InlineData("1")]
    [InlineData("!")]
    [InlineData("👍👍")]
    [InlineData("👍a")]
    [InlineData("<script>")]
    public void TextoNaoEReacao(string emoji) => Assert.Null(ReacaoRegras.Normalizar(emoji));

    [Fact]
    public void EspacoEmVoltaSaiELongoDemaisERecusado()
    {
        Assert.Equal("🔥", ReacaoRegras.Normalizar("  🔥 "));
        Assert.Null(ReacaoRegras.Normalizar(new string('a', ReacaoRegras.MaximoDeCaracteres + 1)));
    }
}

public sealed class MidiaRecebidaTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void AudioDeVozGuardaMetadadoELimpaOMime()
    {
        var m = MidiaRecebida.Extrair(Json("""{"type":"audio","audio":{"id":"MID1","mime_type":"audio/ogg; codecs=opus","voice":true,"duration":12}}"""))!;
        Assert.Equal((TiposDeMidia.Audio, "audio/ogg", 12, "MID1"), (m.Tipo, m.Mime, m.DuracaoSegundos, m.ProvedorMidiaId));
        Assert.Equal("Áudio", m.TextoGravado);
        Assert.Null(m.Legenda);
    }

    [Fact]
    public void FotoComLegendaGuardaALegendaComoTexto()
    {
        var m = MidiaRecebida.Extrair(Json("""{"type":"image","image":{"id":"MID2","mime_type":"image/jpeg","caption":"  olha o portão  "}}"""))!;
        Assert.Equal(TiposDeMidia.Imagem, m.Tipo);
        Assert.Equal("olha o portão", m.Legenda);
        Assert.Equal("olha o portão", m.TextoGravado);
    }

    [Fact]
    public void DocumentoNaoLevaCaminhoNoNome()
    {
        var m = MidiaRecebida.Extrair(Json("""{"type":"document","document":{"id":"MID3","mime_type":"application/pdf","filename":"C:\\Users\\x\\..\\nota\u0007.pdf"}}"""))!;
        Assert.Equal((TiposDeMidia.Arquivo, "nota.pdf"), (m.Tipo, m.Nome));
    }

    [Theory]
    [InlineData("""{"type":"sticker","sticker":{"id":"S","mime_type":"image/webp"}}""", "figurinha", "Figurinha")]
    [InlineData("""{"type":"video","video":{"id":"V","mime_type":"video/mp4"}}""", "video", "Vídeo")]
    public void OutrosTiposTemReserva(string json, string tipo, string reserva)
    {
        var m = MidiaRecebida.Extrair(Json(json))!;
        Assert.Equal((tipo, reserva), (m.Tipo, m.TextoGravado));
    }

    [Fact]
    public void LocalizacaoEContatoViramDadosLegiveis()
    {
        var local = MidiaRecebida.Extrair(Json("""{"type":"location","location":{"latitude":-18.91,"longitude":-48.27,"name":"Casa","address":"Rua A, 10"}}"""))!;
        Assert.Equal((TiposDeMidia.Local, "Localização"), (local.Tipo, local.TextoGravado));
        Assert.Equal(new LocalDto(-18.91, -48.27, "Casa", "Rua A, 10"), MidiaRecebida.Local(local.DadosJson));

        var contato = MidiaRecebida.Extrair(Json("""{"type":"contacts","contacts":[{"name":{"formatted_name":"Ana Ü"},"phones":[{"phone":"+55 34 99999-0000"},{"phone":"+55 34 99999-0000"}]}]}"""))!;
        var dados = MidiaRecebida.Contato(contato.DadosJson)!;
        Assert.Equal("Ana Ü", dados.Nome);
        Assert.Equal(new[] { "+55 34 99999-0000" }, dados.Telefones);
    }

    [Theory]
    [InlineData("""{"type":"text","text":{"body":"oi"}}""")]
    [InlineData("""{"type":"location","location":{"latitude":95,"longitude":0}}""")]
    [InlineData("""{"type":"image"}""")]
    [InlineData("""{"type":"contacts","contacts":[]}""")]
    public void NaoEMidiaOuDadoInvalido(string json) => Assert.Null(MidiaRecebida.Extrair(Json(json)));

    [Theory]
    [InlineData("[audio recebida: o atendimento automatico ainda nao le este tipo]", "Áudio")]
    [InlineData("[image recebida: o atendimento automatico ainda nao le este tipo]", "Foto")]
    [InlineData("[location recebida: o atendimento automatico ainda nao le este tipo]", "Localização")]
    [InlineData("[xpto recebida: o atendimento automatico ainda nao le este tipo]", "Mensagem que o WhatsApp não mostra aqui")]
    [InlineData("oi, tudo bem?", "oi, tudo bem?")]
    [InlineData(null, "")]
    public void MensagemAntigaContinuaLegivel(string? gravado, string tela) => Assert.Equal(tela, MidiaRecebida.TextoLegivel(gravado));

    [Fact]
    public void ReacaoECitadaDoWebhook()
    {
        Assert.Equal(new ReacaoRecebida("wamid.X", "👍"), ReacaoRecebida.Extrair(Json("""{"type":"reaction","reaction":{"message_id":"wamid.X","emoji":"👍"}}""")));
        Assert.Equal(new ReacaoRecebida("wamid.X", ""), ReacaoRecebida.Extrair(Json("""{"type":"reaction","reaction":{"message_id":"wamid.X"}}""")));
        Assert.Null(ReacaoRecebida.Extrair(Json("""{"type":"reaction","reaction":{"emoji":"👍"}}""")));
        Assert.Equal("wamid.C", ReacaoRecebida.Citada(Json("""{"type":"text","context":{"id":"wamid.C"}}""")));
        Assert.Null(ReacaoRecebida.Citada(Json("""{"type":"text"}""")));
    }
}

public sealed class ArquivoAssinaturaTests
{
    private static byte[] Bytes(params int[] b) => b.Select(x => (byte)x).Concat(new byte[16]).ToArray();
    private static byte[] Ascii(string s, int deslocamento = 0) => new byte[deslocamento].Concat(Encoding.ASCII.GetBytes(s)).Concat(new byte[16]).ToArray();

    [Fact]
    public void ConteudoRealDecideNaoAExtensao()
    {
        Assert.Equal("image/png", ArquivoAssinatura.Detectar(Bytes(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A), ".pdf"));
        Assert.Equal("image/jpeg", ArquivoAssinatura.Detectar(Bytes(0xFF, 0xD8, 0xFF, 0xE0), ".png"));
        Assert.Equal("application/pdf", ArquivoAssinatura.Detectar(Ascii("%PDF-1.7"), ".jpg"));
        Assert.Equal("audio/ogg", ArquivoAssinatura.Detectar(Ascii("OggS"), null));
        Assert.Equal("image/webp", ArquivoAssinatura.Detectar(Ascii("RIFF\0\0\0\0WEBP"), null));
    }

    [Fact]
    public void WebmEMp4DependemDeSerGravacaoDeAudio()
    {
        var webm = Bytes(0x1A, 0x45, 0xDF, 0xA3);
        Assert.Equal("video/webm", ArquivoAssinatura.Detectar(webm, ".webm"));
        Assert.Equal("audio/webm", ArquivoAssinatura.Detectar(webm, ".webm", audio: true));
        var mp4 = Ascii("\0\0\0 ftypisom");
        Assert.Equal("video/mp4", ArquivoAssinatura.Detectar(mp4, ".mp4"));
        Assert.Equal("audio/mp4", ArquivoAssinatura.Detectar(mp4, ".mp4", audio: true));
        Assert.Equal("audio/mp4", ArquivoAssinatura.Detectar(Ascii("\0\0\0 ftypM4A "), ".mp4"));
        Assert.Null(ArquivoAssinatura.Detectar(Ascii("\0\0\0 ftypheic"), ".mp4"));
    }

    [Fact]
    public void HtmlDisfarcadoDeTextoESvgSaoRecusados()
    {
        Assert.Null(ArquivoAssinatura.Detectar(Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>"), ".txt"));
        Assert.Null(ArquivoAssinatura.Detectar(Encoding.UTF8.GetBytes("\uFEFF  <svg onload=x>"), ".txt"));
        Assert.Null(ArquivoAssinatura.Detectar(Encoding.UTF8.GetBytes("MZ executavel qualquer coisa"), ".exe"));
        Assert.Equal("text/plain", ArquivoAssinatura.Detectar(Encoding.UTF8.GetBytes("pedido 12: sem cebola"), ".txt"));
        Assert.Null(ArquivoAssinatura.Detectar(new byte[] { 0x41, 0x00, 0x42, 0x43, 0x44 }, ".txt"));
    }

    [Fact]
    public void OfficeSoSemMacro()
    {
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ArquivoAssinatura.Detectar(Zip("[Content_Types].xml", "word/document.xml"), ".docx"));
        Assert.Null(ArquivoAssinatura.Detectar(Zip("[Content_Types].xml", "word/document.xml", "word/vbaProject.bin"), ".docm"));
        Assert.Null(ArquivoAssinatura.Detectar(Zip("qualquer.txt"), ".zip"));
    }

    [Theory]
    [InlineData("image/png", true)]
    [InlineData("audio/ogg", true)]
    [InlineData("application/pdf", true)]
    [InlineData("text/plain", false)]
    [InlineData("text/html", false)]
    [InlineData("image/svg+xml", false)]
    [InlineData("application/vnd.openxmlformats-officedocument.wordprocessingml.document", false)]
    [InlineData(null, false)]
    public void SoMidiaEPdfAbremNoNavegador(string? mime, bool abre) => Assert.Equal(abre, ArquivoAssinatura.AbreNoNavegador(mime));

    [Fact]
    public void TipoEExtensaoDoMime()
    {
        Assert.Equal(TiposDeMidia.Imagem, ArquivoAssinatura.TipoDeMidia("image/png"));
        Assert.Equal(TiposDeMidia.Audio, ArquivoAssinatura.TipoDeMidia("AUDIO/MP4"));
        Assert.Equal(TiposDeMidia.Arquivo, ArquivoAssinatura.TipoDeMidia(null));
        Assert.Equal(".m4a", ArquivoAssinatura.Extensao("audio/mp4"));
        Assert.Equal(".bin", ArquivoAssinatura.Extensao("text/html"));
    }

    private static byte[] Zip(params string[] entradas)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var e in entradas)
                using (var s = zip.CreateEntry(e).Open()) s.Write(Encoding.UTF8.GetBytes("x"));
        return memoria.ToArray();
    }
}

public sealed class MarcosRegrasJanelaTests
{
    private static readonly DateTime A = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PaginaMaisNovaNaoTemFimEMaisAntigaComecaNoInicio()
    {
        var nova = MarcosRegras.Janela(null, A, temMais: true);
        Assert.Equal((A, DateTime.MaxValue), nova);
        var unica = MarcosRegras.Janela(null, A, temMais: false);
        Assert.Equal((DateTime.MinValue, DateTime.MaxValue), unica);
    }

    [Fact]
    public void PaginasVizinhasNaoRepetemNemPerdemMarco()
    {
        // Página 1 (mais nova) começa em A; a página 2 é pedida com before = A e começa em B.
        var b = A.AddHours(-3);
        var pagina1 = MarcosRegras.Janela(null, A, temMais: true);
        var pagina2 = MarcosRegras.Janela(A, b, temMais: false);
        foreach (var marco in new[] { b.AddMinutes(-5), b, A.AddTicks(-1), A, A.AddMinutes(1) })
            Assert.True(MarcosRegras.Dentro(marco, pagina1) ^ MarcosRegras.Dentro(marco, pagina2), $"{marco:O} tem de cair em uma página só");
    }

    [Fact]
    public void HoraSemFusoEHoraLocalViramUtc()
    {
        var janela = MarcosRegras.Janela(DateTime.SpecifyKind(A, DateTimeKind.Unspecified), A.AddHours(-1), temMais: true);
        Assert.Equal(DateTimeKind.Utc, janela.Ate.Kind);
        Assert.True(MarcosRegras.Dentro(A.AddMinutes(-30).ToLocalTime(), janela));
        Assert.False(MarcosRegras.Dentro(A, janela));
    }
}

public sealed class IdDoAnexoNaUrlTests
{
    private static readonly Guid Conversa = Guid.NewGuid(), Arquivo = Guid.NewGuid();

    [Fact]
    public void UrlRelativaOuAbsolutaDaMesmaConversa()
    {
        Assert.Equal(Arquivo, ConversationManagementService.IdDoAnexoNaUrl($"/conversas/{Conversa}/anexos/{Arquivo}", Conversa));
        Assert.Equal(Arquivo, ConversationManagementService.IdDoAnexoNaUrl($"https://api.zippy.com.br/conversas/{Conversa}/anexos/{Arquivo}?v=1", Conversa));
        Assert.Equal(Arquivo, ConversationManagementService.IdDoAnexoNaUrl($"conversas/{Conversa}/anexos/{Arquivo}/", Conversa));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://cdn.exemplo.com/foto.jpg")]
    [InlineData("/uploads/conversas/abc/foto.jpg")]
    public void UrlQueNaoEAnexoDoChat(string? url) => Assert.Null(ConversationManagementService.IdDoAnexoNaUrl(url, Conversa));

    [Fact]
    public void AnexoDeOutraConversaOuIdInvalidoNaoServe()
    {
        Assert.Null(ConversationManagementService.IdDoAnexoNaUrl($"/conversas/{Guid.NewGuid()}/anexos/{Arquivo}", Conversa));
        Assert.Null(ConversationManagementService.IdDoAnexoNaUrl($"/conversas/{Conversa}/anexos/nao-e-guid", Conversa));
        Assert.Null(ConversationManagementService.IdDoAnexoNaUrl($"/conversas/{Conversa}/midia/{Arquivo}", Conversa));
    }
}

public sealed class ChatTempoRealResumoTests
{
    private static readonly Guid Loja = Guid.NewGuid(), Conversa = Guid.NewGuid();

    private static (APIBack.Atendimento.ChatRealtimePublisher, System.Collections.Generic.List<string>) Publicador(IFilaDoChat? fila)
    {
        var enviados = new System.Collections.Generic.List<string>();
        var hub = new Moq.Mock<Microsoft.AspNetCore.SignalR.IHubContext<APIBack.Hubs.DeliveryHub>>();
        var clientes = new Moq.Mock<Microsoft.AspNetCore.SignalR.IHubClients>();
        var grupo = new Moq.Mock<Microsoft.AspNetCore.SignalR.IClientProxy>();
        hub.SetupGet(h => h.Clients).Returns(clientes.Object);
        clientes.Setup(c => c.Group(Moq.It.IsAny<string>())).Returns(grupo.Object);
        grupo.Setup(g => g.SendCoreAsync(Moq.It.IsAny<string>(), Moq.It.IsAny<object?[]>(), Moq.It.IsAny<System.Threading.CancellationToken>()))
            .Callback<string, object?[], System.Threading.CancellationToken>((_, a, _) => enviados.Add(JsonSerializer.Serialize(a[0])))
            .Returns(System.Threading.Tasks.Task.CompletedTask);
        var conversas = new Moq.Mock<APIBack.Automation.Interfaces.IConversationRepository>();
        conversas.Setup(c => c.ObterPorIdAsync(Conversa, null)).ReturnsAsync(new APIBack.Automation.Models.Conversation { IdConversa = Conversa, IdEstabelecimento = Loja });
        return (new APIBack.Atendimento.ChatRealtimePublisher(hub.Object, conversas.Object,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<APIBack.Atendimento.ChatRealtimePublisher>.Instance, fila), enviados);
    }

    [Fact]
    public async System.Threading.Tasks.Task ConversaEMensagemLevamEsperaPedidoEDono()
    {
        var espera = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var fila = new Moq.Mock<IFilaDoChat>();
        fila.Setup(f => f.ResumoAsync(Conversa, Loja)).ReturnsAsync(new ResumoDaFila
        {
            Id = Conversa, Estado = "em_andamento", IdAgenteAtribuido = 9, AgenteUsuarioId = 3, AgenteNome = "Iara", AguardandoDesde = espera, PedidosAtivos = 2,
        });
        var (publicador, enviados) = Publicador(fila.Object);
        await publicador.ConversaAtualizadaAsync(Conversa, Loja, "assign");
        await publicador.MensagemCriadaAsync(new APIBack.Automation.Models.Message
        {
            Id = Guid.NewGuid(), IdConversa = Conversa, Direcao = APIBack.Automation.Models.DirecaoMensagem.Entrada, Conteudo = "Localização", DataHora = espera,
            Midia = new MidiaGuardada { Tipo = TiposDeMidia.Local, Dados = """{"lat":-18.9,"lng":-48.2,"nome":"Casa"}""" },
        });
        await publicador.MensagemCriadaAsync(new APIBack.Automation.Models.Message
        {
            Id = Guid.NewGuid(), IdConversa = Conversa, Direcao = APIBack.Automation.Models.DirecaoMensagem.Saida, Conteudo = "olha", CriadaPor = "Iara", DataHora = espera,
            Midia = new MidiaGuardada { Tipo = TiposDeMidia.Imagem, Mime = "image/jpeg", Legenda = "olha", Situacao = SituacoesDeMidia.Guardada },
        });

        Assert.Equal(3, enviados.Count);
        Assert.All(enviados, e => Assert.Contains("\"aguardandoDesde\":\"2026-12-02T12:00:00Z\"", e));
        Assert.All(enviados, e => Assert.Contains("\"dono\":{\"idAgente\":9,\"usuarioId\":3,\"nome\":\"Iara\"}", e));
        Assert.All(enviados, e => Assert.Contains("\"pedidosAtivos\":2", e));
        Assert.Contains("\"autor\":\"cliente\"", enviados[1]);
        Assert.Contains("\"local\":{\"Lat\":-18.9", enviados[1]);
        Assert.Contains("\"midia\":null", enviados[1]);
        Assert.Contains("\"autor\":\"humano\"", enviados[2]);
        Assert.Contains("\"legenda\":\"olha\"", enviados[2]);
        Assert.Contains($"/conversas/{Conversa}/mensagens/", enviados[2]);
    }

    [Fact]
    public async System.Threading.Tasks.Task SemFilaOuComFalhaOEventoSaiSemResumo()
    {
        var (semFila, enviados) = Publicador(null);
        await semFila.ConversaAtualizadaAsync(Conversa, Loja, "acao");
        Assert.Contains("\"dono\":null", Assert.Single(enviados));

        var quebrada = new Moq.Mock<IFilaDoChat>();
        quebrada.Setup(f => f.ResumoAsync(Moq.It.IsAny<Guid>(), Moq.It.IsAny<Guid>())).ThrowsAsync(new InvalidOperationException("banco fora"));
        var (comFalha, enviados2) = Publicador(quebrada.Object);
        await comFalha.ConversaAtualizadaAsync(Conversa, Loja, "acao");
        Assert.Contains("\"aguardandoDesde\":null", Assert.Single(enviados2));
    }
}

public sealed class ChatTempoRealPedidoTests
{
    private static APIBack.Model.Tracking.DeliveryOutboxRecord Registro(string evento, string grupo, string payload) =>
        new() { EventId = Guid.NewGuid(), EventName = evento, TargetGroup = grupo, Payload = payload };

    [Fact]
    public void SoPedidoDoGrupoDaLojaAvisaOChat()
    {
        var loja = Guid.NewGuid();
        var grupo = APIBack.Hubs.DeliveryRealtimeEvents.EstablishmentGroup(loja);
        Assert.Equal((loja, 42), APIBack.Services.DeliveryOutboxPublisher.PedidoParaOChat(Registro("delivery.order.updated", grupo, """{"pedidoId":42}""")));
        Assert.Equal((loja, 7), APIBack.Services.DeliveryOutboxPublisher.PedidoParaOChat(Registro("delivery.queue.updated", grupo, """{"pedidoId":"7"}""")));
        Assert.Null(APIBack.Services.DeliveryOutboxPublisher.PedidoParaOChat(Registro("delivery.queue.updated", "session:abc", """{"pedidoId":7}""")));
        Assert.Null(APIBack.Services.DeliveryOutboxPublisher.PedidoParaOChat(Registro("delivery.queue.updated", grupo, """{"pedidoId":null}""")));
        Assert.Null(APIBack.Services.DeliveryOutboxPublisher.PedidoParaOChat(Registro("motoboy.location", grupo, """{"pedidoId":7}""")));
        Assert.Null(APIBack.Services.DeliveryOutboxPublisher.PedidoParaOChat(Registro("delivery.order.updated", grupo, "nao e json")));
    }

    [Fact]
    public void DesdeDescontaAFolgaEFicaEmUtc()
    {
        var desde = new DateTime(2026, 12, 2, 10, 0, 5, DateTimeKind.Utc);
        Assert.Equal(desde.AddSeconds(-5), ConversationsController.DesdeComFolga(desde));
        Assert.Equal(DateTimeKind.Utc, ConversationsController.DesdeComFolga(DateTime.SpecifyKind(desde, DateTimeKind.Unspecified)).Kind);
        Assert.True(ConversationsController.DesdeComFolga(DateTime.MinValue) > DateTime.MinValue);
    }
}
