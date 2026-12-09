using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.Automation.Interfaces;
using APIBack.DTOs.Atendimento;
using APIBack.DTOs.Cardapio;
using APIBack.DTOs.Clientes;
using Microsoft.Extensions.Logging.Abstractions;
using APIBack.Model.Cardapio;
using APIBack.Repository.Interface;
using APIBack.Service;
using APIBack.Service.Interface;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit
{
    public class CardapioPublicPedidoTests
    {
        /// <summary>O servico de localizacao devolve a consulta com status; o teste so diz o que o mapa achou.</summary>
        private static GeocodeConsulta Consulta(GeocodeResultado? r) =>
            new(r == null ? "not_found" : r.Exata ? "found" : "approximate", r);

        private static readonly Guid Estabelecimento = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid ProdutoId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid GrupoBacon = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ItemBacon = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

        private sealed class RelogioFixo : TimeProvider
        {
            private readonly DateTimeOffset _agora;
            public RelogioFixo(DateTimeOffset agora) => _agora = agora;
            public override DateTimeOffset GetUtcNow() => _agora;
        }

        private static HorarioAtendimentoDto Horario18as23() =>
            new() { Dias = Enumerable.Range(0, 7).Select(d => new HorarioDiaDto { Dia = d, Abre = "18:00", Fecha = "23:00" }).ToList() };

        private sealed class Fixture
        {
            public Mock<ICardapioRepository> Cardapio { get; } = new();
            public Mock<ILocalizacaoService> Localizacao { get; } = new();
            public Mock<IWabaPhoneRepository> Waba { get; } = new();
            public Mock<ICardapioPedidoWebService> Confirmacao { get; } = new();
            public Mock<IClienteAcessoService> Acesso { get; } = new();
            public Mock<IClienteEnderecoRepository> Enderecos { get; } = new();
            public Mock<IAtendimentoRepository> Atendimento { get; } = new();
            public Mock<IRestaurantSettingsRepository> Restaurant { get; } = new();
            public Mock<IDeliveryZonaRepository> Zonas { get; } = new();
            public Mock<APIBack.Payments.MercadoPago.ICardPaymentService> Meios { get; } = new();
            public Mock<ICardapioPedidoWebRepository> PedidosWeb { get; } = new();
            /// <summary>Quarta-feira, 15h no Brasil (18h UTC): ajustavel por teste.</summary>
            public DateTimeOffset Agora { get; set; } = new(2026, 10, 7, 18, 0, 0, TimeSpan.Zero);
            /// <summary>Sem horario a loja fica fechada; o padrao dos testes e aberta o dia todo.</summary>
            public HorarioAtendimentoDto? Horario { get; set; } = new() { Dias = Enumerable.Range(0, 7).Select(d => new HorarioDiaDto { Dia = d, Abre = "00:00", Fecha = "23:59" }).ToList() };
            public bool AceitaPedidos { get; set; } = true;
            public CardapioPedidoPublico? Gravado { get; private set; }

            public Fixture()
            {
                Acesso.Setup(a => a.RequireAsync(Estabelecimento, It.IsAny<string?>(), It.IsAny<string?>()))
                    .ReturnsAsync(new ClienteSessao(Guid.NewGuid(), Estabelecimento, "+5534991230001", "Maria", DateTimeOffset.UtcNow.AddDays(30)));
                Cardapio.Setup(c => c.ObterEstabelecimentoPublicoAsync(It.IsAny<Guid?>(), It.IsAny<string?>()))
                    .ReturnsAsync(new CardapioEstabelecimentoPublico
                    {
                        Id = Estabelecimento,
                        NomeFantasia = "Pizza Bom",
                        NomePublico = "Pizza Bom Centro",
                        Publicado = true,
                        AceitaPedidos = true,
                        TaxaEntregaFixa = 5m,
                        ModulosAtivosRaw = new[] { "cardapio", "cardapioweb" }
                    });
                Atendimento.Setup(a => a.GetConfigAsync(Estabelecimento))
                    .ReturnsAsync(() => new AtendimentoConfigDto { EstabelecimentoId = Estabelecimento, HorarioAtendimento = Horario });
                Cardapio.Setup(c => c.ListarProdutosPublicosPorIdsAsync(Estabelecimento, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<bool>()))
                    .ReturnsAsync(new[] { Produto() });
                Cardapio.Setup(c => c.CriarPedidoPublicoAsync(It.IsAny<CardapioPedidoPublico>()))
                    .Callback<CardapioPedidoPublico>(entity => Gravado = entity)
                    .ReturnsAsync(Guid.NewGuid());
                Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()))
                    .ReturnsAsync(Consulta(new GeocodeResultado("-18,9186", "-48.2772", true, "google")));
                Waba.Setup(w => w.ObterDisplayPhoneParaServicoAsync(Estabelecimento, "cardapio_web")).ReturnsAsync("+55 34 3333-0000");
                Confirmacao.Setup(c => c.IniciarConfirmacaoAsync(It.IsAny<CardapioPedidoPublico>(), It.IsAny<string>()))
                    .ReturnsAsync(new CardapioConfirmacaoDto { Modo = "codigo", Codigo = "4821" });
                Restaurant.Setup(r => r.GetAsync(Estabelecimento)).ReturnsAsync(new APIBack.DTOs.Delivery.RestaurantSettingsDto
                {
                    EstabelecimentoId = Estabelecimento, NomeFantasia = "Pizza Bom", AceitaPedidos = true,
                    Latitude = -18.9186, Longitude = -48.2772, TaxaEntregaFixa = 5m, PedidoMinimo = 0m, TempoPreparoMin = 30
                });
                Zonas.Setup(z => z.ListAtivasOrdenadasAsync(Estabelecimento))
                    .ReturnsAsync(Array.Empty<APIBack.DTOs.Delivery.DeliveryZonaDto>());
            }

            public CardapioPublicService Build()
            {
                if (!AceitaPedidos)
                {
                    Cardapio.Setup(c => c.ObterEstabelecimentoPublicoAsync(It.IsAny<Guid?>(), It.IsAny<string?>()))
                        .ReturnsAsync(new CardapioEstabelecimentoPublico
                        {
                            Id = Estabelecimento, NomeFantasia = "Pizza Bom", Publicado = true, AceitaPedidos = false, TaxaEntregaFixa = 5m,
                            ModulosAtivosRaw = new[] { "cardapio", "cardapioweb" }
                        });
                }

                return new(Cardapio.Object, Localizacao.Object, Waba.Object, Confirmacao.Object,
                    new PedidosAbertosService(Atendimento.Object, NullLogger<PedidosAbertosService>.Instance, new RelogioFixo(Agora)),
                    NullLogger<CardapioPublicService>.Instance, Acesso.Object, Enderecos.Object, Restaurant.Object, Zonas.Object,
                    meiosDePagamento: Meios.Object, pedidosWeb: PedidosWeb.Object);
            }
        }

        private static CardapioProduto Produto() => new()
        {
            Id = ProdutoId,
            Nome = "X-Bacon",
            PrecoBase = 30m,
            Grupos = new List<CardapioGrupoAdicional>
            {
                new()
                {
                    Id = GrupoBacon,
                    Nome = "Bacon extra",
                    Tipo = "adicional_global",
                    MinSelecionados = 0,
                    MaxSelecionados = 1,
                    Itens = new List<CardapioGrupoAdicionalItem>
                    {
                        new() { Id = ItemBacon, IdGrupo = GrupoBacon, Nome = "Bacon extra", Preco = 4.5m, Ativo = true }
                    }
                }
            }
        };

        private static CriarCardapioPedidoPublicoRequest Pedido(
            string tipoEntrega = "entrega",
            string telefone = "(34) 99123-0001",
            params Guid[] adicionais) => new()
        {
            EstabelecimentoId = Estabelecimento,
            TipoEntrega = tipoEntrega,
            Itens = new List<CardapioPedidoPublicoItemRequest>
            {
                new() { ProdutoId = ProdutoId, Quantidade = 2, Observacao = "sem cebola", AdicionalItemIds = adicionais.ToList() }
            },
            Cliente = new CriarCardapioPedidoPublicoClienteRequest { Nome = "Maria Souza", Telefone = telefone },
            FormaPagamento = "Pix",
            EnderecoEntrega = tipoEntrega == "entrega"
                ? new CriarCardapioPedidoPublicoEnderecoRequest
                {
                    Logradouro = "Rua das Flores", Numero = "120", Bairro = "Centro", Cidade = "Uberlandia", Uf = "mg", Cep = "38400-000"
                }
                : null
        };

        // =====================================================================
        // Adicionais: o cardapio web manda o id do adicional (o grupo)
        // =====================================================================

        [Fact]
        public async Task Pedido_sem_sessao_nao_grava_nem_geocodifica_endereco()
        {
            var f = new Fixture();
            f.Acesso.Setup(a => a.RequireAsync(Estabelecimento, It.IsAny<string?>(), It.IsAny<string?>()))
                .ThrowsAsync(new DeliveryDomainException(403, "CLIENT_UNAUTHENTICATED", "Confirme seu WhatsApp."));
            Assert.Equal("CLIENT_UNAUTHENTICATED", (await Assert.ThrowsAsync<DeliveryDomainException>(() => f.Build().CriarPedidoAsync(Pedido()))).Code);
            Assert.Null(f.Gravado);
            f.Localizacao.Verify(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
            f.Enderecos.Verify(e => e.SaveAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<ClienteEnderecoRequest>()), Times.Never);
        }

        [Fact]
        public async Task Pedido_autenticado_salva_endereco_com_apelido_e_opcao_principal()
        {
            var f = new Fixture(); var request = Pedido(); request.EnderecoPrincipal = true; request.ApelidoEndereco = "Casa";
            await f.Build().CriarPedidoAsync(request);
            f.Enderecos.Verify(e => e.SaveAsync(Estabelecimento, It.IsAny<Guid>(), null,
                It.Is<ClienteEnderecoRequest>(a => a.Principal && a.Apelido == "Casa" && a.Numero == request.EnderecoEntrega!.Numero)), Times.Once);
        }

        [Fact]
        public async Task The_quote_accepts_the_extras_id_and_prices_it_with_its_item()
        {
            var cotacao = await new Fixture().Build().CalcularCotacaoAsync(Pedido(adicionais: GrupoBacon));

            var item = Assert.Single(cotacao.Itens);
            var adicional = Assert.Single(item.AdicionaisSelecionados);
            Assert.Equal(ItemBacon, adicional.Id);
            Assert.Equal(4.5m, adicional.Preco);
            Assert.Equal(60m, item.TotalProduto);
            Assert.Equal(9m, item.TotalAdicionais);
            Assert.Equal(69m + 5m, cotacao.Total);
        }

        [Fact]
        public async Task The_quote_still_accepts_the_item_id_and_never_counts_the_same_extra_twice()
        {
            var fixture = new Fixture();

            var porItem = await fixture.Build().CalcularCotacaoAsync(Pedido(adicionais: ItemBacon));
            var porAmbos = await fixture.Build().CalcularCotacaoAsync(Pedido(adicionais: new[] { GrupoBacon, ItemBacon }));

            Assert.Equal(9m, porItem.Itens.Single().TotalAdicionais);
            Assert.Equal(9m, porAmbos.Itens.Single().TotalAdicionais);
            Assert.Single(porAmbos.Itens.Single().AdicionaisSelecionados);
        }

        [Fact]
        public async Task Cotacao_com_ponto_usa_zona_e_frete_gratis_do_mesmo_nucleo()
        {
            var fixture = new Fixture();
            fixture.Restaurant.Setup(r => r.GetAsync(Estabelecimento)).ReturnsAsync(new APIBack.DTOs.Delivery.RestaurantSettingsDto
            {
                EstabelecimentoId = Estabelecimento, NomeFantasia = "Pizza Bom", AceitaPedidos = true,
                Latitude = -18.9186, Longitude = -48.2772, TaxaEntregaFixa = 20m, TaxaEntregaPorKm = 3m,
                EntregaGratisAcimaDe = 60m, RaioEntregaKm = 10m, TempoPreparoMin = 30
            });
            fixture.Zonas.Setup(z => z.ListAtivasOrdenadasAsync(Estabelecimento)).ReturnsAsync(new[]
            {
                new APIBack.DTOs.Delivery.DeliveryZonaDto { Nome = "Zona 1", RaioAteKm = 2.5m, Taxa = 8.90m, Ativo = true }
            });
            var request = Pedido();
            request.Latitude = -18.9186;
            request.Longitude = -48.2772;

            var cotacao = await fixture.Build().CalcularCotacaoAsync(request);

            Assert.True(cotacao.TaxaEntregaCalculada);
            Assert.Equal("Zona 1", cotacao.ZonaEntrega);
            Assert.True(cotacao.FreteGratisAplicado);
            Assert.Equal(0m, cotacao.TaxaEntrega);
            Assert.Equal(60m, cotacao.Total);
        }

        [Fact]
        public async Task An_id_that_is_neither_an_item_nor_an_extra_of_the_product_is_rejected()
        {
            var erro = await Assert.ThrowsAsync<RequestValidationException>(() =>
                new Fixture().Build().CalcularCotacaoAsync(Pedido(adicionais: Guid.NewGuid())));

            Assert.Contains(erro.Errors.Keys, chave => chave.EndsWith("adicionalItemIds", StringComparison.Ordinal));
        }

        // =====================================================================
        // Criar o pedido
        // =====================================================================

        [Fact]
        public async Task The_order_keeps_what_the_server_understood_the_phone_in_e164_and_the_found_coordinates()
        {
            var fixture = new Fixture();

            var criado = await fixture.Build().CriarPedidoAsync(Pedido(adicionais: GrupoBacon));

            var gravado = fixture.Gravado!;
            Assert.Equal("+5534991230001", gravado.TelefoneCliente);
            Assert.Equal("entrega", gravado.TipoEntrega);
            Assert.Equal(74m, gravado.Total);

            using var itens = JsonDocument.Parse(gravado.ItensJson);
            var solicitado = itens.RootElement.GetProperty("solicitado")[0];
            Assert.Equal(ProdutoId, solicitado.GetProperty("produtoId").GetGuid());
            Assert.Equal(2, solicitado.GetProperty("quantidade").GetInt32());
            // Id de ITEM: e o que o nucleo do delivery precifica no aceite.
            Assert.Equal(ItemBacon, solicitado.GetProperty("adicionalItemIds")[0].GetGuid());

            var endereco = JsonSerializer.Deserialize<CardapioEnderecoArmazenado>(gravado.EnderecoEntregaJson!, Web)!;
            Assert.Equal(-18.9186, endereco.Latitude);
            Assert.Equal(-48.2772, endereco.Longitude);
            Assert.Equal("MG", endereco.Uf);

            Assert.Equal("codigo", criado.Confirmacao.Modo);
            Assert.Equal(CardapioPedidoStatus.AguardandoCodigo, criado.Status);
            // O nome que o cliente le na mensagem e o publico da loja.
            fixture.Confirmacao.Verify(c => c.IniciarConfirmacaoAsync(gravado, "Pizza Bom Centro"), Times.Once);
        }

        [Fact]
        public async Task A_message_already_sent_means_the_order_is_already_waiting_for_the_restaurant()
        {
            var fixture = new Fixture();
            fixture.Confirmacao.Setup(c => c.IniciarConfirmacaoAsync(It.IsAny<CardapioPedidoPublico>(), It.IsAny<string>()))
                .ReturnsAsync(new CardapioConfirmacaoDto { Modo = "mensagem_enviada" });

            var criado = await fixture.Build().CriarPedidoAsync(Pedido());

            Assert.Equal(CardapioPedidoStatus.AguardandoAceite, criado.Status);
        }

        [Theory]
        [InlineData("")]
        [InlineData("12345")]
        [InlineData("abc")]
        public async Task A_phone_that_cannot_be_a_whatsapp_number_is_rejected_before_anything_is_saved(string telefone)
        {
            var fixture = new Fixture();

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(Pedido(telefone: telefone)));

            Assert.Contains("cliente.telefone", erro.Errors.Keys);
            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task A_delivery_address_not_found_on_the_map_is_a_validation_error_and_nothing_is_saved()
        {
            var fixture = new Fixture();
            fixture.Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>())).ReturnsAsync(Consulta(null));

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(Pedido()));

            Assert.Contains("enderecoEntrega", erro.Errors.Keys);
            Assert.Null(fixture.Gravado);
            fixture.Confirmacao.Verify(c => c.IniciarConfirmacaoAsync(It.IsAny<CardapioPedidoPublico>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task An_approximate_point_is_refused_even_when_the_map_found_something()
        {
            var fixture = new Fixture();
            fixture.Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()))
                .ReturnsAsync(Consulta(new GeocodeResultado("-18,9186", "-48.2772", false, "google")));

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(Pedido()));

            Assert.Contains("enderecoEntrega", erro.Errors.Keys);
            Assert.Contains("exato", string.Join(" ", erro.Errors["enderecoEntrega"]));
            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task The_stored_address_records_that_the_point_is_exact()
        {
            var fixture = new Fixture();

            await fixture.Build().CriarPedidoAsync(Pedido());

            Assert.Contains("\"precisao\":\"exata\"", fixture.Gravado!.EnderecoEntregaJson);
        }

        // =====================================================================
        // Ponto de entrega confirmado pelo cliente no mapa
        // =====================================================================

        private static CriarCardapioPedidoPublicoRequest PedidoComPino(double lat, double lng, string? origem)
        {
            var pedido = Pedido();
            pedido.EnderecoEntrega!.Latitude = lat;
            pedido.EnderecoEntrega.Longitude = lng;
            pedido.EnderecoEntrega.OrigemPonto = origem;
            return pedido;
        }

        [Theory]
        [InlineData("pino")]
        [InlineData("gps")]
        [InlineData("geocodificada")]
        public async Task A_point_confirmed_by_the_customer_is_used_without_searching_the_address_again(string origem)
        {
            var fixture = new Fixture();

            await fixture.Build().CriarPedidoAsync(PedidoComPino(-18.9100, -48.2700, origem));

            fixture.Localizacao.Verify(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
            Assert.Contains($"\"precisao\":\"{origem}\"", fixture.Gravado!.EnderecoEntregaJson);
            Assert.Contains("-18.91", fixture.Gravado.EnderecoEntregaJson);
        }

        [Theory]
        [InlineData(-18.91, -48.27, "inventada")]   // origem desconhecida
        [InlineData(-18.91, -48.27, null)]          // sem origem
        [InlineData(40.7, -74.0, "pino")]           // Nova York
        [InlineData(0.0, 0.0, "pino")]              // meio do oceano
        public async Task An_implausible_point_is_refused_and_nothing_is_saved(double lat, double lng, string? origem)
        {
            var fixture = new Fixture();

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(PedidoComPino(lat, lng, origem)));

            Assert.Contains("enderecoEntrega", erro.Errors.Keys);
            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task A_point_far_from_the_store_is_refused_even_inside_brazil()
        {
            var fixture = new Fixture();
            fixture.Cardapio.Setup(c => c.ObterEstabelecimentoPublicoAsync(It.IsAny<Guid?>(), It.IsAny<string?>()))
                .ReturnsAsync(new CardapioEstabelecimentoPublico
                {
                    Id = Estabelecimento, NomeFantasia = "Pizza Bom", Publicado = true, AceitaPedidos = true, TaxaEntregaFixa = 5m,
                    ModulosAtivosRaw = new[] { "cardapio", "cardapioweb" }, Latitude = -18.9186, Longitude = -48.2772, RaioEntregaKm = 8m
                });

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(PedidoComPino(-23.55, -46.63, "pino"))); // Sao Paulo

            Assert.Contains("longe demais", string.Join(" ", erro.Errors["enderecoEntrega"]));
            await fixture.Build().CriarPedidoAsync(PedidoComPino(-18.95, -48.30, "pino")); // ~5 km: aceito
            Assert.NotNull(fixture.Gravado);
        }

        [Fact]
        public async Task The_map_search_returns_the_exact_point_and_stops_at_the_first_exact_result()
        {
            var fixture = new Fixture();
            fixture.Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()))
                .ReturnsAsync(Consulta(new GeocodeResultado("-18.918600", "-48.277200", true, "google")));

            var r = await fixture.Build().LocalizarEnderecoAsync(new LocalizarCardapioEnderecoRequest
            {
                EstabelecimentoId = Estabelecimento, Logradouro = "Rua das Flores", Numero = "120", Bairro = "Centro", Cidade = "Uberlandia", Uf = "MG", Cep = "38400000"
            });

            Assert.True(r.Encontrado);
            Assert.True(r.Exata);
            Assert.Equal(-18.9186, r.Latitude);
            fixture.Localizacao.Verify(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
        }

        [Fact]
        public async Task When_no_search_reaches_the_number_the_best_point_is_the_starting_pin_and_it_is_not_exact()
        {
            var fixture = new Fixture();
            fixture.Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()))
                .ReturnsAsync(Consulta(new GeocodeResultado("-18.920000", "-48.280000", false, "google")));

            var r = await fixture.Build().LocalizarEnderecoAsync(new LocalizarCardapioEnderecoRequest
            {
                EstabelecimentoId = Estabelecimento, Logradouro = "Alameda Dos Mandarins", Numero = "500", Bairro = "Grand Ville", Cidade = "Uberlandia", Uf = "MG"
            });

            Assert.True(r.Encontrado);
            Assert.False(r.Exata);
            Assert.Equal(-18.92, r.Latitude);
        }

        [Fact]
        public async Task An_address_the_map_does_not_know_still_answers_with_the_store_as_the_map_center()
        {
            var fixture = new Fixture();
            fixture.Cardapio.Setup(c => c.ObterEstabelecimentoPublicoAsync(It.IsAny<Guid?>(), It.IsAny<string?>()))
                .ReturnsAsync(new CardapioEstabelecimentoPublico
                {
                    Id = Estabelecimento, NomeFantasia = "Pizza Bom", Publicado = true, AceitaPedidos = true,
                    ModulosAtivosRaw = new[] { "cardapio", "cardapioweb" }, Latitude = -18.9186, Longitude = -48.2772
                });
            fixture.Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>())).ThrowsAsync(new InvalidOperationException("mapa fora"));

            var r = await fixture.Build().LocalizarEnderecoAsync(new LocalizarCardapioEnderecoRequest
            {
                EstabelecimentoId = Estabelecimento, Logradouro = "Rua X", Numero = "1", Cidade = "Uberlandia", Uf = "MG"
            });

            Assert.False(r.Encontrado);
            Assert.False(r.Exata);
            Assert.Equal(-18.9186, r.CentroLatitude);
            Assert.Equal(-48.2772, r.CentroLongitude);
        }

        [Fact]
        public async Task Use_my_location_returns_the_address_of_the_point_and_refuses_points_outside_brazil()
        {
            var fixture = new Fixture();
            fixture.Localizacao.Setup(l => l.ConsultarReversoAsync(-18.9186, -48.2772))
                .ReturnsAsync(new ReversoConsulta("found", new EnderecoReverso("Rua das Flores", "120", "Centro", "Uberlandia", "MG", "38400-000")));
            var service = fixture.Build();

            var r = await service.ObterEnderecoDoPontoAsync(new CardapioEnderecoDoPontoRequest { EstabelecimentoId = Estabelecimento, Latitude = -18.9186, Longitude = -48.2772 });

            Assert.Equal("Rua das Flores", r.Logradouro);
            Assert.Equal("MG", r.Uf);
            await Assert.ThrowsAsync<RequestValidationException>(() =>
                service.ObterEnderecoDoPontoAsync(new CardapioEnderecoDoPontoRequest { EstabelecimentoId = Estabelecimento, Latitude = 40.7, Longitude = -74.0 }));
        }

        [Fact]
        public async Task A_map_service_failure_never_creates_an_order_without_a_position()
        {
            var fixture = new Fixture();
            fixture.Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>())).ThrowsAsync(new InvalidOperationException("mapa fora"));

            await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(Pedido()));

            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task Unreadable_coordinates_are_treated_as_address_not_found()
        {
            var fixture = new Fixture();
            fixture.Localizacao.Setup(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()))
                .ReturnsAsync(Consulta(new GeocodeResultado("abc", "-48.2", true, "google")));

            await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(Pedido()));

            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task A_pickup_order_needs_no_address_and_never_calls_the_map()
        {
            var fixture = new Fixture();

            await fixture.Build().CriarPedidoAsync(Pedido(tipoEntrega: "retirada"));

            Assert.Equal("retirada", fixture.Gravado!.TipoEntrega);
            Assert.Null(fixture.Gravado.EnderecoEntregaJson);
            fixture.Localizacao.Verify(l => l.ConsultarEnderecoAsync(It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
        }

        [Theory]
        [InlineData("MGX", "38400-000", "enderecoEntrega.uf")]
        [InlineData("M1", "38400-000", "enderecoEntrega.uf")]
        [InlineData("MG", "384", "enderecoEntrega.cep")]
        public async Task The_address_fields_the_core_would_refuse_are_refused_here_first(string uf, string cep, string campo)
        {
            var fixture = new Fixture();
            var pedido = Pedido();
            pedido.EnderecoEntrega!.Uf = uf;
            pedido.EnderecoEntrega.Cep = cep;

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(pedido));

            Assert.Contains(campo, erro.Errors.Keys);
            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task Notes_longer_than_the_core_accepts_are_refused_here_not_at_acceptance()
        {
            var pedido = Pedido();
            pedido.Observacoes = new string('x', 501);

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => new Fixture().Build().CriarPedidoAsync(pedido));

            Assert.Contains("observacoes", erro.Errors.Keys);
        }

        [Theory]
        [InlineData("nome", 151, "cliente.nome")]
        [InlineData("pagamento", 51, "formaPagamento")]
        [InlineData("rua", 201, "enderecoEntrega.logradouro")]
        [InlineData("numero", 21, "enderecoEntrega.numero")]
        [InlineData("complemento", 101, "enderecoEntrega.complemento")]
        [InlineData("bairro", 101, "enderecoEntrega.bairro")]
        [InlineData("cidade", 101, "enderecoEntrega.cidade")]
        public async Task Fields_longer_than_the_delivery_order_accepts_are_refused_here_not_at_acceptance(string campo, int tamanho, string chave)
        {
            var fixture = new Fixture();
            var pedido = Pedido();
            var longo = new string('x', tamanho);
            switch (campo)
            {
                case "nome": pedido.Cliente.Nome = longo; break;
                case "pagamento": pedido.FormaPagamento = longo; break;
                case "rua": pedido.EnderecoEntrega!.Logradouro = longo; break;
                case "numero": pedido.EnderecoEntrega!.Numero = longo; break;
                case "complemento": pedido.EnderecoEntrega!.Complemento = longo; break;
                case "bairro": pedido.EnderecoEntrega!.Bairro = longo; break;
                case "cidade": pedido.EnderecoEntrega!.Cidade = longo; break;
            }

            var erro = await Assert.ThrowsAsync<RequestValidationException>(() => fixture.Build().CriarPedidoAsync(pedido));

            Assert.Contains(chave, erro.Errors.Keys);
            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task A_store_without_a_whatsapp_number_cannot_take_orders()
        {
            var fixture = new Fixture();
            fixture.Waba.Setup(w => w.ObterDisplayPhoneParaServicoAsync(Estabelecimento, "cardapio_web")).ReturnsAsync((string?)null);

            var erro = await Assert.ThrowsAsync<DeliveryDomainException>(() => fixture.Build().CriarPedidoAsync(Pedido()));

            Assert.Equal(ErrosOperacionais.CardapioSemWhatsapp, erro.Code);
            Assert.Contains("WhatsApp", erro.Message);
            Assert.Null(fixture.Gravado);
        }

        // =====================================================================
        // Loja fechada nao recebe pedido
        // =====================================================================

        [Fact]
        public async Task Fora_do_horario_o_pedido_e_recusado_com_o_horario_de_abertura_e_nada_e_gravado()
        {
            var fixture = new Fixture { Horario = Horario18as23() };

            var erro = await Assert.ThrowsAsync<DeliveryDomainException>(() => fixture.Build().CriarPedidoAsync(Pedido()));

            Assert.Equal(409, erro.StatusCode);
            Assert.Equal("loja_fechada", erro.Code);
            Assert.Contains("hoje às 18:00", erro.Message);
            Assert.Null(fixture.Gravado);
        }

        [Fact]
        public async Task Dentro_do_horario_o_pedido_passa_e_a_cotacao_diz_que_aceita()
        {
            var fixture = new Fixture { Horario = Horario18as23(), Agora = new DateTimeOffset(2026, 10, 7, 22, 0, 0, TimeSpan.Zero) };

            var cotacao = await fixture.Build().CalcularCotacaoAsync(Pedido());
            await fixture.Build().CriarPedidoAsync(Pedido());

            Assert.True(cotacao.AceitaPedidos);
            Assert.Null(cotacao.MotivoFechado);
            Assert.NotNull(fixture.Gravado);
        }

        [Fact]
        public async Task Pedidos_pausados_pelo_interruptor_fecham_mesmo_dentro_do_horario()
        {
            var fixture = new Fixture { AceitaPedidos = false };

            var cotacao = await fixture.Build().CalcularCotacaoAsync(Pedido());
            var erro = await Assert.ThrowsAsync<DeliveryDomainException>(() => fixture.Build().CriarPedidoAsync(Pedido()));

            Assert.False(cotacao.AceitaPedidos);
            Assert.Equal("pausado", cotacao.MotivoFechado);
            Assert.Equal("loja_fechada", erro.Code);
        }

        [Fact]
        public async Task O_catalogo_informa_se_a_loja_esta_fechada_e_quando_abre()
        {
            var fixture = new Fixture { Horario = Horario18as23() };
            fixture.Cardapio.Setup(c => c.ListarCategoriasAsync(Estabelecimento, It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>()))
                .ReturnsAsync((new List<CardapioCategoria>(), 0));
            fixture.Cardapio.Setup(c => c.ListarProdutosPublicosAsync(Estabelecimento, It.IsAny<string?>()))
                .ReturnsAsync(new List<CardapioProduto>());

            var catalogo = await fixture.Build().ObterCatalogoAsync(Estabelecimento, null, null);

            Assert.False(catalogo.Estabelecimento.AceitaPedidos);
            Assert.Equal("fora_horario", catalogo.Estabelecimento.MotivoFechado);
            Assert.Equal("hoje às 18:00", catalogo.Estabelecimento.AbreEm);
        }

        // =====================================================================
        // Pagamento online: valor do servidor, idempotencia e meio ligado na loja
        // =====================================================================

        private static void LigarOnline(Fixture f, bool pix = true, bool cartao = true, bool presencial = true) =>
            f.Meios.Setup(m => m.ConfiguracaoAsync(Estabelecimento, It.IsAny<System.Threading.CancellationToken>()))
                .ReturnsAsync(new APIBack.Payments.MercadoPago.BrickConfiguracao
                {
                    ContaConectada = true, PixAtivo = pix, CartaoAtivo = cartao, PresencialAtivo = presencial, PublicKey = "TEST-pk", ParcelasMax = 3
                });

        [Fact]
        public async Task O_valor_cobrado_e_recalculado_no_servidor_e_o_navegador_nao_escolhe_preco()
        {
            var f = new Fixture();
            LigarOnline(f);
            var request = Pedido(adicionais: GrupoBacon);
            request.FormaPagamento = "pix_online";
            request.TotalEsperado = 74m;

            var criado = await f.Build().CriarPedidoAsync(request);

            // 2 x (30 + 4,50) + 5 de entrega: o que o banco tem, nao o que a tela somou.
            Assert.Equal(74m, f.Gravado!.Total);
            Assert.Equal(74m, criado.Resumo.Total);
            Assert.True(f.Gravado.PagamentoOnline);
            Assert.Equal("pix", f.Gravado.MetodoOnline);
            Assert.True(criado.PagamentoOnline);
        }

        [Fact]
        public async Task Total_diferente_do_que_o_cliente_viu_barra_o_pedido_antes_de_cobrar()
        {
            var f = new Fixture();
            LigarOnline(f);
            var request = Pedido(adicionais: GrupoBacon);
            request.FormaPagamento = "cartao_online";
            // A tela mostrou o preco antigo do X-Bacon.
            request.TotalEsperado = 59.9m;

            var erro = await Assert.ThrowsAsync<DeliveryDomainException>(() => f.Build().CriarPedidoAsync(request));

            Assert.Equal(409, erro.StatusCode);
            Assert.Equal("CARDAPIO_TOTAL_ALTERADO", erro.Code);
            Assert.Null(f.Gravado);
            f.Confirmacao.Verify(c => c.IniciarConfirmacaoAsync(It.IsAny<CardapioPedidoPublico>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task A_mesma_chave_do_checkout_devolve_o_mesmo_pedido_sem_criar_outro()
        {
            var f = new Fixture();
            LigarOnline(f);
            var existente = new CardapioPedidoPublico
            {
                Id = Guid.NewGuid(), IdEstabelecimento = Estabelecimento, Codigo = "CDP-AAA", Status = CardapioPedidoStatus.AguardandoPagamento,
                Total = 74m, PagamentoOnline = true, MetodoOnline = "pix", ChaveIdempotencia = "chk-1", TipoEntrega = "entrega"
            };
            f.PedidosWeb.Setup(r => r.ObterPorChaveAsync(Estabelecimento, "chk-1")).ReturnsAsync(existente);
            f.Confirmacao.Setup(c => c.ObterStatusAsync(existente.Id))
                .ReturnsAsync(new CardapioPedidoPublicoStatusDto { Id = existente.Id, Status = CardapioPedidoStatus.AguardandoPagamento });
            var request = Pedido();
            request.FormaPagamento = "pix_online";
            request.ChaveIdempotencia = "chk-1";

            var criado = await f.Build().CriarPedidoAsync(request);

            Assert.True(criado.Reaproveitado);
            Assert.Equal(existente.Id, criado.Id);
            Assert.Equal(74m, criado.Resumo.Total);
            Assert.Null(f.Gravado);
            f.Confirmacao.Verify(c => c.IniciarConfirmacaoAsync(It.IsAny<CardapioPedidoPublico>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task Retentativa_de_pedido_que_ficou_pendente_inicia_a_confirmacao_em_vez_de_dizer_que_foi_enviado()
        {
            var f = new Fixture();
            var existente = new CardapioPedidoPublico
            {
                Id = Guid.NewGuid(), IdEstabelecimento = Estabelecimento, Codigo = "CDP-BBB", Status = CardapioPedidoStatus.Pendente,
                Total = 69m, ChaveIdempotencia = "chk-2", TipoEntrega = "entrega"
            };
            f.PedidosWeb.Setup(r => r.ObterPorChaveAsync(Estabelecimento, "chk-2")).ReturnsAsync(existente);
            f.Confirmacao.Setup(c => c.IniciarConfirmacaoAsync(existente, It.IsAny<string>()))
                .ReturnsAsync(new CardapioConfirmacaoDto { Modo = "codigo", Codigo = "4821" });
            f.Confirmacao.Setup(c => c.ObterStatusAsync(existente.Id)).ReturnsAsync(new CardapioPedidoPublicoStatusDto
            {
                Id = existente.Id, Status = CardapioPedidoStatus.AguardandoCodigo,
                Confirmacao = new CardapioConfirmacaoDto { Modo = "codigo", Codigo = "4821" }
            });
            var request = Pedido();
            request.ChaveIdempotencia = "chk-2";

            var criado = await f.Build().CriarPedidoAsync(request);

            Assert.True(criado.Reaproveitado);
            Assert.Equal(CardapioPedidoStatus.AguardandoCodigo, criado.Status);
            Assert.Equal("4821", criado.Confirmacao.Codigo);
            Assert.Null(f.Gravado);
            f.Confirmacao.Verify(c => c.IniciarConfirmacaoAsync(existente, It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task Observacao_de_item_maior_que_a_do_pedido_real_e_recusada_antes_de_chegar_ao_restaurante()
        {
            var f = new Fixture();
            var request = Pedido();
            request.Itens![0].Observacao = new string('a', PedidoPricing.MaxObservacaoItem + 1);

            await Assert.ThrowsAsync<RequestValidationException>(() => f.Build().CriarPedidoAsync(request));

            Assert.Null(f.Gravado);
        }

        [Fact]
        public async Task Pagamento_online_desligado_na_loja_e_recusado_e_o_presencial_continua()
        {
            var f = new Fixture();
            LigarOnline(f, pix: false, cartao: false);
            var online = Pedido();
            online.FormaPagamento = "pix_online";

            var erro = await Assert.ThrowsAsync<DeliveryDomainException>(() => f.Build().CriarPedidoAsync(online));
            await f.Build().CriarPedidoAsync(Pedido());

            Assert.Equal("PAGAMENTO_ONLINE_INDISPONIVEL", erro.Code);
            Assert.False(f.Gravado!.PagamentoOnline);
            Assert.Null(f.Gravado.MetodoOnline);
            Assert.Equal("Pix", f.Gravado.FormaPagamento);
        }

        [Fact]
        public async Task Pedido_online_confirmado_pela_janela_espera_o_pagamento_e_nao_vai_ao_restaurante()
        {
            var f = new Fixture();
            LigarOnline(f);
            f.Confirmacao.Setup(c => c.IniciarConfirmacaoAsync(It.IsAny<CardapioPedidoPublico>(), It.IsAny<string>()))
                .ReturnsAsync(new CardapioConfirmacaoDto { Modo = "mensagem_enviada" });
            var request = Pedido();
            request.FormaPagamento = "cartao_online";

            var online = await f.Build().CriarPedidoAsync(request);
            var presencial = await f.Build().CriarPedidoAsync(Pedido());

            Assert.Equal(CardapioPedidoStatus.AguardandoPagamento, online.Status);
            Assert.Equal(CardapioPedidoStatus.AguardandoAceite, presencial.Status);
        }
    
        [Fact]
        public async Task Identificar_sem_sessao_nao_devolve_nome_nem_endereco()
        {
            var f = new Fixture();
            var semSessao = await f.Build().IdentificarClienteAsync(Estabelecimento, null, null);
            Assert.False(semSessao.Identificado); Assert.Null(semSessao.Nome); Assert.Null(semSessao.Logradouro);

            f.Acesso.Setup(a => a.ProfileAsync(Estabelecimento, "invalida")).ThrowsAsync(new DeliveryDomainException(403, "CLIENT_UNAUTHENTICATED", "x"));
            var invalida = await f.Build().IdentificarClienteAsync(Estabelecimento, null, "invalida");
            Assert.False(invalida.Identificado); Assert.Null(invalida.Nome);
            f.Confirmacao.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Identificar_com_sessao_devolve_nome_e_endereco_principal()
        {
            var f = new Fixture();
            f.Acesso.Setup(a => a.ProfileAsync(Estabelecimento, "token")).ReturnsAsync(new ClienteSessaoDto
            {
                Autenticado = true, Nome = "Ana",
                Enderecos = new[] { new ClienteEnderecoDto { Logradouro = "Rua B" }, new ClienteEnderecoDto { Logradouro = "Rua A", Principal = true, Bairro = "Centro" } }
            });
            var r = await f.Build().IdentificarClienteAsync(Estabelecimento, null, "token");
            Assert.True(r.Identificado); Assert.Equal("Ana", r.Nome); Assert.Equal("Rua A", r.Logradouro); Assert.Equal("Centro", r.Bairro);
        }
    }
}
