using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.GestaoMensagens;

namespace APIBack.AtendimentoZippy
{
    public sealed class ZippyPainelException(int http, string mensagem) : Exception(mensagem)
    {
        public int Http { get; } = http;
    }

    public sealed record TextoDto(string Chave, string Padrao, string Atual);
    public sealed record ConfigDto(bool Ligado, Guid? CanalId, bool OfertaLigada, int Vagas, IReadOnlyList<TextoDto> Textos, IReadOnlyList<NumeroZippy> Numeros,
        bool InstagramLigado, bool InstagramPronto);
    public sealed record SalvarConfigBody(bool Ligado, Guid? CanalId, bool OfertaLigada, int Vagas, Dictionary<string, string>? Textos, bool? InstagramLigado = null);
    public sealed record DetalheDto(ConversaZippy Conversa, IReadOnlyList<MensagemZippy> Mensagens, DateTime? JanelaAte);
    public sealed record ResponderBody(string? Texto);
    /// <summary>Avisos = "conversa:motivo" de cada pendencia; um novo na lista e o que faz a Gestao avisar na tela.</summary>
    public sealed record ResumoDto(int Atencao, IReadOnlyList<string> Avisos);

    /// <summary>O que a loja que vende ve e faz nas conversas dela. Loja nula = a da Zippy. Quem chama ja conferiu a permissao; aqui nada sai da loja pedida.</summary>
    public interface IAtendimentoZippyPainel
    {
        Task<ConfigDto> ConfigAsync(Guid? loja, CancellationToken ct);
        Task<ConfigDto> SalvarAsync(Guid? loja, SalvarConfigBody body, int usuarioId, CancellationToken ct);
        Task<IReadOnlyList<ConversaZippy>> ListarAsync(Guid? loja, CancellationToken ct);
        Task<ResumoDto> ResumoAsync(Guid? loja, CancellationToken ct);
        Task<DetalheDto> DetalheAsync(Guid? loja, Guid id, CancellationToken ct);
        Task<DetalheDto> ResponderAsync(Guid? loja, Guid id, string? texto, int usuarioId, CancellationToken ct);
        Task<DetalheDto> EncerrarAsync(Guid? loja, Guid id, CancellationToken ct);
        Task<DetalheDto> VistaAsync(Guid? loja, Guid id, CancellationToken ct);
    }

