using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace APIBack.Service.Endereco
{
    /// <summary>
    /// Referencia canonica de endereco (Chat B, 03/12). Formato unico trocado entre o painel, o cardapio web, o chat e o
    /// servidor. Os formatos antigos (rua/estado no pedido, logradouro/uf no cliente) convertem para este.
    /// Coordenada ausente e null (nunca zero); <see cref="Cep"/> guarda so os 8 digitos.
    /// </summary>
    public sealed class EnderecoDto
    {
        [JsonPropertyName("logradouro")] public string? Logradouro { get; set; }
        [JsonPropertyName("numero")] public string? Numero { get; set; }
        [JsonPropertyName("complemento")] public string? Complemento { get; set; }
        [JsonPropertyName("bairro")] public string? Bairro { get; set; }
        [JsonPropertyName("cidade")] public string? Cidade { get; set; }
        [JsonPropertyName("uf")] public string? Uf { get; set; }
        /// <summary>Oito digitos, sem traco. Vazio/nulo quando nao informado.</summary>
        [JsonPropertyName("cep")] public string? Cep { get; set; }
        [JsonPropertyName("referencia")] public string? Referencia { get; set; }
        [JsonPropertyName("latitude")] public double? Latitude { get; set; }
        [JsonPropertyName("longitude")] public double? Longitude { get; set; }
        /// <summary>De onde veio o ponto: geocodificada, pino, gps ou cadastro (reaproveitado de endereco salvo).</summary>
        [JsonPropertyName("origemPonto")] public string? OrigemPonto { get; set; }
        /// <summary>exata ou aproximada. Nulo quando nao ha ponto.</summary>
        [JsonPropertyName("precisao")] public string? Precisao { get; set; }

        public bool TemPonto => CoordenadaRules.Valida(Latitude, Longitude);

        public EnderecoDto Clonar() => (EnderecoDto)MemberwiseClone();
    }

    public enum ModoEndereco
    {
        /// <summary>Rua, numero, bairro, cidade e UF obrigatorios.</summary>
        Entrega,
        /// <summary>Retirada/balcao: endereco opcional; o que vier e conferido, mas nada e exigido.</summary>
        Retirada
    }

    public sealed record EnderecoValidado(EnderecoDto Endereco, IReadOnlyDictionary<string, string> Erros)
    {
        public bool Ok => Erros.Count == 0;
    }

    public static class EnderecoOrigemPonto
    {
        public const string Geocodificada = "geocodificada";
        public const string Pino = "pino";
        public const string Gps = "gps";
        public const string Cadastro = "cadastro";
        public static readonly IReadOnlyList<string> Todas = new[] { Geocodificada, Pino, Gps, Cadastro };
    }

    public static class EnderecoPrecisao
    {
        public const string Exata = "exata";
        public const string Aproximada = "aproximada";
    }

    /// <summary>Normalizacao, validacao e comparacao de endereco. Pura, sem banco nem rede.</summary>
    public static class EnderecoRules
    {
        private static readonly string[] TiposDeVia =
        {
            "alameda", "avenida", "av", "travessa", "rodovia", "estrada", "praca", "praça", "viela", "beco", "via", "largo"
        };

        private static readonly string[] PalavrasDeNumero = { "numero", "número", "nº", "n°" };

        public static string? Limpo(string? valor)
        {
            var cortado = valor?.Trim();
            return string.IsNullOrEmpty(cortado) ? null : cortado;
        }

        /// <summary>CEP em 8 digitos. <c>erro</c> preenchido quando veio algo que nao e CEP. Vazio e valido (CEP e opcional).</summary>
        public static string? NormalizarCep(string? cep, out string? erro)
        {
            erro = null;
            var digitos = CoordenadaRules.DigitosDoCep(cep);
            if (digitos.Length == 0) return null;
            if (digitos.Length != 8) { erro = "O CEP deve ter 8 numeros."; return null; }
            return digitos;
        }

        public static string FormatarCep(string? cep)
        {
            var digitos = CoordenadaRules.DigitosDoCep(cep);
            return digitos.Length == 8 ? $"{digitos[..5]}-{digitos[5..]}" : digitos;
        }

        /// <summary>
        /// Limpa e valida. Erros por campo (chave = nome do campo no DTO), em portugues simples. O ponto, se vier, precisa ser
        /// valido; sem ponto nao e erro aqui (quem exige o ponto e a confirmacao de localizacao, nao o formulario).
        /// </summary>
        public static EnderecoValidado Normalizar(EnderecoDto? entrada, ModoEndereco modo)
        {
            var e = (entrada ?? new EnderecoDto()).Clonar();
            var erros = new Dictionary<string, string>(StringComparer.Ordinal);

            e.Logradouro = Limpo(e.Logradouro);
            e.Numero = Limpo(e.Numero);
            e.Complemento = Limpo(e.Complemento);
            e.Bairro = Limpo(e.Bairro);
            e.Cidade = Limpo(e.Cidade);
            e.Referencia = Limpo(e.Referencia);
            e.Uf = Limpo(e.Uf)?.ToUpperInvariant();

            void Max(string campo, string? valor, int max, string rotulo)
            {
                if (valor != null && valor.Length > max) erros[campo] = $"{rotulo}: no maximo {max} caracteres.";
            }
            Max("logradouro", e.Logradouro, 200, "Rua");
            Max("numero", e.Numero, 20, "Numero");
            Max("complemento", e.Complemento, 100, "Complemento");
            Max("bairro", e.Bairro, 100, "Bairro");
            Max("cidade", e.Cidade, 100, "Cidade");
            Max("referencia", e.Referencia, 200, "Referencia");

            if (modo == ModoEndereco.Entrega)
            {
                if (e.Logradouro == null) erros.TryAdd("logradouro", "Informe a rua.");
                if (e.Numero == null) erros.TryAdd("numero", "Informe o numero.");
                if (e.Bairro == null) erros.TryAdd("bairro", "Informe o bairro.");
                if (e.Cidade == null) erros.TryAdd("cidade", "Informe a cidade.");
                if (e.Uf == null) erros.TryAdd("uf", "Informe a UF.");
            }

            if (e.Uf != null && (e.Uf.Length != 2 || !e.Uf.All(char.IsLetter)))
                erros["uf"] = "A UF deve ter duas letras (ex.: MG).";

            e.Cep = NormalizarCep(e.Cep, out var erroCep);
            if (erroCep != null) erros["cep"] = erroCep;

            var erroPonto = CoordenadaRules.ValidarPar(e.Latitude, e.Longitude);
            if (erroPonto != null)
            {
                erros["latitude"] = erroPonto;
            }
            else if (!e.TemPonto)
            {
                // Ausente nunca vira zero: sem ponto, tudo do ponto fica nulo.
                e.Latitude = null; e.Longitude = null; e.OrigemPonto = null; e.Precisao = null;
            }
            else
            {
                e.OrigemPonto = Limpo(e.OrigemPonto)?.ToLowerInvariant();
                if (e.OrigemPonto != null && !EnderecoOrigemPonto.Todas.Contains(e.OrigemPonto))
                    erros["origemPonto"] = "Origem do ponto invalida.";
                e.Precisao = Limpo(e.Precisao)?.ToLowerInvariant();
                if (e.Precisao != null && e.Precisao is not (EnderecoPrecisao.Exata or EnderecoPrecisao.Aproximada))
                    erros["precisao"] = "Precisao do ponto invalida.";
            }

            return new EnderecoValidado(e, erros);
        }

        /// <summary>"Rua, 10 (apto 2) – Bairro": o mesmo texto que o pedido grava (ManualOrderRules).</summary>
        public static string Texto(EnderecoDto e)
        {
            var rua = e.Logradouro ?? string.Empty;
            var numero = e.Numero ?? string.Empty;
            var bairro = e.Bairro ?? string.Empty;
            var cabeca = string.IsNullOrEmpty(numero) ? rua : $"{rua}, {numero}";
            if (!string.IsNullOrEmpty(e.Complemento)) cabeca += $" ({e.Complemento})";
            return string.IsNullOrEmpty(bairro) ? cabeca : $"{cabeca} – {bairro}";
        }

        private static string Chave(string? texto) =>
            string.Join(' ', (texto ?? string.Empty).Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

        /// <summary>
        /// Mesmo lugar? Rua e numero iguais (sem caixa nem espacos duplos) e, havendo CEP nos dois, CEP igual; sem CEP,
        /// cidade igual. Serve para reaproveitar o ponto confirmado de um endereco ja cadastrado.
        /// </summary>
        public static bool MesmoLugar(EnderecoDto a, EnderecoDto b)
        {
            if (Chave(LimparLogradouro(a.Logradouro)) != Chave(LimparLogradouro(b.Logradouro))) return false;
            if (Chave(a.Numero) != Chave(b.Numero)) return false;
            var cepA = CoordenadaRules.DigitosDoCep(a.Cep);
            var cepB = CoordenadaRules.DigitosDoCep(b.Cep);
            if (cepA.Length == 8 && cepB.Length == 8) return cepA == cepB;
            return Chave(a.Cidade) == Chave(b.Cidade) && Chave(a.Uf) == Chave(b.Uf);
        }

        /// <summary>
        /// Deixa so o nome da via: "Rua Alameda Dos Mandarins" vira "Alameda Dos Mandarins" (tipo de via repetido) e
        /// "Alameda Dos Mandarins Numero" perde o "Numero" sobrando no fim (vem do preenchimento por CEP ou de quem digita).
        /// </summary>
        public static string LimparLogradouro(string? logradouro)
        {
            var partes = (logradouro ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

            while (partes.Count > 1 && PalavrasDeNumero.Contains(partes[^1].TrimEnd('.', ',').ToLowerInvariant()))
                partes.RemoveAt(partes.Count - 1);

            if (partes.Count > 2
                && partes[0].Equals("rua", StringComparison.OrdinalIgnoreCase)
                && TiposDeVia.Contains(partes[1].TrimEnd('.').ToLowerInvariant()))
                partes.RemoveAt(0);

            return string.Join(' ', partes);
        }

        /// <summary>
        /// Buscas a tentar, da mais completa para a mais enxuta (o Google as vezes nao conhece o bairro digitado, mas acha a
        /// rua e o numero pelo CEP). So a primeira que devolver ponto exato vale.
        /// </summary>
        public static IReadOnlyList<(string Endereco, string? Cep)> Consultas(EnderecoDto e)
        {
            var rua = LimparLogradouro(e.Logradouro);
            var cidadeUf = $"{e.Cidade} - {e.Uf}, Brasil";
            var numero = string.IsNullOrWhiteSpace(e.Numero) ? string.Empty : $", {e.Numero}";
            var cep = CoordenadaRules.DigitosDoCep(e.Cep);
            var cepOuNulo = cep.Length == 8 ? cep : null;

            var consultas = new List<(string, string?)> { ($"{rua}{numero}, {e.Bairro}, {cidadeUf}", cepOuNulo) };
            if (!string.IsNullOrWhiteSpace(e.Bairro))
                consultas.Add(($"{rua}{numero}, {cidadeUf}", cepOuNulo));
            return consultas;
        }
    }
}
