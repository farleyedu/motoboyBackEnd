using System.Text.Json;
using APIBack.Repository;
using APIBack.Service;
using Dapper;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Migração 20270103_01 (sobe, desce, sobe) e as leituras da tela "App do motoboy" num PostgreSQL local descartável.</summary>
public sealed class AppMotoboyDatabaseTests
{
    // Só as colunas que a tela lê; o resto das tabelas do servidor não importa aqui.
    private const string Base = @"
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
CREATE TABLE usuario (id serial PRIMARY KEY, nome text);
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, nome_fantasia text);
CREATE TABLE motoboy (id serial PRIMARY KEY, nome text, avatar text, is_simulated boolean NOT NULL DEFAULT false, canonical_motoboy_id int);
CREATE TABLE motoboy_estabelecimento (motoboy_id int, estabelecimento_id uuid, ativo boolean NOT NULL DEFAULT true, created_at_utc timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE motoboy_active_sessions (session_id uuid PRIMARY KEY, motoboy_id int, id_estabelecimento uuid, device_type text NOT NULL, origin text,
  created_at timestamptz NOT NULL DEFAULT NOW(), last_seen_at timestamptz NOT NULL DEFAULT NOW(), revoked_at timestamptz, started_at_utc timestamptz,
  last_heartbeat_at_utc timestamptz, expires_at_utc timestamptz, ended_at_utc timestamptz, paused_at_utc timestamptz);
CREATE TABLE motoboy_location_current (session_id uuid PRIMARY KEY, received_at_utc timestamptz NOT NULL);
CREATE TABLE delivery_route_stops (id bigserial PRIMARY KEY, motoboy_id int, estabelecimento_id uuid, stop_status text);
CREATE TABLE delivery_motoboy_disconnect_incidents (incident_id uuid PRIMARY KEY, estabelecimento_id uuid, motoboy_id int, end_reason text,
  client_platform text, opened_at_utc timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE delivery_motoboy_disconnect_incident_items (id bigserial PRIMARY KEY, incident_id uuid, pedido_id int);
CREATE TABLE delivery_chat_push_outbox (id bigserial PRIMARY KEY, state text, created_at_utc timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE delivery_offer_push_outbox (id bigserial PRIMARY KEY, state text, created_at_utc timestamptz NOT NULL DEFAULT NOW());";

    private static string Pasta => Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery");
    private static Task<string> Arquivo(params string[] caminho) => File.ReadAllTextAsync(Path.Combine(new[] { Pasta }.Concat(caminho).ToArray()));

    [DeliveryDatabaseFact]
    public Task Migracao_sobe_duas_vezes_desce_e_sobe_de_novo() => Com(async (cx, _) =>
    {
        var sobe = await Arquivo("20270103_01_app_motoboy.sql");
        await cx.ExecuteAsync(sobe);
        await cx.ExecuteAsync(sobe);   // rodar de novo não duplica nada

        var verificacao = (await cx.QueryAsync<(string Item, bool Ok)>(await Arquivo("20270103_02_app_motoboy_verify.sql"))).ToList();
        Assert.Equal(3, verificacao.Count);
        Assert.All(verificacao, v => Assert.True(v.Ok, v.Item));
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM delivery_tracking_schema_versions WHERE version = '20270103_01_app_motoboy'"));
        Assert.Equal(6, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM app_motoboy_manual"));
        Assert.Equal(7, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM app_motoboy_historico"));
        Assert.Equal("3", await cx.ExecuteScalarAsync<string>("SELECT valor::text FROM app_motoboy_manual WHERE chave = 'fase'"));
        Assert.Equal("\"internal\"", await cx.ExecuteScalarAsync<string>("SELECT valor::text FROM app_motoboy_manual WHERE chave = 'envioDestino'"));

        // O tipo do histórico é fechado: valor fora da lista é recusado.
        await Assert.ThrowsAsync<PostgresException>(() =>
            cx.ExecuteAsync("INSERT INTO app_motoboy_historico (titulo, tipo) VALUES ('x', 'inventado')"));

        await cx.ExecuteAsync(await Arquivo("rollback", "20270103_01_app_motoboy.down.sql"));
        Assert.Null(await cx.ExecuteScalarAsync<string?>("SELECT to_regclass('app_motoboy_manual')::text"));
        Assert.Null(await cx.ExecuteScalarAsync<string?>("SELECT to_regclass('app_motoboy_historico')::text"));
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM delivery_tracking_schema_versions WHERE version = '20270103_01_app_motoboy'"));

        await cx.ExecuteAsync(sobe);
        Assert.Equal(7, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM app_motoboy_historico"));
    });

    [DeliveryDatabaseFact]
    public Task Anotar_grava_o_campo_e_o_historico_com_quem_fez() => Com(async (cx, fonte) =>
    {
        await cx.ExecuteAsync(await Arquivo("20270103_01_app_motoboy.sql"));
        await cx.ExecuteAsync("INSERT INTO usuario (id, nome) VALUES (7, 'Farley')");
        var repo = new AppMotoboyRepository(fonte);

        var (mudancas, erro) = AppMotoboyRegras.LerManual(
            JsonDocument.Parse("""{"testadores":5,"fase":3,"avisos":{"regras":[{"id":"turnoCaiuComPedido","ligado":false}]}}""").RootElement,
            new DateOnly(2026, 12, 17));
        Assert.Null(erro);
        await repo.GravarAsync(mudancas, 7);

        var manual = await repo.LerManualAsync();
        Assert.Equal(5, manual["testadores"].Valor.GetInt32());
        Assert.Equal("Farley", manual["testadores"].Quem);
        Assert.False(manual["aviso:turnoCaiuComPedido"].Valor.GetBoolean());
        Assert.Equal("Levantamento de 17/12", manual["versao:interno"].Quem);   // o que veio da migração segue igual

        var historico = await repo.LerHistoricoAsync();
        Assert.Equal(10, historico.Count);
        Assert.Equal("Farley", historico[0].Quem);
        Assert.Contains(historico, h => h.Titulo.StartsWith("Testadores") && h.Tipo == "manual");
        Assert.Contains(historico, h => h.Tipo == "fase");
        Assert.True(historico.Zip(historico.Skip(1)).All(p => p.First.Data >= p.Second.Data));   // mais novo primeiro

        // Anotar de novo troca o valor, não duplica a linha.
        var (de_novo, _) = AppMotoboyRegras.LerManual(JsonDocument.Parse("""{"testadores":null}""").RootElement, new DateOnly(2026, 12, 17));
        await repo.GravarAsync(de_novo, 7);
        var depois = await repo.LerManualAsync();
        Assert.Equal(JsonValueKind.Null, depois["testadores"].Valor.ValueKind);
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM app_motoboy_manual WHERE chave = 'testadores'"));
    });

    [DeliveryDatabaseFact]
    public Task Motoboys_e_saude_vem_do_banco_sem_simulados_e_sem_dobrar_quem_tem_duas_contas() => Com(async (cx, fonte) =>
    {
        var l1 = Guid.NewGuid();
        var l2 = Guid.NewGuid();
        await cx.ExecuteAsync("INSERT INTO estabelecimentos VALUES (@l1, 'Loja Um'), (@l2, 'Loja Dois')", new { l1, l2 });
        await cx.ExecuteAsync(@"
INSERT INTO motoboy (id, nome, avatar, is_simulated, canonical_motoboy_id) VALUES
  (1, 'Ana',  'https://x/ana.png', false, 1),     -- turno aberto na web, em entrega
  (2, 'Bia',  NULL,                false, 2),     -- vinculada, nunca abriu turno
  (3, 'Simulado', NULL,            true,  3),     -- não conta
  (4, 'Ana (outra loja)', NULL,    false, 1),     -- mesma pessoa que a Ana
  (5, 'Caio', NULL,                false, 5),     -- só sessão de simulador
  (6, 'Duda', NULL,                false, 6);     -- usou há 20 dias
INSERT INTO motoboy_estabelecimento (motoboy_id, estabelecimento_id) VALUES (1, @l1), (2, @l1), (3, @l1), (4, @l2), (5, @l1), (6, @l1);
INSERT INTO motoboy_active_sessions (session_id, motoboy_id, id_estabelecimento, device_type, origin, last_seen_at, started_at_utc, expires_at_utc) VALUES
  ('00000000-0000-0000-0000-0000000000a1', 1, @l1, 'web',     'mobile',    NOW() - interval '1 minute', NOW() - interval '2 hours', NOW() + interval '5 hours'),
  ('00000000-0000-0000-0000-0000000000a4', 4, @l2, 'android', 'mobile',    NOW() - interval '3 days',   NOW() - interval '3 days',  NOW() - interval '3 days' + interval '7 hours'),
  ('00000000-0000-0000-0000-0000000000a5', 5, @l1, 'web',     'simulator', NOW(),                       NOW() - interval '1 hour',  NOW() + interval '5 hours'),
  ('00000000-0000-0000-0000-0000000000a6', 6, @l1, 'android', 'mobile',    NOW() - interval '20 days',  NOW() - interval '20 days', NOW() - interval '20 days' + interval '7 hours');
INSERT INTO motoboy_location_current VALUES ('00000000-0000-0000-0000-0000000000a1', NOW() - interval '30 seconds');
INSERT INTO delivery_route_stops (motoboy_id, estabelecimento_id, stop_status) VALUES (1, @l1, 'en_route'), (2, @l1, 'completed');

-- Saúde: só o incidente real, com pedido na mão, dos últimos 7 dias.
INSERT INTO delivery_motoboy_disconnect_incidents (incident_id, estabelecimento_id, motoboy_id, end_reason, client_platform, opened_at_utc) VALUES
  ('10000000-0000-0000-0000-000000000001', @l1, 4, 'heartbeat_timeout', 'ANDROID',   NOW() - interval '1 day'),
  ('10000000-0000-0000-0000-000000000002', @l1, 1, 'logout',            'web',       NOW() - interval '1 day'),     -- sem pedido
  ('10000000-0000-0000-0000-000000000003', @l1, 1, 'logout',            'simulator', NOW() - interval '1 day'),     -- simulador
  ('10000000-0000-0000-0000-000000000004', @l1, 3, 'logout',            'web',       NOW() - interval '1 day'),     -- motoboy simulado
  ('10000000-0000-0000-0000-000000000005', @l1, 1, 'logout',            'web',       NOW() - interval '9 days');    -- velho
INSERT INTO delivery_motoboy_disconnect_incident_items (incident_id, pedido_id) VALUES
  ('10000000-0000-0000-0000-000000000001', 11), ('10000000-0000-0000-0000-000000000001', 12),
  ('10000000-0000-0000-0000-000000000003', 13), ('10000000-0000-0000-0000-000000000004', 14), ('10000000-0000-0000-0000-000000000005', 15);
INSERT INTO delivery_chat_push_outbox (state, created_at_utc) VALUES ('sent', NOW()), ('sent', NOW()), ('sent', NOW()), ('failed', NOW()), ('queued', NOW()), ('sent', NOW() - interval '10 days');
INSERT INTO delivery_offer_push_outbox (state) VALUES ('sent'), ('delivered'), ('failed');", new { l1, l2 });

        var repo = new AppMotoboyRepository(fonte);

        var motoboys = await repo.LerMotoboysAsync();
        Assert.Equal(new[] { 1, 2, 5, 6 }.Order(), motoboys.Select(m => m.Id).Order());   // sem o simulado; a Ana não dobra
        var ana = motoboys.Single(m => m.Id == 1);
        Assert.True(ana.TurnoAberto);
        Assert.True(ana.EmRota);
        Assert.False(ana.Pausado);
        Assert.Equal("web", ana.TipoDeAparelho);
        Assert.Equal("Loja Um", ana.Loja);
        Assert.Equal("https://x/ana.png", ana.Avatar);
        Assert.True(ana.UltimoContato > DateTimeOffset.UtcNow.AddMinutes(-2));    // vale a posição de 30 s, mais nova que a sessão
        var bia = motoboys.Single(m => m.Id == 2);
        Assert.False(bia.TurnoAberto);
        Assert.Null(bia.UltimoTurnoEm);
        Assert.False(bia.EmRota);                                                 // parada concluída não é entrega
        Assert.Equal("Loja Um", bia.Loja);
        Assert.Null(motoboys.Single(m => m.Id == 5).UltimoTurnoEm);              // sessão de simulador não conta
        Assert.True(motoboys.Single(m => m.Id == 6).UltimoTurnoEm < DateTimeOffset.UtcNow.AddDays(-14));

        var saude = await repo.LerSaudeAsync();
        Assert.Equal(1, saude.Motoboys);             // a Ana e a conta dela na outra loja contam uma vez; a Duda saiu da janela de 7 dias
        Assert.Equal(2, saude.Turnos);               // a sessão de 3 dias e a de agora
        Assert.Equal(1, saude.CaidosComPedido);
        var caido = Assert.Single(saude.UltimosCaidos);
        Assert.Equal(2, caido.Pedidos);
        Assert.Equal("heartbeat_timeout", caido.Motivo);
        Assert.Equal("android", caido.Plataforma);
        Assert.Equal("Loja Um", caido.Loja);
        Assert.Equal(5, saude.Enviadas);             // 3 de chat + 'sent' e 'delivered' da oferta; a velha e a na fila ficam de fora
        Assert.Equal(2, saude.Falharam);
        var aberto = Assert.Single(saude.TurnosAbertos);
        Assert.Equal("web", aberto.TipoDeAparelho);
        Assert.NotNull(aberto.UltimaPosicao);

        // De ponta a ponta: o serviço com o banco de verdade entrega a tela inteira.
        var servico = new AppMotoboyService(repo, new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(),
            Microsoft.Extensions.Options.Options.Create(new APIBack.Options.DeliveryTrackingOptions()), TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AppMotoboyService>.Instance);
        await cx.ExecuteAsync(await Arquivo("20270103_01_app_motoboy.sql"));
        var tela = await servico.ObterAsync(true);
        Assert.Equal("ok", tela.Motoboys.Situacao);
        Assert.Equal("ok", tela.Saude.Situacao);
        Assert.Equal(1, tela.Motoboys.Dados!.Contagens.EmEntrega);
        Assert.True(tela.Saude.Dados!.AmostraPequena);
        Assert.Equal(1, tela.Saude.Dados.TurnosCaidosComPedido.Quantidade);
        Assert.Equal("ok", tela.Historico.Situacao);
        Assert.Equal(7, tela.Historico.Dados!.Count);
        Assert.Equal(3, tela.Fase.Dados!.Atual);
        Assert.Equal("trava", tela.Travas.Dados!.First(t => t.Id == "destinoEnvio").Nivel);   // o envio ainda aponta para o interno
    });

    [DeliveryDatabaseFact]
    public Task Sem_a_migracao_a_fonte_falha_e_os_outros_blocos_seguem() => Com(async (cx, fonte) =>
    {
        // Tabelas das anotações ainda não existem: anotações e histórico dão erro; motoboys e saúde seguem.
        var servico = new AppMotoboyService(new AppMotoboyRepository(fonte), new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(),
            Microsoft.Extensions.Options.Options.Create(new APIBack.Options.DeliveryTrackingOptions()), TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AppMotoboyService>.Instance);
        var tela = await servico.ObterAsync(true);
        Assert.Equal("erro", tela.Historico.Situacao);
        Assert.Null(tela.Historico.Dados);
        Assert.Equal("erro", tela.Versoes.Situacao);
        Assert.Equal("ok", tela.Motoboys.Situacao);
        Assert.Equal("ok", tela.Saude.Situacao);
        await Task.CompletedTask;
    });

    private static async Task Com(Func<NpgsqlConnection, NpgsqlDataSource, Task> teste)
    {
        var baseOptions = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")!);
        if (baseOptions.Host != "127.0.0.1" && baseOptions.Host != "localhost") throw new InvalidOperationException("Use apenas PostgreSQL local para estes testes.");
        var schema = "appm_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(baseOptions.ConnectionString);
        await admin.OpenAsync();
        await admin.ExecuteAsync($"CREATE SCHEMA {schema}");
        var conexao = new NpgsqlConnectionStringBuilder(baseOptions.ConnectionString) { SearchPath = schema }.ConnectionString;
        try
        {
            await using var fonte = NpgsqlDataSource.Create(conexao);
            await using var cx = await fonte.OpenConnectionAsync();
            await cx.ExecuteAsync(Base);
            await teste(cx, fonte);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await admin.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }
}
