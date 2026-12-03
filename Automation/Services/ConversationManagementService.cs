using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using APIBack.Atendimento.Chat;
using APIBack.Automation.Dtos;
using APIBack.Automation.Helpers;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace APIBack.Automation.Services
{
    public class ConversationManagementService : IConversationCloser
    {
        private const string WhatsAppWindowExpiredCode = "whatsapp_window_expired";
        private const string WhatsAppWindowExpiredMessage = "A janela de 24 horas do WhatsApp esta fechada. Fora dela so e possivel enviar um template aprovado pela Meta.";

        private static readonly HashSet<string> StatusAbertos = new(StringComparer.OrdinalIgnoreCase)
        {
            "com_bot",
            "em_andamento",
            "aguardando_cliente",
            "aguardando_interno"
        };

        private static readonly HashSet<string> StatusHumanos = new(StringComparer.OrdinalIgnoreCase)
        {
            "em_andamento",
            "aguardando_cliente",
            "aguardando_interno"
        };

        private static readonly HashSet<string> StatusAlteraveis = new(StringComparer.OrdinalIgnoreCase)
        {
            "com_bot",
            "em_andamento",
            "aguardando_cliente",
            "aguardando_interno"
        };

        private static readonly HashSet<string> TiposFechamento = new(StringComparer.OrdinalIgnoreCase)
        {
            "manual",
            "inatividade"
        };

        private readonly IConversationRepository _conversationRepository;
        private readonly IMessageService _messageService;
        private readonly IClienteRepository _clienteRepository;
        private readonly IWabaPhoneRepository _wabaPhoneRepository;
        private readonly APIBack.Atendimento.ICanalRepository _canais;
        private readonly APIBack.Atendimento.IChatRealtimePublisher _tempoReal;
        private readonly WhatsAppSender _whatsAppSender;
        private readonly AgenteService _agenteService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ConversationManagementService> _logger;
        private readonly EnvioRepositorio? _envios;
        private readonly ReacoesDoChat? _reacoes;
        private readonly ArquivosDoChatRepositorio? _arquivos;
        private readonly ConversaAnexoService? _anexos;
        private readonly IPessoasDaLoja? _pessoas;
        private readonly APIBack.Atendimento.Templates.ITemplateRepository? _templates;

        public ConversationManagementService(
            IConversationRepository conversationRepository,
            IMessageService messageService,
            IClienteRepository clienteRepository,
            IWabaPhoneRepository wabaPhoneRepository,
            APIBack.Atendimento.ICanalRepository canais,
            APIBack.Atendimento.IChatRealtimePublisher tempoReal,
            WhatsAppSender whatsAppSender,
            AgenteService agenteService,
            IConfiguration configuration,
            ILogger<ConversationManagementService> logger,
            EnvioRepositorio? envios = null,
            ReacoesDoChat? reacoes = null,
            ArquivosDoChatRepositorio? arquivos = null,
            ConversaAnexoService? anexos = null,
            IPessoasDaLoja? pessoas = null,
            APIBack.Atendimento.Templates.ITemplateRepository? templates = null)
        {
            _templates = templates;
            _envios = envios;
            _reacoes = reacoes;
            _arquivos = arquivos;
            _anexos = anexos;
            _pessoas = pessoas;
            _conversationRepository = conversationRepository;
            _messageService = messageService;
            _clienteRepository = clienteRepository;
            _wabaPhoneRepository = wabaPhoneRepository;
            _canais = canais;
            _tempoReal = tempoReal;
            _whatsAppSender = whatsAppSender;
            _agenteService = agenteService;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<IReadOnlyList<ConversationAgentDto>> ListarAgentesAsync(Guid idEstabelecimento, int? usuarioLogadoId, bool podeAssumir)
        {
            // Paineis abertos antes da atualizacao ainda procuram o proprio usuario nesta lista antes de assumir.
            if (podeAssumir && usuarioLogadoId is > 0)
            {
                await _agenteService.GarantirAgenteAsync(usuarioLogadoId.Value);
            }

            return await _agenteService.ListarAgentesDaLojaAsync(idEstabelecimento, usuarioLogadoId);
        }

        public async Task<ConversationActionResponseDto> AssignAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName,
            AssignConversationRequest? request)
        {
            var controleAtual = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            EnsureNotClosed(controleAtual);

            HandoverAgentDto? agente;
            if (request?.IdAgente is not > 0 && request?.IdUsuario is > 0 && request.IdUsuario != actorUserId)
            {
                // Passar para alguem da equipe que ainda nao tem registro de agente: o registro nasce aqui, depois de conferir a pessoa.
                if (_pessoas != null && !await _pessoas.PodeAtenderAsync(idEstabelecimento, request.IdUsuario.Value))
                    throw new ConversationManagementException(422, "Essa pessoa nao atende conversas nesta loja.", "AGENTE_NAO_ATENDE");
                agente = await _agenteService.GarantirAgenteAsync(request.IdUsuario.Value);
            }
            else
            {
                agente = await ResolveAgentAsync(
                    request?.IdAgente > 0 ? request.IdAgente : null,
                    actorUserId,
                    idEstabelecimento,
                    request?.NomeAgente ?? actorName);
            }

            if (agente == null)
            {
                throw new ConversationManagementException(422, "Nao foi possivel resolver o agente para assumir a conversa.");
            }

            var meuAgente = actorUserId is > 0 ? await _agenteService.ObterAgentePorUsuarioIdAsync(actorUserId.Value) : null;
            // Passar = o responsavel novo e outra pessoa que nao quem clicou. Assumir para si mesmo nunca e transferencia.
            var passando = meuAgente?.Id != agente.Id;
            if (passando && _pessoas != null)
            {
                var usuarioDoAgente = await _agenteService.ObterUsuarioDoAgenteAsync(agente.Id);
                if (usuarioDoAgente is > 0 && !await _pessoas.PodeAtenderAsync(idEstabelecimento, usuarioDoAgente.Value))
                    throw new ConversationManagementException(422, "Essa pessoa nao atende conversas nesta loja.", "AGENTE_NAO_ATENDE");
            }

            var donoAtual = controleAtual.AssignedAgentId;
            // Ja e dele e ja esta em atendimento humano: clique repetido, nada muda e nada e registrado.
            if (donoAtual == agente.Id && StatusHumanos.Contains(controleAtual.Status))
                return await BuildResponseAsync(requestedConversationId, idEstabelecimento);

            if (donoAtual.HasValue && donoAtual != agente.Id && donoAtual != meuAgente?.Id && request?.Forcar != true)
                throw JaAssumida(controleAtual.AssignedAgentName, donoAtual.Value);

            var updated = await _conversationRepository.AtribuirConversaSeAsync(requestedConversationId, agente.Id, donoAtual, idEstabelecimento);
            if (!updated)
            {
                // Outra pessoa mexeu entre a leitura e a gravacao: quem ficou com ela e dito na resposta.
                var agora = await _conversationRepository.ObterControleConversaAsync(requestedConversationId, idEstabelecimento)
                    ?? throw new ConversationManagementException(404, "Conversa nao encontrada.");
                if (agora.AssignedAgentId == agente.Id) return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
                throw JaAssumida(agora.AssignedAgentName, agora.AssignedAgentId ?? 0);
            }

            var usuarioNovo = await _agenteService.ObterUsuarioDoAgenteAsync(agente.Id);
            var dados = new Dictionary<string, object?>
            {
                ["assignedAgentId"] = agente.Id,
                ["assignedUserId"] = usuarioNovo,
                ["assignedAgentName"] = agente.Nome
            };
            if (passando) dados["passedToName"] = agente.Nome;
            else if (donoAtual.HasValue && donoAtual != agente.Id) dados["takenFromName"] = controleAtual.AssignedAgentName;

            await RegistrarEventoAsync(
                controleAtual.ConversationId,
                idEstabelecimento,
                "assigned",
                actorName ?? agente.Nome,
                controleAtual.Status,
                "em_andamento",
                null,
                null,
                "api",
                actorUserId,
                agente.Id,
                dados);

            return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
        }

        private static ConversationManagementException JaAssumida(string? nome, int agenteId) =>
            new(409, $"{(string.IsNullOrWhiteSpace(nome) ? "Outra pessoa" : nome)} ja esta atendendo esta conversa.", "CONVERSA_JA_ASSUMIDA")
            {
                Details = new { donoNome = nome, donoAgenteId = agenteId }
            };

        public async Task<ConversationActionResponseDto> BackToBotAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName)
        {
            var controleAtual = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            EnsureNotClosed(controleAtual);

            // Ja esta com o robo e sem responsavel: clique repetido, nada muda e nada e registrado.
            if (string.Equals(controleAtual.Status, "com_bot", StringComparison.OrdinalIgnoreCase) && !controleAtual.AssignedAgentId.HasValue)
                return await BuildResponseAsync(requestedConversationId, idEstabelecimento);

            var updated = await _conversationRepository.VoltarParaBotAsync(requestedConversationId, idEstabelecimento);
            if (!updated)
            {
                throw new ConversationManagementException(404, "Conversa nao encontrada.");
            }

            await RegistrarEventoAsync(
                controleAtual.ConversationId,
                idEstabelecimento,
                "returned_to_bot",
                actorName,
                controleAtual.Status,
                "com_bot",
                null,
                null,
                "api",
                actorUserId,
                null);


            return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
        }

        public async Task<ConversationActionResponseDto> UpdateStatusAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName,
            UpdateConversationStatusRequest? request)
        {
            var status = NormalizeStatus(request?.Status);
            if (string.IsNullOrWhiteSpace(status) || !StatusAlteraveis.Contains(status))
            {
                throw new ConversationManagementException(422, "Status de atendimento invalido.");
            }

            var controleAtual = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            EnsureNotClosed(controleAtual);

            if (string.Equals(controleAtual.Status, status, StringComparison.OrdinalIgnoreCase))
            {
                return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
            }

            if (string.Equals(status, "com_bot", StringComparison.OrdinalIgnoreCase))
            {
                var updatedBot = await _conversationRepository.VoltarParaBotAsync(requestedConversationId, idEstabelecimento);
                if (!updatedBot)
                {
                    throw new ConversationManagementException(404, "Conversa nao encontrada.");
                }
            }
            else
            {
                var agenteId = controleAtual.AssignedAgentId;
                var requerAgenteAtribuido = !string.Equals(status, "aguardando_interno", StringComparison.OrdinalIgnoreCase);

                if (!agenteId.HasValue && requerAgenteAtribuido)
                {
                    var agente = await ResolveAgentAsync(null, actorUserId, idEstabelecimento, actorName);
                    agenteId = agente?.Id;
                }

                if (!agenteId.HasValue && requerAgenteAtribuido)
                {
                    throw new ConversationManagementException(422, "Status humano exige um agente atribuido.");
                }

                var updated = await _conversationRepository.AtualizarStatusAtendimentoAsync(
                    requestedConversationId,
                    status,
                    agenteId,
                    actorName,
                    idEstabelecimento);

                if (!updated)
                {
                    throw new ConversationManagementException(404, "Conversa nao encontrada.");
                }
            }

            await RegistrarEventoAsync(
                controleAtual.ConversationId,
                idEstabelecimento,
                "status_changed",
                actorName,
                controleAtual.Status,
                status,
                null,
                null,
                "api",
                actorUserId,
                null);


            return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
        }

        public async Task<ConversationActionResponseDto> CloseAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName,
            CloseConversationRequest? request)
        {
            var tipoFechamento = NormalizeCloseType(request?.Tipo);
            if (!TiposFechamento.Contains(tipoFechamento))
            {
                throw new ConversationManagementException(422, "Tipo de fechamento invalido.");
            }

            var controleAtual = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            EnsureNotClosed(controleAtual);

            int? agenteId = request?.IdAgente > 0
                ? (await ResolveAgentAsync(request.IdAgente, actorUserId, idEstabelecimento, null))?.Id
                : controleAtual.AssignedAgentId;
            if (!agenteId.HasValue && string.Equals(tipoFechamento, "manual", StringComparison.OrdinalIgnoreCase))
            {
                // Encerrar nao exige assumir: usa o agente de quem encerra, se existir, sem criar.
                agenteId = actorUserId is > 0 ? (await _agenteService.ObterAgentePorUsuarioIdAsync(actorUserId.Value))?.Id : null;
            }

            var updated = await _conversationRepository.FecharConversaAsync(
                requestedConversationId,
                agenteId,
                request?.Motivo,
                idEstabelecimento,
                tipoFechamento);

            if (!updated)
            {
                throw new ConversationManagementException(404, "Conversa nao encontrada.");
            }

            var novoStatus = string.Equals(tipoFechamento, "inatividade", StringComparison.OrdinalIgnoreCase)
                ? "encerrada_inatividade"
                : "encerrada_manual";

            await RegistrarEventoAsync(
                controleAtual.ConversationId,
                idEstabelecimento,
                "closed",
                actorName,
                controleAtual.Status,
                novoStatus,
                request?.Motivo,
                tipoFechamento,
                "api",
                actorUserId,
                agenteId);


            return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
        }

        public async Task<ConversationActionResponseDto> ReopenAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName,
            ReopenConversationRequest? request)
        {
            var controleAtual = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            if (StatusAbertos.Contains(controleAtual.Status))
            {
                throw new ConversationManagementException(409, "Conversa ja esta aberta.");
            }

            var updated = await _conversationRepository.ReabrirConversaAsync(requestedConversationId, idEstabelecimento);
            if (!updated)
            {
                throw new ConversationManagementException(404, "Conversa nao encontrada.");
            }

            await RegistrarEventoAsync(
                controleAtual.ConversationId,
                idEstabelecimento,
                "reopened",
                actorName,
                controleAtual.Status,
                "com_bot",
                request?.Motivo,
                null,
                string.IsNullOrWhiteSpace(request?.Origem) ? "api" : request!.Origem,
                actorUserId,
                null);

            return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
        }

        public async Task<ConversationActionResponseDto> MarkAsReadAsync(Guid requestedConversationId, Guid idEstabelecimento)
        {
            var updated = await _conversationRepository.MarcarComoLidaAsync(requestedConversationId, idEstabelecimento);
            if (!updated)
            {
                throw new ConversationManagementException(404, "Conversa nao encontrada.");
            }

            return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
        }

        public async Task<ConversationActionResponseDto> SendMediaAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName,
            SendConversationMediaRequest? request,
            string? chaveDeEnvio = null)
        {
            var url = request?.Url?.Trim();
            var arquivoId = request?.ArquivoId ?? IdDoAnexoNaUrl(url, requestedConversationId);
            if (string.IsNullOrWhiteSpace(url) && !arquivoId.HasValue)
                throw new ConversationManagementException(422, "URL do arquivo e obrigatoria.");

            ArquivoDoChat? arquivo = null;
            if (arquivoId.HasValue)
            {
                arquivo = _arquivos == null ? null : await _arquivos.ObterAsync(idEstabelecimento, requestedConversationId, arquivoId.Value);
                if (arquivo == null) throw new ConversationManagementException(422, "Anexo nao encontrado nesta conversa. Envie o arquivo de novo.", "CHAT_ATTACHMENT_INVALID");
            }

            var legenda = string.IsNullOrWhiteSpace(request?.Legenda) ? null : request!.Legenda!.Trim();
            if (legenda?.Length > 1024) throw new ConversationManagementException(422, "A legenda passa de 1024 caracteres.");
            var mime = arquivo?.Mime ?? request?.ContentType;
            var nome = arquivo?.Nome ?? request?.Nome?.Trim();
            var querAudio = string.Equals(request?.Tipo, "audio", StringComparison.OrdinalIgnoreCase);
            string tipoWa;
            if (querAudio)
            {
                if (mime is not ("audio/mp4" or "audio/mpeg" or "audio/ogg" or "audio/aac" or "audio/amr"))
                    throw new ConversationManagementException(422, "Este audio nao esta num formato que o WhatsApp aceita. Grave de novo.", "CLIENT_MEDIA_UNSUPPORTED");
                if (legenda != null)
                    throw new ConversationManagementException(422, "Audio nao leva legenda no WhatsApp. Envie o texto em outra mensagem.", "CLIENT_AUDIO_CAPTION_UNSUPPORTED");
                tipoWa = "audio";
            }
            else if (!string.IsNullOrWhiteSpace(mime) ? mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && mime is not "image/gif"
                     : Path.GetExtension(url ?? string.Empty).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp")
                tipoWa = "image";
            else if (mime is "video/mp4" or "video/3gpp")
                tipoWa = "video";
            else
                tipoWa = "document";

            var tipoOriginal = tipoWa;
            var link = arquivo != null ? _anexos?.LinkParaMeta(arquivo) ?? url : url;
            if (string.IsNullOrWhiteSpace(link)) throw new ConversationManagementException(503, "O arquivo nao pode ser entregue ao WhatsApp agora.");
            // Foto com legenda guarda as duas coisas: a legenda vira o texto, a foto fica no metadado. Sem metadado (anexo antigo), a URL segue no texto.
            var conteudo = legenda ?? (arquivo != null && arquivo.Armazenamento == ArquivoDoChat.R2 ? TiposDeMidia.Reserva(ArquivoAssinatura.TipoDeMidia(mime)) : link);
            var midia = arquivo == null ? null : new MidiaGuardada
            {
                Tipo = tipoWa switch { "image" => TiposDeMidia.Imagem, "audio" => TiposDeMidia.Audio, "video" => TiposDeMidia.Video, _ => TiposDeMidia.Arquivo },
                Mime = arquivo.Mime, Nome = arquivo.Nome, Bytes = arquivo.Bytes, Legenda = legenda, IdArquivo = arquivo.Id, Situacao = SituacoesDeMidia.Guardada,
            };
            var impressao = Impressao(tipoWa, legenda, arquivo?.Id.ToString() ?? link, request?.RespostaA);
            return await EnviarDaLojaAsync(requestedConversationId, idEstabelecimento, actorName,
                new PedidoDeEnvio(tipoWa, legenda, link, nome, midia, conteudo, tipoOriginal, request?.RespostaA, impressao), chaveDeEnvio,
                "Falha ao enviar arquivo pelo WhatsApp");
        }

        public Task<ConversationActionResponseDto> SendMessageAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName,
            SendConversationMessageRequest? request,
            string? chaveDeEnvio = null)
        {
            var texto = request?.Mensagem?.Trim();
            if (string.IsNullOrWhiteSpace(texto))
            {
                throw new ConversationManagementException(422, "Mensagem e obrigatoria.");
            }

            return EnviarDaLojaAsync(requestedConversationId, idEstabelecimento, actorName,
                new PedidoDeEnvio("text", texto, null, null, null, texto, "text", request?.RespostaA, Impressao("text", texto, null, request?.RespostaA)),
                chaveDeEnvio, "Falha ao enviar mensagem pelo WhatsApp");
        }

        /// <summary>Templates aprovados pela Meta que esta conversa pode enviar (do numero em que ela vive), com as variaveis de cada um.</summary>
        public async Task<IReadOnlyList<ConversationTemplateDto>> ListarTemplatesAsync(Guid requestedConversationId, Guid idEstabelecimento)
        {
            var controle = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            var conversa = await _conversationRepository.ObterPorIdAsync(controle.ConversationId, idEstabelecimento)
                ?? throw new ConversationManagementException(404, "Conversa nao encontrada.");
            var aprovados = await TemplatesAprovadosAsync(conversa);
            return aprovados.Select(Para).ToList();
        }

        public async Task<ConversationActionResponseDto> SendTemplateAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            int? actorUserId,
            string? actorName,
            SendConversationTemplateRequest? request,
            string? chaveDeEnvio = null)
        {
            if (request == null || (request.TemplateId == Guid.Empty && string.IsNullOrWhiteSpace(request.Nome)))
                throw new ConversationManagementException(422, "Escolha o template.", "TEMPLATE_OBRIGATORIO");

            var controle = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            var conversa = await _conversationRepository.ObterPorIdAsync(controle.ConversationId, idEstabelecimento)
                ?? throw new ConversationManagementException(404, "Conversa nao encontrada.");
            var aprovados = await TemplatesAprovadosAsync(conversa);
            var escolhido = request.TemplateId != Guid.Empty
                ? aprovados.FirstOrDefault(t => t.Id == request.TemplateId)
                : aprovados.FirstOrDefault(t => string.Equals(t.Nome, request.Nome!.Trim(), StringComparison.Ordinal)
                    && (string.IsNullOrWhiteSpace(request.Idioma) || string.Equals(t.Idioma, request.Idioma.Trim(), StringComparison.OrdinalIgnoreCase)));
            if (escolhido == null)
                throw new ConversationManagementException(422, "Este template nao esta aprovado para o numero desta conversa.", "TEMPLATE_INDISPONIVEL");

            var detalhe = Para(escolhido);
            var variaveis = (request.Variaveis ?? new List<string>()).Select(v => v?.Trim() ?? string.Empty).ToList();
            if (variaveis.Count != detalhe.QuantidadeVariaveis || variaveis.Any(string.IsNullOrEmpty))
                throw new ConversationManagementException(422, $"O template pede {detalhe.QuantidadeVariaveis} variavel(is) preenchida(s).", "TEMPLATE_VARIAVEIS");
            var sufixo = string.IsNullOrWhiteSpace(request.BotaoUrlVariavel) ? null : request.BotaoUrlVariavel.Trim();
            if (detalhe.BotaoUrlVariavel != (sufixo != null))
                throw new ConversationManagementException(422, detalhe.BotaoUrlVariavel ? "Preencha a parte variavel do botao de link." : "Este template nao tem botao de link variavel.", "TEMPLATE_VARIAVEIS");

            var texto = System.Text.RegularExpressions.Regex.Replace(detalhe.Corpo ?? detalhe.Nome, @"\{\{\s*(\d+)\s*\}\}",
                m => int.TryParse(m.Groups[1].Value, out var n) && n >= 1 && n <= variaveis.Count ? variaveis[n - 1] : m.Value);
            var modelo = new ModeloDeEnvio(escolhido.Nome, escolhido.Idioma, variaveis, sufixo);
            return await EnviarDaLojaAsync(requestedConversationId, idEstabelecimento, actorName,
                new PedidoDeEnvio("template", texto, null, null, null, texto, "template", null,
                    Impressao("template", $"{escolhido.Id}|{string.Join("\u001f", variaveis)}|{sufixo}", null, null), modelo),
                chaveDeEnvio, "Falha ao enviar template pelo WhatsApp");
        }

        private async Task<IReadOnlyList<APIBack.Atendimento.Templates.TemplateWhatsapp>> TemplatesAprovadosAsync(Conversation conversa)
        {
            if (_templates == null) return Array.Empty<APIBack.Atendimento.Templates.TemplateWhatsapp>();
            var canalId = conversa.IdCanal;
            if (canalId == null)
                canalId = (await _canais.ObterPrimeiroUsavelAsync(conversa.IdEstabelecimento))?.Id;
            if (canalId == null) return Array.Empty<APIBack.Atendimento.Templates.TemplateWhatsapp>();
            var todos = await _templates.ListarAsync(conversa.IdEstabelecimento, canalId.Value, null);
            return todos.Where(t => t.IdEstabelecimento == conversa.IdEstabelecimento
                    && t.Situacao == APIBack.Atendimento.Templates.SituacaoTemplate.Enviado
                    && string.Equals(t.StatusMeta, APIBack.Atendimento.Templates.StatusMeta.Aprovado, StringComparison.OrdinalIgnoreCase))
                .OrderBy(t => t.Nome).ToList();
        }

        private static ConversationTemplateDto Para(APIBack.Atendimento.Templates.TemplateWhatsapp t)
        {
            APIBack.Atendimento.Templates.TemplateConteudo? c = null;
            try { c = System.Text.Json.JsonSerializer.Deserialize<APIBack.Atendimento.Templates.TemplateConteudo>(t.ConteudoJson, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)); } catch { }
            var botao = c?.Botoes?.FirstOrDefault(b => string.Equals(b.Tipo, APIBack.Atendimento.Templates.TipoBotao.Url, StringComparison.OrdinalIgnoreCase));
            return new ConversationTemplateDto
            {
                Id = t.Id, Nome = t.Nome, Idioma = t.Idioma, Categoria = t.Categoria,
                Cabecalho = c?.Cabecalho, Corpo = c?.Corpo, Rodape = c?.Rodape,
                CorpoExemplos = c?.CorpoExemplos ?? Array.Empty<string>(),
                QuantidadeVariaveis = ContarVariaveis(c?.Corpo),
                BotaoUrlVariavel = botao?.Url?.Contains("{{") == true,
                BotaoUrlTexto = botao?.Texto,
            };
        }

        private static int ContarVariaveis(string? corpo) =>
            string.IsNullOrEmpty(corpo) ? 0 : System.Text.RegularExpressions.Regex.Matches(corpo, @"\{\{\s*(\d+)\s*\}\}").Select(m => m.Groups[1].Value).Distinct().Count();

        private sealed record ModeloDeEnvio(string Nome, string Idioma, IReadOnlyList<string> Corpo, string? SufixoBotaoUrl);

        private sealed record PedidoDeEnvio(string TipoWa, string? Texto, string? Link, string? NomeArquivo, MidiaGuardada? Midia, string Conteudo,
            string TipoOriginal, Guid? RespostaA, string Impressao, ModeloDeEnvio? Modelo = null);

        private static string Impressao(string tipo, string? texto, string? alvo, Guid? respostaA) =>
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                System.Text.Json.JsonSerializer.Serialize(new { tipo, texto, alvo, respostaA }))));

        /// <summary>A URL devolvida pelo upload no R2 ("/conversas/{conversa}/anexos/{arquivo}") vira o id do arquivo.</summary>
        internal static Guid? IdDoAnexoNaUrl(string? url, Guid conversa)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            var caminho = Uri.TryCreate(url, UriKind.Absolute, out var absoluta) ? absoluta.AbsolutePath : url.Split('?')[0];
            var partes = caminho.Trim('/').Split('/');
            return partes.Length >= 4 && partes[^4] == "conversas" && partes[^2] == "anexos" && Guid.TryParse(partes[^3], out var c) && c == conversa
                && Guid.TryParse(partes[^1], out var arquivo) ? arquivo : null;
        }

        /// <summary>
        /// Envio de uma pessoa da loja. Travas de sempre: atendimento humano aberto com dono, janela de 24 h, cliente que ja escreveu, WhatsApp
        /// configurado (cliente de teste nunca recebe nada real: o WhatsAppSender suprime). Com Idempotency-Key, repetir devolve a mesma mensagem;
        /// falha certa pode ser tentada de novo com a mesma chave (reusa a mensagem); envio sem resposta da Meta fica "incerto" e nao e reenviado.
        /// </summary>
        private async Task<ConversationActionResponseDto> EnviarDaLojaAsync(Guid requestedConversationId, Guid idEstabelecimento, string? actorName,
            PedidoDeEnvio pedido, string? chaveDeEnvio, string prefixoDoErro)
        {
            var controleAtual = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            EnsureNotClosed(controleAtual);

            if (!StatusHumanos.Contains(controleAtual.Status))
                throw new ConversationManagementException(409, "Envio manual so e permitido em atendimento humano aberto.");

            // Modalidade vem do servidor: texto livre e midia so com a janela aberta; template vale dentro e fora dela.
            if (pedido.Modelo == null)
            {
                if (controleAtual.SendMode == JanelaWhatsApp.SomenteTemplate)
                    throw new ConversationManagementException(409, WhatsAppWindowExpiredMessage, WhatsAppWindowExpiredCode);
                if (!controleAtual.CanManualReply)
                    throw new ConversationManagementException(409, "Envio manual indisponivel para esta conversa no momento.", controleAtual.SendBlockReasonCode);
            }
            else if (!controleAtual.CanSendTemplate)
                throw new ConversationManagementException(409, "Envio de template indisponivel para esta conversa no momento.", controleAtual.SendBlockReasonCode);

            var conversaOperacional = await _conversationRepository.ObterPorIdAsync(controleAtual.ConversationId);
            if (conversaOperacional == null)
                throw new ConversationManagementException(404, "Conversa operacional nao encontrada.");

            var numeroDestino = await _clienteRepository.ObterTelefoneClienteAsync(conversaOperacional.IdCliente, conversaOperacional.IdEstabelecimento);
            if (string.IsNullOrWhiteSpace(numeroDestino))
                throw new ConversationManagementException(422, "Telefone do cliente nao encontrado para envio.");

            var (displayPhone, phoneNumberId) = await ResolverNumeroDeEnvioAsync(conversaOperacional);

            string? contexto = null;
            if (pedido.RespostaA is Guid citada && pedido.Modelo == null)
            {
                if (_envios == null) throw new ConversationManagementException(503, "Responder citando ainda nao esta disponivel.");
                var (existe, provedor) = await _envios.CitavelAsync(idEstabelecimento, controleAtual.ConversationId, citada);
                if (!existe) throw new ConversationManagementException(422, "A mensagem citada nao pertence a esta conversa.", "CHAT_REPLY_INVALID");
                contexto = provedor ?? throw new ConversationManagementException(422,
                    "Esta mensagem nao pode ser citada no WhatsApp: ela nao tem o registro do WhatsApp (nao saiu ou nao chegou por la).", "CHAT_REPLY_INVALID");
            }

            var chave = NormalizarChave(chaveDeEnvio);
            var usaChave = chave != null && _envios != null && await _envios.DisponivelAsync();
            var idMensagem = Guid.NewGuid();
            var reenviar = false;
            if (usaChave)
            {
                ReservaDeEnvio reserva;
                try { reserva = await _envios!.ReservarAsync(controleAtual.ConversationId, idEstabelecimento, chave!, pedido.Impressao, idMensagem); }
                catch (ConflitoDeChaveException ex) { throw new ConversationManagementException(409, ex.Message, "IDEMPOTENCY_KEY_REUSED"); }
                if (reserva.Acao == "devolver")
                    return await BuildResponseAsync(requestedConversationId, idEstabelecimento,
                        await _envios.MensagemAsync(idEstabelecimento, requestedConversationId, reserva.IdMensagem));
                idMensagem = reserva.IdMensagem;
                reenviar = reserva.Acao == "reenviar";
            }

            async Task Concluir(string situacao)
            {
                if (usaChave) await _envios!.ConcluirAsync(controleAtual.ConversationId, chave!, situacao);
            }

            var criadoPor = !string.IsNullOrWhiteSpace(actorName) ? actorName!.Trim() : controleAtual.AssignedAgentName ?? "atendente";
            var agora = DateTime.UtcNow;
            var mensagem = new Message
            {
                Id = idMensagem,
                IdConversa = controleAtual.ConversationId,
                IdMensagemWa = $"manual-{Guid.NewGuid():N}",
                Direcao = DirecaoMensagem.Saida,
                Conteudo = pedido.Conteudo,
                DataHora = agora,
                DataCriacao = agora,
                DataEnvio = agora,
                CriadaPor = criadoPor,
                TipoOriginal = pedido.TipoOriginal,
                Tipo = MessageTypeMapper.MapType(pedido.Modelo != null ? "text" : pedido.TipoOriginal, DirecaoMensagem.Saida, criadoPor),
                Status = "fila",
                AutorTipo = AutorDaMensagem.Humano,
                RespostaA = pedido.RespostaA,
                Midia = pedido.Midia,
            };

            if (reenviar)
            {
                await _messageService.AtualizarStatusAsync(idMensagem, MessageStatusMapper.Fila);
            }
            else if (await _messageService.AdicionarMensagemAsync(mensagem, displayPhone, numeroDestino) == null)
            {
                await Concluir("falhou");
                throw new ConversationManagementException(409, "Nao foi possivel persistir a mensagem.");
            }

            if (string.IsNullOrWhiteSpace(phoneNumberId))
            {
                await _messageService.AtualizarStatusAsync(idMensagem, "falhou", "waba_not_configured", "PhoneNumberId nao configurado para o estabelecimento.");
                await Concluir("falhou");
                throw new ConversationManagementException(422, "Configuracao do WhatsApp Business ausente para este estabelecimento.");
            }

            string status;
            try
            {
                if (pedido.Modelo != null)
                    await _whatsAppSender.SendTemplateAsync(mensagem.IdConversa, phoneNumberId, numeroDestino, pedido.Modelo.Nome, pedido.Modelo.Idioma,
                        pedido.Modelo.Corpo, pedido.Modelo.SufixoBotaoUrl, idMensagem, incertoSemResposta: true);
                else
                    await _whatsAppSender.EnviarDoAtendimentoAsync(mensagem.IdConversa, phoneNumberId, numeroDestino, pedido.TipoWa, pedido.Texto, pedido.Link,
                        pedido.NomeArquivo, contexto, idMensagem);
                await _messageService.AtualizarStatusAsync(idMensagem, MessageStatusMapper.Enviada);
                await Concluir("enviada");
                status = MessageStatusMapper.Enviada;
            }
            catch (WhatsAppSender.EnvioIncertoException ex)
            {
                _logger.LogWarning(ex, "Envio sem confirmacao da Meta na conversa {Conversa}", mensagem.IdConversa);
                await _messageService.AtualizarStatusAsync(idMensagem, "falhou", CodigosDeEnvio.Incerto, ex.Message);
                await Concluir("incerta");
                status = "incerto";
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao enviar mensagem manual da conversa {Conversa}", mensagem.IdConversa);
                await _messageService.AtualizarStatusAsync(idMensagem, "falhou", "send_failed", ex.Message);
                await Concluir("falhou");
                throw new ConversationManagementException(422, $"{prefixoDoErro}: {ex.Message}");
            }

            var item = new ConversationMessageItemDto
            {
                Id = idMensagem,
                CriadaPor = criadoPor,
                Conteudo = pedido.Conteudo,
                Tipo = string.IsNullOrWhiteSpace(mensagem.Tipo) ? "texto" : mensagem.Tipo!,
                Status = status,
                DataEnvio = agora,
                DataCriacao = agora,
                Autor = AutorDaMensagem.Humano,
                Legenda = pedido.Midia?.Legenda,
            };
            if (pedido.Midia != null) DetalhesDasMensagens.Aplicar(item, pedido.Midia, requestedConversationId);
            return await BuildResponseAsync(requestedConversationId, idEstabelecimento, item);
        }

        private static string? NormalizarChave(string? chave)
        {
            var limpa = chave?.Trim();
            if (string.IsNullOrEmpty(limpa)) return null;
            if (limpa.Length > EnvioRepositorio.TamanhoMaximoDaChave || limpa.Any(char.IsControl))
                throw new ConversationManagementException(422, "Idempotency-Key invalida (ate 100 caracteres).", "IDEMPOTENCY_KEY_INVALID");
            return limpa;
        }

        /// <summary>Reacao da loja (vazio tira). Mesmas travas do envio; a reacao vai pelo WhatsApp e fica guardada com quem reagiu.</summary>
        public async Task<ConversationActionResponseDto> ReactAsync(Guid requestedConversationId, Guid idEstabelecimento, int? actorUserId, string? actorName,
            Guid mensagemId, string? emoji)
        {
            var limpo = ReacaoRegras.Normalizar(emoji)
                ?? throw new ConversationManagementException(422, "Reacao invalida: use um emoji.", "CHAT_REACTION_INVALID");
            if (_envios == null || _reacoes == null || !await _envios.DisponivelAsync())
                throw new ConversationManagementException(503, "Reacoes ainda nao estao disponiveis.");
            var controle = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            EnsureNotClosed(controle);
            if (!StatusHumanos.Contains(controle.Status) || !controle.CanManualReply)
            {
                if (StatusHumanos.Contains(controle.Status) && controle.SendMode == JanelaWhatsApp.SomenteTemplate)
                    throw new ConversationManagementException(409, WhatsAppWindowExpiredMessage, WhatsAppWindowExpiredCode);
                throw new ConversationManagementException(409, "Reagir so e permitido em atendimento humano aberto.");
            }
            var (existe, provedor) = await _envios.CitavelAsync(idEstabelecimento, controle.ConversationId, mensagemId);
            if (!existe) throw new ConversationManagementException(404, "Mensagem nao encontrada nesta conversa.");
            if (provedor == null) throw new ConversationManagementException(422, "Esta mensagem nao permite reacao no WhatsApp.", "CHAT_REACTION_INVALID");
            await SendOperationalReactionAsync(requestedConversationId, idEstabelecimento, provedor, limpo);
            await _reacoes.DaLojaAsync(idEstabelecimento, mensagemId, actorUserId ?? 0, actorName, limpo);
            return await BuildResponseAsync(requestedConversationId, idEstabelecimento);
        }

        /// <summary>
        /// Aviso automatico ao cliente (Fase 6) ou mensagem do motoboy ao cliente (Fase D do fluxo de motoboy):
        /// grava a mensagem na conversa, marcada por <c>criadaPor</c> ("sistema" por padrao, ou o nome do
        /// motoboy), e envia pelo WhatsApp SEM exigir que a conversa esteja assumida por um atendente. A janela
        /// de 24h continua valendo: fora dela a conversa nao aceita texto livre e o envio e recusado (409).
        /// </summary>
        /// <summary>
        /// Numero pelo qual a resposta sai: o numero (canal) em que a conversa nasceu, para o cliente receber a resposta
        /// no mesmo WhatsApp que ele procurou. Conversas antigas, sem canal, usam o primeiro numero em uso da loja.
        /// </summary>
        private async Task<(string? DisplayPhone, string? PhoneNumberId)> ResolverNumeroDeEnvioAsync(Conversation conversa)
        {
            if (conversa.IdCanal.HasValue)
            {
                var canal = await _canais.ObterAsync(conversa.IdCanal.Value);
                if (canal != null && canal.Status != APIBack.Atendimento.StatusCanal.Inativo)
                {
                    return (canal.NumeroE164, canal.PhoneNumberId);
                }
            }

            var display = await _wabaPhoneRepository.ObterDisplayPhonePorEstabelecimentoAsync(conversa.IdEstabelecimento);
            var phoneNumberId = await _wabaPhoneRepository.ObterPhoneNumberIdPorEstabelecimentoAsync(conversa.IdEstabelecimento);
            return (display, phoneNumberId);
        }

        public async Task<Guid> SendSystemNoticeAsync(Guid requestedConversationId, Guid idEstabelecimento, string texto, string criadaPor = "sistema")
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                throw new ConversationManagementException(422, "Mensagem e obrigatoria.");
            }

            var controle = await EnsureControlAsync(requestedConversationId, idEstabelecimento);
            if (!controle.WindowOpen)
            {
                throw new ConversationManagementException(409, WhatsAppWindowExpiredMessage, WhatsAppWindowExpiredCode);
            }

            var conversa = await _conversationRepository.ObterPorIdAsync(controle.ConversationId)
                ?? throw new ConversationManagementException(404, "Conversa operacional nao encontrada.");
            var numeroDestino = await _clienteRepository.ObterTelefoneClienteAsync(conversa.IdCliente, conversa.IdEstabelecimento);
            if (string.IsNullOrWhiteSpace(numeroDestino))
            {
                throw new ConversationManagementException(422, "Telefone do cliente nao encontrado para envio.");
            }

            var (displayPhone, phoneNumberId) = await ResolverNumeroDeEnvioAsync(conversa);

            var agora = DateTime.UtcNow;
            var mensagem = new Message
            {
                Id = Guid.NewGuid(),
                IdConversa = controle.ConversationId,
                IdMensagemWa = $"notice-{Guid.NewGuid():N}",
                Direcao = DirecaoMensagem.Saida,
                Conteudo = texto.Trim(),
                DataHora = agora,
                DataCriacao = agora,
                DataEnvio = agora,
                CriadaPor = criadaPor,
                TipoOriginal = "text",
                Tipo = MessageTypeMapper.MapType("text", DirecaoMensagem.Saida, criadaPor),
                Status = "fila"
            };

            var persisted = await _messageService.AdicionarMensagemAsync(mensagem, displayPhone, numeroDestino);
            if (persisted == null)
            {
                throw new ConversationManagementException(409, "Nao foi possivel persistir a mensagem.");
            }

            if (string.IsNullOrWhiteSpace(phoneNumberId))
            {
                await _messageService.AtualizarStatusAsync(mensagem.Id, "falhou", "waba_not_configured", "PhoneNumberId nao configurado para o estabelecimento.");
                throw new ConversationManagementException(422, "Configuracao do WhatsApp Business ausente para este estabelecimento.");
            }

            try
            {
                await _whatsAppSender.SendTextAsync(mensagem.IdConversa, phoneNumberId, numeroDestino, mensagem.Conteudo, displayPhone, mensagem.Id);
                await _messageService.AtualizarStatusAsync(mensagem.Id, MessageStatusMapper.Enviada);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao enviar aviso automatico da conversa {Conversa}", mensagem.IdConversa);
                await _messageService.AtualizarStatusAsync(mensagem.Id, "falhou", "send_failed", ex.Message);
                throw new ConversationManagementException(422, $"Falha ao enviar mensagem pelo WhatsApp: {ex.Message}");
            }

            return mensagem.Id;
        }

        public async Task<Guid> SendOperationalMessageAsync(Guid requestedConversationId,Guid establishmentId,string body,string sender,byte[]? media,string? contentType,string? replyProviderId)
        {
            var control=await EnsureControlAsync(requestedConversationId,establishmentId);
            EnsureNotClosed(control);
            if(!control.WindowOpen) throw new ConversationManagementException(409,WhatsAppWindowExpiredMessage,WhatsAppWindowExpiredCode);
            var conversation=await _conversationRepository.ObterPorIdAsync(control.ConversationId) ?? throw new ConversationManagementException(404,"Conversa nao encontrada.");
            var destination=await _clienteRepository.ObterTelefoneClienteAsync(conversation.IdCliente,conversation.IdEstabelecimento);
            if(string.IsNullOrWhiteSpace(destination))throw new ConversationManagementException(422,"Telefone do cliente nao encontrado.");
            var (display,phoneId)=await ResolverNumeroDeEnvioAsync(conversation);
            if(string.IsNullOrWhiteSpace(phoneId))throw new ConversationManagementException(422,"WhatsApp da loja nao configurado.");
            var type=media==null?"text":contentType!.StartsWith("image/")?"image":"audio";
            var now=DateTime.UtcNow;
            var message=new Message{Id=Guid.NewGuid(),IdConversa=control.ConversationId,IdMensagemWa=$"courier-{Guid.NewGuid():N}",Direcao=DirecaoMensagem.Saida,Conteudo=string.IsNullOrEmpty(body)?type=="audio"?"[Audio]":"[Foto]":body,
                DataHora=now,DataCriacao=now,DataEnvio=now,CriadaPor=sender,TipoOriginal=type,Tipo=MessageTypeMapper.MapType(type,DirecaoMensagem.Saida,sender),Status="fila"};
            if(await _messageService.AdicionarMensagemAsync(message,display,destination)==null)throw new ConversationManagementException(409,"Nao foi possivel persistir o envio.");
            try { await _whatsAppSender.SendOperationalAsync(message.IdConversa,phoneId,destination,body,media,contentType,message.Id,replyProviderId);await _messageService.AtualizarStatusAsync(message.Id,MessageStatusMapper.Enviada); }
            catch(Exception ex){await _messageService.AtualizarStatusAsync(message.Id,"falhou","send_uncertain","Envio precisa de conferencia.");_logger.LogWarning(ex,"Envio do motoboy nao confirmado na conversa {ConversationId}",message.IdConversa);throw new ConversationManagementException(409,"Envio nao confirmado. Consulte a loja antes de tentar novamente.","CHAT_SEND_UNCERTAIN");}
            return message.Id;
        }

        public async Task SendOperationalReactionAsync(Guid id,Guid establishmentId,string providerId,string emoji)
        {
            var control=await EnsureControlAsync(id,establishmentId);EnsureNotClosed(control);
            if(!control.WindowOpen)throw new ConversationManagementException(409,WhatsAppWindowExpiredMessage,WhatsAppWindowExpiredCode);
            var conversation=await _conversationRepository.ObterPorIdAsync(control.ConversationId)??throw new ConversationManagementException(404,"Conversa nao encontrada.");
            var destination=await _clienteRepository.ObterTelefoneClienteAsync(conversation.IdCliente,conversation.IdEstabelecimento);
            var (_,phone)=await ResolverNumeroDeEnvioAsync(conversation);
            if(string.IsNullOrWhiteSpace(destination)||string.IsNullOrWhiteSpace(phone))throw new ConversationManagementException(422,"WhatsApp da loja indisponivel.");
            try{await _whatsAppSender.SendOperationalReactionAsync(control.ConversationId,phone,destination,providerId,emoji);}
            catch(HttpRequestException){throw new ConversationManagementException(502,"Reacao nao confirmada pelo WhatsApp. Atualize a conversa antes de tentar novamente.","CHAT_REACTION_UNCONFIRMED");}
        }
        private async Task<ConversationControlDto> EnsureControlAsync(Guid requestedConversationId, Guid idEstabelecimento)
        {
            var controle = await _conversationRepository.ObterControleConversaAsync(requestedConversationId, idEstabelecimento);
            if (controle == null)
            {
                throw new ConversationManagementException(404, "Conversa nao encontrada.");
            }

            return controle;
        }

        private static void EnsureNotClosed(ConversationControlDto controle)
        {
            if (StatusAbertos.Contains(controle.Status))
            {
                return;
            }

            throw new ConversationManagementException(409, "Conversa encerrada. Reabra antes de continuar.");
        }

        /// <summary>
        /// Agente que fica com a conversa. Sem id, e o usuario logado: o registro nasce aqui na primeira vez, porque quem decide se ele
        /// pode assumir e a permissao WhatsApp.assumir_conversa, ja conferida na rota. Com id, so vale agente da propria loja.
        /// </summary>
        private async Task<HandoverAgentDto?> ResolveAgentAsync(int? idAgente, int? actorUserId, Guid idEstabelecimento, string? fallbackName)
        {
            HandoverAgentDto? agente = null;

            if (idAgente is > 0)
            {
                agente = await _agenteService.ObterAgenteDaLojaAsync(idAgente.Value, idEstabelecimento);
                if (agente == null && actorUserId is > 0)
                {
                    // Super admin nao tem vinculo com a loja, mas pode usar o proprio agente.
                    var proprio = await _agenteService.ObterAgentePorUsuarioIdAsync(actorUserId.Value);
                    if (proprio?.Id == idAgente.Value) agente = proprio;
                }

                if (agente == null)
                {
                    throw new ConversationManagementException(422, "Esse atendente nao pertence a esta loja.");
                }
            }
            else if (actorUserId is > 0)
            {
                agente = await _agenteService.GarantirAgenteAsync(actorUserId.Value);
            }

            if (agente != null && string.IsNullOrWhiteSpace(agente.Nome) && !string.IsNullOrWhiteSpace(fallbackName))
            {
                agente.Nome = fallbackName;
            }

            return agente;
        }

        private async Task RegistrarEventoAsync(
            Guid conversationId,
            Guid idEstabelecimento,
            string tipo,
            string? actorName,
            string? fromStatus,
            string? toStatus,
            string? reason,
            string? closeType,
            string? source,
            int? actorUserId,
            int? actorAgentId,
            Dictionary<string, object?>? data = null)
        {
            var evento = new ConversationEventDto
            {
                Id = Guid.NewGuid(),
                Type = tipo,
                At = DateTime.UtcNow,
                ActorName = string.IsNullOrWhiteSpace(actorName) ? null : actorName.Trim(),
                FromStatus = fromStatus,
                ToStatus = toStatus,
                Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
                CloseType = string.IsNullOrWhiteSpace(closeType) ? null : closeType.Trim(),
                Source = string.IsNullOrWhiteSpace(source) ? "api" : source.Trim(),
                ActorUserId = actorUserId,
                ActorAgentId = actorAgentId,
                Data = data
            };

            await _conversationRepository.RegistrarEventoAsync(conversationId, evento, idEstabelecimento);
        }

        private async Task<ConversationActionResponseDto> BuildResponseAsync(
            Guid requestedConversationId,
            Guid idEstabelecimento,
            ConversationMessageItemDto? mensagem = null)
        {
            var detalhes = await _conversationRepository.ObterDetalhesConversaAsync(requestedConversationId, idEstabelecimento);
            var controle = await _conversationRepository.ObterControleConversaAsync(requestedConversationId, idEstabelecimento);
            var eventos = await _conversationRepository.ListarEventosConversaAsync(requestedConversationId, idEstabelecimento);

            // Toda acao sobre a conversa (assumir, devolver ao bot, fechar, reabrir, ler...) avisa as telas abertas.
            await _tempoReal.ConversaAtualizadaAsync(requestedConversationId, idEstabelecimento, "acao");

            return new ConversationActionResponseDto
            {
                Conversa = detalhes,
                Controle = controle,
                Eventos = eventos,
                Mensagem = mensagem
            };
        }

        private static string NormalizeStatus(string? status)
            => (status ?? string.Empty).Trim().ToLowerInvariant();

        private static string NormalizeCloseType(string? tipo)
            => string.IsNullOrWhiteSpace(tipo) ? "manual" : tipo.Trim().ToLowerInvariant();
    }
}
