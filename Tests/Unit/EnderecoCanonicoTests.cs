using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.Service;
using APIBack.Service.Endereco;
using APIBack.Service.Interface;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>Codigos de resultado, coordenada, cobertura e retirada do servico canonico de endereco (Prompt 2).</summary>
    public class EnderecoCanonicoTests
    {
        private sealed class LocalizacaoFalsa : ILocalizacaoService
        {
            public Func<GeocodeConsulta> Consulta { get; set; } = () => new GeocodeConsulta("not_found", null);
            public GeocodeResultado? Osm { get; set; }
            public bool OsmFalha { get; set; }
            public int Consultas { get; private set; }

            public Task<GeocodeConsulta> ConsultarEnderecoAsync(string endereco, string? cep = null)
            {
                Consultas++;
                return Task.FromResult(Consulta());
            }

            public Task<GeocodeResultado?> BuscarAproximadoAsync(string endereco) =>
                OsmFalha ? throw new InvalidOperationException("osm fora") : Task.FromResult(Osm);

            public Task<(string Latitude, string Longitude)?> ObterCoordenadasAsync(string endereco) => throw new NotSupportedException();
            public Task<GeocodeResultado?> GeocodificarAsync(string endereco, string? cep = null) => throw new NotSupportedException();
            public Task<EnderecoReverso?> GeocodificarReversoAsync(double latitude, double longitude) => throw new NotSupportedException();
            public Task<ReversoConsulta> ConsultarReversoAsync(double latitude, double longitude) => throw new NotSupportedException();
        }

        private static EnderecoDto Entrada() => new()
        {
            Logradouro = "Rua das Flores", Numero = "100", Bairro = "Centro", Cidade = "Uberlandia", Uf = "MG", Cep = "38400000"
        };

        private static GeocodeResultado Ponto(bool exata, string lat = "-18.9186", string lng = "-48.2772") =>
            new(lat, lng, exata, "google");

        [Fact]
        public async Task Achou_o_numero_devolve_ENCONTRADO_com_ponto_exato()
        {
            var fake = new LocalizacaoFalsa { Consulta = () => new GeocodeConsulta("found", Ponto(true)) };
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada());

            Assert.Equal(ResultadoLocalizacao.Encontrado, r.Status);
            Assert.True(r.Exato && r.TemPonto && r.ConsultouProvedor);
            Assert.Equal(EnderecoPrecisao.Exata, r.Endereco.Precisao);
            Assert.Equal(EnderecoOrigemPonto.Geocodificada, r.Endereco.OrigemPonto);
        }

        [Fact]
        public async Task So_a_rua_devolve_APROXIMADO_e_nunca_exato()
        {
            var fake = new LocalizacaoFalsa { Consulta = () => new GeocodeConsulta("approximate", Ponto(false)) };
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada());

            Assert.Equal(ResultadoLocalizacao.Aproximado, r.Status);
            Assert.False(r.Exato);
            Assert.True(r.TemPonto);
            Assert.Equal(EnderecoPrecisao.Aproximada, r.Endereco.Precisao);
        }

        [Fact]
        public async Task Provedor_sem_resultado_devolve_NAO_ENCONTRADO()
        {
            var fake = new LocalizacaoFalsa();
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada());

            Assert.Equal(ResultadoLocalizacao.NaoEncontrado, r.Status);
            Assert.False(r.TemPonto);
        }

        [Theory]
        [InlineData(GeocodeCausa.Provedor, ResultadoLocalizacao.Indisponivel)]
        [InlineData(GeocodeCausa.Configuracao, ResultadoLocalizacao.Configuracao)]
        [InlineData(GeocodeCausa.Quota, ResultadoLocalizacao.Quota)]
        public async Task Falha_do_servico_nunca_vira_nao_achou(string causa, string esperado)
        {
            var fake = new LocalizacaoFalsa { Consulta = () => new GeocodeConsulta("unavailable", null, causa) };
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada());

            Assert.Equal(esperado, r.Status);
            Assert.NotEqual(ResultadoLocalizacao.NaoEncontrado, r.Status);
            Assert.False(r.TemPonto);
            // Para na primeira falha: a proxima consulta falharia pelo mesmo motivo e custaria de novo.
            Assert.Equal(1, fake.Consultas);
        }

        [Fact]
        public async Task Excecao_do_provedor_vira_INDISPONIVEL()
        {
            var fake = new LocalizacaoFalsa { Consulta = () => throw new InvalidOperationException("rede") };
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada());

            Assert.Equal(ResultadoLocalizacao.Indisponivel, r.Status);
        }

        [Fact]
        public async Task Sem_rua_cidade_ou_uf_nem_consulta()
        {
            var fake = new LocalizacaoFalsa();
            var entrada = Entrada();
            entrada.Cidade = null;
            var r = await EnderecoLocalizador.ResolverAsync(fake, entrada);

            Assert.Equal(ResultadoLocalizacao.EnderecoIncompleto, r.Status);
            Assert.Equal(0, fake.Consultas);
            Assert.False(r.ConsultouProvedor);
        }

        [Theory]
        [InlineData("0", "0")]
        [InlineData("abc", "-48.2")]
        [InlineData("95", "-48.2")]
        [InlineData("-18.9", "200")]
        public async Task Coordenada_invalida_do_provedor_e_descartada_e_nunca_vira_zero(string lat, string lng)
        {
            var fake = new LocalizacaoFalsa { Consulta = () => new GeocodeConsulta("found", Ponto(true, lat, lng)) };
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada());

            Assert.False(r.TemPonto);
            Assert.Null(r.Endereco.Latitude);
            Assert.Null(r.Endereco.Longitude);
            Assert.Equal(ResultadoLocalizacao.NaoEncontrado, r.Status);
        }

        [Fact]
        public async Task Ponto_ja_confirmado_e_reaproveitado_sem_consultar()
        {
            var fake = new LocalizacaoFalsa();
            var entrada = Entrada();
            entrada.Latitude = -18.92; entrada.Longitude = -48.27;
            entrada.OrigemPonto = EnderecoOrigemPonto.Pino; entrada.Precisao = EnderecoPrecisao.Exata;
            var r = await EnderecoLocalizador.ResolverAsync(fake, entrada);

            Assert.Equal(ResultadoLocalizacao.Encontrado, r.Status);
            Assert.False(r.ConsultouProvedor);
            Assert.Equal(0, fake.Consultas);
        }

        [Fact]
        public async Task Ponto_aproximado_confirmado_continua_aproximado()
        {
            var fake = new LocalizacaoFalsa();
            var entrada = Entrada();
            entrada.Latitude = -18.92; entrada.Longitude = -48.27;
            entrada.OrigemPonto = EnderecoOrigemPonto.Geocodificada; entrada.Precisao = EnderecoPrecisao.Aproximada;
            var r = await EnderecoLocalizador.ResolverAsync(fake, entrada);

            Assert.Equal(ResultadoLocalizacao.Aproximado, r.Status);
        }

        [Fact]
        public async Task OpenStreetMap_so_serve_como_aproximado()
        {
            var fake = new LocalizacaoFalsa { Osm = new GeocodeResultado("-18.91", "-48.27", false, "nominatim") };
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada(), permitirAproximadoOsm: true);

            Assert.Equal(ResultadoLocalizacao.Aproximado, r.Status);
            Assert.Equal("nominatim", r.Provedor);
            Assert.False(r.Exato);
        }

        [Fact]
        public async Task OpenStreetMap_fora_do_ar_mantem_o_motivo_anterior()
        {
            var fake = new LocalizacaoFalsa
            {
                Consulta = () => new GeocodeConsulta("unavailable", null, GeocodeCausa.Configuracao),
                OsmFalha = true
            };
            var r = await EnderecoLocalizador.ResolverAsync(fake, Entrada(), permitirAproximadoOsm: true);

            Assert.Equal(ResultadoLocalizacao.Configuracao, r.Status);
        }

        // ---- Coordenada ----------------------------------------------------------------------------------------

        [Theory]
        [InlineData(null, null, false)]
        [InlineData(-18.9, null, false)]
        [InlineData(0.0, 0.0, false)]
        [InlineData(91.0, 10.0, false)]
        [InlineData(10.0, -181.0, false)]
        [InlineData(double.NaN, 10.0, false)]
        [InlineData(-18.9186, -48.2772, true)]
        [InlineData(0.0, -48.2, true)]
        public void Valida_barra_ausente_zero_e_fora_do_globo(double? lat, double? lng, bool esperado) =>
            Assert.Equal(esperado, CoordenadaRules.Valida(lat, lng));

        [Fact]
        public void ValidarPar_aceita_sem_ponto_e_recusa_metade_ou_invalido()
        {
            Assert.Null(CoordenadaRules.ValidarPar(null, null));
            Assert.NotNull(CoordenadaRules.ValidarPar(-18.9, null));
            Assert.NotNull(CoordenadaRules.ValidarPar(0, 0));
            Assert.Null(CoordenadaRules.ValidarPar(-18.9, -48.2));
        }

        [Fact]
        public void TentarLer_aceita_virgula_e_recusa_lixo()
        {
            Assert.True(CoordenadaRules.TentarLer("-18,9186", out var v));
            Assert.Equal(-18.9186, v, 4);
            Assert.False(CoordenadaRules.TentarLer("", out _));
            Assert.False(CoordenadaRules.TentarLer("NaN", out _));
            Assert.False(CoordenadaRules.TentarLer(null, out _));
        }

        // ---- Cobertura -----------------------------------------------------------------------------------------

        private static RestaurantSettingsDto Loja(decimal? raio = null, decimal? porKm = null, decimal? fixa = null, decimal? gratis = null) => new()
        {
            Latitude = -18.9186, Longitude = -48.2772, RaioEntregaKm = raio, TaxaEntregaPorKm = porKm,
            TaxaEntregaFixa = fixa, EntregaGratisAcimaDe = gratis
        };

        // ~1,1 km ao norte e ~11 km ao norte da loja.
        private const double PertoLat = -18.9086, LongeLat = -18.8186, LojaLng = -48.2772;

        [Fact]
        public void Raio_dentro_cobre_e_fora_nao_cobre()
        {
            var dentro = CoberturaRules.Avaliar(Loja(raio: 5m, fixa: 4m), null, PertoLat, LojaLng);
            Assert.Equal(CoberturaCodigo.DentroDaArea, dentro.Codigo);
            Assert.True(dentro.Cobre);
            Assert.Equal(4m, dentro.TaxaEntrega);

            var fora = CoberturaRules.Avaliar(Loja(raio: 5m, fixa: 4m), null, LongeLat, LojaLng);
            Assert.Equal(CoberturaCodigo.ForaDoRaio, fora.Codigo);
            Assert.False(fora.Cobre);
            Assert.True(fora.Fora);
        }

        [Fact]
        public void Zonas_sem_raio_decidem_a_cobertura_e_a_taxa()
        {
            var zonas = new List<DeliveryZonaDto>
            {
                new() { Nome = "Perto", RaioAteKm = 3m, Taxa = 5m, Ativo = true },
                new() { Nome = "Inativa", RaioAteKm = 30m, Taxa = 1m, Ativo = false }
            };

            var dentro = CoberturaRules.Avaliar(Loja(), zonas, PertoLat, LojaLng);
            Assert.Equal(CoberturaCodigo.DentroDaArea, dentro.Codigo);
            Assert.Equal("Perto", dentro.Zona);
            Assert.Equal(5m, dentro.TaxaEntrega);

            // A zona inativa nao conta: 11 km fica fora das zonas.
            var fora = CoberturaRules.Avaliar(Loja(), zonas, LongeLat, LojaLng);
            Assert.Equal(CoberturaCodigo.ForaDasZonas, fora.Codigo);
            Assert.False(fora.Cobre);
        }

        [Fact]
        public void Sem_raio_nem_zona_a_cobertura_nao_esta_configurada()
        {
            var r = CoberturaRules.Avaliar(Loja(), null, PertoLat, LojaLng);
            Assert.Equal(CoberturaCodigo.CoberturaNaoConfigurada, r.Codigo);
            Assert.False(r.Cobre);
            Assert.False(r.Fora);
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(0.0, 0.0)]
        public void Ponto_ausente_ou_zero_nao_mede_nem_vira_distancia(double? lat, double? lng)
        {
            var r = CoberturaRules.Avaliar(Loja(raio: 5m), null, lat, lng);
            Assert.Equal(CoberturaCodigo.SemPonto, r.Codigo);
            Assert.Null(r.DistanciaKm);
            Assert.False(r.Cobre);
            Assert.False(r.TaxaCalculada);
        }

        [Fact]
        public void Loja_sem_posicao_nao_mede()
        {
            var loja = Loja(raio: 5m);
            loja.Latitude = null; loja.Longitude = null;
            var r = CoberturaRules.Avaliar(loja, null, PertoLat, LojaLng);
            Assert.Equal(CoberturaCodigo.LojaSemCoordenada, r.Codigo);
            Assert.False(r.Cobre);
        }

        [Fact]
        public void Retirada_nunca_exige_cobertura_nem_ponto()
        {
            var r = CoberturaRules.Avaliar(Loja(raio: 5m, fixa: 4m), null, null, null, entrega: false);
            Assert.Equal(CoberturaCodigo.NaoSeAplica, r.Codigo);
            Assert.True(r.Cobre);
            Assert.Equal(0m, r.TaxaEntrega);

            // Mesmo muito longe, retirada continua valendo.
            var longe = CoberturaRules.Avaliar(Loja(raio: 5m), null, LongeLat, LojaLng, entrega: false);
            Assert.True(longe.Cobre);
            Assert.False(longe.Fora);
        }

        [Fact]
        public void Frete_gratis_acima_do_valor_zera_a_taxa()
        {
            var r = CoberturaRules.Avaliar(Loja(raio: 5m, fixa: 4m, gratis: 50m), null, PertoLat, LojaLng, subtotal: 60m);
            Assert.True(r.FreteGratis);
            Assert.Equal(0m, r.TaxaEntrega);
        }

        [Fact]
        public void Fora_do_raio_mostra_os_quilometros_com_virgula()
        {
            var msg = CoberturaRules.Mensagem(new CoberturaResultado(CoberturaCodigo.ForaDoRaio, false, true, false, 544.1, 7m, null, 0m, false));
            Assert.Contains("544,1 km", msg);
            Assert.Contains("7,0 km", msg);
            Assert.DoesNotContain("544.1", msg);
        }

        [Fact]
        public void Todo_codigo_de_cobertura_tem_mensagem_propria()
        {
            foreach (var codigo in new[]
            {
                CoberturaCodigo.DentroDaArea, CoberturaCodigo.ForaDoRaio, CoberturaCodigo.ForaDasZonas, CoberturaCodigo.NaoSeAplica,
                CoberturaCodigo.SemPonto, CoberturaCodigo.LojaSemCoordenada, CoberturaCodigo.CoberturaNaoConfigurada
            })
            {
                var msg = CoberturaRules.Mensagem(new CoberturaResultado(codigo, false, false, false, null, null, null, 0m, false));
                Assert.NotEqual("Nao foi possivel avaliar a entrega.", msg);
            }
        }

        [Fact]
        public void Todo_status_de_localizacao_tem_mensagem_propria()
        {
            foreach (var status in new[]
            {
                ResultadoLocalizacao.Encontrado, ResultadoLocalizacao.Aproximado, ResultadoLocalizacao.NaoEncontrado,
                ResultadoLocalizacao.Indisponivel, ResultadoLocalizacao.Configuracao, ResultadoLocalizacao.Quota,
                ResultadoLocalizacao.EnderecoIncompleto
            })
                Assert.NotEqual(ResultadoLocalizacao.Mensagem("?"), ResultadoLocalizacao.Mensagem(status));
        }

        // ---- Retirada no pedido ---------------------------------------------------------------------------------

        [Fact]
        public void Retirada_sem_endereco_fica_na_posicao_da_loja_sem_exigir_cobertura()
        {
            var request = new CreatePedidoRequest
            {
                NomeCliente = "Maria", TelefoneCliente = "(34) 99999-0000", Modalidade = "retirada", Items = "Pizza", Value = 40m
            };
            var loja = Loja(raio: 1m);

            var order = ManualOrderRules.Validate(request, loja);

            Assert.Equal(loja.Latitude, order.Latitude);
            Assert.Equal(loja.Longitude, order.Longitude);
            Assert.Equal("Balcão", order.EnderecoEntrega);
        }

        [Fact]
        public void Entrega_sem_endereco_continua_recusada()
        {
            var request = new CreatePedidoRequest
            {
                NomeCliente = "Maria", TelefoneCliente = "(34) 99999-0000", Items = "Pizza", Value = 40m
            };
            Assert.ThrowsAny<Exception>(() => ManualOrderRules.Validate(request, Loja(raio: 5m)));
        }
    }
}
