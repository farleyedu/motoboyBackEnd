using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.DTOs.Clientes;
using APIBack.Model.Cardapio;
using APIBack.Model.Delivery;
using APIBack.Repository.Interface;
using APIBack.Service.Interface;

namespace APIBack.Service
{
    public sealed class PedidoCoreService : IPedidoCoreService
    {
        private const int MaxOrigemRefLength = 120;
        // Texto da coluna legada pedido.items: guarda acentos e "+" legiveis (nao vai para HTML).
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly IPedidoQueueRepository _queue;
        private readonly IRestaurantSettingsRepository _restaurant;
        private readonly ICardapioRepository _cardapio;
        private readonly IDeliveryZonaRepository _zonas;
        private readonly IHorarioOperacaoRepository _horarios;
        private readonly IAtendenteConfirmacaoSender _confirmacaoAtendente;
        private readonly IClienteCadastroRepository _clientes;
        private readonly IClienteEnderecoRepository _enderecos;

        public PedidoCoreService(
            IPedidoQueueRepository queue,
            IRestaurantSettingsRepository restaurant,
            ICardapioRepository cardapio,
            IDeliveryZonaRepository zonas,
            IHorarioOperacaoRepository horarios,
            IAtendenteConfirmacaoSender confirmacaoAtendente,
            IClienteCadastroRepository clientes,
            IClienteEnderecoRepository enderecos)
        {
            _queue = queue;
            _restaurant = restaurant;
            _cardapio = cardapio;
            _zonas = zonas;
            _horarios = horarios;
            _confirmacaoAtendente = confirmacaoAtendente;
            _clientes = clientes;
            _enderecos = enderecos;
        }

        public async Task<CreatedPedidoDto> CreateAsync(Guid estabelecimentoId, int actorUserId, CreatePedidoRequest request, string? idempotencyKey, bool autoAtribuir = true)
        {
            var order = await BuildAsync(estabelecimentoId, request, idempotencyKey, exigirLojaAberta: true);
            // Valida o endereço antes de criar o pedido: metadados inválidos não podem deixar um pedido criado com resposta de erro.
            if (order.ClienteId.HasValue && !string.IsNullOrWhiteSpace(order.Estado)) ClienteEnderecoRules.Validate(AddressInput(order, request));
            var created = await _queue.CreatePedidoAsync(estabelecimentoId, actorUserId, order);
            if (!created.JaExistia) await SaveAddressAsync(estabelecimentoId, order, request);
            var isPending = string.Equals(created.Status, "pendente", StringComparison.OrdinalIgnoreCase);
            // Retirada nunca vai para motoboy: nem tenta a autoatribuicao.
            if (autoAtribuir && !created.JaExistia && isPending && order.Modalidade != PedidoModalidade.Retirada)
            {
                await TryAutoAssignAsync(estabelecimentoId, actorUserId, created.Id);
            }
            if (!created.JaExistia && order.Origem == PedidoOrigem.Atendente)
                await _horarios.RegistrarAberturaPorPedidoAsync(estabelecimentoId, actorUserId);
            if (!created.JaExistia && isPending && order.Origem == PedidoOrigem.Atendente)
            {
                // Pedido feito pelo atendente (telefone/balcao): confirma com o cliente mostrando os itens,
                // sempre, mesmo que ele tenha desligado os avisos automaticos de rastreio (nao e a mesma coisa:
                // esta existe pra pegar erro de digitacao, nao pra rastrear entrega). Nunca lanca.
                await _confirmacaoAtendente.TrySendAsync(estabelecimentoId, created.Id);
            }
            return created;
        }

        /// <summary>
        /// Venda de balcao pelo Caixa (6C5): pedido sem endereco (fica na posicao da loja), so com itens do cardapio (sem linha avulsa e
        /// sem taxa), pago e entregue na hora pela conclusao do balcao, que publica a venda no livro. Mesma chave devolve o mesmo pedido
        /// (origem_ref "caixa:{chave}"). Sem autoatribuicao de motoboy e sem mensagem ao cliente. Com <c>Concluir</c> false o pedido fica
        /// pendente e segue o fluxo da loja (cozinha, retirada); a venda so vai para o livro quando o fluxo concluir.
        /// </summary>
        private const int DefaultPreparoRetiradaMin = 20;

