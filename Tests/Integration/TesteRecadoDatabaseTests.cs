using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.TestesNavegador;
using Dapper;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>POST api/testes/recado no banco: o ok do dono segura o caminho, a observação cresce e a origem fica 'recado'.</summary>
public sealed class TesteRecadoDatabaseTests
{
    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();

    private sealed class Banco : IAsyncDisposable
    {
        private readonly string _schema = "recado_" + Guid.NewGuid().ToString("N");
        private string _base = "";
        public NpgsqlDataSource Source { get; private set; } = null!;
        public TesteResultadoStore Store => new(Source);

        public static async Task<Banco> Criar()
        {
            APIBack.Infrastructure.DapperConfiguration.Configure();
            var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
            if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
            var db = new Banco { _base = options.ConnectionString };
            await using (var cx = new NpgsqlConnection(db._base)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {db._schema}"); }
            options.SearchPath = db._schema;
            db.Source = NpgsqlDataSource.Create(options.ConnectionString);
            await using var c = await db.Source.OpenConnectionAsync();
            await c.ExecuteAsync("CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);");
            foreach (var m in new[] { "20261228_01_testes_resultados.sql", "20261231_02_testes_recado.sql", "20261231_02_testes_recado.sql" })
                await c.ExecuteAsync(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", m)));
            return db;
        }

        public async ValueTask DisposeAsync()
        {
            await Source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base); await cx.OpenAsync(); await cx.ExecuteAsync($"DROP SCHEMA {_schema} CASCADE");
        }
    }

    private static Task<(System.Collections.Generic.List<string> Gravados, System.Collections.Generic.List<TesteRecadoRecusa> Recusados)> Enviar(Banco db, string caminhos) =>
        db.Store.GravarRecadoAsync(TesteRecadoRegras.Ler(Json($"{{\"zippy_resultado\":1,\"versao\":\"4b52eb5\",\"modulos\":{{\"caixa\":{caminhos}}}}}")).Itens, CancellationToken.None);

    [DeliveryDatabaseFact]
    public async Task CaminhoComOkDoDonoNaoMudaEOsOutrosEntram()
    {
        await using var db = await Banco.Criar();
        await db.Store.SalvarAsync("caixa", new System.Collections.Generic.Dictionary<string, SalvarTesteResultadoRequest>
        { ["aprovado"] = new() { Situacao = "passou", Versao = "4b52eb5", Origem = "ia" } }, 7, CancellationToken.None);
        await db.Store.DarOkAsync("caixa", "aprovado", true, 7, CancellationToken.None);

        var (gravados, recusados) = await Enviar(db, """{"aprovado":{"situacao":"defeito","defeito":"quebrou"},"novo":{"situacao":"passou"}}""");

        Assert.Equal(new[] { "caixa/novo" }, gravados);
        var recusa = Assert.Single(recusados);
        Assert.Equal(("aprovado", 409), (recusa.Caminho, recusa.Status));
        var lista = await db.Store.ListarAsync("caixa", CancellationToken.None);
        var aprovado = lista.Single(x => x.Caminho == "aprovado");
        Assert.Equal(("passou", "ia"), (aprovado.Situacao, aprovado.Origem));
        Assert.NotNull(aprovado.OkDoDonoEm);
        var novo = lista.Single(x => x.Caminho == "novo");
        Assert.Equal(("recado", null as int?), (novo.Origem, novo.AtualizadoPor));
    }

    [DeliveryDatabaseFact]
    public async Task ObservacaoEAcrescentadaEODonoAoSalvarTiraORecado()
    {
        await using var db = await Banco.Criar();
        await db.Store.SalvarAsync("caixa", new System.Collections.Generic.Dictionary<string, SalvarTesteResultadoRequest>
        { ["a"] = new() { Situacao = "defeito", Observacao = "Anotação do dono.", Origem = "dono" } }, 7, CancellationToken.None);

        await Enviar(db, """{"a":{"situacao":"defeito","defeito":"x","observacao":"primeiro recado"}}""");
        await Enviar(db, """{"a":{"situacao":"defeito","defeito":"x","observacao":"segundo recado"}}""");
        await Enviar(db, """{"a":{"situacao":"defeito","defeito":"x"}}""");

        var a = (await db.Store.ListarAsync("caixa", CancellationToken.None)).Single();
        var linhas = a.Observacao!.Split('\n');
        Assert.Equal(3, linhas.Length);
        Assert.Equal("Anotação do dono.", linhas[0]);
        Assert.EndsWith("] primeiro recado", linhas[1]);
        Assert.EndsWith("] segundo recado", linhas[2]);
        Assert.Equal("recado", a.Origem);

        await db.Store.SalvarAsync("caixa", new System.Collections.Generic.Dictionary<string, SalvarTesteResultadoRequest>
        { ["a"] = new() { Situacao = "defeito", Origem = "dono" } }, 7, CancellationToken.None);
        Assert.Equal("dono", (await db.Store.ListarAsync("caixa", CancellationToken.None)).Single().Origem);
    }
}
