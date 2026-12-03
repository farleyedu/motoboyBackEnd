using System;
using System.Globalization;
using System.Linq;

namespace APIBack.Service.Endereco
{
    /// <summary>
    /// Referencia canonica de coordenada e distancia (Chat B, 03/12). Toda validacao de latitude/longitude e todo calculo de
    /// distancia do backend passam por aqui: ausente nunca vira zero, 0/0 e invalido, fora do globo e invalido.
    /// </summary>
    public static class CoordenadaRules
    {
        /// <summary>Latitude e longitude presentes, finitas, dentro do globo e diferentes de 0/0.</summary>
        public static bool Valida(double? latitude, double? longitude) =>
            latitude.HasValue && longitude.HasValue && Valida(latitude.Value, longitude.Value);

        public static bool Valida(double latitude, double longitude) =>
            double.IsFinite(latitude) && double.IsFinite(longitude)
            && latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180
            && !(latitude == 0 && longitude == 0);

        /// <summary>Dentro da caixa do Brasil: barra o que e absurdo (ponto no oceano, em outro pais).</summary>
        public static bool NoBrasil(double latitude, double longitude) =>
            double.IsFinite(latitude) && double.IsFinite(longitude)
            && latitude is >= -34.0 and <= 6.0
            && longitude is >= -74.5 and <= -28.0;

        /// <summary>
        /// Par vindo de um cliente da API: os dois ausentes e ok (sem ponto); so um deles ou um par invalido e erro.
        /// Devolve null quando esta tudo certo, ou a mensagem para o usuario.
        /// </summary>
        public static string? ValidarPar(double? latitude, double? longitude)
        {
            if (!latitude.HasValue && !longitude.HasValue) return null;
            if (latitude.HasValue != longitude.HasValue) return "Informe latitude e longitude juntas.";
            return Valida(latitude, longitude) ? null : "Localizacao invalida.";
        }

        /// <summary>Distancia em linha reta (haversine), em km. Unica implementacao do backend.</summary>
        public static double DistanciaKm(double lat1, double lng1, double lat2, double lng2)
        {
            const double raioDaTerraKm = 6371.0;
            static double Rad(double g) => g * Math.PI / 180.0;
            var dLat = Rad(lat2 - lat1);
            var dLng = Rad(lng2 - lng1);
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                    + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
            return 2 * raioDaTerraKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
        }

        /// <summary>Le uma coordenada em texto (aceita virgula). Falha, nunca devolve zero por engano.</summary>
        public static bool TentarLer(string? texto, out double valor) =>
            double.TryParse((texto ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor)
            && double.IsFinite(valor);

        /// <summary>6 casas decimais (cerca de 10 cm), sempre com ponto.</summary>
        public static string Formatar(double valor) => valor.ToString("F6", CultureInfo.InvariantCulture);

        /// <summary>So os digitos do CEP. Vazio quando nao ha nenhum.</summary>
        public static string DigitosDoCep(string? cep) => new string((cep ?? string.Empty).Where(char.IsDigit).ToArray());
    }
}
