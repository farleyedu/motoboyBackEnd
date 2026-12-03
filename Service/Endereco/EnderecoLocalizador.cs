using System;
using System.Threading.Tasks;
using APIBack.Service.Interface;

namespace APIBack.Service.Endereco
{
    /// <summary>
    /// Codigos de resultado da localizacao (estaveis: o front traduz cada um e nunca mostra "nao achou" para uma falha de servico).
    /// </summary>
    public static class ResultadoLocalizacao
    {
        /// <summary>Achamos o numero informado: ponto exato.</summary>
        public const string Encontrado = "ENCONTRADO";
        /// <summary>Achamos so a rua, o bairro ou o CEP: o ponto e aproximado e precisa ser confirmado ou ajustado no mapa.</summary>
        public const string Aproximado = "APROXIMADO";
        /// <summary>O servico respondeu e o endereco nao existe para ele.</summary>
        public const string NaoEncontrado = "NAO_ENCONTRADO";
        /// <summary>O servico de mapas esta fora do ar ou nao respondeu.</summary>
        public const string Indisponivel = "INDISPONIVEL";
        /// <summary>Chave do servico de mapas ausente ou recusada: problema de configuracao do servidor, nao do endereco.</summary>
        public const string Configuracao = "CONFIGURACAO";
        /// <summary>Limite de consultas do mes atingido.</summary>
        public const string Quota = "QUOTA";
        /// <summary>Faltam rua, cidade ou UF: nem tentamos procurar.</summary>
        public const string EnderecoIncompleto = "ENDERECO_INCOMPLETO";

        public static string Mensagem(string status) => status switch
        {
            Encontrado => "Endereco encontrado no mapa.",
            Aproximado => "Achamos so a regiao do endereco. Confirme ou ajuste o ponto no mapa.",
            NaoEncontrado => "Nao encontramos esse endereco no mapa. Confira rua, numero e cidade, ou marque o ponto no mapa.",
            Indisponivel => "O mapa esta indisponivel no momento. Tente de novo em instantes ou marque o ponto no mapa.",
            Configuracao => "A busca de enderecos nao esta configurada neste ambiente. Marque o ponto no mapa e avise a Zippy.",
            Quota => "A busca de enderecos atingiu o limite do mes. Marque o ponto no mapa e avise a Zippy.",
            EnderecoIncompleto => "Preencha rua, cidade e UF para procurar o endereco.",
            _ => "Nao foi possivel localizar o endereco."
        };
    }

    /// <param name="Endereco">Endereco normalizado; com ponto (latitude, longitude, origemPonto, precisao) quando achou algo.</param>
    /// <param name="ConsultouProvedor">Falso quando o ponto foi reaproveitado (nenhuma consulta, nenhum custo).</param>
    /// <param name="Provedor">google, nominatim, cadastro ou informado.</param>
    public sealed record LocalizacaoResultado(
        string Status, string Mensagem, EnderecoDto Endereco, bool ConsultouProvedor, string? Provedor)
    {
        public bool TemPonto => Endereco.TemPonto;
        public bool Exato => Status == ResultadoLocalizacao.Encontrado;
    }