        public async Task<CreatedPedidoDto> CreateBalcaoAsync(Guid estabelecimentoId, int actorUserId, PedidoBalcao balcao)
        {
            if (balcao.Itens is not { Count: > 0 } || balcao.Itens.Any(item => item?.ProdutoId is not { } id || id == Guid.Empty))
                throw new DeliveryDomainException(422, "INVALID_ORDER", "Venda de balcão: escolha produtos do cardápio.");
            // Loja, horario e produtos nao dependem um do outro: as leituras andam juntas e as recusas seguem na ordem de sempre.
            var ids = balcao.Itens.Select(item => item.ProdutoId!.Value).Distinct().ToList();
            var lojaTarefa = _restaurant.GetAsync(estabelecimentoId);
            var aberturaTarefa = _horarios.AvaliarAberturaAsync(estabelecimentoId, DateTimeOffset.UtcNow);
            var produtosTarefa = _cardapio.ListarProdutosPublicosPorIdsAsync(estabelecimentoId, ids, exigirPublicoWeb: false);
            await Task.WhenAll(lojaTarefa, aberturaTarefa, produtosTarefa);
            var restaurant = await lojaTarefa;
            // Venda nova de balcao e pedido novo: loja fechada (horario ou pausa) nao recebe, nem pelo Caixa.
            ExigirLojaAberta(await aberturaTarefa, restaurant);
            if (restaurant?.Latitude is not { } latitude || restaurant.Longitude is not { } longitude)
                throw new DeliveryDomainException(409, "LOJA_SEM_LOCAL", "Cadastre o endereço da loja em Configurações antes de vender no balcão.");

            var products = (await produtosTarefa).ToDictionary(product => product.Id);
            var priced = PedidoPricing.Price(balcao.Itens, products, allowFreeLines: false);
            var total = priced.Subtotal;
            if (total <= 0 || total > OrderCoreRules.MaxMoney)
                throw new DeliveryDomainException(422, "INVALID_ORDER", "Valor da venda inválido.");
            // Pagamento dividido: as partes têm de cobrir o total de agora; se o preço mudou, recusa antes de criar o pedido.
            if (balcao.TotalEsperado is { } esperado && esperado != total)
                throw new DeliveryDomainException(422, "INVALID_ORDER", $"As partes somam R$ {esperado:N2}, mas a venda é de R$ {total:N2}. Confira os preços e divida de novo.");
            if (balcao.ValorRecebido is { } recebido && recebido < total)
                throw new DeliveryDomainException(422, "INVALID_ORDER", $"Valor recebido menor que o total (R$ {total:N2}).");

            var nome = string.IsNullOrWhiteSpace(balcao.NomeCliente) ? "Balcão" : balcao.NomeCliente.Trim();
            var order = new ManualOrder
            {
                NomeCliente = nome, TelefoneCliente = string.IsNullOrWhiteSpace(balcao.TelefoneCliente) ? null : balcao.TelefoneCliente.Trim(),
                EnderecoEntrega = "Balcão", Rua = "Balcão", Numero = "s/n", Bairro = restaurant.Bairro ?? "Balcão", Cidade = restaurant.Cidade ?? "",
                Latitude = latitude, Longitude = longitude,
                Items = LegacyItemsJson(priced.Lines), Lines = priced.Lines, Value = total, Subtotal = total, TaxaEntrega = 0m,
                // Forma informada no balcão = o cliente pagou agora: o pedido já nasce pago (quem lê não cobra de novo). Sem forma, nasce
                // pendente e a venda fica a receber até o Caixa receber.
                TipoPagamento = balcao.TipoPagamento, StatusPagamento = balcao.TipoPagamento is null ? null : "Pago",
                Troco = balcao.ValorRecebido, Observacoes = balcao.Observacoes,
                // Retirada: o prazo é de preparo (config. da loja), não o minuto fixo que fazia o cartão dizer "entrega até" um minuto depois.
                PrevisaoMinutos = restaurant.TempoPreparoMin is > 0 ? restaurant.TempoPreparoMin.Value : DefaultPreparoRetiradaMin,
                // Venda de balcão é sempre retirada: nunca entra na fila de motoboy (o endereço "Balcão" não é de entrega).
                Origem = PedidoOrigem.Atendente, Modalidade = APIBack.Model.Delivery.PedidoModalidade.Retirada, OrigemRef = CleanRef($"caixa:{balcao.Chave}"),
                ClienteId = await _clientes.ResolverOuCriarAsync(estabelecimentoId, balcao.TelefoneCliente, nome),
            };
            var created = await _queue.CreatePedidoAsync(estabelecimentoId, actorUserId, order);
            // O registro de abertura e informativo e nunca falha: corre junto da conclusao.
            var aberturaRegistrada = _horarios.RegistrarAberturaPorPedidoAsync(estabelecimentoId, actorUserId);
            try
            {
                if (balcao.Concluir)
                    created.Status = await _queue.MarcarEntregueManualAsync(estabelecimentoId, actorUserId, created.Id, EncerramentoRules.OrigemBalcao);
            }
            finally { await aberturaRegistrada; }
            return created;
        }

