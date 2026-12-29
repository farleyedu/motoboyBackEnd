using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.AtendimentoZippy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>Direct e comentarios do Instagram: abertura, o que nao recebe resposta, repeticao e pessoa assumindo.</summary>
    public class AtendimentoInstagramTests
    {
        private const string Conta = "17840000000000000", Pessoa = "9000000000000001";

        private sealed class Cenario
        {
            public ConfigZippy Config { get; } = new() { Ligado = true, InstagramLigado = true, CanalId = Guid.NewGuid() };
            public List<ConversaZippy> Conversas { get; } = new();
            public List<MensagemInstagram> Mensagens { get; } = new();
            public List<string> Enviadas { get; } = new();
            public List<string> Publicas { get; } = new();
            public List<string> PorComentario { get; } = new();
            public Mock<IClassificadorZippy> Ia { get; } = new();
            public string? Intencao { get; set; } = APIBack.AtendimentoZippy.Intencao.Fora;
            private readonly Mock<IAtendimentoZippyRepositorio> _repo = new();
            private readonly Mock<IInstagramRepositorio> _msgs = new();
            private readonly Mock<IInstagramApi> _api = new();
            private int _n;

            private static ConversaZippy Copia(ConversaZippy c) => JsonSerializer.Deserialize<ConversaZippy>(JsonSerializer.Serialize(c))!;
            private ConversaZippy Achar(Guid id) => Conversas.Single(c => c.Id == id);

            public Cenario()
            {
                Ia.Setup(i => i.ClassificarAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Intencao);
                _repo.Setup(r => r.ConfigAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => Config);
                _repo.Setup(r => r.NumerosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new[] { new NumeroZippy(Config.CanalId!.Value, "+5534900000042", null) });
                _repo.Setup(r => r.AbertaAsync(Guid.Empty, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid _, string p, CancellationToken _) =>
                    Conversas.Where(c => c.TelefoneChave == p && c.EncerradaEm == null).Select(Copia).FirstOrDefault());
                _repo.Setup(r => r.AbrirAsync(It.IsAny<ConversaZippy>(), It.IsAny<CancellationToken>())).ReturnsAsync((ConversaZippy c, CancellationToken _) => { Conversas.Add(c); return Copia(c); });
                _repo.Setup(r => r.AssumirAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                    .Callback((Guid id, DateTime _, CancellationToken _) => { Achar(id).Estado = EstadoZippy.Humano; Achar(id).Atencao = null; });
                _repo.Setup(r => r.AvisarAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                    .Callback((Guid id, string? a, CancellationToken _) => Achar(id).Atencao = a);
                _repo.Setup(r => r.EncerrarAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                    .Callback((Guid id, DateTime em, CancellationToken _) => { Achar(id).Estado = EstadoZippy.Encerrada; Achar(id).EncerradaEm = em; });
                _repo.Setup(r => r.PassoDoRoboAsync(It.IsAny<ConversaZippy>(), It.IsAny<CancellationToken>())).ReturnsAsync((ConversaZippy c, CancellationToken _) =>
                {
                    if (Achar(c.Id).Estado != EstadoZippy.Robo) return false;
                    c.Atencao ??= Achar(c.Id).Atencao; // o banco usa COALESCE
                    Conversas[Conversas.FindIndex(x => x.Id == c.Id)] = Copia(c);
                    return true;
                });

                _msgs.Setup(m => m.InserirAsync(It.IsAny<MensagemInstagram>(), It.IsAny<CancellationToken>())).ReturnsAsync((MensagemInstagram m, CancellationToken _) =>
                {
                    if (m.Referencia != null && Mensagens.Any(x => x.Referencia == m.Referencia)) return false;
                    Mensagens.Add(m);
                    return true;
                });
                _msgs.Setup(m => m.ExisteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string r, CancellationToken _) => Mensagens.Any(x => x.Referencia == r));
                _msgs.Setup(m => m.ConcluirAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                    .Callback((Guid id, string estado, string? r, CancellationToken _) =>
                    {
                        var i = Mensagens.FindIndex(x => x.Id == id);
                        Mensagens[i] = Mensagens[i] with { Estado = estado, Referencia = r };
                    });
                _msgs.Setup(m => m.EncerradaEmAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((string p, CancellationToken _) => Conversas.Where(c => c.TelefoneChave == p).Max(c => c.EncerradaEm));

                _api.Setup(a => a.NomeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("marina souza");
                _api.Setup(a => a.EnviarAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((string p, string t, CancellationToken _) => { Enviadas.Add(t); return new EnvioInstagram("mid.saida." + Enviadas.Count, p); });
                _api.Setup(a => a.EnviarPorComentarioAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((string _, string t, CancellationToken _) => { PorComentario.Add(t); return new EnvioInstagram("mid.privada." + PorComentario.Count, Pessoa); });
                _api.Setup(a => a.ResponderComentarioAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((string _, string t, CancellationToken _) => { Publicas.Add(t); return true; });
                _api.Setup(a => a.LinkDoPostAsync("m1", It.IsAny<CancellationToken>())).ReturnsAsync("https://instagram.com/p/x");
            }

            private async Task<List<string>> AvisoAsync(string entrada)
            {
                var antes = Enviadas.Count;
                using var doc = JsonDocument.Parse($@"{{""object"":""instagram"",""entry"":[{{""id"":""{Conta}"",{entrada}}}]}}");
                await new AtendimentoInstagramServico(_repo.Object, _msgs.Object, _api.Object, Ia.Object, TimeProvider.System,
                    NullLogger<AtendimentoInstagramServico>.Instance).ReceberAsync(doc.RootElement);
                return Enviadas.Skip(antes).ToList();
            }

            public Task<List<string>> Manda(string texto, string? mid = null, string extra = "") => AvisoAsync(
                $@"""messaging"":[{{""sender"":{{""id"":""{Pessoa}""}},""recipient"":{{""id"":""{Conta}""}},""message"":{{""mid"":""{mid ?? "mid." + ++_n}"",""text"":{JsonSerializer.Serialize(texto)}{extra}}}}}]");

            public Task<List<string>> Eco(string mid) => AvisoAsync(
                $@"""messaging"":[{{""sender"":{{""id"":""{Conta}""}},""recipient"":{{""id"":""{Pessoa}""}},""message"":{{""mid"":""{mid}"",""text"":""oi"",""is_echo"":true}}}}]");

            public Task<List<string>> Reage() => AvisoAsync(
                $@"""messaging"":[{{""sender"":{{""id"":""{Pessoa}""}},""recipient"":{{""id"":""{Conta}""}},""reaction"":{{""mid"":""x"",""action"":""react"",""emoji"":""❤""}}}}]");

            public Task<List<string>> Comenta(string texto, string id = "c1", string de = Pessoa) => AvisoAsync(
                $@"""changes"":[{{""field"":""comments"",""value"":{{""comment_id"":""{id}"",""text"":""{texto}"",""from"":{{""id"":""{de}"",""username"":""marina.burger""}},""media"":{{""id"":""m1""}}}}}}]");

            public ConversaZippy Conversa => Conversas.Last();
        }

        [Fact]
        public async Task Mensagem_direta_recebe_a_mesma_abertura_sem_codigo()
        {
            var c = new Cenario();

            Assert.StartsWith("Oi, Marina! Tudo bem? Aqui é o Farley", Assert.Single(await c.Manda("oi")));
            Assert.Equal((MeioZippy.Instagram, "Direct", "Interessado novo"), (c.Conversa.Meio, c.Conversa.Origem, c.Conversa.Atencao));
        }

        [Fact]
        public async Task Story_com_texto_responde_e_emoji_ou_reacao_nao()
        {
            var c = new Cenario();
            const string story = @",""reply_to"":{""story"":{""id"":""s1"",""url"":""https://x""}}";

            Assert.Empty(await c.Manda("😍🔥", extra: story));
            Assert.Empty(await c.Reage());
            Assert.Empty(c.Conversas);
            Assert.Single(await c.Manda("quanto é?", extra: story));
        }

        [Fact]
        public async Task Mensagem_repetida_recebe_uma_resposta_so()
        {
            var c = new Cenario();

            Assert.Single(await c.Manda("oi", "mid.a"));
            Assert.Empty(await c.Manda("oi", "mid.a"));
            Assert.Equal("Confira se a resposta foi enviada", c.Conversa.Atencao);
        }

        [Fact]
        public async Task Quero_ver_termina_com_o_link_do_WhatsApp_e_o_robo_para()
        {
            var c = new Cenario { Intencao = Intencao.QueroVer };
            await c.Manda("oi");
            await c.Manda("quero ver");
            c.Intencao = Intencao.Conversa;
            await c.Manda("Burger da Marina");

            var fim = await c.Manda("Centro");

            Assert.Equal(2, fim.Count);
            Assert.Contains("https://wa.me/5534900000042?text=", fim[1]);
            Assert.Contains("%23ZIP", fim[1]);
            Assert.Empty(await c.Manda("obrigado"));
        }

        [Fact]
        public async Task Eco_do_nosso_envio_nao_cala_o_robo_e_pessoa_pelo_aplicativo_cala()
        {
            var c = new Cenario();
            await c.Manda("oi");

            await c.Eco("mid.saida.1");
            Assert.Equal(EstadoZippy.Robo, c.Conversa.Estado);

            await c.Eco("mid.do.farley");
            Assert.Equal(EstadoZippy.Humano, c.Conversa.Estado);
            Assert.Empty(await c.Manda("e o preço?"));
        }

        [Fact]
        public async Task Quem_o_Farley_chamou_primeiro_nao_recebe_robo()
        {
            var c = new Cenario();

            await c.Eco("mid.do.farley");

            Assert.Empty(await c.Manda("oi Farley"));
        }

        [Fact]
        public async Task Comentario_ZIP_responde_em_publico_e_uma_vez_no_Direct_e_o_sim_continua()
        {
            var c = new Cenario();

            await c.Comenta("ZIP");
            await c.Comenta("ZIP");

            Assert.Equal("Te chamei no Direct! 🧡", Assert.Single(c.Publicas));
            Assert.Contains("você comentou ZIP", Assert.Single(c.PorComentario));
            Assert.Equal("Comentário ZIP no post https://instagram.com/p/x", c.Conversa.Origem);
            Assert.Empty(c.Enviadas);
            Assert.StartsWith("Boa! Qual o nome", Assert.Single(await c.Manda("sim")));
        }

        [Theory]
        [InlineData("que legal", Pessoa)]
        [InlineData("zipado", Pessoa)]
        [InlineData("ZIP", Conta)]
        public async Task Outro_comentario_nao_recebe_nada(string texto, string de)
        {
            var c = new Cenario();

            await c.Comenta(texto, de: de);

            Assert.Empty(c.Publicas);
            Assert.Empty(c.PorComentario);
            Assert.Empty(c.Conversas);
        }

        [Fact]
        public async Task Desligado_nao_faz_nada()
        {
            var c = new Cenario();
            c.Config.InstagramLigado = false;

            Assert.Empty(await c.Manda("oi"));
            await c.Comenta("zip");
            Assert.Empty(c.Conversas);
        }

        [Fact]
        public async Task Depois_de_SAIR_um_obrigado_nao_reinicia_o_robo()
        {
            var c = new Cenario();
            await c.Manda("oi");
            await c.Manda("SAIR");

            Assert.Empty(await c.Manda("valeu"));
            Assert.Equal(("Voltou a escrever", EstadoZippy.Humano), (c.Conversa.Atencao, c.Conversa.Estado));
        }

        [Fact]
        public void So_aceita_aviso_assinado_com_o_segredo_do_app()
        {
            var cred = new InstagramCredenciais(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Instagram:AppSecret"] = "s" }).Build());
            var corpo = Encoding.UTF8.GetBytes("{}");
            var certa = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes("s"), corpo)).ToLowerInvariant();

            Assert.True(cred.AssinaturaValida(certa, corpo));
            Assert.False(cred.AssinaturaValida(certa, Encoding.UTF8.GetBytes("{ }")));
            Assert.False(cred.AssinaturaValida(null, corpo));
        }
    }
}
