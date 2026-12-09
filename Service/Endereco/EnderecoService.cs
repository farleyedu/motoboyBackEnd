using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.Repository.Interface;
using APIBack.Service.Interface;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace APIBack.Service.Endereco
{
    /// <summary>Resultado da consulta de CEP. Status: ENCONTRADO, NAO_ENCONTRADO, CEP_INVALIDO ou INDISPONIVEL.</summary>
    public sealed record CepResultado(string Status, string Mensagem, EnderecoDto? Endereco);

    /// <summary>Resultado da consulta reversa (ponto -> endereco). Status: ENCONTRADO, NAO_ENCONTRADO, COORDENADA_INVALIDA, INDISPONIVEL, CONFIGURACAO ou QUOTA.</summary>
    public sealed record ReversoResultado(string Status, string Mensagem, EnderecoDto? Endereco);

    /// <summary>Cobertura e cotacao de um ponto para a loja ativa (ver <see cref="CoberturaRules"/>).</summary>
    public sealed record CoberturaConsulta(CoberturaResultado Cobertura, string Mensagem);

    public interface IEnderecoService
    {
        Task<CepResultado> ConsultarCepAsync(string? cep, CancellationToken ct = default);

        /// <summary>
        /// Endereco -> ponto. Reaproveita o ponto ja confirmado do proprio pedido/formulario ou de um endereco salvo do cliente
        /// (<paramref name="clienteId"/>), sem consultar o provedor.
        /// </summary>
        Task<LocalizacaoResultado> ResolverAsync(
            Guid estabelecimentoId, EnderecoDto endereco, Guid? clienteId = null, bool permitirAproximado = true);

        Task<ReversoResultado> ReversoAsync(double? latitude, double? longitude);

        Task<CoberturaConsulta> CoberturaAsync(Guid estabelecimentoId, double? latitude, double? longitude, bool entrega, decimal subtotal);
    }

    /// <summary>
    /// Servico canonico de endereco (Chat B). Painel, chat, Modo Comando, Pedidos, Motoboys e Configuracoes chamam as rotas
    /// /api/endereco/* que caem aqui; cardapio web e atendimento usam as mesmas regras (<see cref="EnderecoLocalizador"/>, <see cref="CoberturaRules"/>).
    /// </summary>
    public sealed class EnderecoService : IEnderecoService
    {
        private static readonly TimeSpan TtlCepEncontrado = TimeSpan.FromDays(7);
        private static readonly TimeSpan TtlCepNaoEncontrado = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan TimeoutCep = TimeSpan.FromSeconds(6);

        private readonly ILocalizacaoService _localizacao;
        private readonly IClienteEnderecoRepository? _enderecos;
        private readonly IRestaurantSettingsRepository? _restaurant;
        private readonly IDeliveryZonaRepository? _zonas;
        private readonly HttpClient _http;
        private readonly IMemoryCache? _cache;
        private readonly ILogger<EnderecoService> _logger;

        public EnderecoService(
            ILocalizacaoService localizacao, HttpClient http, ILogger<EnderecoService> logger,
            IClienteEnderecoRepository? enderecos = null, IRestaurantSettingsRepository? restaurant = null,
            IDeliveryZonaRepository? zonas = null, IMemoryCache? cache = null)
        {
            _localizacao = localizacao;
            _http = http;
            _logger = logger;
            _enderecos = enderecos;
            _restaurant = restaurant;
            _zonas = zonas;
            _cache = cache;
        }

        // ---- CEP ------------------------------------------------------------------------------------------------

        public async Task<CepResultado> ConsultarCepAsync(string? cep, CancellationToken ct = default)
        {
            var digitos = CoordenadaRules.DigitosDoCep(cep);
            if (digitos.Length != 8) return new("CEP_INVALIDO", "O CEP deve ter 8 numeros.", null);

            var chave = $"cep:{digitos}";
            if (_cache != null && _cache.TryGetValue(chave, out CepResultado? guardado) && guardado != null) return guardado;

            CepResultado resultado;
            try
            {
                resultado = await ViaCepAsync(digitos, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "CEP: ViaCEP falhou; tentando BrasilAPI.");
                try { resultado = await BrasilApiAsync(digitos, ct); }
                catch (Exception ex2) when (ex2 is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _logger.LogWarning(ex2, "CEP: BrasilAPI falhou.");
                    // Falha de servico nunca vai para o cache: o proximo pedido tenta de novo.
                    return new("INDISPONIVEL", "A busca por CEP esta fora do ar. Preencha o endereco a mao.", null);
                }
            }

            _cache?.Set(chave, resultado, resultado.Status == "ENCONTRADO" ? TtlCepEncontrado : TtlCepNaoEncontrado);
            return resultado;
        }

        private async Task<CepResultado> ViaCepAsync(string digitos, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeoutCep);
            using var resposta = await _http.GetAsync($"https://viacep.com.br/ws/{digitos}/json/", cts.Token);
            // ViaCEP responde 400 para CEP malformado; para o que nao existe responde 200 com {"erro":true}.
            if (resposta.StatusCode == System.Net.HttpStatusCode.BadRequest) return NaoAchouCep();
            resposta.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(cts.Token));
            var raiz = json.RootElement;
            if (raiz.TryGetProperty("erro", out var erro) && (erro.ValueKind == JsonValueKind.True || erro.GetString() == "true")) return NaoAchouCep();

            string? Ler(string nome) => raiz.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? EnderecoRules.Limpo(v.GetString()) : null;
            return Achou(digitos, Ler("logradouro"), Ler("bairro"), Ler("localidade"), Ler("uf"), null); // o "complemento" do ViaCEP e a faixa de numeracao do CEP ("ate 568/569"), nao um complemento
        }

        private async Task<CepResultado> BrasilApiAsync(string digitos, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeoutCep);
            using var resposta = await _http.GetAsync($"https://brasilapi.com.br/api/cep/v1/{digitos}", cts.Token);
            if (resposta.StatusCode == System.Net.HttpStatusCode.NotFound) return NaoAchouCep();
            resposta.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(cts.Token));
            var raiz = json.RootElement;
            string? Ler(string nome) => raiz.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? EnderecoRules.Limpo(v.GetString()) : null;
            return Achou(digitos, Ler("street"), Ler("neighborhood"), Ler("city"), Ler("state"), null);
        }

        private static CepResultado NaoAchouCep() =>
            new("NAO_ENCONTRADO", "Nao encontramos esse CEP. Confira os numeros ou preencha o endereco a mao.", null);

        private static CepResultado Achou(string digitos, string? rua, string? bairro, string? cidade, string? uf, string? complemento) =>
            new("ENCONTRADO", "CEP encontrado.", new EnderecoDto
            {
                Cep = digitos, Logradouro = rua, Bairro = bairro, Cidade = cidade, Uf = uf?.ToUpperInvariant(), Complemento = complemento
            });

        // ---- Endereco -> ponto ----------------------------------------------------------------------------------

        public async Task<LocalizacaoResultado> ResolverAsync(
            Guid estabelecimentoId, EnderecoDto endereco, Guid? clienteId = null, bool permitirAproximado = true)
        {
            var validado = EnderecoRules.Normalizar(endereco, ModoEndereco.Entrega);
            var e = validado.Endereco;

            // 1) Ponto ja confirmado vem no proprio pedido: nao consulta nada.
            if (!e.TemPonto && clienteId.HasValue && _enderecos != null)
            {
                // 2) Endereco ja salvo do cliente com ponto confirmado (cadastro): reaproveita, sem custo.
                var salvo = await AcharNoCadastroAsync(estabelecimentoId, clienteId.Value, e);
                if (salvo != null)
                    return new(ResultadoLocalizacao.Encontrado, ResultadoLocalizacao.Mensagem(ResultadoLocalizacao.Encontrado), salvo, false, "cadastro");
            }

            return await EnderecoLocalizador.ResolverAsync(_localizacao, e, permitirAproximado);
        }

        private async Task<EnderecoDto?> AcharNoCadastroAsync(Guid estabelecimentoId, Guid clienteId, EnderecoDto procurado)
        {
            try
            {
                var lista = await _enderecos!.ListAsync(estabelecimentoId, clienteId);
                foreach (var salvo in lista)
                {
                    if (!CoordenadaRules.Valida(salvo.Latitude, salvo.Longitude)) continue;
                    var candidato = new EnderecoDto
                    {
                        Logradouro = salvo.Logradouro, Numero = salvo.Numero, Complemento = salvo.Complemento, Bairro = salvo.Bairro,
                        Cidade = salvo.Cidade, Uf = salvo.Uf, Cep = salvo.Cep, Referencia = salvo.Referencia
                    };
                    if (!EnderecoRules.MesmoLugar(procurado, candidato)) continue;
                    var resultado = procurado.Clonar();
                    resultado.Latitude = salvo.Latitude;
                    resultado.Longitude = salvo.Longitude;
                    resultado.OrigemPonto = EnderecoOrigemPonto.Cadastro;
                    resultado.Precisao = EnderecoPrecisao.Exata;
                    return resultado;
                }
            }
            catch (Exception ex)
            {
                // Cadastro fora do ar nao impede a busca normal.
                _logger.LogWarning(ex, "Endereco: nao deu para ler os enderecos salvos do cliente.");
            }

            return null;
        }

        // ---- Ponto -> endereco ----------------------------------------------------------------------------------

        public async Task<ReversoResultado> ReversoAsync(double? latitude, double? longitude)
        {
            if (!CoordenadaRules.Valida(latitude, longitude))
                return new("COORDENADA_INVALIDA", "O ponto informado nao e valido.", null);

            var r = await _localizacao.ConsultarReversoAsync(latitude!.Value, longitude!.Value);
            if (r.Status == "found" && r.Endereco != null)
            {
                var a = r.Endereco;
                return new(ResultadoLocalizacao.Encontrado, "Endereco do ponto encontrado.", new EnderecoDto
                {
                    Logradouro = a.Logradouro, Numero = a.Numero, Bairro = a.Bairro, Cidade = a.Cidade, Uf = a.Uf,
                    Cep = CoordenadaRules.DigitosDoCep(a.Cep) is { Length: 8 } d ? d : null,
                    Latitude = latitude, Longitude = longitude, OrigemPonto = EnderecoOrigemPonto.Pino, Precisao = EnderecoPrecisao.Exata
                });
            }

            if (r.Status == "not_found")
                return new(ResultadoLocalizacao.NaoEncontrado, "Nao achamos um endereco nesse ponto. Preencha a mao.", null);

            var status = r.Causa switch
            {
                GeocodeCausa.Configuracao => ResultadoLocalizacao.Configuracao,
                GeocodeCausa.Quota => ResultadoLocalizacao.Quota,
                _ => ResultadoLocalizacao.Indisponivel
            };
            return new(status, ResultadoLocalizacao.Mensagem(status), null);
        }

        // ---- Cobertura e cotacao --------------------------------------------------------------------------------

        public async Task<CoberturaConsulta> CoberturaAsync(Guid estabelecimentoId, double? latitude, double? longitude, bool entrega, decimal subtotal)
        {
            if (_restaurant == null) throw new InvalidOperationException("Configuracao da loja indisponivel.");
            var loja = await _restaurant.GetAsync(estabelecimentoId)
                ?? throw new DeliveryDomainException(404, "ESTABELECIMENTO_NOT_FOUND", "Estabelecimento nao encontrado.");
            IReadOnlyList<DeliveryZonaDto> zonas = _zonas == null
                ? Array.Empty<DeliveryZonaDto>()
                : (await _zonas.ListAtivasOrdenadasAsync(estabelecimentoId)).ToList();

            var cobertura = CoberturaRules.Avaliar(loja, zonas, latitude, longitude, entrega, Math.Max(0m, subtotal));
            return new(cobertura, CoberturaRules.Mensagem(cobertura));
        }
    }
}