        /// <summary>
        /// Autoatribuicao (Fase 2 de Configuracoes): so age quando ha EXATAMENTE um motoboy disponivel
        /// (FindSingleAvailableMotoboyAsync nunca escolhe entre varios). E uma conveniencia: qualquer
        /// falha aqui e ignorada, o pedido ja foi criado e continua na fila normal para o atendente
        /// atribuir manualmente.
        /// </summary>
        private async Task TryAutoAssignAsync(Guid estabelecimentoId, int actorUserId, int pedidoId)
        {
            try
            {
                var delivery = await _queue.GetSettingsAsync(estabelecimentoId);
                if (delivery is not { AutoatribuirMotoboy: true })
                {
                    return;
                }
                var motoboyId = await _queue.FindSingleAvailableMotoboyAsync(estabelecimentoId);
                if (motoboyId.HasValue)
                {
                    await _queue.AssignAsync(estabelecimentoId, actorUserId, motoboyId.Value, pedidoId);
                }
            }
            catch (DeliveryDomainException)
            {
                // Autoatribuicao e conveniencia; nunca derruba a criacao do pedido, que ja aconteceu.
            }
        }

        public async Task<CreatedPedidoDto> UpdateAsync(Guid estabelecimentoId, int actorUserId, int pedidoId, CreatePedidoRequest request)
        {
            if (pedidoId <= 0)
            {
                throw new DeliveryDomainException(422, "INVALID_REQUEST", "pedidoId invalido.");
            }
            // Editar nao cria: a chave de idempotencia nao se aplica.
            // Editar pedido existente nunca depende de a loja estar aberta.
            // Modalidade so muda quando quem edita a informa: sem ela, uma retirada nao vira entrega em silencio.
            var order = (await BuildAsync(estabelecimentoId, request, idempotencyKey: null, exigirLojaAberta: false)) with
            {
                OrigemRef = null,
                Modalidade = PedidoModalidade.Normalize(request.Modalidade)
            };
            var updated = await _queue.UpdatePedidoAsync(estabelecimentoId, actorUserId, pedidoId, order);
            await SaveAddressAsync(estabelecimentoId, order, request);
            return updated;
        }

        private async Task SaveAddressAsync(Guid est, ManualOrder order, CreatePedidoRequest request)
        {
            if (!order.ClienteId.HasValue || string.IsNullOrWhiteSpace(order.Estado)) return;
            await _enderecos.SaveAsync(est, order.ClienteId.Value, null, AddressInput(order, request));
        }

