using System;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using APIBack.GestaoMensagens;
using Microsoft.Extensions.Logging;

namespace APIBack.AtendimentoZippy
{
    public interface IAtendimentoInstagram
    {
        /// <summary>Um aviso da Meta (corpo do webhook ja com a assinatura conferida).</summary>
        Task ReceberAsync(JsonElement corpo, CancellationToken ct = default);
    }

    /// <summary>
    /// Direct e comentarios do perfil da Zippy. Mesmas respostas do WhatsApp; nunca passa por loja. Pode receber o mesmo aviso
    /// mais de uma vez: a referencia unica da mensagem garante uma resposta so.
    /// </summary>
    public sealed class AtendimentoInstagramServico(IAtendimentoZippyRepositorio repo, IInstagramRepositorio mensagens, IInstagramApi api,
        IClassificadorZippy ia, TimeProvider relogio, ILogger<AtendimentoInstagramServico> logger) : IAtendimentoInstagram
    {
        // Um de cada vez: o eco da nossa resposta so e lido depois que o id dela foi gravado.
        // ponytail: trava de um processo so; com mais de uma instancia no ar, trocar por trava no banco.
        private static readonly SemaphoreSlim Vez = new(1, 1);
        private static readonly Regex PalavraZip = new(@"(?<![\p{L}\p{N}_])zip(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

        public static bool ComentouZip(string? texto) => texto != null && PalavraZip.IsMatch(texto);
        /// <summary>So emoji ou pontuacao (inclui a reacao rapida a um story): nao e pedido de atendimento.</summary>
        public static bool SoEmoji(string texto) => !texto.Any(char.IsLetterOrDigit);

        private static JsonElement? No(JsonElement e, string nome) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) ? v : null;
        private static string? Texto(JsonElement? e, string nome) =>
            e is { } o && No(o, nome) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
        private static bool Marcado(JsonElement e, string nome) => No(e, nome) is { ValueKind: JsonValueKind.True };
        private static JsonElement[] Lista(JsonElement e, string nome) =>
            No(e, nome) is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray().ToArray() : Array.Empty<JsonElement>();

        public async Task ReceberAsync(JsonElement corpo, CancellationToken ct = default)
        {
            if (Texto(corpo, "object") != "instagram") return;
            var cfg = await repo.ConfigAsync(ct);
            if (cfg is not { InstagramLigado: true }) return;

            await Vez.WaitAsync(ct);
            try
            {
                foreach (var entrada in Lista(corpo, "entry"))
                {
                    var conta = Texto(entrada, "id") ?? "";
                    foreach (var evento in Lista(entrada, "messaging")) await MensagemAsync(cfg, evento, ct);
                    foreach (var mudanca in Lista(entrada, "changes"))
                        if (Texto(mudanca, "field") == "comments" && No(mudanca, "value") is { } valor) await ComentarioAsync(cfg, conta, valor, ct);
                }
            }
            finally { Vez.Release(); }
        }

        private async Task MensagemAsync(ConfigZippy cfg, JsonElement evento, CancellationToken ct)
        {
            // Reacao, visto e afins nao tem "message".
            if (No(evento, "message") is not { } m || Marcado(m, "is_deleted") || Marcado(m, "is_self")) return;
            var mid = Texto(m, "mid");
            var eco = Marcado(m, "is_echo");
            var pessoa = Texto(No(evento, eco ? "recipient" : "sender"), "id");
            if (mid == null || pessoa == null) return;

            var texto = Texto(m, "text");
            if (eco) { await RespondeuPeloAppAsync(pessoa, mid, texto, ct); return; }
            // Marcaram o perfil num story: nao e pedido de atendimento.
            if (texto == null && Lista(m, "attachments").Any(a => Texto(a, "type") == "story_mention")) return;
            var soEmoji = texto != null && SoEmoji(texto);

            var conversa = await AbertaAsync(pessoa, ct);
            if (conversa == null)
            {
                if (soEmoji || await mensagens.ExisteAsync(mid, ct)) return;
                // Encerrou sozinha em 24 h: volta a mesma conversa, com o robo ou a pessoa que estava nela.
                conversa = await repo.ReabrirAsync(Guid.Empty, pessoa, null, Agora, Agora - RegrasZippy.Parada, ct);
            }
            else await repo.TocarAsync(conversa.Id, Agora, ct);
            if (conversa == null)
            {
                var encerrada = await mensagens.EncerradaEmAsync(pessoa, ct);
                // Acabou de encerrar: um "obrigado" nao faz o robo recomecar. Pedir pelo ZIP, sim.
                var voltou = encerrada is { } quando && Agora - quando < RegrasZippy.Parada && !ComentouZip(texto);
                conversa = await repo.AbrirAsync(Nova(pessoa, await api.NomeAsync(pessoa, ct), "Direct", voltou ? "Voltou a escrever" : "Interessado novo",
                    voltou ? EstadoZippy.Humano : EstadoZippy.Robo), ct);
            }

            // Ja registrada = a Meta entregou de novo: nunca responde duas vezes, mas a Gestao confere.
            if (!await mensagens.InserirAsync(Registro(conversa, "entrada", texto ?? "[áudio, imagem ou arquivo]", "recebida", mid), ct))
            {
                await repo.AvisarAsync(conversa.Id, "Confira se a resposta foi enviada", ct);
                return;
            }
            if (soEmoji) return;

            if (conversa.Estado != EstadoZippy.Robo)
            {
                if (RegrasZippy.PediuSair(texto)) await repo.EncerrarAsync(conversa.Id, Agora, ct);
                else await repo.AvisarAsync(conversa.Id, conversa.Atencao ?? "Mensagem sem resposta", ct);
                return;
            }

            var passo = await RegrasZippy.DecidirComIaAsync(cfg, conversa, texto, ia, ct);
            RegrasZippy.Aplicar(conversa, passo, Agora);
            if (!await repo.PassoDoRoboAsync(conversa, ct)) return;

            var respostas = passo.Respostas.ToList();
            // Ao passar para o Farley, a pessoa pode escolher seguir no WhatsApp.
            if (passo.Atencao is "Quer ver funcionando" or "Quer falar com você" && await ContinuarAsync(cfg, ct) is { } convite) respostas.Add(convite);
            foreach (var resposta in respostas)
                if (!await ResponderAsync(conversa, resposta, t => api.EnviarAsync(pessoa, t, ct), ct)) break;
        }

        private async Task ComentarioAsync(ConfigZippy cfg, string conta, JsonElement valor, CancellationToken ct)
        {
            var id = Texto(valor, "comment_id") ?? Texto(valor, "id");
            var de = No(valor, "from");
            var pessoa = Texto(de, "id");
            var texto = Texto(valor, "text");
            if (id == null || pessoa == null || pessoa == conta || !ComentouZip(texto) || await mensagens.ExisteAsync(id, ct)) return;

            if (await AbertaAsync(pessoa, ct) == null) await repo.ReabrirAsync(Guid.Empty, pessoa, null, Agora, Agora - RegrasZippy.Parada, ct);
            var media = Texto(No(valor, "media"), "id");
            var post = media == null ? "" : " no post " + (await api.LinkDoPostAsync(media, ct) ?? media);
            var usuario = Texto(de, "username");
            var conversa = await AbertaAsync(pessoa, ct)
                ?? await repo.AbrirAsync(Nova(pessoa, usuario == null ? null : "@" + usuario, "Comentário ZIP" + post, "Interessado novo", EstadoZippy.Robo), ct);
            if (!await mensagens.InserirAsync(Registro(conversa, "entrada", $"Comentou{post}: {texto}", "recebida", id, comentario: true), ct)) return;

            if (!await api.ResponderComentarioAsync(id, cfg.Texto(TextosZippy.ComentarioPublico), ct))
                await repo.AvisarAsync(conversa.Id, "A resposta no comentário não foi enviada", ct);
            if (conversa.Estado != EstadoZippy.Robo)
            {
                await repo.AvisarAsync(conversa.Id, "Comentou ZIP de novo", ct);
                return;
            }

            // So continua se a pessoa responder; "sim" ja leva a demonstracao.
            conversa.Etapa = EtapaZippy.ConviteDemo;
            if (!await repo.PassoDoRoboAsync(conversa, ct)) return;
            string? destinatario = null;
            await ResponderAsync(conversa, cfg.Texto(TextosZippy.ComentarioDirect), async t =>
            {
                var envio = await api.EnviarPorComentarioAsync(id, t, ct);
                destinatario = envio?.DestinatarioId;
                return envio;
            }, ct);
            // A resposta da pessoa chega com o id que a Meta devolveu aqui.
            if (destinatario != null && destinatario != pessoa) await mensagens.TrocarPessoaAsync(conversa.Id, destinatario, ct);
        }

        /// <summary>Eco que nao e nosso = alguem escreveu pelo aplicativo do Instagram: o robo se cala.</summary>
        private async Task RespondeuPeloAppAsync(string pessoa, string mid, string? texto, CancellationToken ct)
        {
            if (await mensagens.ExisteAsync(mid, ct)) return;
            if (await AbertaAsync(pessoa, ct) == null) await repo.ReabrirAsync(Guid.Empty, pessoa, null, Agora, Agora - RegrasZippy.Parada, ct);
            // Sem conversa aberta, abre ja com uma pessoa: o robo nao cumprimenta quem o Farley chamou.
            var conversa = await AbertaAsync(pessoa, ct)
                ?? await repo.AbrirAsync(Nova(pessoa, await api.NomeAsync(pessoa, ct), "Direct", null, EstadoZippy.Humano), ct);
            await mensagens.InserirAsync(Registro(conversa, "saida", texto ?? "[áudio, imagem ou arquivo]", "enviado", mid, autor: 0), ct);
            await repo.AssumirAsync(conversa.Id, Agora, ct);
        }

        private async Task<ConversaZippy?> AbertaAsync(string pessoa, CancellationToken ct)
        {
            var aberta = await repo.AbertaAsync(Guid.Empty, pessoa, ct);
            if (aberta == null || Agora - aberta.UltimaMensagemEm <= RegrasZippy.Parada) return aberta;
            await repo.EncerrarAsync(aberta.Id, Agora, ct);
            return null;
        }

        private ConversaZippy Nova(string pessoa, string? nome, string origem, string? atencao, string estado) => new()
        {
            Id = Guid.NewGuid(), Meio = MeioZippy.Instagram, CanalId = Guid.Empty, TelefoneChave = pessoa, TelefoneE164 = "", NomePerfil = nome,
            Origem = origem, Atencao = atencao, Estado = estado, UltimaMensagemEm = Agora, CriadoEm = Agora
        };

        private MensagemInstagram Registro(ConversaZippy c, string direcao, string texto, string estado, string? referencia, bool comentario = false, int? autor = null) =>
            new(Guid.NewGuid(), c.Id, direcao, texto, estado, autor, referencia, comentario, Agora);

        private async Task<string?> ContinuarAsync(ConfigZippy cfg, CancellationToken ct)
        {
            var numero = (await repo.NumerosAsync(ct)).FirstOrDefault(n => n.CanalId == cfg.CanalId)?.Numero;
            if (!cfg.Ligado || numero == null) return null; // sem o robo do WhatsApp ligado o #ZIP nao chegaria a ninguem
            var link = $"https://wa.me/{new string(numero.Where(char.IsDigit).ToArray())}?text={Uri.EscapeDataString("Oi! Vim do Instagram e quero conhecer a ZippyGo. #ZIP")}";
            return cfg.Texto(TextosZippy.Continuar).Replace("{link}", link);
        }

        private async Task<bool> ResponderAsync(ConversaZippy c, string texto, Func<string, Task<EnvioInstagram?>> enviar, CancellationToken ct)
        {
            var m = Registro(c, "saida", texto, EstadoMensagem.Enviando, null);
            await mensagens.InserirAsync(m, ct);
            var envio = await enviar(texto);
            await mensagens.ConcluirAsync(m.Id, envio == null ? EstadoMensagem.Falhou : EstadoMensagem.Enviado, envio?.MensagemId, ct);
            if (envio != null) return true;
            logger.LogWarning("[zippy.ig] ev=resposta_falhou conversa={Conversa}", c.Id);
            await repo.AvisarAsync(c.Id, "A resposta automática não foi enviada", ct);
            return false;
        }
    }
}
