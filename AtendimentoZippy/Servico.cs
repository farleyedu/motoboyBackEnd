using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Relacionamento;
using APIBack.Atendimento;
using APIBack.ComprasZippy;
using APIBack.DTOs.CRM;
using APIBack.GestaoMensagens;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using Microsoft.Extensions.Logging;
using R = APIBack.Acompanhamento.Relacionamento.RelacionamentoRegras;
using Telefone = APIBack.GestaoMensagens.GestaoMensagensRegras;

namespace APIBack.AtendimentoZippy
{
    public interface IAtendimentoZippy
    {
        /// <summary>No INGRESSO, antes de existir loja: esta mensagem deste numero e da Zippy? Se for, ja abre/mantem a conversa.</summary>
        Task<bool> EhDaZippyAsync(Guid canalId, JsonElement mensagem, JsonElement contatos, CancellationToken ct = default);
        /// <summary>No worker: grava a entrada e responde (no maximo uma vez por wamid).</summary>
        Task ReceberAsync(CanalWhatsapp canal, JsonElement mensagem, JsonElement contatos, CancellationToken ct = default);
        /// <summary>Resposta pelo app WhatsApp Business (coexistencia): o robo se cala.</summary>
        Task PessoaRespondeuPeloAppAsync(Guid canalId, string destino, CancellationToken ct = default);
    }

    public sealed class AtendimentoZippyServico : IAtendimentoZippy, ILinkDaCompra
    {
        private readonly IAtendimentoZippyRepositorio _repo;
        private readonly IGestaoMensagensStore _mensagens;
        private readonly IGestaoEnviadorMeta _meta;
        private readonly IClassificadorZippy _ia;
        private readonly ILeadStore _leads;
        private readonly IGestaoMarcos _marcos;
        private readonly TimeProvider _relogio;
        private readonly ILogger<AtendimentoZippyServico> _logger;
        private readonly ICriacaoDeLoja? _lojas;
        private readonly IChaveDasVendas? _vendas;
        private readonly ICanalRepository? _canais;

        public AtendimentoZippyServico(IAtendimentoZippyRepositorio repo, IGestaoMensagensStore mensagens, IGestaoEnviadorMeta meta, IClassificadorZippy ia,
            ILeadStore leads, IGestaoMarcos marcos, TimeProvider relogio, ILogger<AtendimentoZippyServico> logger,
            ICriacaoDeLoja? lojas = null, IChaveDasVendas? vendas = null, ICanalRepository? canais = null)
        {
            _canais = canais;
            _lojas = lojas;
            // A mesma chave que liga as vendas: desligada, o robo segue combinando a demonstracao com uma pessoa.
            _vendas = vendas;
            _repo = repo;
            _mensagens = mensagens;
            _meta = meta;
            _ia = ia;
            _leads = leads;
            _marcos = marcos;
            _relogio = relogio;
            _logger = logger;
        }

        private DateTime Agora => _relogio.GetUtcNow().UtcDateTime;

        private static string? Texto(JsonElement e, string nome) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static string? NomeDoPerfil(JsonElement contatos, string de)
        {
            if (contatos.ValueKind != JsonValueKind.Array) return null;
            foreach (var c in contatos.EnumerateArray())
                if (Texto(c, "wa_id") == de && c.TryGetProperty("profile", out var p)) return Texto(p, "name");
            return null;
        }

        private async Task<ConfigZippy?> ConfigDoCanalAsync(Guid canalId, CancellationToken ct)
        {
            var cfg = await _repo.ConfigDoCanalAsync(canalId, ct);
            if (cfg != null) cfg.VendaLigada = cfg.LojaId == null && _lojas != null && _vendas != null && await _vendas.LigadaAsync(ct);
            return cfg;
        }