        private static ClienteEnderecoRequest AddressInput(ManualOrder order, CreatePedidoRequest request) => new()
        {
            Logradouro = order.Rua, Numero = order.Numero, Complemento = request.Complemento,
            Bairro = order.Bairro, Cidade = order.Cidade, Uf = order.Estado, Cep = order.Cep,
            Latitude = order.Latitude, Longitude = order.Longitude, Principal = request.EnderecoPrincipal,
            Apelido = request.ApelidoEndereco
        };

        public async Task<CreatedPedidoDto> ConfirmAsync(Guid estabelecimentoId, int actorUserId, int pedidoId)
        {
            if (pedidoId <= 0)
            {
                throw new DeliveryDomainException(422, "INVALID_REQUEST", "pedidoId invalido.");
            }
            var settings = await _queue.GetSettingsAsync(estabelecimentoId);
            var confirmed = await _queue.ConfirmPedidoAsync(estabelecimentoId, actorUserId, pedidoId,
                settings?.DefaultDeliveryMinutes ?? ManualOrderRules.DefaultPrevisaoMinutos);
            // Aceitar um pedido e operar de fato: conta como abertura do dia (a primeira vence).
            await _horarios.RegistrarAberturaPorPedidoAsync(estabelecimentoId, actorUserId);
            return confirmed;
        }

