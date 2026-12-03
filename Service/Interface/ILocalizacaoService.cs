namespace APIBack.Service.Interface
{
    /// <summary>Resultado de uma busca de endereco: a coordenada e se ela aponta para a porta do endereco.</summary>
    /// <param name="Exata">
    /// Verdadeiro so quando o servico achou o numero informado (nao so a rua, o bairro ou o CEP). Fora disso o ponto e
    /// aproximado e nao serve para entrega sem o cliente confirmar no mapa.
    /// </param>
    public sealed record GeocodeResultado(string Latitude, string Longitude, bool Exata, string Provedor);

    /// <summary>
    /// <paramref name="Status"/>: found, approximate, not_found ou unavailable. Quando unavailable, <paramref name="Causa"/>
    /// diz por que (<see cref="GeocodeCausa"/>): configuracao (chave ausente/negada), quota (limite do mes) ou provedor
    /// (rede, timeout, erro do servico). Nunca confundir "nao achou" com "nao deu para procurar".
    /// </summary>
    public sealed record GeocodeConsulta(string Status, GeocodeResultado? Resultado, string? Causa = null);

    public static class GeocodeCausa
    {
        public const string Configuracao = "configuracao";
        public const string Quota = "quota";
        public const string Provedor = "provedor";
    }

    /// <summary>Endereco de um ponto do mapa (para "usar minha localizacao"). Qualquer campo pode faltar.</summary>
    public sealed record EnderecoReverso(string? Logradouro, string? Numero, string? Bairro, string? Cidade, string? Uf, string? Cep);

    /// <summary>Consulta reversa com o motivo quando nao deu: found, not_found ou unavailable (+ causa).</summary>
    public sealed record ReversoConsulta(string Status, EnderecoReverso? Endereco, string? Causa = null);

    public interface ILocalizacaoService
    {
        Task<GeocodeConsulta> ConsultarEnderecoAsync(string endereco, string? cep = null);
        /// <summary>
        /// Coordenada do endereco, exata ou nao (telas internas, onde o operador ajusta o pino). Devolve null quando
        /// nenhum servico achou o endereco. Rota legada: o servico canonico (EnderecoService) devolve o motivo da falha.
        /// </summary>
        Task<(string Latitude, string Longitude)?> ObterCoordenadasAsync(string endereco);

        /// <summary>
        /// Busca pelo Google Geocoding e informa se o ponto e exato. Devolve null quando o servico nao esta configurado
        /// ou nao achou o endereco. <paramref name="cep"/> (8 digitos) restringe a busca ao CEP informado.
        /// </summary>
        Task<GeocodeResultado?> GeocodificarAsync(string endereco, string? cep = null);

        /// <summary>Endereco do ponto (Google). Nulo quando o servico nao esta configurado ou nao conhece o ponto.</summary>
        Task<EnderecoReverso?> GeocodificarReversoAsync(double latitude, double longitude);

        /// <summary>Como <see cref="GeocodificarReversoAsync"/>, mas diz por que nao deu (nao achou x servico fora x configuracao x quota).</summary>
        Task<ReversoConsulta> ConsultarReversoAsync(double latitude, double longitude);

        /// <summary>Busca so no OpenStreetMap (sem chave): acha a rua, nunca o numero. Sempre aproximado. Nulo quando nao achou ou o servico falhou.</summary>
        Task<GeocodeResultado?> BuscarAproximadoAsync(string endereco);
    }
}
