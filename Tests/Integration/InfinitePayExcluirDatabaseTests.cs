using APIBack.Payments.Conexao;
using APIBack.Payments.MercadoPago;
using Dapper;
using Moq;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Excluir a InfinitePay tira a conta da loja sem apagar o que as cobrancas antigas precisam.</summary>
public sealed class InfinitePayExcluirDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task Excluir_some_da_tela_guarda_a_versao_e_salvar_de_novo_traz_de_volta()
    {
        APIBack.Infrastructure.DapperConfiguration.Configure();
        var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
        if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
        var baseCx = options.ConnectionString;
        var esquema = "infinitepay_excluir_" + Guid.NewGuid().ToString("N");
        await using (var cx = new NpgsqlConnection(baseCx)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {esquema}"); }
        options.SearchPath = esquema;
        try
        {
            await using var db = NpgsqlDataSource.Create(options.ConnectionString);
            var loja = Guid.NewGuid();
            await using var c = await db.OpenConnectionAsync();
            await c.ExecuteAsync(@"
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, nome_fantasia text);
CREATE TABLE clientes (id uuid PRIMARY KEY);
CREATE TABLE usuario (id int PRIMARY KEY, nome text);
CREATE TABLE conversas (id uuid PRIMARY KEY);
CREATE TABLE cardapio_pedido_publico (id uuid PRIMARY KEY, id_estabelecimento uuid, id_pedido int);
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
INSERT INTO estabelecimentos VALUES (@loja, 'Loja'); INSERT INTO usuario VALUES (7, 'Ana');", new { loja });
            var migracoes = Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery");
            foreach (var arquivo in new[] { "20261031_01_mercadopago_nucleo.sql", "20261102_60_mercadopago_orders.sql", "20261104_10_pagamentos_multigateway.sql" })
                await c.ExecuteAsync(File.ReadAllText(Path.Combine(migracoes, arquivo)));

            var service = new InfinitePayConexaoLojaService(db, Mock.Of<IPagamentoSegredoProtector>());
            var provedores = new PagamentoProvedorLojaService(db);
            await Assert.ThrowsAsync<PagamentoException>(() => service.ExcluirAsync(loja, 7));

            await service.ConfigurarAsync(loja, 7, new() { InfiniteTag = "minhaloja", Habilitada = true });
            await provedores.SalvarAsync(loja, 7, new() { CheckoutOnline = "infinitepay" });

            var excluida = await service.ExcluirAsync(loja, 7);
            Assert.Null(excluida.InfiniteTag);
            Assert.False(excluida.Habilitada);
            var depois = await provedores.ObterAsync(loja);
            Assert.Equal("mercadopago", depois.CheckoutOnline);
            Assert.DoesNotContain(depois.Provedores, p => p.Provedor == "infinitepay" && p.Habilitado);
            Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM infinitepay_conta_versao WHERE NOT ativa"));
            await Assert.ThrowsAsync<PagamentoException>(() => service.ExcluirAsync(loja, 7));

            var volta = await service.ConfigurarAsync(loja, 7, new() { InfiniteTag = "outraloja", Habilitada = true });
            Assert.Equal("outraloja", volta.InfiniteTag);
            Assert.Equal(2, volta.Versao);
        }
        finally
        {
            await using var cx = new NpgsqlConnection(baseCx);
            await cx.OpenAsync();
            await cx.ExecuteAsync($"DROP SCHEMA {esquema} CASCADE");
        }
    }
}