    /// <summary>
    /// Referencia canonica do caminho endereco -> ponto no mapa. Cardapio web, painel, chat e Caixa usam o mesmo caminho.
    /// Regras: ponto ja confirmado e reaproveitado (sem consulta); consulta falha nunca vira "nao achou"; aproximado nunca vira
    /// exato em silencio; coordenada que o provedor devolver quebrada e descartada, nunca vira zero.
    /// </summary>
    public static class EnderecoLocalizador
    {
        public static async Task<LocalizacaoResultado> ResolverAsync(
            ILocalizacaoService localizacao, EnderecoDto entrada, bool permitirAproximadoOsm = false)
        {
            var validado = EnderecoRules.Normalizar(entrada, ModoEndereco.Entrega);
            var e = validado.Endereco;

            // Ponto ja confirmado (pino, GPS, cadastro ou busca anterior): vale ele, sem gastar outra consulta.
            if (e.TemPonto && e.OrigemPonto != null)
            {
                var exato = e.Precisao != EnderecoPrecisao.Aproximada;
                var status = exato ? ResultadoLocalizacao.Encontrado : ResultadoLocalizacao.Aproximado;
                return new(status, ResultadoLocalizacao.Mensagem(status), e, false, e.OrigemPonto == EnderecoOrigemPonto.Cadastro ? "cadastro" : "informado");
            }

            if (validado.Erros.ContainsKey("logradouro") || validado.Erros.ContainsKey("cidade") || validado.Erros.ContainsKey("uf"))
                return Sem(ResultadoLocalizacao.EnderecoIncompleto, e, false, null);

            e.Latitude = null; e.Longitude = null; e.OrigemPonto = null; e.Precisao = null;

            GeocodeResultado? aproximado = null;
            string? falha = null;
            var consultas = EnderecoRules.Consultas(e);
            foreach (var (consulta, cep) in consultas)
            {
                GeocodeConsulta? r;
                try { r = await localizacao.ConsultarEnderecoAsync(consulta, cep); }
                catch (Exception) { r = new GeocodeConsulta("unavailable", null, GeocodeCausa.Provedor); }
                r ??= new GeocodeConsulta("unavailable", null, GeocodeCausa.Provedor);

                if (r.Status == "unavailable")
                {
                    // A proxima consulta falharia pelo mesmo motivo (chave, limite ou rede): para por aqui.
                    falha = r.Causa ?? GeocodeCausa.Provedor;
                    break;
                }

                if (r.Resultado == null || !PontoUtil(r.Resultado, out var lat, out var lng))
                    continue;

                if (r.Resultado.Exata)
                    return Com(ResultadoLocalizacao.Encontrado, e, lat, lng, EnderecoPrecisao.Exata, r.Resultado.Provedor);

                aproximado ??= r.Resultado;
            }

            if (aproximado != null && PontoUtil(aproximado, out var la, out var lo))
                return Com(ResultadoLocalizacao.Aproximado, e, la, lo, EnderecoPrecisao.Aproximada, aproximado.Provedor);

            // Sem o Google (ou sem resposta dele), o OpenStreetMap acha a rua: serve de ponto de partida para o pino, nunca como exato.
            if (permitirAproximadoOsm && consultas.Count > 0)
            {
                GeocodeResultado? osm = null;
                try { osm = await localizacao.BuscarAproximadoAsync(consultas[0].Endereco); }
                catch (Exception) { /* servico de apoio fora: segue com o motivo anterior */ }
                if (osm != null && PontoUtil(osm, out var lat2, out var lng2))
                    return Com(ResultadoLocalizacao.Aproximado, e, lat2, lng2, EnderecoPrecisao.Aproximada, osm.Provedor);
            }

            var final = falha switch
            {
                GeocodeCausa.Configuracao => ResultadoLocalizacao.Configuracao,
                GeocodeCausa.Quota => ResultadoLocalizacao.Quota,
                GeocodeCausa.Provedor => ResultadoLocalizacao.Indisponivel,
                _ => ResultadoLocalizacao.NaoEncontrado
            };
            return Sem(final, e, true, "google");
        }

        private static bool PontoUtil(GeocodeResultado r, out double lat, out double lng)
        {
            lat = 0; lng = 0;
            return CoordenadaRules.TentarLer(r.Latitude, out lat) && CoordenadaRules.TentarLer(r.Longitude, out lng)
                && CoordenadaRules.Valida(lat, lng);
        }

        private static LocalizacaoResultado Com(string status, EnderecoDto e, double lat, double lng, string precisao, string provedor)
        {
            e.Latitude = Math.Round(lat, 6);
            e.Longitude = Math.Round(lng, 6);
            e.OrigemPonto = EnderecoOrigemPonto.Geocodificada;
            e.Precisao = precisao;
            return new(status, ResultadoLocalizacao.Mensagem(status), e, true, provedor);
        }

        private static LocalizacaoResultado Sem(string status, EnderecoDto e, bool consultou, string? provedor) =>
            new(status, ResultadoLocalizacao.Mensagem(status), e, consultou, provedor);
    }
}
