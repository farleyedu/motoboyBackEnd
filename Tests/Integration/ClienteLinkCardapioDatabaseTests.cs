using APIBack.Infrastructure;
using APIBack.Repository;
using APIBack.Service;
using Dapper;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Link do cardápio com código (P36) contra PostgreSQL real: validade, loja, 30 dias, limite por telefone e pedido pendente.</summary>
public sealed class ClienteLinkCardapioDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task Codigo_valido_vencido_de_outra_loja_e_velho_demais()
    {
        await using var db = await Database.Create();
        var repo = new ClienteLinkCardapioRepository(db.Source);
        var trinta = ClienteLinkCardapioRules.ReconhecerVencidoPor;

        Assert.Equal(db.Client, await repo.ObterClienteDaConversaAsync(db.Est, db.Conversa));
        Assert.Null(await repo.ObterClienteDaConversaAsync(Guid.NewGuid(), db.Conversa));

        await repo.CriarAsync(db.Est, db.Client, db.Conversa, "h-valido", "robo", DateTimeOffset.UtcNow.AddHours(24), trinta);
        var valido = await repo.ObterAsync(db.Est, "h-valido", trinta);
        Assert.NotNull(valido); Assert.True(valido!.Valido); Assert.Equal("+5534991230001", valido.Telefone);
        Assert.NotNull(await repo.ObterAsync(db.Est, "h-valido", trinta)); // abre de novo: não é uso único
        Assert.Null(await repo.ObterAsync(Guid.NewGuid(), "h-valido", trinta));
        Assert.Null(await repo.ObterAsync(db.Est, "h-inventado", trinta));

        await repo.CriarAsync(db.Est, db.Client, db.Conversa, "h-vencido", "robo", DateTimeOffset.UtcNow.AddDays(-2), trinta);
        var vencido = await repo.ObterAsync(db.Est, "h-vencido", trinta);
        Assert.NotNull(vencido); Assert.False(vencido!.Valido);

        await repo.CriarAsync(db.Est, db.Client, db.Conversa, "h-velho", "robo", DateTimeOffset.UtcNow.AddDays(-31), TimeSpan.FromDays(3650));
        Assert.Null(await repo.ObterAsync(db.Est, "h-velho", trinta));
        // A próxima criação limpa o que passou dos 30 dias.
        await repo.CriarAsync(db.Est, db.Client, null, "h-outro", "site", DateTimeOffset.UtcNow.AddHours(24), trinta);
        Assert.Equal(0, await db.Scalar<long>("SELECT COUNT(*) FROM cliente_links_cardapio WHERE token_hash = 'h-velho'"));

        await db.Execute("UPDATE clientes SET ativo = FALSE");
        Assert.Null(await repo.ObterAsync(db.Est, "h-valido", trinta));
    }

    [DeliveryDatabaseFact]
    public async Task Limite_por_telefone_e_pedido_pendente_atendido_uma_vez()
    {
        await using var db = await Database.Create();
        var repo = new ClienteLinkCardapioRepository(db.Source);
        var dez = TimeSpan.FromMinutes(10);

        var simultaneos = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => repo.RegistrarPedidoAsync(db.Est, "5534991230001", 3, dez)));
        Assert.Equal(3, simultaneos.Count(ok => ok));
        Assert.True(await repo.RegistrarPedidoAsync(db.Est, "5534998887777", 3, dez)); // outro número não é afetado
        Assert.True(await repo.RegistrarPedidoAsync(Guid.NewGuid(), "5534991230001", 3, dez)); // nem outra loja
        await db.Execute("UPDATE cliente_pedidos_link_cardapio SET pedido_em = NOW() - INTERVAL '11 minutes' WHERE telefone_digitos = '5534991230001'");
        Assert.True(await repo.RegistrarPedidoAsync(db.Est, "5534991230001", 3, dez));

        var variantes = CardapioConfirmacaoRules.VariantesTelefone("+553491230001"); // WhatsApp sem o nono dígito
        Assert.True(await repo.ConsumirPendenteAsync(db.Est, variantes, TimeSpan.FromHours(1)));
        Assert.False(await repo.ConsumirPendenteAsync(db.Est, variantes, TimeSpan.FromHours(1)));

        Assert.True(await repo.RegistrarPedidoAsync(db.Est, "5534998887777", 3, dez));
        await repo.MarcarAtendidoAsync(db.Est, CardapioConfirmacaoRules.VariantesTelefone("34998887777"));
        Assert.False(await repo.ConsumirPendenteAsync(db.Est, CardapioConfirmacaoRules.VariantesTelefone("34998887777"), TimeSpan.FromHours(1)));
    }

    [DeliveryDatabaseFact]
    public async Task Espera_liberada_so_pelo_proprio_numero_e_entregue_uma_vez()
    {
        await using var db = await Database.Create();
        var repo = new ClienteLinkCardapioRepository(db.Source);
        var ana = CardapioConfirmacaoRules.VariantesTelefone("+5534991230001");
        var outro = CardapioConfirmacaoRules.VariantesTelefone("+5534998887777");
        await repo.CriarEsperaAsync(db.Est, "e-ana", "5534991230001", "K7P2", DateTimeOffset.UtcNow.AddHours(1));

        Assert.Equal("K7P2", await repo.ConferenciaAguardandoAsync(db.Est, ana));
        Assert.Null(await repo.ConferenciaAguardandoAsync(db.Est, outro));
        Assert.Null(await repo.EntregarEsperaAsync(db.Est, "e-ana")); // ainda não liberada
        Assert.True((await repo.ObterEsperaAsync(db.Est, "e-ana"))!.Aguardando);

        // Sessão de outro número, código errado ou outra loja não liberam.
        Assert.False(await repo.LiberarEsperaAsync(db.Est, outro, "K7P2", db.Client));
        Assert.False(await repo.LiberarEsperaAsync(db.Est, ana, "ZZZZ", db.Client));
        Assert.False(await repo.LiberarEsperaAsync(Guid.NewGuid(), ana, "K7P2", db.Client));
        Assert.Null(await repo.EntregarEsperaAsync(db.Est, "e-ana"));

        Assert.True(await repo.LiberarEsperaAsync(db.Est, CardapioConfirmacaoRules.VariantesTelefone("+553491230001"), "K7P2", db.Client));
        Assert.Null(await repo.EntregarEsperaAsync(Guid.NewGuid(), "e-ana"));
        var entregas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => repo.EntregarEsperaAsync(db.Est, "e-ana")));
        Assert.Equal(new Guid?[] { db.Client }, entregas.Where(c => c != null).ToArray());
        Assert.True((await repo.ObterEsperaAsync(db.Est, "e-ana"))!.Entregue);
        Assert.Null(await repo.ConferenciaAguardandoAsync(db.Est, ana));
    }

    [DeliveryDatabaseFact]
    public async Task Espera_vencida_ou_recusada_nao_libera_nem_entrega()
    {
        await using var db = await Database.Create();
        var repo = new ClienteLinkCardapioRepository(db.Source);
        var ana = CardapioConfirmacaoRules.VariantesTelefone("+5534991230001");
        await repo.CriarEsperaAsync(db.Est, "e-vencida", "5534991230001", "AAAA", DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.Null(await repo.ConferenciaAguardandoAsync(db.Est, ana));
        Assert.False(await repo.LiberarEsperaAsync(db.Est, ana, "AAAA", db.Client));

        // Liberada e depois vencida: também não entrega.
        await repo.CriarEsperaAsync(db.Est, "e-liberada", "5534991230001", "BBBB", DateTimeOffset.UtcNow.AddHours(1));
        Assert.True(await repo.LiberarEsperaAsync(db.Est, ana, "BBBB", db.Client));
        await db.Execute("UPDATE cliente_esperas_link_cardapio SET expira_em = NOW() - INTERVAL '1 second' WHERE token_hash = 'e-liberada'");
        Assert.Null(await repo.EntregarEsperaAsync(db.Est, "e-liberada"));

        await repo.CriarEsperaAsync(db.Est, "e-recusada", "5534991230001", "CCCC", DateTimeOffset.UtcNow.AddHours(1));
        Assert.True(await repo.RecusarEsperaAsync(db.Est, ana, "CCCC"));
        Assert.False(await repo.LiberarEsperaAsync(db.Est, ana, "CCCC", db.Client));
        Assert.Null(await repo.EntregarEsperaAsync(db.Est, "e-recusada"));
        Assert.True((await repo.ObterEsperaAsync(db.Est, "e-recusada"))!.Recusada);
    }

    private sealed class Database : IAsyncDisposable
    {
        public NpgsqlDataSource Source { get; private set; } = null!;
        public Guid Est { get; } = Guid.NewGuid();
        public Guid Client { get; } = Guid.NewGuid();
        public Guid Conversa { get; } = Guid.NewGuid();
        private readonly string _schema = "cliente_links_" + Guid.NewGuid().ToString("N");
        private string _base = "";

        public static async Task<Database> Create()
        {
            var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
            if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
            var db = new Database { _base = options.ConnectionString };
            await using (var cx = new NpgsqlConnection(db._base)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {db._schema}"); }
            options.SearchPath = db._schema;
            db.Source = NpgsqlDataSource.Create(options.ConnectionString);
            SqlMapper.AddTypeHandler(new DateTimeOffsetTypeHandler());
            await db.Execute(@"
CREATE TABLE delivery_tracking_schema_versions(version text PRIMARY KEY);
CREATE TABLE clientes(id uuid PRIMARY KEY, id_estabelecimento uuid, telefone_e164 text, nome text, ativo bool DEFAULT TRUE);
CREATE TABLE conversas(id uuid PRIMARY KEY, id_estabelecimento uuid, id_cliente uuid);
INSERT INTO clientes(id, id_estabelecimento, telefone_e164, nome) VALUES(@Client, @Est, '+5534991230001', 'Ana');
INSERT INTO conversas(id, id_estabelecimento, id_cliente) VALUES(@Conversa, @Est, @Client);", new { db.Client, db.Est, db.Conversa });
            var migracao = Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", "20261229_01_cliente_links_cardapio.sql");
            await db.Execute(await File.ReadAllTextAsync(migracao));
            await db.Execute(await File.ReadAllTextAsync(migracao)); // reaplicar não quebra
            var esperas = Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", "20261230_01_cliente_esperas_link.sql");
            await db.Execute(await File.ReadAllTextAsync(esperas));
            await db.Execute(await File.ReadAllTextAsync(esperas));
            return db;
        }

        public async Task Execute(string sql, object? args = null) { await using var cx = await Source.OpenConnectionAsync(); await cx.ExecuteAsync(sql, args); }
        public async Task<T?> Scalar<T>(string sql) { await using var cx = await Source.OpenConnectionAsync(); return await cx.ExecuteScalarAsync<T>(sql); }

        public async ValueTask DisposeAsync()
        {
            await Source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base); await cx.OpenAsync(); await cx.ExecuteAsync($"DROP SCHEMA {_schema} CASCADE");
        }
    }
}
