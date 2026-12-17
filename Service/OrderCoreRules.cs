using System;
using System.Collections.Generic;
using System.Linq;
using APIBack.DTOs.Delivery;
using APIBack.Model.Delivery;

namespace APIBack.Service
{
    /// <summary>Resultado das regras do estabelecimento para um pedido.</summary>
    public sealed class StoreRulesResult
    {
        /// <summary>Taxa de entrega a cobrar (fixa + por km, ou a informada quando a origem permite).</summary>
        public decimal DeliveryFee { get; init; }
        /// <summary>Distancia em linha reta loja-endereco; null sem coordenada da loja.</summary>
        public double? DistanceKm { get; init; }
        /// <summary>Regras que nao bloquearam (origens em que o atendente decide).</summary>
        public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    }

    /// <summary>
    /// Regras do estabelecimento aplicadas no servidor (aceita pedidos, pedido minimo, raio e taxa).
    /// Pura, sem banco: recebe as configuracoes ja carregadas. Nas origens estritas (cardapio web e
    /// IA) as violacoes bloqueiam; nas demais viram avisos, para nao mudar o fluxo do atendente.
    /// </summary>
    public static class OrderCoreRules
    {
        public const decimal MaxMoney = 100_000m;

        public static StoreRulesResult Evaluate(
            RestaurantSettingsDto settings,
            decimal subtotal,
            double latitude,
            double longitude,
            PedidoOrigem.OriginRules rules,
            decimal? feeOverride,
            IReadOnlyList<DeliveryZonaDto>? zonas = null,
            bool ignorarPausa = false)
        {
            var warnings = new List<string>();
            void Violation(string code, string message, IReadOnlyDictionary<string, object?>? dados = null)
            {
                // Origens estritas recusam com o caminho de correcao do catalogo; as demais viram aviso para o atendente.
                if (rules.EnforceStoreRules) throw ErrosOperacionais.Excecao(code, message, dados: dados);
                warnings.Add(message);
            }

            // ignorarPausa: pedido que a loja ja recebeu com os pedidos abertos (aceitar depois da pausa e operar pedido existente).
            if (!settings.AceitaPedidos && !ignorarPausa)
            {
                Violation(ErrosOperacionais.StoreNotAccepting, "O estabelecimento nao esta aceitando pedidos no momento.");
            }

            var minimum = settings.PedidoMinimo ?? 0m;
            if (minimum > 0 && subtotal < minimum)
            {
                Violation(ErrosOperacionais.MinimumNotReached,
                    $"Pedido minimo de {minimum:0.00} nao atingido (subtotal {subtotal:0.00}).",
                    new Dictionary<string, object?> { ["pedidoMinimo"] = minimum, ["subtotal"] = subtotal });
            }

            double? distance = null;
            if (HasStorePosition(settings))
            {
                distance = DistanceKm(settings.Latitude!.Value, settings.Longitude!.Value, latitude, longitude);
                var radius = settings.RaioEntregaKm ?? 0m;
                if (radius > 0 && distance.Value > (double)radius)
                {
                    Violation(ErrosOperacionais.OutOfDeliveryRange,
                        $"Endereço fora do raio de entrega ({APIBack.Service.Endereco.CoberturaRules.Km(distance.Value)} km, máximo {APIBack.Service.Endereco.CoberturaRules.Km(radius)} km).",
                        new Dictionary<string, object?> { ["raioKm"] = radius, ["distanciaKm"] = Math.Round(distance.Value, 1) });
                }
                else if (radius <= 0 && APIBack.Service.Endereco.CoberturaRules.ForaDaArea(null, zonas, distance))
                {
                    // Loja que entrega so por zona: alem da ultima zona ativa tambem e fora da area.
                    Violation(ErrosOperacionais.OutOfDeliveryRange,
                        $"Endereco fora das zonas de entrega ({distance.Value:0.0} km).",
                        new Dictionary<string, object?> { ["distanciaKm"] = Math.Round(distance.Value, 1) });
                }
            }

            decimal fee;
            if (feeOverride.HasValue && rules.AllowFeeOverride)
            {
                if (feeOverride.Value < 0 || feeOverride.Value > MaxMoney)
                {
                    throw new DeliveryDomainException(422, "INVALID_ORDER", "Taxa de entrega invalida.");
                }
                fee = decimal.Round(feeOverride.Value, 2);
            }
            else
            {
                fee = ComputeFee(settings, distance, zonas);
                // Isencao so no caminho calculado: taxa informada manualmente (atendente) e uma decisao
                // dele, a isencao automatica nao a sobrescreve.
                if (settings.EntregaGratisAcimaDe is { } threshold && threshold > 0 && subtotal >= threshold)
                {
                    fee = 0m;
                }
            }

            return new StoreRulesResult { DeliveryFee = fee, DistanceKm = distance, Warnings = warnings };
        }