        /// <summary>Valida, precifica e aplica as regras do estabelecimento; devolve o pedido pronto para gravar.</summary>
        internal async Task<ManualOrder> BuildAsync(Guid estabelecimentoId, CreatePedidoRequest? request, string? idempotencyKey, bool exigirLojaAberta = true)
        {
            if (request == null)
            {
                throw new DeliveryDomainException(400, "INVALID_REQUEST", "Corpo da requisicao obrigatorio.");
            }

            var origin = PedidoOrigem.Normalize(request.Origem)
                ?? throw new DeliveryDomainException(422, "INVALID_ORIGIN",
                    $"Origem invalida. Use: {string.Join(", ", PedidoOrigem.All)}.");
            var rules = PedidoOrigem.Rules(origin);
            var origemRef = CleanRef(request.OrigemRef ?? idempotencyKey);

            var restaurant = await _restaurant.GetAsync(estabelecimentoId)
                ?? throw new DeliveryDomainException(404, "ESTABELECIMENTO_NOT_FOUND", "Estabelecimento nao encontrado.");
            var delivery = await _queue.GetSettingsAsync(estabelecimentoId);

            // Sem previsao informada vale o prazo padrao do estabelecimento (mesma regra do pedido manual).
            if (!request.PrevisaoMinutos.HasValue && PedidoModalidade.Normalize(request.Modalidade) == PedidoModalidade.Retirada)
            {
                // Retirada nao tem deslocamento: vale o tempo de preparo da loja.
                request.PrevisaoMinutos = restaurant.TempoPreparoMin is > 0 ? restaurant.TempoPreparoMin.Value : DefaultPreparoRetiradaMin;
            }
            else if (!request.PrevisaoMinutos.HasValue && delivery != null)
            {
                request.PrevisaoMinutos = delivery.DefaultDeliveryMinutes;
            }

            // Loja fechada (fora do horario, sem horario cadastrado ou com os pedidos pausados) nao recebe pedido NOVO em nenhuma origem: nem o do
            // atendente. So o simulador (pedido de teste da implantacao) fica de fora. Pedido que ja existe segue operavel: editar nao passa
            // por aqui, e o pedido que o cardapio ja recebeu com a loja aberta pode ser aceito depois do fechamento.
            // Nas origens estritas (cliente/IA) a loja ainda decide se o pedido entra direto como Pendente ou precisa de confirmacao.
            // iFood: o pedido ja foi aceito pela plataforma (o cliente pagou la), entao e pedido RECEBIDO, nunca barrado pela loja fechada; o
            // painel so o mostra e a loja decide aceitar ou recusar. A importacao oficial do iFood nem passa por aqui; isto vale para quem a chame.
            var verificaLoja = exigirLojaAberta && origin != PedidoOrigem.Simulador && origin != PedidoOrigem.Ifood && !request.JaRecebidoComLojaAberta;
            if (verificaLoja) await ExigirLojaAbertaAsync(estabelecimentoId, restaurant);
            bool? forcarRascunho = null;
            if (rules.EnforceStoreRules && delivery is { AutoConfirmarPedidos: false })
            {
                forcarRascunho = true;
            }

            var zonas = await _zonas.ListAtivasOrdenadasAsync(estabelecimentoId);
            if (origin == PedidoOrigem.Atendente)
            {
                // Só entrega precisa de área: retirada/balcão não tem distância nem taxa. Zona ativa vale como área (igual à Prontidão).
                if (PedidoModalidade.Normalize(request.Modalidade) != PedidoModalidade.Retirada)
                    ExigirRaioECoordenada(restaurant, zonas.Count);
            }

            var manual = ManualOrderRules.Validate(request, restaurant);
            // Fase 3c (D14): todo pedido, de qualquer origem, fica ligado a um cliente de verdade
            // (acha pelo telefone ou cria um novo); nunca mais nome/telefone soltos no pedido.
            var clienteId = await _clientes.ResolverOuCriarAsync(estabelecimentoId, manual.TelefoneCliente, manual.NomeCliente);
            var hasItems = request.Itens is { Count: > 0 };

            if (!hasItems)
            {
                if (rules.EnforceStoreRules)
                {
                    throw new DeliveryDomainException(422, "INVALID_ORDER_ITEMS",
                        "Informe os itens do pedido: esta origem calcula o preco a partir do cardapio.");
                }
                // Formato antigo (items em texto + valor digitado): mantido como esta; so avisos.
                var legacy = OrderCoreRules.Evaluate(restaurant, manual.Value, manual.Latitude, manual.Longitude, rules, feeOverride: null, zonas, ignorarPausa: !verificaLoja);
                return manual with
                {
                    Origem = origin,
                    OrigemRef = origemRef,
                    ConversaId = request.ConversaId,
                    ClienteId = clienteId,
                    Rascunho = forcarRascunho ?? request.Rascunho,
                    Avisos = legacy.Warnings
                };
            }

            if (request.TaxaEntrega.HasValue && !rules.AllowFeeOverride)
            {
                throw new DeliveryDomainException(422, "INVALID_ORDER",
                    "A taxa de entrega e calculada pelo servidor nesta origem.");
            }

            var productIds = request.Itens!
                .Where(item => item?.ProdutoId is { } id && id != Guid.Empty)
                .Select(item => item!.ProdutoId!.Value)
                .Distinct()
                .ToList();
            var products = productIds.Count == 0
                ? new Dictionary<Guid, CardapioProduto>()
                : (await _cardapio.ListarProdutosPublicosPorIdsAsync(estabelecimentoId, productIds, exigirPublicoWeb: false))
                    .ToDictionary(product => product.Id);

            var priced = PedidoPricing.Price(request.Itens, products, rules.AllowFreeLines);
            var evaluation = OrderCoreRules.Evaluate(restaurant, priced.Subtotal, manual.Latitude, manual.Longitude, rules, request.TaxaEntrega, zonas, ignorarPausa: !verificaLoja);
            // Retirada nao tem entrega: nunca cobra taxa (a taxa fixa da loja valeria ate no ponto da propria loja).
            var taxaEntrega = PedidoModalidade.Normalize(request.Modalidade) == PedidoModalidade.Retirada ? 0m : evaluation.DeliveryFee;
            var total = decimal.Round(priced.Subtotal + taxaEntrega, 2);
            if (total > OrderCoreRules.MaxMoney)
            {
                throw new DeliveryDomainException(422, "INVALID_ORDER", "Valor do pedido invalido.");
            }

            return manual with
            {
                Origem = origin,
                // Esta é a criação de pedido de entrega (endereço, zona e taxa): quem é retirada diz (cardápio web, Caixa). Sem dizer, é delivery.
                Modalidade = APIBack.Model.Delivery.PedidoModalidade.Normalize(request.Modalidade) ?? APIBack.Model.Delivery.PedidoModalidade.Delivery,
                OrigemRef = origemRef,
                ConversaId = request.ConversaId,
                ClienteId = clienteId,
                Rascunho = forcarRascunho ?? request.Rascunho,
                Lines = priced.Lines,
                Subtotal = priced.Subtotal,
                TaxaEntrega = taxaEntrega,
                Value = total,
                Items = LegacyItemsJson(priced.Lines),
                TipoPagamento = OrderCoreRules.NormalizePayment(manual.TipoPagamento),
                Avisos = evaluation.Warnings
            };
        }

