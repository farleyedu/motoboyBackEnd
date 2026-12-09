using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// Prontidao lida do PostgreSQL real (TEST_DELIVERY_DATABASE). P21: numero de WhatsApp movido de outra loja so fica "ok" com mensagem
/// recebida depois da troca; tentativas de conexao da Meta (origem vazia) nao contam como chegada. P10: raio 0 sem zona e pendencia.
/// </summary>
public sealed class ProntidaoCanalDatabaseTests
{
    private static readonly DateTime Troca = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [DeliveryDatabaseFact]
    public async Task Numero_movido_de_outra_loja_com_recebimento_antigo_fica_pendente()
    {
        await using var db = await Banco.Criar();
        var canal = await db.Canal(ultimoRecebimento: Troca.AddDays(-3), webhook: "recebendo");
        await db.Auditoria(canal, "central_atualizado", origem: db.OutraLoja, destino: db.Loja, em: Troca);

        var item = await db.Item(ProntidaoRegras.WhatsappRecebendo);

        Assert.Equal(ProntidaoRegras.Pendente, item.Status);
        Assert.Equal("O número chegou a esta loja e ainda não recebeu mensagem por ela.", item.Mensagem);
    }

    [DeliveryDatabaseFact]
    public async Task Mensagem_depois_da_troca_deixa_o_item_ok()
    {
        await using var db = await Banco.Criar();
        var canal = await db.Canal(ultimoRecebimento: Troca.AddHours(1));
        await db.Auditoria(canal, "central_atualizado", origem: db.OutraLoja, destino: db.Loja, em: Troca);

        Assert.Equal(ProntidaoRegras.Ok, (await db.Item(ProntidaoRegras.WhatsappRecebendo)).Status);
    }

    [DeliveryDatabaseFact]
    public async Task Tentativa_de_conexao_cancelada_ou_com_erro_nao_deixa_pendente_um_numero_que_recebe()
    {
        await using var db = await Banco.Criar();
        var canal = await db.Canal(ultimoRecebimento: Troca.AddDays(-3), webhook: "recebendo");
        // Linhas gravadas pelo fluxo de conexao da Meta: origem vazia e destino = a propria loja, DEPOIS do ultimo recebimento.
        foreach (var acao in new[] { "meta_cancelado", "meta_erro_fluxo", "meta_autorizacao_falhou", "meta_reconexao_iniciada", "criado" })
            await db.Auditoria(canal, acao, origem: null, destino: db.Loja, em: Troca);
        // Movimento de volta para a propria loja (origem = destino) tambem nao e chegada.
        await db.Auditoria(canal, "central_atualizado", origem: db.Loja, destino: db.Loja, em: Troca);

        var item = await db.Item(ProntidaoRegras.WhatsappRecebendo);

        Assert.Equal(ProntidaoRegras.Ok, item.Status);
    }

    [DeliveryDatabaseFact]
    public async Task Sem_tabela_de_auditoria_vale_o_criterio_antigo()
    {
        await using var db = await Banco.Criar();
        await db.Canal(ultimoRecebimento: Troca.AddDays(-3));
        await db.Execute("DROP TABLE canal_whatsapp_auditoria;");

        Assert.Equal(ProntidaoRegras.Ok, (await db.Item(ProntidaoRegras.WhatsappRecebendo)).Status);
    }

    [DeliveryDatabaseFact]
    public async Task Raio_zero_sem_zona_e_pendencia_e_uma_zona_ativa_resolve()
    {
        await using var db = await Banco.Criar();
        await db.Execute("UPDATE estabelecimentos SET raio_entrega_km = 0 WHERE id = @L;", new { L = db.Loja });
        await db.Execute("INSERT INTO delivery_zona (estabelecimento_id, ativo) VALUES (@L, FALSE);", new { L = db.Loja });

        var semZona = await db.Item(ProntidaoRegras.RaioEntrega);
        Assert.Equal(ProntidaoRegras.Pendente, semZona.Status);
        Assert.True(semZona.Bloqueia);

        await db.Execute("INSERT INTO delivery_zona (estabelecimento_id, ativo) VALUES (@L, TRUE);", new { L = db.Loja });
        var comZona = await db.Item(ProntidaoRegras.RaioEntrega);
        Assert.Equal(ProntidaoRegras.Ok, comZona.Status);
        Assert.Contains("1 zona", comZona.Mensagem);

        await db.Execute("DELETE FROM delivery_zona; UPDATE estabelecimentos SET raio_entrega_km = 5 WHERE id = @L;", new { L = db.Loja });
        Assert.Equal(ProntidaoRegras.Ok, (await db.Item(ProntidaoRegras.RaioEntrega)).Status);
    }

