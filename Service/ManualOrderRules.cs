using System;
using System.Linq;
using APIBack.DTOs.Delivery;

namespace APIBack.Service
{
    /// <summary>Pedido manual validado e normalizado, pronto para gravar.</summary>
    public sealed record ManualOrder
    {
        public string NomeCliente { get; init; } = string.Empty;
        public string? TelefoneCliente { get; init; }
        public string EnderecoEntrega { get; init; } = string.Empty;
        public string Rua { get; init; } = string.Empty;
        public string Numero { get; init; } = string.Empty;
        public string Bairro { get; init; } = string.Empty;
        public string Cidade { get; init; } = string.Empty;
        public string? Estado { get; init; }
        public string? Cep { get; init; }
        public double Latitude { get; init; }
        public double Longitude { get; init; }
        public string? Items { get; init; }
        public decimal Value { get; init; }
        public string? TipoPagamento { get; init; }
        /// <summary>
        /// Só o que a loja já recebeu: "Pago" quando o dinheiro/Pix/cartão entrou antes do pedido existir (balcão pago na hora).
        /// Nulo = nasce "Pendente" (como sempre). A forma em <see cref="TipoPagamento"/> é só a combinada e nunca prova recebimento.
        /// </summary>
        public string? StatusPagamento { get; init; }
        public decimal? Troco { get; init; }
        public string? Observacoes { get; init; }
        public int PrevisaoMinutos { get; init; }
        public string? CodigoEntrega { get; init; }

        // ---- Nucleo de pedido (Fase 2). Padroes = comportamento anterior (pedido manual pendente) ----
        public string Origem { get; init; } = APIBack.Model.Delivery.PedidoOrigem.Atendente;
        /// <summary>retirada ou delivery (<see cref="APIBack.Model.Delivery.PedidoModalidade"/>); nulo = quem criou não afirmou.</summary>
        public string? Modalidade { get; init; }
        public string? OrigemRef { get; init; }
        public Guid? ConversaId { get; init; }
        /// <summary>Cliente resolvido (achado por telefone ou criado) pelo nucleo; null quando o telefone e invalido (Fase 3c).</summary>
        public Guid? ClienteId { get; init; }
        /// <summary>Pedido em montagem (status Rascunho).</summary>
        public bool Rascunho { get; init; }
        /// <summary>Linhas precificadas pelo servidor; vazio = pedido no formato antigo (items texto + valor).</summary>
        public System.Collections.Generic.IReadOnlyList<PricedLine> Lines { get; init; } = System.Array.Empty<PricedLine>();
        public decimal? Subtotal { get; init; }
        public decimal? TaxaEntrega { get; init; }
        public decimal? Desconto { get; init; }
        /// <summary>Regras do estabelecimento que nao bloquearam.</summary>
        public System.Collections.Generic.IReadOnlyList<string> Avisos { get; init; } = System.Array.Empty<string>();

        /// <summary>Usa recursos que exigem as migracoes da Fase 2 (colunas novas e pedido_item).</summary>
        public bool NeedsCoreSchema => Lines.Count > 0 || OrigemRef != null || ConversaId != null || Rascunho
            || Origem != APIBack.Model.Delivery.PedidoOrigem.Atendente || Subtotal.HasValue || TaxaEntrega.HasValue;
    }

    /// <summary>
    /// Validacao do pedido criado pelo atendente. A coordenada e obrigatoria: ela vem da
    /// busca do endereco ou de um clique no mapa -- o sistema nunca inventa posicao.
    /// </summary>
    public static class ManualOrderRules
    {
        public const int DefaultPrevisaoMinutos = 40;

