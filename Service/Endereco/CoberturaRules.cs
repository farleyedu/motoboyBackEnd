using System;
using System.Collections.Generic;
using System.Linq;
using APIBack.DTOs.Delivery;

namespace APIBack.Service.Endereco
{
    /// <summary>Codigos de cobertura de entrega (estaveis: o front traduz cada um).</summary>
    public static class CoberturaCodigo
    {
        public const string DentroDaArea = "DENTRO_DA_AREA";
        public const string ForaDoRaio = "FORA_DO_RAIO";
        public const string ForaDasZonas = "FORA_DAS_ZONAS";
        /// <summary>Retirada/balcao: nao tem area, distancia nem taxa.</summary>
        public const string NaoSeAplica = "NAO_SE_APLICA";
        /// <summary>Faltou o ponto do cliente (ou veio invalido): nao da para medir.</summary>
        public const string SemPonto = "SEM_PONTO";
        public const string LojaSemCoordenada = "LOJA_SEM_COORDENADA";
        /// <summary>A loja nao tem raio nem zona ativa.</summary>
        public const string CoberturaNaoConfigurada = "COBERTURA_NAO_CONFIGURADA";
    }

    /// <param name="Cobre">O pedido de entrega pode ser aceito neste endereco (ou nao e entrega).</param>
    /// <param name="Fora">Medimos e o ponto esta fora do raio ou das zonas. Unico caso que a regra antiga chamava de "fora do raio".</param>
    /// <param name="TaxaCalculada">A taxa e confiavel (falso quando a regra exige distancia e nao foi possivel medir).</param>
    public sealed record CoberturaResultado(
        string Codigo, bool Cobre, bool Fora, bool TaxaCalculada, double? DistanciaKm, decimal? RaioKm, string? Zona,
        decimal TaxaEntrega, bool FreteGratis);

    /// <summary>
    /// Referencia canonica de cobertura e cotacao de entrega (raio, zonas, taxa fixa + por km, frete gratis). Pura: recebe a
    /// loja e as zonas ativas ja carregadas. Cardapio web, chat, Modo Comando, Pedidos e Caixa usam esta regra.
    /// </summary>
    public static class CoberturaRules
    {
        public static bool LojaTemPosicao(RestaurantSettingsDto loja) => CoordenadaRules.Valida(loja.Latitude, loja.Longitude);

        /// <summary>
        /// Fora da area? Com raio: alem do raio. Sem raio: ha zona ativa e nenhuma cobre a distancia. Sem distancia: nunca "fora"
        /// (nao medimos, entao nao recusamos aqui).
        /// </summary>
        public static bool ForaDaArea(decimal? raioKm, IReadOnlyList<DeliveryZonaDto>? zonas, double? distanciaKm)
        {
            if (!distanciaKm.HasValue) return false;
            if (raioKm is > 0) return distanciaKm.Value > (double)raioKm.Value;
            var ativas = (zonas ?? Array.Empty<DeliveryZonaDto>()).Where(z => z.Ativo).ToList();
            return ativas.Count > 0 && OrderCoreRules.ResolveZone(ativas, distanciaKm) == null;
        }

        public static CoberturaResultado Avaliar(
            RestaurantSettingsDto loja, IReadOnlyList<DeliveryZonaDto>? zonas, double? latitude, double? longitude,
            bool entrega = true, decimal subtotal = 0m)
        {
            if (!entrega)
                return new(CoberturaCodigo.NaoSeAplica, true, false, true, null, null, null, 0m, false);

            var ativas = (zonas ?? Array.Empty<DeliveryZonaDto>()).Where(z => z.Ativo).ToList();
            var temPonto = CoordenadaRules.Valida(latitude, longitude);
            var lojaOk = LojaTemPosicao(loja);
            double? distancia = temPonto && lojaOk
                ? CoordenadaRules.DistanciaKm(loja.Latitude!.Value, loja.Longitude!.Value, latitude!.Value, longitude!.Value)
                : null;
            var raio = loja.RaioEntregaKm is > 0 ? loja.RaioEntregaKm : null;
            var zona = OrderCoreRules.ResolveZone(ativas, distancia);
            var taxa = OrderCoreRules.ComputeFee(loja, distancia, ativas);
            var gratis = loja.EntregaGratisAcimaDe is { } limite && limite > 0 && subtotal >= limite;
            if (gratis) taxa = 0m;

            var exigeDistancia = ativas.Count > 0 || (loja.TaxaEntregaPorKm ?? 0m) > 0 || raio.HasValue;
            var taxaCalculada = temPonto && (!exigeDistancia || distancia.HasValue);
            var fora = ForaDaArea(raio, ativas, distancia);

            string codigo;
            if (!temPonto) codigo = CoberturaCodigo.SemPonto;
            else if (!lojaOk) codigo = CoberturaCodigo.LojaSemCoordenada;
            else if (!raio.HasValue && ativas.Count == 0) codigo = CoberturaCodigo.CoberturaNaoConfigurada;
            else if (fora) codigo = raio.HasValue ? CoberturaCodigo.ForaDoRaio : CoberturaCodigo.ForaDasZonas;
            else codigo = CoberturaCodigo.DentroDaArea;

            return new(codigo, codigo == CoberturaCodigo.DentroDaArea, fora, taxaCalculada, distancia, raio, zona?.Nome, taxa, gratis);
        }

        private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>Distancia como se le em portugues: "544,1". O servidor roda em cultura neutra e escreveria com ponto.</summary>
        public static string Km(double km) => km.ToString("0.0", PtBr);
        public static string Km(decimal km) => km.ToString("0.0", PtBr);

        /// <summary>Mensagem para o usuario (portugues simples), uma por codigo.</summary>
        public static string Mensagem(CoberturaResultado r) => r.Codigo switch
        {
            CoberturaCodigo.DentroDaArea => "O endereço está dentro da área de entrega.",
            CoberturaCodigo.NaoSeAplica => "Retirada não tem área de entrega.",
            CoberturaCodigo.ForaDoRaio => r.DistanciaKm is { } d && r.RaioKm is { } k
                ? $"O endereço está fora do raio de entrega ({Km(d)} km, máximo {Km(k)} km)."
                : "O endereço está fora do raio de entrega.",
            CoberturaCodigo.ForaDasZonas => "O endereço está fora das zonas de entrega.",
            CoberturaCodigo.SemPonto => "Confirme o ponto do endereço no mapa para calcular a entrega.",
            CoberturaCodigo.LojaSemCoordenada => "A loja ainda não tem a posição no mapa. Confirme o endereço da loja em Configurações.",
            CoberturaCodigo.CoberturaNaoConfigurada => "A loja ainda não tem raio nem zona de entrega. Configure em Configurações > Delivery.",
            _ => "Não foi possível avaliar a entrega."
        };
    }
}