    private sealed class Banco : IAsyncDisposable
    {
        public Guid Loja { get; } = Guid.NewGuid();
        public Guid OutraLoja { get; } = Guid.NewGuid();
        private NpgsqlDataSource _source = null!;
        private readonly string _schema = "prontidao_canal_" + Guid.NewGuid().ToString("N");
        private string _base = "";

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
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, id_empresa uuid, situacao_comercial text NOT NULL DEFAULT 'ativo', teste_termina_em timestamptz,
  id_tipo_estabelecimento uuid, plano_comercial text, modulos_ativos modulo_enum[] NOT NULL DEFAULT '{}', logradouro text, numero text, bairro text,
  cidade text, uf text, cep text, latitude numeric, longitude numeric, raio_entrega_km numeric, taxa_entrega_fixa numeric, taxa_entrega_por_km numeric,
  tempo_preparo_min int, pedido_minimo numeric, url_logo text, cor_primaria text, telefone text, email text, cnpj_loja text);
CREATE TABLE usuario (id int PRIMARY KEY, is_super_admin boolean, deleted_at timestamptz, senha_pendente boolean);
CREATE TABLE usuario_estabelecimentos (id_usuario int, id_estabelecimento uuid, tipo_acesso text, ativo boolean, status text);
CREATE TABLE usuario_empresas (id_usuario int, id_empresa uuid, tipo_acesso text, ativo boolean, status text);
CREATE TABLE delivery_zona (estabelecimento_id uuid, ativo boolean);
CREATE TABLE canal_whatsapp (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, status text NOT NULL, origem text NOT NULL DEFAULT 'zippy',
  webhook_estado text NOT NULL DEFAULT 'nao_aplicavel', ultimo_recebimento_em timestamptz, ultimo_envio_ok_em timestamptz);
CREATE TABLE canal_whatsapp_auditoria (id bigserial PRIMARY KEY, id_canal uuid, acao text NOT NULL, id_estabelecimento_origem uuid,
  id_estabelecimento_destino uuid, usuario_id int, detalhe jsonb, created_at_utc timestamptz NOT NULL DEFAULT NOW());
INSERT INTO estabelecimentos (id, modulos_ativos, raio_entrega_km) VALUES (@L, '{WHATSAPP,DELIVERY,CARDAPIOWEB}', 5), (@O, '{WHATSAPP}', 5);",
                new { L = db.Loja, O = db.OutraLoja });
            return db;
        }

        public async Task<Guid> Canal(DateTime? ultimoRecebimento, string webhook = "nao_aplicavel")
        {
            var id = Guid.NewGuid();
            await Execute(@"INSERT INTO canal_whatsapp (id, id_estabelecimento, status, origem, webhook_estado, ultimo_recebimento_em)
VALUES (@id, @L, 'ativo', 'proprio', @webhook, @ultimoRecebimento);", new { id, L = Loja, webhook, ultimoRecebimento });
            return id;
        }

        public Task Auditoria(Guid canal, string acao, Guid? origem, Guid? destino, DateTime em) => Execute(@"
INSERT INTO canal_whatsapp_auditoria (id_canal, acao, id_estabelecimento_origem, id_estabelecimento_destino, created_at_utc)
VALUES (@canal, @acao, @origem, @destino, @em);", new { canal, acao, origem, destino, em });

        public async Task<ProntidaoItemDto> Item(string codigo)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
            var dto = await new ProntidaoService(_source, config).ObterAsync(Loja, visaoGestao: true);
            Assert.NotNull(dto);
            return Assert.Single(dto!.Itens, i => i.Codigo == codigo);
        }

        public async Task Execute(string sql, object? param = null)
        {
            await using var cx = await _source.OpenConnectionAsync();
            await cx.ExecuteAsync(sql, param);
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