        /// <summary>Zona ativa de menor raio que ainda cobre a distancia; null sem zona ou sem distancia.</summary>
        public static DeliveryZonaDto? ResolveZone(IReadOnlyList<DeliveryZonaDto>? zonas, double? distanceKm)
        {
            if (!distanceKm.HasValue || zonas is not { Count: > 0 }) return null;
            return zonas
                .Where(z => z.Ativo && (double)z.RaioAteKm >= distanceKm.Value)
                .OrderBy(z => z.RaioAteKm)
                .FirstOrDefault();
        }

        /// <summary>
        /// Com zona ativa cobrindo a distancia, usa a taxa da zona (menor raio que ainda cobre).
        /// Sem zona (ou sem distancia), cai no calculo antigo: taxa fixa + taxa por km x distancia.
        /// Arredondada a 2 casas.
        /// </summary>
        public static decimal ComputeFee(RestaurantSettingsDto settings, double? distanceKm, IReadOnlyList<DeliveryZonaDto>? zonas = null)
        {
            var zona = ResolveZone(zonas, distanceKm);
            if (zona != null)
            {
                return decimal.Round(zona.Taxa, 2);
            }

            var fee = settings.TaxaEntregaFixa ?? 0m;
            var perKm = settings.TaxaEntregaPorKm ?? 0m;
            if (perKm > 0 && distanceKm.HasValue)
            {
                // Taxa por km vira valor de troco: sobe para o proximo multiplo de R$ 0,50 (5,06 -> 5,50).
                return ArredondarTaxa(fee + perKm * (decimal)distanceKm.Value);
            }
            return decimal.Round(fee, 2);
        }

        /// <summary>Sobe para o proximo multiplo de R$ 0,50. Unico lugar onde a taxa calculada por km e arredondada.</summary>
        public static decimal ArredondarTaxa(decimal valor)
        {
            var centavos = decimal.Round(valor, 2);
            return Math.Ceiling(centavos * 2m) / 2m;
        }

        private static bool HasStorePosition(RestaurantSettingsDto settings) =>
            APIBack.Service.Endereco.CoordenadaRules.Valida(settings.Latitude, settings.Longitude);

        /// <summary>Distancia em linha reta (haversine), em km. Implementacao unica: <see cref="APIBack.Service.Endereco.CoordenadaRules"/>.</summary>
        public static double DistanceKm(double lat1, double lon1, double lat2, double lon2) =>
            APIBack.Service.Endereco.CoordenadaRules.DistanciaKm(lat1, lon1, lat2, lon2);

        private static readonly Dictionary<string, string> PaymentAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["dinheiro"] = "dinheiro",
            ["pix"] = "pix",
            ["cartao_entrega"] = "cartao_entrega",
            ["cartao na entrega"] = "cartao_entrega",
            ["cartao"] = "cartao_entrega",
            ["link"] = "link",
            ["link de pagamento"] = "link",
            ["outro"] = "outro",
        };

        /// <summary>
        /// Forma de pagamento informativa (D10): valores conhecidos sao normalizados; texto livre
        /// legado (ex.: "pagoApp", "Dinheiro") e preservado como veio, sem quebrar o painel.
        /// </summary>
        public static string? NormalizePayment(string? value)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return null;
            var key = RemoveAccents(trimmed);
            return PaymentAliases.TryGetValue(key, out var normalized) ? normalized : trimmed;
        }

        private static string RemoveAccents(string value)
        {
            var normalized = value.Normalize(System.Text.NormalizationForm.FormD);
            var builder = new System.Text.StringBuilder(normalized.Length);
            foreach (var ch in normalized)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(ch);
                }
            }
            return builder.ToString().Normalize(System.Text.NormalizationForm.FormC);
        }
    }
}
