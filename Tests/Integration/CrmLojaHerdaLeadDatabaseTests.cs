using System.Reflection;
using APIBack.Model.CRM;
using APIBack.Repository;
using Dapper;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// P11 no PostgreSQL real (TEST_DELIVERY_DATABASE): a loja criada no fechamento do CRM herda o telefone e o CNPJ do lead
/// (a prontidao le estabelecimentos.cnpj_loja). CNPJ ja usado por outra loja ou sem 14 digitos nao e gravado.
/// Chama o passo de criacao da loja direto (privado), sem montar o esquema inteiro do fechamento.
/// </summary>
public sealed class CrmLojaHerdaLeadDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task Loja_do_fechamento_recebe_cnpj_e_telefone_do_lead()
    {
        await using var db = await Banco.Criar();
        var loja = await db.CriarLoja("Bistrô da Ana", cnpj: "12.345.678/0001-95", telefone: "+5534991480112");

        var (cnpj, telefone) = await db.Ler(loja);
        Assert.Equal("12345678000195", cnpj);
        Assert.Equal("+5534991480112", telefone);
    }

    [DeliveryDatabaseFact]
    public async Task Cnpj_de_outra_loja_ou_incompleto_fica_vazio_e_a_loja_nasce_mesmo_assim()
    {
        await using var db = await Banco.Criar();
        await db.Execute("INSERT INTO estabelecimentos (id, slug, cnpj_loja) VALUES (gen_random_uuid(), 'outra', '12345678000195');");

        var repetido = await db.CriarLoja("Bistrô Dois", cnpj: "12345678000195", telefone: "+5534991480113");
        var incompleto = await db.CriarLoja("Bistrô Três", cnpj: "123456", telefone: "+5534991480114");
        var semCnpj = await db.CriarLoja("Bistrô Quatro", cnpj: null, telefone: "+5534991480115");

        Assert.Null((await db.Ler(repetido)).Cnpj);
        Assert.Equal("+5534991480113", (await db.Ler(repetido)).Telefone);
        Assert.Null((await db.Ler(incompleto)).Cnpj);
        Assert.Null((await db.Ler(semCnpj)).Cnpj);
    }

    private sealed class Banco : IAsyncDisposable
    {
        private NpgsqlDataSource _source = null!;
        private readonly string _schema = "crm_lead_" + Guid.NewGuid().ToString("N");
        private string _base = "";
        private readonly Guid _empresa = Guid.NewGuid();

        public static async Task<Banco> Criar()
        {
            APIBack.Infrastructure.DapperConfiguration.Configure();
            var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
            if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
            var db = new Banco { _base = options.ConnectionString };
            await using (var cx = new NpgsqlConnection(db._base)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {db._schema}"); }
            options.SearchPath = db._schema;
            db._source = NpgsqlDataSource.Create(options.ConnectionString);
            await db.Execute(@"
CREATE TYPE modulo_enum AS ENUM ('GERAL','CARDAPIO','CARDAPIOWEB','PEDIDOS','CLIENTES','IMPRESSAO','IFOOD','WHATSAPP','MAPA','DELIVERY','REMUNERACAO','INTELIGENCIA','FINANCEIRO','MESAS');
CREATE TYPE tipo_unidade_enum AS ENUM ('matriz', 'filial');
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), id_empresa uuid, tipo_unidade tipo_unidade_enum, nome_fantasia text,
  whatsapp_e164 text, email text, ativo boolean, aceita_pedidos boolean, timezone_iana text, raio_entrega_km numeric, pedido_minimo numeric,
  taxa_entrega_fixa numeric, taxa_entrega_por_km numeric, tempo_preparo_min int, modulos_ativos modulo_enum[], id_tipo_estabelecimento uuid,
  slug text UNIQUE, status text, situacao_comercial text, telefone text, cnpj_loja text);");
            return db;
        }

        public async Task<Guid> CriarLoja(string nome, string? cnpj, string telefone)
        {
            var command = new CrmCloseOpportunityCommand { NomeEmpresa = nome, NomeContato = "Ana", Telefone = telefone, Cnpj = cnpj };
            var metodo = typeof(CrmRepository).GetMethod("CriarEstabelecimentoAsync", BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("CriarEstabelecimentoAsync nao encontrado.");
            await using var cx = await _source.OpenConnectionAsync();
            await using var tx = await cx.BeginTransactionAsync();
            var id = await (Task<Guid>)metodo.Invoke(new CrmRepository(_source), new object[] { cx, tx, command, _empresa, Guid.NewGuid() })!;
            await tx.CommitAsync();
            return id;
        }

        public async Task<(string? Cnpj, string? Telefone)> Ler(Guid loja)
        {
            await using var cx = await _source.OpenConnectionAsync();
            return await cx.QuerySingleAsync<(string?, string?)>("SELECT cnpj_loja, telefone FROM estabelecimentos WHERE id = @loja", new { loja });
        }

        public async Task Execute(string sql)
        {
            await using var cx = await _source.OpenConnectionAsync();
            await cx.ExecuteAsync(sql);
        }

        public async ValueTask DisposeAsync()
        {
            await _source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base);
            await cx.OpenAsync();
            await cx.ExecuteAsync($"DROP SCHEMA IF EXISTS {_schema} CASCADE");
        }
    }
}
