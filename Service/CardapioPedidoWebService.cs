using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Automation.Interfaces;
using APIBack.DTOs.Cardapio;
using APIBack.DTOs.Delivery;
using APIBack.Model.Cardapio;
using APIBack.Model.Delivery;
using APIBack.Repository.Interface;
using APIBack.Service.Interface;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace APIBack.Service
{
    public sealed class CardapioPedidoWebService : ICardapioPedidoWebService
    {
        private const int LimiteFila = 50;
        private const string TipoEntrega = "entrega";
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly ICardapioPedidoWebRepository _repository;
        private readonly ICardapioRepository _cardapio;
        private readonly IConversationRepository _conversas;
        private readonly IClienteRepository _clientes;
        private readonly IClienteCadastroRepository _clientesCadastro;
        private readonly IWabaPhoneRepository _waba;
        private readonly ITrackingNoticeSender _sender;
        private readonly IPedidoCoreService _core;
        private readonly IRastreioRepository _rastreio;
        private readonly IMemoryCache _cache;
        private readonly ILogger<CardapioPedidoWebService> _logger;
        private readonly ISituacaoComercialService? _situacoes;
        private readonly ICardapioPagamentoService? _pagamentos;

        public CardapioPedidoWebService(
            ICardapioPedidoWebRepository repository,
            ICardapioRepository cardapio,
            IConversationRepository conversas,
            IClienteRepository clientes,
            IClienteCadastroRepository clientesCadastro,
            IWabaPhoneRepository waba,
            ITrackingNoticeSender sender,
            IPedidoCoreService core,
            IRastreioRepository rastreio,
            IMemoryCache cache,
            ILogger<CardapioPedidoWebService> logger,
            ISituacaoComercialService? situacoes = null,
            ICardapioPagamentoService? pagamentos = null)
        {
            _repository = repository;
            _cardapio = cardapio;
            _conversas = conversas;
            _clientes = clientes;
            _clientesCadastro = clientesCadastro;
            _waba = waba;
            _sender = sender;
            _core = core;
            _rastreio = rastreio;
            _cache = cache;
            _logger = logger;
            _situacoes = situacoes;
            _pagamentos = pagamentos;
        }

        private async Task ExigirCardapioDisponivelAsync(Guid estabelecimentoId)
        {
            if (_situacoes == null) return;
            var situacao = await _situacoes.ObterAsync(estabelecimentoId);
            if (situacao?.Situacao is SituacoesComerciais.Bloqueado or SituacoesComerciais.Implantacao)
                throw new KeyNotFoundException(CardapioPublicService.MensagemIndisponivel);
            if (!await _situacoes.TemModuloAsync(estabelecimentoId, "CARDAPIOWEB"))
                throw new KeyNotFoundException(CardapioPublicService.MensagemIndisponivel);
        }

        /// <summary>Monta os valores comuns dos templates configuraveis (avisos ao cliente) para um pedido do cardapio.</summary>
        private static Dictionary<string, string?> ValoresDoPedido(CardapioPedidoPublico pedido, string nomeLoja) => new()
        {
            ["cliente"] = TrackingNoticeService.FirstName(pedido.NomeCliente) ?? "cliente",
            ["loja"] = nomeLoja,
            ["itens"] = string.Join("\n", LinhasDoPedido(pedido)),
            ["total"] = QuickReplyRenderer.FormatMoney(pedido.Total),
            ["endereco"] = EhEntrega(pedido)
                ? TextoDoEndereco(LerEndereco(pedido.EnderecoEntregaJson)) ?? "-"
                : "Retirada no balcão",
        };

        // =====================================================================
        // Confirmacao pelo cliente
        // =====================================================================

        public async Task<CardapioConfirmacaoDto> IniciarConfirmacaoAsync(CardapioPedidoPublico pedido, string nomeLoja)
        {
            await _repository.ExpirarCodigosVencidosAsync(pedido.IdEstabelecimento);

            var variantes = CardapioConfirmacaoRules.VariantesTelefone(pedido.TelefoneCliente);
            var conversa = await _repository.ObterConversaPorTelefoneAsync(pedido.IdEstabelecimento, variantes);
            if (conversa is { JanelaAberta: true })
            {
                var settings = await _rastreio.GetSettingsAsync(pedido.IdEstabelecimento);
                var faltaPagar = FaltaPagar(pedido);
                var texto = TextoDeRecebido(pedido, settings, nomeLoja);
                // O envio so e aceito com a janela de 24h aberta: aceitar o envio e a prova de que o numero ja falou com a loja.
                // A redacao e configuravel (settings.ReceivedEnabled so controla o texto padrao vs custom); o envio em si
                // nao pode ser desligado aqui, pois tambem prova a janela aberta pro fluxo de codigo (cenario A/B).
                if (await TentarEnviarAsync(conversa.ConversaId, pedido.IdEstabelecimento, texto))
                {
                    var telefone = PhoneKey.ToE164(pedido.TelefoneCliente) ?? pedido.TelefoneCliente;
                    if (await _repository.MarcarAguardandoAceiteAsync(pedido.Id, telefone, conversa.ConversaId))
                    {
                        // Marcado depois do envio: o "pagamento aprovado" nunca chega antes do "recebemos".
                        if (faltaPagar) await MarcarAvisoDePagamentoPendenteAsync(pedido.Id);
                        return new CardapioConfirmacaoDto { Modo = "mensagem_enviada" };
                    }
                }
            }

            return await GerarCodigoAsync(pedido.Id);
        }

        public async Task<CardapioConfirmacaoDto> GerarNovoCodigoAsync(Guid id)
        {
            var pedido = await _repository.ObterAsync(id)
                ?? throw new KeyNotFoundException("Pedido nao encontrado.");
            await ExigirCardapioDisponivelAsync(pedido.IdEstabelecimento);
            await _repository.ExpirarCodigosVencidosAsync(pedido.IdEstabelecimento);
            return await GerarCodigoAsync(id);
        }

        public async Task<CardapioConfirmacaoDto> TrocarTelefoneAsync(Guid id, string telefoneBruto, string? codigo)
        {
            var pedido = await _repository.ObterAsync(id)
                ?? throw new KeyNotFoundException("Pedido nao encontrado.");
            // Alem do id (GUID), exige o codigo atual do pedido: so quem fez o pedido o conhece. Codigo ausente ou
            // errado responde igual a pedido inexistente, para nao revelar se o id existe.
            if (string.IsNullOrWhiteSpace(codigo) || !string.Equals(pedido.Codigo, codigo.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new KeyNotFoundException("Pedido nao encontrado.");
            }
            await ExigirCardapioDisponivelAsync(pedido.IdEstabelecimento);
            var telefone = PhoneKey.ToE164(telefoneBruto);
            if (telefone == null)
            {
                throw new InvalidOperationException("Informe um WhatsApp valido com DDD.");
            }

            var atualizado = await _repository.TrocarTelefoneAsync(id, telefone);
            if (!atualizado)
            {
                throw new InvalidOperationException("So e possivel trocar o WhatsApp enquanto o pedido aguarda confirmacao.");
            }

            return await GerarCodigoAsync(id);
        }

        private async Task<CardapioConfirmacaoDto> GerarCodigoAsync(Guid pedidoId)
        {
            // Dois pre-pedidos da mesma loja podem sortear o mesmo numero: o indice unico recusa e tentamos outro.
            for (var tentativa = 0; tentativa < 10; tentativa++)
            {
                var (atualizado, colisao) = await _repository.DefinirCodigoAsync(
                    pedidoId, CardapioConfirmacaoRules.GerarCodigo(), CardapioConfirmacaoRules.CodigoValidade);
                if (atualizado != null) return await ConfirmacaoPorCodigoAsync(atualizado);
                if (!colisao) throw new InvalidOperationException("Este pedido nao aceita um novo codigo.");
            }

            throw new InvalidOperationException("Nao foi possivel gerar o codigo agora. Tente novamente.");
        }

        private async Task<CardapioConfirmacaoDto> ConfirmacaoPorCodigoAsync(CardapioPedidoPublico pedido)
        {
            var telefoneDaLoja = await _waba.ObterDisplayPhoneParaServicoAsync(pedido.IdEstabelecimento, "cardapio_web");
            return new CardapioConfirmacaoDto
            {
                Modo = CardapioCanalConfirmacao.Codigo,
                Codigo = pedido.CodigoConfirmacao,
                ExpiraEm = pedido.CodigoExpiraEm,
                WhatsappUrl = pedido.CodigoConfirmacao == null
                    ? null
                    : CardapioConfirmacaoRules.LinkWhatsapp(telefoneDaLoja, pedido.CodigoConfirmacao)
            };
        }

        public async Task<CardapioPedidoPublicoStatusDto?> ObterStatusAsync(Guid id)
        {
            var pedido = await _repository.ObterAsync(id);
            if (pedido == null) return null;
            await ExigirCardapioDisponivelAsync(pedido.IdEstabelecimento);

            var vencido = pedido.Status == CardapioPedidoStatus.AguardandoCodigo
                && (!pedido.CodigoExpiraEm.HasValue || pedido.CodigoExpiraEm.Value <= DateTimeOffset.UtcNow);
            var status = vencido ? CardapioPedidoStatus.Expirado : pedido.Status;
            var (statusEntrega, rastreio) = await AndamentoDaEntregaAsync(pedido);

            return new CardapioPedidoPublicoStatusDto
            {
                StatusEntrega = statusEntrega,
                RastreioToken = rastreio,
                ProntoParaRetirar = await ProntoParaRetirarAsync(pedido, statusEntrega),
                FormaPagamento = pedido.PagamentoOnline
                    ? CardapioPagamentoRules.FormaPagamentoDoPedido(pedido.MetodoOnline)
                    : pedido.FormaPagamento,
                Id = pedido.Id,
                Codigo = pedido.Codigo,
                Status = status,
                TipoEntrega = pedido.TipoEntrega,
                MotivoRecusa = status == CardapioPedidoStatus.Recusado ? pedido.MotivoRecusa : null,
                NumeroPedido = pedido.IdPedido,
                TelefoneCheckout = pedido.TelefoneCliente,
                TelefoneConfirmado = pedido.TelefoneContato,
                Confirmacao = status == CardapioPedidoStatus.AguardandoCodigo ? await ConfirmacaoPorCodigoAsync(pedido) : null,
                // Pagamento e aceite sao mostrados separados: "pagamento confirmado" nao quer dizer "pedido aceito".
                Pagamento = _pagamentos == null ? null : await _pagamentos.ResumoAsync(pedido),
                PodeCancelar = status is CardapioPedidoStatus.Pendente or CardapioPedidoStatus.AguardandoCodigo or CardapioPedidoStatus.Expirado
                    or CardapioPedidoStatus.AguardandoPagamento or CardapioPedidoStatus.AguardandoAceite,
                MotivoCancelamento = status == CardapioPedidoStatus.Cancelado ? pedido.MotivoCancelamento : null
            };
        }

        /// <summary>
        /// Depois do aceite o cliente acompanha o pedido real (entrega e retirada); o link do mapa so existe na entrega com motoboy
        /// a caminho.
        /// </summary>
        private async Task<(string? Status, string? Rastreio)> AndamentoDaEntregaAsync(CardapioPedidoPublico pedido)
        {
            if (pedido.Status != CardapioPedidoStatus.Aceito || pedido.IdPedido is not { } idPedido) return (null, null);

            var status = await _repository.ObterStatusPedidoRealAsync(pedido.IdEstabelecimento, idPedido);
            if (!EhEntrega(pedido) || status is not ("atribuido" or "em_rota")) return (status, null);
            try
            {
                return (status, await _rastreio.EnsureTokenAsync(idPedido));
            }
            catch (Exception ex)
            {
                // Sem o link o cliente continua acompanhando pelas etapas.
                _logger.LogWarning(ex, "Link de rastreio do pedido {Pedido} indisponivel.", idPedido);
                return (status, null);
            }
        }

        /// <summary>O mesmo "pronto" que dispara o "pode vir retirar" no WhatsApp; pedido encerrado nao esta mais esperando.</summary>
        private async Task<bool> ProntoParaRetirarAsync(CardapioPedidoPublico pedido, string? statusReal)
        {
            if (EhEntrega(pedido) || pedido.IdPedido is not { } idPedido) return false;
            if (statusReal is null or "concluido" or "cancelado" or "encerrado_auto") return false;
            return await _repository.PedidoRealProntoAsync(pedido.IdEstabelecimento, idPedido);
        }

        // =====================================================================
        // Mensagem recebida pelo webhook
        // =====================================================================

        public async Task<bool> TentarConfirmarPorMensagemAsync(Guid conversaId, string? texto)
        {
            var extraido = CardapioConfirmacaoRules.ExtrairCodigo(texto);
            if (extraido == null) return false;

            var conversa = await _conversas.ObterPorIdAsync(conversaId);
            if (conversa == null) return false;

            var estabelecimentoId = conversa.IdEstabelecimento;
            var telefone = await _clientes.ObterTelefoneClienteAsync(conversa.IdCliente, estabelecimentoId);
            if (string.IsNullOrWhiteSpace(telefone)) return false;

            var chave = $"cardapio-codigo:{estabelecimentoId:N}:{PhoneKey.From(telefone) ?? conversaId.ToString("N")}";
            // Chutar codigos de 4 digitos: depois de poucos erros a mensagem segue como conversa normal.
            if (Bloqueado(chave)) return false;

            var telefoneContato = PhoneKey.ToE164(telefone) ?? telefone;
            if (await _repository.CodigoDeOutroTelefoneAsync(estabelecimentoId, extraido.Value.Codigo, telefoneContato))
            {
                await TentarEnviarAsync(conversaId, estabelecimentoId, CardapioConfirmacaoRules.CodigoDeOutroTelefone());
                return true;
            }

            var pedido = await _repository.ConfirmarPorCodigoAsync(estabelecimentoId, extraido.Value.Codigo, telefoneContato, conversaId);
            if (pedido == null)
            {
                RegistrarFalha(chave);
                // "4821" sozinho pode ser outra coisa (numero da casa); "codigo 4821" e claramente a confirmacao.
                if (!extraido.Value.Explicito) return false;

                await TentarEnviarAsync(conversaId, estabelecimentoId, CardapioConfirmacaoRules.CodigoInvalido());
                return true;
            }

            var nomeLoja = await NomeDaLojaAsync(estabelecimentoId);
            var settings = await _rastreio.GetSettingsAsync(estabelecimentoId);
            var mensagem = TextoDeRecebido(pedido, settings, nomeLoja);
            if (await TentarEnviarAsync(conversaId, estabelecimentoId, mensagem) && FaltaPagar(pedido))
                await MarcarAvisoDePagamentoPendenteAsync(pedido.Id);
            return true;
        }

        private static bool FaltaPagar(CardapioPedidoPublico pedido) => pedido.PagamentoOnline && !pedido.Pago;

        /// <summary>
        /// O "recebemos" conforme o pagamento: presencial segue o texto de sempre; online sem pagar nao diz que ja foi ao
        /// restaurante; online pago antes da confirmacao ja avisa que o pagamento foi aprovado.
        /// </summary>
        private static string TextoDeRecebido(CardapioPedidoPublico pedido, NoticeSettings settings, string nomeLoja)
        {
            var faltaPagar = FaltaPagar(pedido);
            var texto = QuickReplyRenderer.Render(
                faltaPagar ? settings.ReceivedAwaitingPaymentText : settings.ReceivedText, ValoresDoPedido(pedido, nomeLoja)).Texto;
            if (faltaPagar) return $"{texto}\n\n{CardapioPagamentoRules.LinhaFaltaPagar}";
            return pedido.PagamentoOnline ? $"{texto}\n\n{CardapioPagamentoRules.LinhaPagamentoAprovado}" : texto;
        }

        private async Task MarcarAvisoDePagamentoPendenteAsync(Guid id)
        {
            try
            {
                await _repository.MarcarAvisoDePagamentoPendenteAsync(id);
            }
            catch (Exception ex)
            {
                // A confirmacao do pedido ja valeu: so o aviso de pagamento aprovado fica sem sair.
                _logger.LogWarning(ex, "Aviso de pagamento do pedido do cardapio {Pedido} nao ficou marcado.", id);
            }
        }

        public async Task<int> AvisarPagamentosAprovadosAsync(Guid? somente = null)
        {
            var pagos = await _repository.ReservarAvisosDePagamentoAsync(20, somente) ?? Array.Empty<CardapioPedidoPublico>();
            var avisados = 0;
            foreach (var pedido in pagos)
            {
                if (!pedido.IdConversa.HasValue) continue;
                var nomeLoja = await NomeDaLojaAsync(pedido.IdEstabelecimento);
                if (await TentarEnviarAsync(pedido.IdConversa.Value, pedido.IdEstabelecimento,
                        CardapioPagamentoRules.PagamentoAprovado(pedido.NomeCliente, nomeLoja, pedido.Codigo, pedido.Total)))
                    avisados++;
            }
            return avisados;
        }

        private sealed class ContadorDeFalhas
        {
            public int Falhas;
        }

        private bool Bloqueado(string chave) =>
            _cache.TryGetValue(chave, out ContadorDeFalhas? contador)
            && contador is { Falhas: >= CardapioConfirmacaoRules.MaxTentativasErradas };

        private void RegistrarFalha(string chave)
        {
            var contador = _cache.GetOrCreate(chave, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CardapioConfirmacaoRules.JanelaTentativas;
                return new ContadorDeFalhas();
            })!;
            Interlocked.Increment(ref contador.Falhas);
        }

        // =====================================================================
        // Fila e decisao do restaurante
        // =====================================================================

        public async Task<IReadOnlyList<CardapioPedidoAguardandoDto>> ListarAguardandoAsync(Guid estabelecimentoId) =>
            (await _repository.ListarAguardandoAceiteAsync(estabelecimentoId, LimiteFila)).Select(MapearAguardando).ToList();

        public async Task<AceitarCardapioPedidoResultDto> AceitarAsync(Guid estabelecimentoId, int actorUserId, Guid id)
        {
            var pedido = await _repository.ObterAsync(estabelecimentoId, id)
                ?? throw new DeliveryDomainException(404, "CARDAPIO_PEDIDO_NOT_FOUND", "Pedido do cardapio nao encontrado.");
            if (pedido.Status == CardapioPedidoStatus.Aceito)
            {
                // Clique duplo depois de concluido: devolve o que ja foi feito, sem avisar o cliente de novo.
                return new AceitarCardapioPedidoResultDto { Id = pedido.Id, PedidoId = pedido.IdPedido, TotalCliente = pedido.Total };
            }

            // Reserva primeiro (aguardando_aceite -> aceitando): a recusa e o cancelamento do cliente nao passam mais, e pedido
            // online sem dinheiro confirmado nunca e reservado. So depois o pedido real nasce.
            if (!await _repository.IniciarAceiteAsync(estabelecimentoId, id))
            {
                if (pedido.PagamentoOnline && !pedido.Pago && pedido.Status == CardapioPedidoStatus.AguardandoAceite)
                    throw new DeliveryDomainException(409, "CARDAPIO_PAGAMENTO_PENDENTE", "O pagamento online deste pedido ainda nao foi confirmado.");
                throw new DeliveryDomainException(409, "CARDAPIO_PEDIDO_STATUS",
                    "Este pedido nao esta mais aguardando aceite. Atualize a lista.");
            }

            int? pedidoId = null;
            decimal? totalPedido = null;
            var avisos = new List<string>();
            try
            {
                // O pedido real nasce pelo nucleo, com a origem cardapio_web e o codigo do pedido como origemRef:
                // aceitar de novo (clique duplo, dois atendentes) devolve o mesmo pedido em vez de criar outro.
                // Entrega e retirada nascem igual: a modalidade (MontarPedido) tira a retirada da fila de motoboy e da taxa.
                var criado = await _core.CreateAsync(estabelecimentoId, actorUserId, MontarPedido(pedido), idempotencyKey: null);
                if (string.Equals(criado.Status, "rascunho", StringComparison.OrdinalIgnoreCase))
                {
                    // A loja pode exigir confirmacao dos pedidos de cliente; aqui o atendente acabou de aceitar.
                    criado = await _core.ConfirmAsync(estabelecimentoId, actorUserId, criado.Id);
                }
                pedidoId = criado.Id;
                totalPedido = criado.Total;
                avisos.AddRange(criado.Avisos);
            }
            catch
            {
                await _repository.DesfazerAceiteAsync(estabelecimentoId, id);
                throw;
            }
            if (pedido.PagamentoOnline && totalPedido.HasValue && totalPedido.Value > pedido.Total)
            {
                avisos.Add($"O cliente pagou {CardapioConfirmacaoRules.Dinheiro(pedido.Total)} online; o pedido no delivery ficou em " +
                           $"{CardapioConfirmacaoRules.Dinheiro(totalPedido.Value)}. Nao cobre a diferenca na entrega sem combinar com o cliente.");
            }

            var resultado = new AceitarCardapioPedidoResultDto
            {
                Id = pedido.Id,
                PedidoId = pedidoId,
                TotalCliente = pedido.Total,
                TotalPedido = totalPedido,
                Avisos = avisos
            };

            // So quem muda o status de fato avisa o cliente: dois cliques nao mandam duas mensagens.
            if (!await _repository.MarcarAceitoAsync(estabelecimentoId, id, pedidoId)) return resultado;

            // A loja aceitou antes de o aviso de pagamento sair: ele vai primeiro, para a conversa ficar na ordem.
            if (pedido.PagamentoOnline)
            {
                try
                {
                    await AvisarPagamentosAprovadosAsync(pedido.Id);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Aviso de pagamento do pedido aceito {Pedido} nao saiu.", pedido.Id);
                }
            }

            if (pedido.IdConversa.HasValue)
            {
                var nomeLoja = await NomeDaLojaAsync(estabelecimentoId);
                var settings = await _rastreio.GetSettingsAsync(estabelecimentoId);
                if (settings.AcceptedEnabled)
                {
                    var texto = QuickReplyRenderer.Render(settings.AcceptedText, ValoresDoPedido(pedido, nomeLoja)).Texto;
                    resultado.ClienteAvisado = await TentarEnviarAsync(pedido.IdConversa.Value, estabelecimentoId, texto);
                }
            }
            return resultado;
        }

        public async Task RecusarAsync(Guid estabelecimentoId, Guid id, string? motivo)
        {
            var motivoLimpo = CardapioConfirmacaoRules.NormalizarMotivo(motivo);

            // Recusa e reembolso integral (se pago) gravados na mesma transacao, com o pre-pedido travado contra o aceite.
            var decisao = await _repository.RecusarAsync(estabelecimentoId, id, motivoLimpo);
            if (decisao.Pedido == null)
                throw new DeliveryDomainException(404, "CARDAPIO_PEDIDO_NOT_FOUND", "Pedido do cardapio nao encontrado.");
            if (!decisao.Mudou)
            {
                // Clique duplo na recusa: nada a fazer. Qualquer outro status (aceitando, aceito, cancelado) e conflito.
                if (decisao.Status == CardapioPedidoStatus.Recusado) return;
                throw new DeliveryDomainException(409, "CARDAPIO_PEDIDO_STATUS",
                    "Este pedido nao esta mais aguardando aceite. Atualize a lista.");
            }

            var pedido = decisao.Pedido;
            if (pedido.IdConversa.HasValue)
            {
                var nomeLoja = await NomeDaLojaAsync(estabelecimentoId);
                await TentarEnviarAsync(pedido.IdConversa.Value, estabelecimentoId, decisao.ReembolsoId.HasValue
                    ? CardapioPagamentoRules.PedidoRecusadoComEstorno(pedido.NomeCliente, nomeLoja, motivoLimpo, decisao.ValorReembolso)
                    : CardapioConfirmacaoRules.PedidoRecusado(pedido.NomeCliente, nomeLoja, motivoLimpo));
            }

            if (_pagamentos != null)
            {
                try
                {
                    await _pagamentos.AposEncerrarAsync(decisao);
                }
                catch (Exception ex)
                {
                    // O reembolso ja esta gravado: o trabalhador do cardapio tenta de novo.
                    _logger.LogWarning(ex, "Reembolso do pedido recusado {Pedido} fica para o trabalhador.", id);
                }
            }
        }

        /// <summary>
        /// Disparo manual: avisa que o pedido de retirada ja esta pronto (so depois de aceito, so retirada). Devolve se a mensagem
        /// saiu (false: aviso desligado nas configuracoes, pedido sem conversa ou WhatsApp recusou).
        /// </summary>
        public async Task<bool> ProntoParaRetiradaAsync(Guid estabelecimentoId, Guid id)
        {
            var pedido = await _repository.ObterAsync(estabelecimentoId, id)
                ?? throw new DeliveryDomainException(404, "CARDAPIO_PEDIDO_NOT_FOUND", "Pedido do cardapio nao encontrado.");
            return await AvisarProntoAsync(estabelecimentoId, pedido);
        }

        /// <summary>
        /// O mesmo aviso pelo numero do pedido real: e o que o card de Pedidos conhece. So vale para a retirada do cardapio web
        /// ainda em aberto (pedido concluido, cancelado ou encerrado nao recebe "pronto").
        /// </summary>
        public async Task<bool> ProntoParaRetiradaDoPedidoAsync(Guid estabelecimentoId, int pedidoId)
        {
            var pedido = await _repository.ObterPorPedidoAsync(estabelecimentoId, pedidoId)
                ?? throw new DeliveryDomainException(404, "CARDAPIO_PEDIDO_NOT_FOUND",
                    "Esse aviso so existe para pedido de retirada feito pelo cardapio web.");
            var statusReal = await _repository.ObterStatusPedidoRealAsync(estabelecimentoId, pedidoId);
            if (statusReal is "concluido" or "cancelado" or "encerrado_auto")
            {
                throw new DeliveryDomainException(409, "CARDAPIO_PEDIDO_STATUS", "Esse pedido ja foi encerrado.");
            }
            return await AvisarProntoAsync(estabelecimentoId, pedido);
        }

        private async Task<bool> AvisarProntoAsync(Guid estabelecimentoId, CardapioPedidoPublico pedido)
        {
            if (pedido.Status != CardapioPedidoStatus.Aceito || EhEntrega(pedido))
            {
                throw new DeliveryDomainException(409, "CARDAPIO_PEDIDO_STATUS",
                    "Esse aviso so vale para pedido de retirada ja aceito.");
            }
            if (!pedido.IdConversa.HasValue) return false;

            var settings = await _rastreio.GetSettingsAsync(estabelecimentoId);
            if (!settings.ProntoRetiradaEnabled) return false;

            var nomeLoja = await NomeDaLojaAsync(estabelecimentoId);
            var texto = QuickReplyRenderer.Render(settings.ProntoRetiradaText, ValoresDoPedido(pedido, nomeLoja)).Texto;
            return await TentarEnviarAsync(pedido.IdConversa.Value, estabelecimentoId, texto);
        }

        // =====================================================================
        // Montagem dos dados
        // =====================================================================

        private static bool EhEntrega(CardapioPedidoPublico pedido) =>
            string.Equals(pedido.TipoEntrega, TipoEntrega, StringComparison.OrdinalIgnoreCase);

        private sealed class ItensArmazenados
        {
            public List<CardapioPedidoPublicoItemRequest>? Solicitado { get; set; }
            public List<CardapioCotacaoItemDto>? Cotacao { get; set; }
        }

        private static ItensArmazenados LerItens(string? json)
        {
            try
            {
                return JsonSerializer.Deserialize<ItensArmazenados>(string.IsNullOrWhiteSpace(json) ? "{}" : json, Json)
                    ?? new ItensArmazenados();
            }
            catch (JsonException)
            {
                return new ItensArmazenados();
            }
        }

        private static CardapioEnderecoArmazenado? LerEndereco(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                return JsonSerializer.Deserialize<CardapioEnderecoArmazenado>(json, Json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static IEnumerable<string> LinhasDoPedido(CardapioPedidoPublico pedido) =>
            (LerItens(pedido.ItensJson).Cotacao ?? new List<CardapioCotacaoItemDto>())
                .Select(item => CardapioConfirmacaoRules.LinhaDoItem(
                    item.Quantidade, item.ProdutoNome, item.AdicionaisSelecionados.Select(a => a.Nome)));

        private static string? TextoDoEndereco(CardapioEnderecoArmazenado? endereco)
        {
            if (endereco == null || string.IsNullOrWhiteSpace(endereco.Logradouro)) return null;
            var complemento = string.IsNullOrWhiteSpace(endereco.Complemento) ? string.Empty : $" ({endereco.Complemento.Trim()})";
            var bairro = string.IsNullOrWhiteSpace(endereco.Bairro) ? string.Empty : $" – {endereco.Bairro.Trim()}";
            return $"{endereco.Logradouro.Trim()}, {endereco.Numero?.Trim()}{complemento}{bairro}";
        }

        private static CardapioPedidoAguardandoDto MapearAguardando(CardapioPedidoPublico pedido)
        {
            var itens = LerItens(pedido.ItensJson);
            var solicitados = itens.Solicitado ?? new List<CardapioPedidoPublicoItemRequest>();
            var linhas = (itens.Cotacao ?? new List<CardapioCotacaoItemDto>())
                .Select(item => new CardapioPedidoAguardandoItemDto
                {
                    Quantidade = item.Quantidade,
                    Nome = item.ProdutoNome,
                    Adicionais = item.AdicionaisSelecionados.Select(a => a.Nome).ToList(),
                    Observacao = item.Observacao
                })
                .ToList();

            return new CardapioPedidoAguardandoDto
            {
                Id = pedido.Id,
                Codigo = pedido.Codigo,
                ConfirmadoEm = pedido.ConfirmadoEm ?? new DateTimeOffset(DateTime.SpecifyKind(pedido.CreatedAt, DateTimeKind.Utc)),
                NomeCliente = pedido.NomeCliente,
                Telefone = pedido.TelefoneContato ?? pedido.TelefoneCliente,
                TelefoneCheckout = pedido.TelefoneCliente,
                TelefoneConfirmado = pedido.TelefoneContato,
                TipoEntrega = pedido.TipoEntrega,
                Endereco = EhEntrega(pedido) ? TextoDoEndereco(LerEndereco(pedido.EnderecoEntregaJson)) : null,
                Itens = linhas.Count > 0
                    ? linhas
                    : solicitados.Select(item => new CardapioPedidoAguardandoItemDto { Quantidade = item.Quantidade, Nome = "Item" }).ToList(),
                Observacoes = pedido.Observacoes,
                FormaPagamento = pedido.PagamentoOnline ? CardapioPagamentoRules.FormaPagamentoDoPedido(pedido.MetodoOnline) : pedido.FormaPagamento,
                Total = pedido.Total,
                PagoOnline = pedido.PagamentoOnline && pedido.Pago,
                Status = pedido.Status
            };
        }

        private static CreatePedidoRequest MontarPedido(CardapioPedidoPublico pedido)
        {
            var endereco = LerEndereco(pedido.EnderecoEntregaJson) ?? new CardapioEnderecoArmazenado();
            var itens = LerItens(pedido.ItensJson).Solicitado ?? new List<CardapioPedidoPublicoItemRequest>();

            var observacoes = pedido.Observacoes;
            if (!string.IsNullOrWhiteSpace(endereco.Referencia))
            {
                observacoes = string.IsNullOrWhiteSpace(observacoes)
                    ? $"Ref.: {endereco.Referencia.Trim()}"
                    : $"{observacoes.Trim()} | Ref.: {endereco.Referencia.Trim()}";
            }
            if (observacoes is { Length: > 500 }) observacoes = observacoes[..500];

            return new CreatePedidoRequest
            {
                NomeCliente = pedido.NomeCliente,
                TelefoneCliente = pedido.TelefoneContato ?? pedido.TelefoneCliente,
                Rua = endereco.Logradouro,
                Numero = endereco.Numero,
                Complemento = endereco.Complemento,
                Bairro = endereco.Bairro,
                Cidade = endereco.Cidade,
                Estado = endereco.Uf,
                Cep = endereco.Cep,
                Latitude = endereco.Latitude,
                Longitude = endereco.Longitude,
                TipoPagamento = pedido.PagamentoOnline ? CardapioPagamentoRules.FormaPagamentoDoPedido(pedido.MetodoOnline) : pedido.FormaPagamento,
                Observacoes = observacoes,
                Origem = PedidoOrigem.CardapioWeb,
                // O pedido entrou no cardápio com a loja aberta: aceitar depois do fechamento é operar pedido existente.
                JaRecebidoComLojaAberta = true,
                // O cliente escolheu no cardápio: entrega vai para motoboy, retirada não.
                Modalidade = EhEntrega(pedido) ? APIBack.Model.Delivery.PedidoModalidade.Delivery : APIBack.Model.Delivery.PedidoModalidade.Retirada,
                OrigemRef = pedido.Codigo,
                ConversaId = pedido.IdConversa,
                Itens = itens.Select(item => new PedidoItemRequest
                {
                    ProdutoId = item.ProdutoId,
                    Quantidade = item.Quantidade,
                    Observacao = item.Observacao,
                    AdicionalItemIds = item.AdicionalItemIds
                }).ToList()
            };
        }

        // =====================================================================
        // Envio
        // =====================================================================

        private async Task<string> NomeDaLojaAsync(Guid estabelecimentoId)
        {
            var loja = await _cardapio.ObterEstabelecimentoPublicoAsync(estabelecimentoId, null);
            return string.IsNullOrWhiteSpace(loja?.NomePublico) ? loja?.NomeFantasia ?? "restaurante" : loja.NomePublico!;
        }

        /// <summary>Manda pela conversa do cliente; falha (janela fechada, WhatsApp fora) vira false, nunca excecao.</summary>
        private async Task<bool> TentarEnviarAsync(Guid conversaId, Guid estabelecimentoId, string texto)
        {
            try
            {
                await _sender.SendAsync(conversaId, estabelecimentoId, texto);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Mensagem do pedido do cardapio nao enviada (conversa {Conversa}).", conversaId);
                return false;
            }
        }
    }
}
