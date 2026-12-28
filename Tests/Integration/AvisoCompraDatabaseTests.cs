using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Payments.Apps;
using APIBack.Automation.Interfaces;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Aviso da compra no banco: uma tentativa por referencia, recibos fora de ordem e conta do mes por loja.</summary>
public sealed class AvisoCompraDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task Tentativas_recibos_e_conta_do_mes()
    {
        APIBack.Infrastructure.DapperConfiguration.Configure();
        var o = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
        if (o.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
        var schema = "aviso_" + Guid.NewGuid().ToString("N");
        await using var raiz = new NpgsqlConnection(o.ConnectionString);
        await raiz.OpenAsync();
        await raiz.ExecuteAsync($"CREATE SCHEMA {schema}");
        o.SearchPath = schema;
        await using var db = NpgsqlDataSource.Create(o.ConnectionString);
        try
        {
            Guid a = Guid.NewGuid(), b = Guid.NewGuid();
            await using var cx = await db.OpenConnectionAsync();
            await cx.ExecuteAsync(@"CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, nome_fantasia text);
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
INSERT INTO estabelecimentos VALUES (@A, 'Doces da Ana'), (@B, 'Outra');", new { A = a, B = b });
            string Sql(params string[] p) => File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory, "Migrations", "Delivery" }.Concat(p).ToArray()));
            // Duas vezes: a mudanca so acrescenta e pode repetir.
            foreach (var _ in new[] { 1, 2 }) await cx.ExecuteAsync(Sql("20270109_01_aviso_compra.sql"));
            await cx.ExecuteAsync(Sql("20270109_02_aviso_compra_verify.sql"));

            var s = new AvisoCompraPostgresStore(db);
            var c = await s.ConfigAsync(a);
            Assert.Equal((false, null, false, "Doces da Ana"), (c.Ligado, c.IdCanal, c.Parada, c.LojaNome));
            await s.SalvarLigadoAsync(true, 1);
            await s.SalvarParadaAsync(b, true, 1);
            await s.SalvarParadaAsync(b, true, 1);
            Assert.True((await s.ConfigAsync(b)).Parada);
            Assert.False((await s.ConfigAsync(a)).Parada);
            Assert.True((await s.ConfigAsync(a)).Ligado);

            // Dez chamadas juntas com a mesma referencia: so uma pode enviar.
            Guid compra = Guid.NewGuid(), r1 = Guid.NewGuid();
            var juntas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => s.IniciarAsync(a, r1, compra, false)));
            Assert.Single(juntas, j => j.Novo);
            Assert.True((await s.IniciarAsync(b, r1, compra, false)).Novo); // a mesma referencia em outra loja e outro envio

            // O recibo chega antes de a resposta do envio ser gravada: acha pela marca e nao volta atras.
            var id = juntas[0].Envio.Id;
            Assert.True(await s.AplicarReciboAsync("wamid.A", id, "delivered", "outro"));
            await s.ConcluirAsync(id, "enviado", null, "wamid.A");
            async Task<(string, string?)> Estado(Guid loja, Guid r) { var x = (await s.IniciarAsync(loja, r, compra, false)).Envio; return (x.Estado, x.Motivo); }
            Assert.Equal(("entregue", (string?)null), await Estado(a, r1));
            var em = (await s.MudancasAsync(a, DateTime.UnixEpoch)).Single().Em;
            foreach (var tarde in new[] { "sent", "failed", "read", "delivered" }) Assert.True(await s.AplicarReciboAsync("wamid.A", null, tarde, "outro"));
            Assert.Equal(("entregue", (string?)null), await Estado(a, r1));
            Assert.False(await s.AplicarReciboAsync("wamid.de.outra.coisa", null, "read", null));
            Assert.Empty(await s.MudancasAsync(a, DateTime.SpecifyKind(em, DateTimeKind.Utc).AddSeconds(30)));

            // Aceito e depois recusado: sem WhatsApp, pelo webhook de verdade.
            var r2 = Guid.NewGuid();
            var e2 = (await s.IniciarAsync(a, r2, Guid.NewGuid(), false)).Envio;
            await s.ConcluirAsync(e2.Id, "enviado", null, "wamid.B");
            var mensagens = new Mock<IMessageService>();
            var p = new WaEventoProcessor(Mock.Of<ICanalRepository>(), mensagens.Object, Mock.Of<IPipelineDeMensagem>(), NullLogger<WaEventoProcessor>.Instance,
                avisosDeCompra: new AvisoCompraRecibos(s, NullLogger<AvisoCompraRecibos>.Instance));
            WaEvento Recibo(string wamid) => new() { Tipo = TipoEvento.Status, PayloadJson = JsonSerializer.Serialize(new { status = new { id = wamid, status = "failed", errors = new[] { new { code = 131026, title = "Undeliverable" } } } }) };
            Assert.Equal("processado", (await p.ProcessarAsync(Recibo("wamid.B"))).Resultado);
            Assert.Equal("tentar_de_novo", (await p.ProcessarAsync(Recibo("wamid.nada"))).Resultado);
            Assert.Equal(("falhou", "sem_whatsapp"), await Estado(a, r2));

            // Sem resposta e, depois, o recibo com a marca: a duvida se resolve sozinha.
            var r3 = Guid.NewGuid();
            var e3 = (await s.IniciarAsync(a, r3, Guid.NewGuid(), false)).Envio;
            await s.ConcluirAsync(e3.Id, "incerto", null, null);
            await s.AplicarReciboAsync("wamid.C", e3.Id, "sent", null);
            Assert.Equal("enviado", (await Estado(a, r3)).Item1);

            // Uma loja so ve os proprios envios; teste nao entra na conta nem na lista.
            var t = (await s.IniciarAsync(a, Guid.NewGuid(), Guid.NewGuid(), true)).Envio;
            await s.ConcluirAsync(t.Id, "enviado", null, "wamid.T");
            Assert.Equal(1, await s.TestesNaHoraAsync());
            Assert.Equal(3, (await s.MudancasAsync(a, DateTime.UnixEpoch)).Count);
            Assert.Empty(await s.MudancasAsync(b, DateTime.UnixEpoch)); // o dela ainda esta "enviando"

            // Tres tentativas da mesma compra contam uma falha so.
            var c4 = Guid.NewGuid();
            foreach (var _ in new[] { 1, 2, 3 }) await s.ConcluirAsync((await s.IniciarAsync(b, Guid.NewGuid(), c4, false)).Envio.Id, "falhou", "outro", null);
            var mes = await s.MesAsync(new[] { a, b });
            Assert.Equal((2, 1), (mes.Single(l => l.Id == a).Enviadas, mes.Single(l => l.Id == a).Falhas));
            Assert.Equal((0, 1, true), (mes.Single(l => l.Id == b).Enviadas, mes.Single(l => l.Id == b).Falhas, mes.Single(l => l.Id == b).Parada));

            await cx.ExecuteAsync(Sql("rollback", "20270109_01_aviso_compra.down.sql"));
        }
        finally { await raiz.ExecuteAsync($"DROP SCHEMA {schema} CASCADE"); }
    }
}