        public async Task<bool> EhDaZippyAsync(Guid canalId, JsonElement mensagem, JsonElement contatos, CancellationToken ct = default)
        {
            var cfg = await ConfigDoCanalAsync(canalId, ct);
            if (cfg?.CanalId != canalId) return false;
            var de = Texto(mensagem, "from");
            var chave = Telefone.ChaveTelefone(de);
            if (de == null || chave == null) return false;

            var aberta = await _repo.AbertaAsync(canalId, chave, ct);
            // Parada demais, ou o numero mudou de loja: a conversa antiga nao passa para a nova.
            if (aberta != null && (Agora - aberta.UltimaMensagemEm > RegrasZippy.Parada || aberta.LojaId != cfg.LojaId))
            {
                await _repo.EncerrarAsync(aberta.Id, Agora, ct);
                aberta = null;
            }

            if (aberta == null)
            {
                // Encerrou sozinha em 24 h e a pessoa voltou: a mesma conversa continua, com ou sem o #ZIP. Reenvio antigo da Meta nao reabre.
                if (!(Texto(mensagem, "id") is { } repetida && await _repo.JaRecebidaAsync(repetida, ct))
                    && await _repo.ReabrirAsync(canalId, chave, cfg.LojaId, Agora, Agora - RegrasZippy.Parada, ct) != null) return true;
                if (!cfg.Ligado || !RegrasZippy.Entra(mensagem)) return false;
                // Reenvio de um #ZIP antigo nao reabre a conversa que a pessoa ou a Gestao encerrou.
                if (Texto(mensagem, "id") is { } wamid && await _repo.JaRecebidaAsync(wamid, ct)) return true;
                await AbrirNovaAsync(cfg, canalId, de, chave, mensagem, contatos, ct);
                return true;
            }

            // Usou o link de novo e nenhuma pessoa respondeu ainda: recomeca do zero, em vez de ficar preso esperando a equipe.
            // Reenvio da Meta nao conta, e conversa que alguem ja assumiu nao e interrompida.
            if (aberta is { Estado: EstadoZippy.Humano, Etapa: EtapaZippy.Fim } && cfg.Ligado && RegrasZippy.Entra(mensagem)
                && !await _repo.PessoaRespondeuAsync(canalId, chave, aberta.CriadoEm, ct)
                && !(Texto(mensagem, "id") is { } id && await _repo.JaRecebidaAsync(id, ct)))
            {
                await _repo.EncerrarAsync(aberta.Id, Agora, ct);
                await AbrirNovaAsync(cfg, canalId, de, chave, mensagem, contatos, ct);
                return true;
            }

            await _repo.TocarAsync(aberta.Id, Agora, ct);
            return true;
        }

        private async Task<ConversaZippy> AbrirNovaAsync(ConfigZippy cfg, Guid canalId, string de, string chave, JsonElement mensagem, JsonElement contatos, CancellationToken ct)
        {
            var nova = Nova(canalId, de, chave, mensagem, contatos);
            nova.LojaId = cfg.LojaId;
            // O que a pessoa ja contou nao e perguntado de novo, e quem ja tem demonstracao recebe a mesma.
            if (cfg.VendaLigada && await _repo.UltimaAsync(canalId, chave, cfg.LojaId, ct) is { } antes)
                (nova.Negocio, nova.Bairro, nova.Vende, nova.Email, nova.DemonstracaoCodigo) =
                    (antes.Negocio, antes.Bairro, antes.Vende, antes.Email, antes.DemonstracaoCodigo);
            return await _repo.AbrirAsync(nova, ct);
        }

        private ConversaZippy Nova(Guid canalId, string de, string chave, JsonElement mensagem, JsonElement contatos)
        {
            var (origem, anuncio) = RegrasZippy.Origem(mensagem);
            return new ConversaZippy
            {
                Id = Guid.NewGuid(), CanalId = canalId, TelefoneChave = chave, TelefoneE164 = "+" + de.TrimStart('+'), NomePerfil = NomeDoPerfil(contatos, de),
                Origem = origem, AnuncioId = anuncio, Atencao = "Interessado novo", UltimaMensagemEm = Agora, CriadoEm = Agora
            };
        }