        /// <summary>
        /// <paramref name="loja"/> so importa na retirada/balcao: sem endereco do cliente, o pedido fica no endereco e na posicao da
        /// loja (o mesmo que a venda de balcao do Caixa faz) e nada de cobertura e exigido. Entrega continua exigindo endereco completo
        /// e ponto valido.
        /// </summary>
        public static ManualOrder Validate(CreatePedidoRequest? request, RestaurantSettingsDto? loja = null)
        {
            if (request == null)
            {
                throw Invalid("Corpo da requisicao obrigatorio.");
            }

            var retirada = APIBack.Model.Delivery.PedidoModalidade.Normalize(request.Modalidade) == APIBack.Model.Delivery.PedidoModalidade.Retirada;
            var nome = Required(request.NomeCliente, "nome do cliente", 150);
            var rua = retirada ? Optional(request.Rua, "rua", 200) : Required(request.Rua, "rua", 200);
            var numero = retirada ? Optional(request.Numero, "numero", 20) : Required(request.Numero, "numero", 20);
            var bairro = retirada ? Optional(request.Bairro, "bairro", 100) : Required(request.Bairro, "bairro", 100);
            var cidade = retirada ? Optional(request.Cidade, "cidade", 100) : Required(request.Cidade, "cidade", 100);
            var complemento = Optional(request.Complemento, "complemento", 100);
            var telefone = Optional(request.TelefoneCliente, "telefone", 30);
            var estado = Optional(request.Estado, "estado", 2)?.ToUpperInvariant();
            if (estado != null && (estado.Length != 2 || !estado.All(char.IsLetter)))
            {
                throw Invalid("Estado deve ter 2 letras (ex.: MG).");
            }

            string? cep = null;
            if (!string.IsNullOrWhiteSpace(request.Cep))
            {
                var digits = APIBack.Service.Endereco.CoordenadaRules.DigitosDoCep(request.Cep);
                if (digits.Length != 8)
                {
                    throw Invalid("CEP deve ter 8 digitos.");
                }
                cep = $"{digits[..5]}-{digits[5..]}";
            }

            double latitude, longitude;
            if (request.Latitude.HasValue || request.Longitude.HasValue || !retirada)
            {
                if (!request.Latitude.HasValue || !request.Longitude.HasValue)
                {
                    throw Invalid("Localizacao obrigatoria: busque o endereco ou clique no mapa.");
                }
                // Ausente nunca vira zero; 0/0, fora do globo e nao finito sao recusados (CoordenadaRules).
                if (!APIBack.Service.Endereco.CoordenadaRules.Valida(request.Latitude.Value, request.Longitude.Value))
                {
                    throw Invalid("Localizacao invalida.");
                }
                latitude = request.Latitude.Value;
                longitude = request.Longitude.Value;
            }
            else
            {
                // Retirada sem ponto: fica na posicao da loja. Sem posicao da loja nao ha ponto honesto para gravar.
                if (loja == null || !APIBack.Service.Endereco.CoordenadaRules.Valida(loja.Latitude, loja.Longitude))
                {
                    throw ErrosOperacionais.Excecao(ErrosOperacionais.LojaSemCoordenada);
                }
                latitude = loja.Latitude!.Value;
                longitude = loja.Longitude!.Value;
            }

            if (retirada && rua == null)
            {
                rua = "Balcão";
                numero ??= "s/n";
                bairro ??= loja?.Bairro ?? "Balcão";
                cidade ??= loja?.Cidade ?? string.Empty;
            }
            rua ??= string.Empty; numero ??= string.Empty; bairro ??= string.Empty; cidade ??= string.Empty;

            var value = request.Value ?? 0m;
            if (value < 0 || value > 100_000)
            {
                throw Invalid("Valor do pedido invalido.");
            }
            if (request.Troco is < 0 or > 100_000)
            {
                throw Invalid("Troco invalido.");
            }

            var previsao = request.PrevisaoMinutos ?? DefaultPrevisaoMinutos;
            if (previsao is < 1 or > 600)
            {
                throw Invalid("Previsao deve ficar entre 1 e 600 minutos.");
            }

            var endereco = retirada && rua == "Balcão"
                ? "Balcão"
                : complemento == null
                    ? $"{rua}, {numero} – {bairro}"
                    : $"{rua}, {numero} ({complemento}) – {bairro}";

            return new ManualOrder
            {
                NomeCliente = nome,
                TelefoneCliente = telefone,
                EnderecoEntrega = endereco,
                Rua = rua,
                Numero = numero,
                Bairro = bairro,
                Cidade = cidade,
                Estado = estado,
                Cep = cep,
                Latitude = latitude,
                Longitude = longitude,
                Items = Optional(request.Items, "itens", 2000),
                Value = decimal.Round(value, 2),
                TipoPagamento = Optional(request.TipoPagamento, "forma de pagamento", 50),
                Troco = request.Troco.HasValue ? decimal.Round(request.Troco.Value, 2) : null,
                Observacoes = Optional(request.Observacoes, "observacoes", 500),
                PrevisaoMinutos = previsao,
                CodigoEntrega = Optional(request.CodigoEntrega, "codigo de entrega", 20)
            };
        }

        private static string Required(string? value, string label, int max) =>
            Optional(value, label, max) ?? throw Invalid($"Informe {label}.");

        private static string? Optional(string? value, string label, int max)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return null;
            if (trimmed.Length > max)
            {
                throw Invalid($"Campo {label} excede {max} caracteres.");
            }
            return trimmed;
        }

        private static DeliveryDomainException Invalid(string message) =>
            new(422, "INVALID_ORDER", message);
    }
}

namespace APIBack.Service
{
    /// <summary>
    /// Venda de balcão vinda do Caixa (6C5). <c>TipoPagamento</c> é o texto gravado no pedido (Dinheiro, Pix, Débito, Crédito), que a venda
    /// do livro lê; <c>ValorRecebido</c> só no dinheiro (vira o "troco para" do pedido). <c>Concluir</c> false: o pedido segue o fluxo
    /// normal (fica pendente no quadro) e a venda vai para o livro quando o fluxo concluir; sem <c>TipoPagamento</c> (paga na retirada)
    /// a venda fica a receber no Caixa.
    /// </summary>
    public sealed record PedidoBalcao(string Chave, System.Collections.Generic.IReadOnlyList<APIBack.DTOs.Delivery.PedidoItemRequest> Itens,
        string? TipoPagamento, decimal? ValorRecebido, string? NomeCliente = null, string? TelefoneCliente = null, string? Observacoes = null,
        bool Concluir = true, decimal? TotalEsperado = null);
}