        /// <summary>
        /// Texto para a coluna legada pedido.items (o painel e o app do motoboy ainda a leem):
        /// [{"nome","quantidade","preco"}], com os adicionais no nome e no preco unitario.
        /// </summary>
        internal static string LegacyItemsJson(IReadOnlyList<PricedLine> lines) =>
            JsonSerializer.Serialize(lines.Select(line => new
            {
                nome = line.Adicionais.Count == 0
                    ? line.Nome
                    : line.Nome + " + " + string.Join(", ", line.Adicionais.Select(a => a.Nome)),
                quantidade = line.Quantidade,
                preco = line.PrecoUnitario + line.Adicionais.Sum(a => a.Preco)
            }), Json);

        /// <summary>
        /// A regra unica de "pode entrar pedido novo": dentro do horario (excecoes, abertura e fechamento feitos pelo painel valem) E com os
        /// pedidos nao pausados. Mesmo estado que o Caixa usa para abrir. Recusa com 409 e o caminho para resolver.
        /// </summary>
        private async Task ExigirLojaAbertaAsync(Guid estabelecimentoId, RestaurantSettingsDto? restaurant) =>
            ExigirLojaAberta(await _horarios.AvaliarAberturaAsync(estabelecimentoId, DateTimeOffset.UtcNow), restaurant);

        private static void ExigirLojaAberta(AberturaLoja? abertura, RestaurantSettingsDto? restaurant)
        {
            if (abertura is { Dentro: false }) throw LojaFechada(abertura);
            if (restaurant is { AceitaPedidos: false })
                throw ErrosOperacionais.Excecao(ErrosOperacionais.StoreNotAccepting, "O estabelecimento nao esta aceitando pedidos no momento.");
        }

        /// <summary>Loja fechada para pedido novo: 409 STORE_CLOSED. Detalhes (motivo, quando abre, como resolver) so para o dono.</summary>
        private static DeliveryDomainException LojaFechada(AberturaLoja abertura)
        {
            var dados = new Dictionary<string, object?> { ["motivo"] = abertura.Motivo, ["abreEm"] = abertura.ProximaAbertura };
            return ErrosOperacionais.Excecao(ErrosOperacionais.StoreClosed, "O estabelecimento esta fechado no momento.", dados: dados);
        }

        /// <summary>
        /// Pedido manual de entrega: sem raio de entrega nem posicao da loja nao ha como calcular distancia, taxa e rota.
        /// Retirada nao exige. Pedidos do iFood nao passam por aqui.
        /// </summary>
        internal static void ExigirRaioECoordenada(RestaurantSettingsDto restaurant, int zonasAtivas = 0)
        {
            if (restaurant.RaioEntregaKm is not > 0 && zonasAtivas <= 0)
                throw ErrosOperacionais.Excecao(ErrosOperacionais.RaioEntregaNaoConfigurado);
            if (!ProntidaoRegras.CoordenadaValida(restaurant.Latitude, restaurant.Longitude))
                throw ErrosOperacionais.Excecao(ErrosOperacionais.LojaSemCoordenada);
        }

        private static string? CleanRef(string? value)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return null;
            if (trimmed.Length > MaxOrigemRefLength)
            {
                throw new DeliveryDomainException(422, "INVALID_REQUEST", $"origemRef excede {MaxOrigemRefLength} caracteres.");
            }
            return trimmed;
        }
    }
}
