using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.Cakto;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace APIBack.Tests.Unit
{
    public class CaktoGatewayTests
    {
        private sealed class Falsa : HttpMessageHandler, IHttpClientFactory
        {
            public readonly List<(string Caminho, string Corpo, string? Idempotencia)> Chamadas = new();
            public string Preco = "24.9";
            public HttpStatusCode Cobranca = HttpStatusCode.Created;

            public HttpClient CreateClient(string name) => new(this, false) { BaseAddress = new Uri("https://cakto.test/") };

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                var caminho = r.RequestUri!.AbsolutePath;
                Chamadas.Add((caminho, r.Content == null ? "" : await r.Content.ReadAsStringAsync(ct),
                    r.Headers.TryGetValues("X-Idempotency-Key", out var k) ? string.Join("", k) : null));
                if (caminho.EndsWith("/token/")) return Resposta(HttpStatusCode.OK, "{\"access_token\":\"t\",\"expires_in\":36000}");
                if (caminho.Contains("/offers/")) return Resposta(HttpStatusCode.OK, $"{{\"price\":{Preco}}}");
                return Resposta(Cobranca, "{\"id\":\"10bb51bb-03be-473c-b4c5-3490765c4096\",\"status\":\"waiting_payment\",\"amount\":\"24.90\",\"pix\":{\"qrCode\":\"000201\"}}");
            }

            private static HttpResponseMessage Resposta(HttpStatusCode s, string json) => new(s) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        private static CaktoGateway Gateway(Falsa f) => new(f, Microsoft.Extensions.Options.Options.Create(new CaktoOptions { ClientId = "id", ClientSecret = "segredo" }),
            new CaktoCache(), NullLogger<CaktoGateway>.Instance);

        private static CaktoCobrarRequest Pedido(string forma = "pix") => new()
        {
            Referencia = Guid.NewGuid(), Forma = forma, Valor = 24.90m, OfertaId = "of1",
            Cliente = new CaktoCliente { Nome = "Maria Souza", Email = "m@x.com", Telefone = "5511999999999", Documento = "12345678909", Fingerprint = "fp" },
            Cartao = forma == "cartao" ? new CaktoCartao { Token = "tok", Antifraude = "ref" } : null
        };

        [Fact]
        public async Task Pix_manda_o_que_a_cakto_exige_e_devolve_o_codigo()
        {
            var f = new Falsa();
            var p = Pedido();
            var c = await Gateway(f).CobrarAsync(p);

            Assert.Equal("pendente", c.Status);
            Assert.Equal(24.90m, c.Valor);
            Assert.Equal("000201", c.PixCodigo);
            var (_, corpo, chave) = f.Chamadas[^1];
            Assert.Equal(p.Referencia.ToString(), chave);
            var d = JsonDocument.Parse(corpo).RootElement;
            Assert.Equal("pix", d.GetProperty("paymentMethod").GetString());
            Assert.Equal("of1", d.GetProperty("items")[0].GetProperty("offerId").GetString());
            Assert.Equal("cpf", d.GetProperty("customer").GetProperty("docType").GetString());
            Assert.Equal(p.Referencia.ToString(), d.GetProperty("metadata").GetProperty("sck").GetString());
            Assert.False(d.TryGetProperty("card", out _));
        }

        [Fact]
        public async Task Cartao_usa_o_nome_em_snake_case_do_antifraude()
        {
            var f = new Falsa();
            await Gateway(f).CobrarAsync(Pedido("cartao"));
            var d = JsonDocument.Parse(f.Chamadas[^1].Corpo).RootElement;
            Assert.Equal("credit_card", d.GetProperty("paymentMethod").GetString());
            Assert.Equal("tok", d.GetProperty("card").GetProperty("token").GetString());
            Assert.Equal("ref", d.GetProperty("antifraud_profiling_attempt_reference").GetString());
        }

        [Fact]
        public async Task Preco_diferente_na_cakto_nao_cobra()
        {
            var f = new Falsa { Preco = "19.9" };
            var e = await Assert.ThrowsAsync<CaktoException>(() => Gateway(f).CobrarAsync(Pedido()));
            Assert.Equal("CAKTO_PRECO", e.Codigo);
            Assert.DoesNotContain(f.Chamadas, x => x.Caminho.EndsWith("/payments/"));
        }

        [Theory]
        [InlineData(HttpStatusCode.BadRequest, 400)]
        [InlineData(HttpStatusCode.InternalServerError, 502)]
        [InlineData(HttpStatusCode.Conflict, 502)]
        public async Task Recusa_e_queda_sao_diferentes(HttpStatusCode daCakto, int esperado)
        {
            var e = await Assert.ThrowsAsync<CaktoException>(() => Gateway(new Falsa { Cobranca = daCakto }).CobrarAsync(Pedido()));
            Assert.Equal(esperado, e.Http);
        }

        [Theory]
        [InlineData("paid", "pago")]
        [InlineData("refund_requested", "pago")]
        [InlineData("refunded", "devolvido")]
        [InlineData("chargedback", "devolvido")]
        [InlineData("declined", "recusado")]
        [InlineData("canceled", "cancelado")]
        [InlineData("waiting_payment", "pendente")]
        public void Status_da_cakto(string daCakto, string nosso) => Assert.Equal(nosso, CaktoGateway.Status(daCakto));

        [Fact]
        public void Sem_configuracao_a_porta_fica_fechada()
        {
            var chave = new string('a', 32);
            Assert.False(new CaktoOptions { Chave = chave }.ChaveConfere(chave));
            var o = new CaktoOptions { Chave = chave, ClientId = "i", ClientSecret = "s" };
            Assert.True(o.ChaveConfere(chave));
            Assert.False(o.ChaveConfere(chave + "b"));
        }
    }
}