    public sealed class AtendimentoZippyPainel(IAtendimentoZippyRepositorio repo, IGestaoMensagensStore mensagens, IGestaoEnviadorMeta meta,
        ICanalRepository canais, TimeProvider relogio, IInstagramRepositorio direct, IInstagramApi instagram,
        InstagramCredenciais credenciais) : IAtendimentoZippyPainel
    {
        private const int MaximoTexto = 900;

        private Task<ConfigZippy?> DaLojaAsync(Guid? loja, CancellationToken ct) => loja is { } l ? repo.ConfigDaLojaAsync(l, ct) : repo.ConfigAsync(ct);

        private Task<IReadOnlyList<NumeroZippy>> NumerosAsync(Guid? loja, CancellationToken ct) => loja is { } l ? repo.NumerosDaLojaAsync(l, ct) : repo.NumerosAsync(ct);

        private async Task<ConfigZippy> CarregarAsync(Guid? loja, CancellationToken ct) =>
            await DaLojaAsync(loja, ct) ?? throw new ZippyPainelException(503, "O atendimento ainda não foi instalado no servidor.");

        public async Task<ConfigDto> ConfigAsync(Guid? loja, CancellationToken ct) => await MontarAsync(await CarregarAsync(loja, ct), ct);

        private async Task<ConfigDto> MontarAsync(ConfigZippy c, CancellationToken ct) => new(c.Ligado, c.CanalId, c.OfertaLigada, c.Vagas,
            TextosZippy.PadraoDe(c.LojaId).Keys.Where(k => c.VendasNoAr || !TextosZippy.SoComVenda.Contains(k)).Select(k => new TextoDto(k, c.Padrao(k), c.Texto(k))).ToList(),
            await NumerosAsync(c.LojaId, ct), c.InstagramLigado, c.LojaId == null && credenciais.Prontas);

        public async Task<ConfigDto> SalvarAsync(Guid? loja, SalvarConfigBody body, int usuarioId, CancellationToken ct)
        {
            var atual = await CarregarAsync(loja, ct);
            if (body.Vagas is < 0 or > 10000) throw new ZippyPainelException(400, "Número de vagas inválido.");
            if (body.Ligado && body.CanalId == null) throw new ZippyPainelException(400, "Escolha o número antes de ligar.");
            if (body.CanalId is { } escolhido && escolhido != atual.CanalId && (await NumerosAsync(loja, ct)).All(n => n.CanalId != escolhido))
                throw new ZippyPainelException(400, loja == null ? "Esse número não pode ser usado pela Zippy." : "Escolha um número conectado a esta loja.");
            if (body.CanalId is { } numero && await repo.ConfigDoCanalAsync(numero, ct) is { } dono && dono.LojaId != loja)
                throw new ZippyPainelException(409, "Esse número já atende outra loja.");

            var instagramLigado = loja == null && (body.InstagramLigado ?? atual.InstagramLigado);
            if (instagramLigado && !atual.InstagramLigado && !credenciais.Prontas)
                throw new ZippyPainelException(400, "Falta conectar o Instagram no servidor antes de ligar.");

            var textos = new Dictionary<string, string>(atual.Textos);
            foreach (var (chave, valor) in body.Textos ?? new())
            {
                if (!TextosZippy.PadraoDe(loja).ContainsKey(chave)) throw new ZippyPainelException(400, "Texto desconhecido.");
                var limpo = (valor ?? "").Replace("\r\n", "\n").Trim();
                if (limpo.Length > MaximoTexto) throw new ZippyPainelException(400, $"Cada texto pode ter até {MaximoTexto} letras.");
                if (limpo.Length == 0 || limpo == atual.Padrao(chave)) textos.Remove(chave);
                else textos[chave] = limpo;
            }

            var novo = new ConfigZippy
            {
                LojaId = loja, Ligado = body.Ligado, InstagramLigado = instagramLigado, CanalId = body.CanalId, OfertaLigada = body.OfertaLigada, Vagas = body.Vagas, Textos = textos,
                // Quem salvou primeiro e o responsavel pelos interessados no CRM.
                ResponsavelUsuarioId = atual.ResponsavelUsuarioId ?? usuarioId
            };
            await repo.SalvarConfigAsync(novo, usuarioId, ct);
            return await MontarAsync(novo, ct);
        }

        public Task<IReadOnlyList<ConversaZippy>> ListarAsync(Guid? loja, CancellationToken ct) => repo.ListarAsync(loja, ct);

        public async Task<ResumoDto> ResumoAsync(Guid? loja, CancellationToken ct)
        {
            if (await DaLojaAsync(loja, ct) == null) return new(0, Array.Empty<string>());
            var avisos = (await repo.ListarAsync(loja, ct)).Where(c => c.Atencao != null).Select(c => $"{c.Id}:{c.Atencao}").ToList();
            return new(avisos.Count, avisos);
        }

        private async Task<ConversaZippy> AcharAsync(Guid? loja, Guid id, CancellationToken ct) =>
            await repo.ObterAsync(id, ct) is { } c && c.LojaId == loja ? c : throw new ZippyPainelException(404, "Conversa não encontrada.");

        private async Task<DetalheDto> MontarAsync(ConversaZippy c, CancellationToken ct)
        {
            if (c.Meio == MeioZippy.Instagram)
            {
                var historico = await direct.HistoricoAsync(c.TelefoneChave, ct);
                // Comentario nao abre a janela: so o que a pessoa mandou no Direct.
                var recebida = historico.LastOrDefault(m => m.Direcao == DirecaoMensagem.Entrada && !m.Comentario);
                return new DetalheDto(c, historico.Select(m => new MensagemZippy(m.Id, m.Direcao, m.Texto, m.Estado, m.Direcao == DirecaoMensagem.Saida && m.AutorUsuarioId == null, m.CriadoEm)).ToList(),
                    Janela(recebida?.CriadoEm));
            }
            var lista = await repo.MensagensAsync(c, ct);
            var ultima = lista.LastOrDefault(m => m.Direcao == DirecaoMensagem.Entrada);
            return new DetalheDto(c, lista, Janela(ultima?.CriadoEm));
        }

        private DateTime? Janela(DateTime? ultimaEntrada) => GestaoMensagensRegras.JanelaAte(
            ultimaEntrada is { } em ? new DateTimeOffset(DateTime.SpecifyKind(em, DateTimeKind.Utc)) : null, relogio.GetUtcNow())?.UtcDateTime;

        private async Task<DetalheDto> ResponderNoDirectAsync(ConversaZippy c, string texto, int usuarioId, CancellationToken ct)
        {
            if (System.Text.Encoding.UTF8.GetByteCount(texto) > 1000) throw new ZippyPainelException(400, "Mensagem longa demais para o Instagram. Divida em duas.");
            var m = new MensagemInstagram(Guid.NewGuid(), c.Id, DirecaoMensagem.Saida, texto, EstadoMensagem.Enviando, usuarioId, null, false, relogio.GetUtcNow().UtcDateTime);
            await direct.InserirAsync(m, ct);
            await repo.AssumirAsync(c.Id, m.CriadoEm, ct);
            var envio = await instagram.EnviarAsync(c.TelefoneChave, texto, ct);
            await direct.ConcluirAsync(m.Id, envio == null ? EstadoMensagem.Falhou : EstadoMensagem.Enviado, envio?.MensagemId, ct);
            if (envio == null) throw new ZippyPainelException(502, "O Instagram não confirmou o envio. Tente de novo.");
            return await DetalheAsync(c.LojaId, c.Id, ct);
        }

        public async Task<DetalheDto> DetalheAsync(Guid? loja, Guid id, CancellationToken ct) => await MontarAsync(await AcharAsync(loja, id, ct), ct);

        public async Task<DetalheDto> ResponderAsync(Guid? loja, Guid id, string? texto, int usuarioId, CancellationToken ct)
        {
            var c = await AcharAsync(loja, id, ct);
            if (c.EncerradaEm != null) throw new ZippyPainelException(409, "Esta conversa foi encerrada. Ela volta se a pessoa usar o link de novo.");
            var limpo = (texto ?? "").Trim();
            if (limpo.Length is 0 or > 4000) throw new ZippyPainelException(400, "Escreva a mensagem.");
            if ((await MontarAsync(c, ct)).JanelaAte == null)
                throw new ZippyPainelException(409, c.Meio == MeioZippy.Instagram
                    ? "Só dá para responder por aqui até 24 horas depois da última mensagem no Direct. Use o aplicativo do Instagram."
                    : "Passaram 24 horas da última mensagem. O WhatsApp só deixa responder depois que a pessoa escrever de novo.");
            if (c.Meio == MeioZippy.Instagram) return await ResponderNoDirectAsync(c, limpo, usuarioId, ct);
            var canal = await canais.ObterAsync(c.CanalId);
            if (canal == null || canal.Status == StatusCanal.Inativo) throw new ZippyPainelException(409, "O número está desconectado.");

            var m = new MensagemRegistro
            {
                Id = Guid.NewGuid(), Direcao = DirecaoMensagem.Saida, Via = ViaMensagem.Painel, CanalId = c.CanalId,
                AlvoTipo = c.OportunidadeId.HasValue ? "oportunidade" : null, OportunidadeId = c.OportunidadeId,
                TelefoneE164 = c.TelefoneE164, TelefoneChave = c.TelefoneChave, AutorUsuarioId = usuarioId, Texto = limpo,
                Estado = EstadoMensagem.Enviando, CriadoEm = relogio.GetUtcNow()
            };
            await mensagens.InserirAsync(m, ct);

            // Uma pessoa assumiu: o robo se cala mesmo que o envio falhe.
            await repo.AssumirAsync(id, relogio.GetUtcNow().UtcDateTime, ct);

            var wamid = await meta.EnviarTextoAsync(AtendimentoZippyServico.CanalDe(canal), c.TelefoneE164, limpo, ct);
            m.Estado = string.IsNullOrWhiteSpace(wamid) ? EstadoMensagem.Falhou : EstadoMensagem.Enviado;
            if (m.Estado == EstadoMensagem.Enviado) { m.ReferenciaExterna = wamid; m.EnviadoEm = relogio.GetUtcNow(); }
            else m.ErroCodigo = "SEM_CONFIRMACAO_META";
            await mensagens.AtualizarAsync(m, EstadoMensagem.Enviando, ct);
            if (m.Estado == EstadoMensagem.Falhou) throw new ZippyPainelException(502, "O WhatsApp não confirmou o envio. Tente de novo.");
            return await DetalheAsync(loja, id, ct);
        }

        public async Task<DetalheDto> EncerrarAsync(Guid? loja, Guid id, CancellationToken ct)
        {
            var c = await AcharAsync(loja, id, ct);
            if (c.EncerradaEm == null)
            {
                await repo.EncerrarAsync(id, relogio.GetUtcNow().UtcDateTime, ct);
                await repo.AvisarAsync(id, null, ct);
            }
            return await DetalheAsync(loja, id, ct);
        }

        public async Task<DetalheDto> VistaAsync(Guid? loja, Guid id, CancellationToken ct)
        {
            await AcharAsync(loja, id, ct);
            await repo.AvisarAsync(id, null, ct);
            return await DetalheAsync(loja, id, ct);
        }
    }
}