        public async Task ReceberAsync(CanalWhatsapp canal, JsonElement mensagem, JsonElement contatos, CancellationToken ct = default)
        {
            var de = Texto(mensagem, "from");
            var wamid = Texto(mensagem, "id");
            var chave = Telefone.ChaveTelefone(de);
            if (de == null || chave == null || wamid == null || Texto(mensagem, "type") == "reaction") return;

            var cfg = await ConfigDoCanalAsync(canal.Id, ct) ?? await _repo.ConfigAsync(ct) ?? throw new InvalidOperationException("Atendimento da Zippy sem configuracao.");
            var conversa = await _repo.AbertaAsync(canal.Id, chave, ct);
            if (conversa == null)
            {
                // Encerrou entre o ingresso e o processamento: so volta com #ZIP ou anuncio.
                if (!RegrasZippy.Entra(mensagem)) return;
                conversa = await AbrirNovaAsync(cfg, canal.Id, de, chave, mensagem, contatos, ct);
            }

            await GarantirLeadAsync(cfg, conversa, ct);

            var texto = RegrasZippy.TextoDe(mensagem);
            var entrada = Registro(conversa, DirecaoMensagem.Entrada, texto ?? "[áudio, imagem ou arquivo]", EstadoMensagem.Recebida);
            entrada.ReferenciaExterna = wamid;
            // Ja registrada = nova tentativa depois de uma falha no meio: nunca responde duas vezes, mas a Gestao confere.
            if (!await _mensagens.InserirAsync(entrada, ct))
            {
                await _repo.AvisarAsync(conversa.Id, RegrasZippy.ConfiraEnvio, ct);
                return;
            }
            await MarcoAsync(conversa, "recebida", wamid, ct);

            if (conversa.Estado == EstadoZippy.Robo && await _repo.PessoaRespondeuAsync(canal.Id, chave, conversa.CriadoEm, ct))
            {
                conversa.Estado = EstadoZippy.Humano;
                await _repo.AssumirAsync(conversa.Id, Agora, ct);
            }

            // O numero passou para outra loja no meio: o robo dela nao fala nesta conversa.
            if (conversa.Estado != EstadoZippy.Robo || !cfg.Ligado || conversa.LojaId != cfg.LojaId)
            {
                if (RegrasZippy.PediuSair(texto)) await _repo.EncerrarAsync(conversa.Id, Agora, ct);
                // O link sai mesmo com uma pessoa na conversa: foi pedido pelo botao. Outra mensagem no meio nao apaga o pedido.
                else if (cfg.Ligado && RegrasZippy.PedeLinkDaCompra(cfg, conversa, texto)) await _repo.AvisarAsync(conversa.Id, RegrasZippy.PediuLink, ct);
                else if (conversa.Atencao != RegrasZippy.PediuLink) await _repo.AvisarAsync(conversa.Id, RegrasZippy.OrigemDoTexto(texto) == OrigemZippy.Assinou ? RegrasZippy.AvisoAssinou : RegrasZippy.SemResposta, ct);
                return;
            }

            var passo = await RegrasZippy.DecidirComIaAsync(cfg, conversa, texto, _ia, ct);
            RegrasZippy.Aplicar(conversa, passo, Agora);
            // Alguem respondeu ou encerrou enquanto a IA pensava: o robo se cala.
            if (!await _repo.PassoDoRoboAsync(conversa, ct)) return;

            if (conversa.OportunidadeId is { } oportunidade && (passo.Negocio != null || passo.Bairro != null))
                await TentarAsync("lead_atualizar", () => _repo.AtualizarLeadAsync(oportunidade, passo.Negocio, passo.Bairro, ct));

            foreach (var resposta in passo.Respostas)
                if (!await ResponderAsync(canal, conversa, resposta, ct))
                {
                    await _repo.AvisarAsync(conversa.Id, RegrasZippy.NaoEnviada, ct);
                    return;
                }
            if (passo.CriarDemonstracao) await DemonstracaoAsync(canal, cfg, conversa, ct);
            // So depois do "vou achar": assim o link nunca chega antes dele.
            if (RegrasZippy.PedeLinkDaCompra(cfg, conversa, texto)) await _repo.AvisarAsync(conversa.Id, RegrasZippy.PediuLink, ct);
        }

        public async Task<IReadOnlyList<PedidoDeLinkDto>> PedidosAsync(CancellationToken ct = default) =>
            (await _repo.PediramLinkAsync(Agora.AddHours(-23), ct)).Select(c => new PedidoDeLinkDto(c.Id, c.TelefoneE164)).ToList();

        public async Task<LinkDaCompraResposta> ResponderPedidoAsync(Guid id, LinkDaCompraRequest pedido, CancellationToken ct = default)
        {
            if (pedido.Codigo is { } codigo && !(codigo.Length == 48 && codigo.All(char.IsAsciiHexDigitLower))) throw PagamentoException.Invalida("Código inválido.", "codigo");
            if (await _repo.ObterAsync(id, ct) is not { } conversa || await _canais!.ObterAsync(conversa.CanalId) is not { } canal) throw PagamentoException.NaoEncontrado("Conversa não encontrada.");
            if (!await _repo.PegarPedidoDeLinkAsync(id, pedido.Codigo == null ? RegrasZippy.SemCompra : RegrasZippy.LinkEnviado, ct)) return new(false);
            var texto = pedido.Codigo == null ? RegrasZippy.CompraNaoAchada : pedido.CriarLoja ? RegrasZippy.LinkParaCriar : RegrasZippy.LinkParaVer;
            var foi = await ResponderAsync(canal, conversa, texto, ct, pedido.Codigo == null ? null : $"{RegrasZippy.PaginaDaCompra}#pedido-{pedido.Codigo}");
            if (!foi) await _repo.AvisarAsync(id, RegrasZippy.NaoEnviada, ct);
            _logger.LogInformation("[zippy] ev=link_da_compra conversa={Conversa} achou={Achou} enviado={Enviado}", id, pedido.Codigo != null, foi);
            return new(foi);
        }

        /// <summary>Cria (ou acha) a loja de demonstração e manda a entrada. Qualquer falha vira resposta honesta e aviso: a pessoa nunca fica sem retorno.</summary>
        private async Task DemonstracaoAsync(CanalWhatsapp canal, ConfigZippy cfg, ConversaZippy conversa, CancellationToken ct)
        {
            string texto;
            string? entrada = null;
            try
            {
                var nome = string.IsNullOrWhiteSpace(conversa.NomePerfil) || conversa.NomePerfil.Trim().Length < 2 ? conversa.Negocio ?? "Cliente Zippy" : conversa.NomePerfil.Trim();
                if (nome.Length > 120) nome = nome[..120];
                var loja = await _lojas!.CriarDemonstracaoAsync(new DemonstracaoPedido(nome, conversa.TelefoneE164, conversa.Email!), ct);
                var comprada = loja.JaExistia && await _repo.DemonstracaoCompradaAsync(loja.Compra, ct);
                conversa.DemonstracaoCodigo = comprada ? null : loja.Codigo; // o codigo de quem ja comprou nao vale mais
                await _repo.GuardarDemonstracaoAsync(conversa.Id, conversa.DemonstracaoCodigo, ct);
                if (!loja.JaExistia && !string.IsNullOrWhiteSpace(conversa.Negocio))
                    await TentarAsync("nome_da_loja", () => _repo.NomearLojaAsync(loja.LojaId, conversa.Negocio, ct));

                var chave = comprada ? TextosZippy.LojaComprada : !loja.JaExistia ? TextosZippy.DemoPronta
                    : loja.ValidaAte > _relogio.GetUtcNow() ? TextosZippy.DemoExistente : TextosZippy.DemoVencida;
                texto = RegrasZippy.Para(cfg, conversa, chave);
                if (chave != TextosZippy.DemoVencida)
                {
                    entrada = loja.UrlDeEntrada;
                    // Se o dono apagou o lugar do link ao mudar o texto, ele vai no fim.
                    if (!texto.Contains("{entrada}", StringComparison.Ordinal)) texto += "\n\n{entrada}";
                }
                // Vence a meia-noite: o ultimo dia de uso e o anterior.
                texto = texto.Replace("{ate}", FusoComercial.Data(loja.ValidaAte.AddMinutes(-1)).ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("[zippy] ev=demonstracao_falhou conversa={Conversa} erro={Erro} codigo={Codigo}", conversa.Id, ex.GetType().Name, (ex as PagamentoException)?.Codigo);
                (conversa.Estado, conversa.Etapa, conversa.Atencao) = (EstadoZippy.Humano, EtapaZippy.Fim, RegrasZippy.DemoFalhou);
                if (!await _repo.PassoDoRoboAsync(conversa, ct)) await _repo.AvisarAsync(conversa.Id, RegrasZippy.DemoFalhou, ct);
                // Se nem este texto sair, o aviso da falha ja esta na lista do dono.
                await ResponderAsync(canal, conversa, RegrasZippy.Para(cfg, conversa, TextosZippy.DemoFalhou), ct);
                return;
            }
            if (!await ResponderAsync(canal, conversa, texto, ct, entrada)) await _repo.AvisarAsync(conversa.Id, RegrasZippy.NaoEnviada, ct);
        }

        /// <summary>O link de entrada abre a loja da pessoa: vai na mensagem, mas no historico fica so o lugar dele.</summary>
        private async Task<bool> ResponderAsync(CanalWhatsapp canal, ConversaZippy conversa, string texto, CancellationToken ct, string? entrada = null)
        {
            var m = Registro(conversa, DirecaoMensagem.Saida, texto.Replace("{entrada}", "[link só desta pessoa]"), EstadoMensagem.Enviando);
            texto = texto.Replace("{entrada}", entrada);
            await _mensagens.InserirAsync(m, ct);
            string? wamid = null;
            try { wamid = await _meta.EnviarTextoAsync(CanalDe(canal), conversa.TelefoneE164, texto, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _logger.LogWarning(ex, "[zippy] ev=meta_falhou canal={Canal}", canal.Id); }

            if (string.IsNullOrWhiteSpace(wamid))
            {
                m.Estado = EstadoMensagem.Falhou;
                m.ErroCodigo = "SEM_CONFIRMACAO_META";
            }
            else
            {
                m.Estado = EstadoMensagem.Enviado;
                m.ReferenciaExterna = wamid;
                m.EnviadoEm = _relogio.GetUtcNow();
            }
            await _mensagens.AtualizarAsync(m, EstadoMensagem.Enviando, ct);
            return m.Estado == EstadoMensagem.Enviado;
        }

        public static CanalGestao CanalDe(CanalWhatsapp c) =>
            new(Guid.Empty, c.Id, c.PhoneNumberId, c.NumeroE164, "Zippy", "comercial", null, true, true, null, Array.Empty<int>());

        private MensagemRegistro Registro(ConversaZippy c, string direcao, string texto, string estado) => new()
        {
            Id = Guid.NewGuid(), Direcao = direcao, Via = ViaMensagem.Numero, CanalId = c.CanalId,
            AlvoTipo = c.OportunidadeId.HasValue ? "oportunidade" : null, OportunidadeId = c.OportunidadeId,
            TelefoneE164 = c.TelefoneE164, TelefoneChave = c.TelefoneChave, Texto = texto, Estado = estado, CriadoEm = _relogio.GetUtcNow()
        };

        private Task MarcoAsync(ConversaZippy c, string direcao, string referencia, CancellationToken ct) => c.OportunidadeId is { } o
            ? TentarAsync("marco", () => _marcos.RegistrarAsync(o, direcao, _relogio.GetUtcNow(), referencia, ct))
            : Task.CompletedTask;

        private async Task TentarAsync(string o_que, Func<Task> acao)
        {
            try { await acao(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _logger.LogWarning(ex, "[zippy] ev={Ev}_falhou", o_que); }
        }

        /// <summary>Lead no CRM, sem duplicar pelo telefone. Falhar aqui nunca deixa a pessoa sem resposta.</summary>
        private async Task GarantirLeadAsync(ConfigZippy cfg, ConversaZippy c, CancellationToken ct)
        {
            // O CRM e da Zippy: quem procura outra loja nao entra nele.
            if (c.LojaId != null) return;
            if (c.OportunidadeId.HasValue || cfg.ResponsavelUsuarioId is not { } responsavel) return;
            await TentarAsync("lead", async () =>
            {
                var nome = string.IsNullOrWhiteSpace(c.NomePerfil) || R.NormalizarNome(c.NomePerfil).Length == 0
                    ? $"Interessado {c.TelefoneE164[^4..]}" : c.NomePerfil!.Trim();
                var criador = new LeadCriador(_leads, _relogio);
                var parecidos = await criador.ParecidosAsync(nome, R.TelefoneE164(c.TelefoneE164), ct);
                var mesmo = parecidos.FirstOrDefault(p => p.Tipo == "lead" && p.Motivos.Contains("telefone_igual"));
                if (mesmo != null) { c.OportunidadeId = mesmo.Id; }
                else
                {
                    var criado = await criador.CriarAsync(new CriarCrmLeadRequest
                    {
                        Nome = nome, Whatsapp = c.TelefoneE164, Origem = c.Origem,
                        // Quem decide ainda nao e conhecido: vale o nome do perfil, para a equipe confirmar na conversa.
                        Decisor = string.IsNullOrWhiteSpace(c.NomePerfil) ? "A confirmar" : c.NomePerfil!.Trim(),
                        ResponsavelUsuarioId = responsavel,
                        ProximoPasso = new CrmLeadProximoPassoRequest { Tipo = TiposProximoPasso.Mensagem, Data = R.Hoje(_relogio.GetUtcNow()), Nota = "Responder no WhatsApp" },
                        DecisaoDuplicidade = parecidos.Count > 0 ? LeadCriador.DecisaoCriarNovo : null,
                        MotivoDuplicidade = parecidos.Count > 0 ? "Telefone diferente; entrou sozinho pelo WhatsApp da Zippy." : null,
                        CandidatosConfirmados = parecidos.Select(p => p.Id).ToList()
                    }, responsavel, $"zippy:{c.Id:N}", ct);
                    c.OportunidadeId = criado.OportunidadeId;
                }
                if (c.OportunidadeId is { } lead) await _repo.LigarLeadAsync(c.Id, lead, ct);
            });
        }

        public async Task PessoaRespondeuPeloAppAsync(Guid canalId, string destino, CancellationToken ct = default)
        {
            var chave = Telefone.ChaveTelefone(destino);
            if (chave == null || (await _repo.ConfigDoCanalAsync(canalId, ct))?.CanalId != canalId) return;
            var c = await _repo.AbertaAsync(canalId, chave, ct);
            if (c != null) await _repo.AssumirAsync(c.Id, Agora, ct);
        }
    }
}
