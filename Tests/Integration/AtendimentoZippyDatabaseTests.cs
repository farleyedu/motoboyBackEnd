using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using APIBack.AtendimentoZippy;
using Dapper;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Migracao e consultas do atendimento da Zippy num PostgreSQL de verdade (tabelas vizinhas em versao minima).</summary>
public sealed class AtendimentoZippyDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task Migracao_rota_zippy_conversa_e_rollback()
    {
        APIBack.Infrastructure.DapperConfiguration.Configure();
        var o = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
        if (o.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
        var schema = "zippy_" + Guid.NewGuid().ToString("N");
        await using var raiz = new NpgsqlConnection(o.ConnectionString);
        await raiz.OpenAsync();
        await raiz.ExecuteAsync($"CREATE SCHEMA {schema}");
        o.SearchPath = schema;
        await using var db = NpgsqlDataSource.Create(o.ConnectionString);
        try
        {
            await using var cx = await db.OpenConnectionAsync();
            var repo = new AtendimentoZippyRepositorio(db);
            Assert.Null(await repo.ConfigAsync()); // antes da migracao tudo segue como hoje

            await cx.ExecuteAsync(@"CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
CREATE TABLE wa_evento (id uuid PRIMARY KEY, rota text, rota_capturada_em timestamptz, id_canal_destino uuid, id_estabelecimento_destino uuid, tipo text, chave text,
    CONSTRAINT ck_wa_evento_rota CHECK (rota IS NULL OR rota IN ('operacional','gestao','sem_canal')),
    CONSTRAINT ck_wa_evento_destino CHECK (rota IS NULL OR rota = 'sem_canal' OR (id_canal_destino IS NOT NULL AND id_estabelecimento_destino IS NOT NULL AND rota_capturada_em IS NOT NULL)));
CREATE TABLE canal_whatsapp (id uuid PRIMARY KEY, numero_e164 text, nome text, status text, central boolean, teste boolean);
CREATE TABLE gestao_canal (canal_id uuid, ativo boolean);
CREATE TABLE gestao_mensagem (id uuid PRIMARY KEY, direcao text, canal_id uuid, telefone_chave text, texto text, estado text, autor_usuario_id int, criado_em timestamptz);
CREATE TABLE crm_oportunidade (id uuid PRIMARY KEY, nome_empresa text, nome_normalizado text, responsavel_usuario_id int);
CREATE TABLE crm_oportunidade_historico (id_oportunidade uuid, id_usuario int, acao text, detalhe text);");
            string Sql(params string[] p) => File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory, "Migrations", "Delivery" }.Concat(p).ToArray()));
            foreach (var _ in new[] { 1, 2 })
            {
                await cx.ExecuteAsync(Sql("20270110_01_atendimento_zippy.sql"));
                await cx.ExecuteAsync(Sql("20270110_03_atendimento_zippy_instagram.sql"));
            }
            await cx.ExecuteAsync(Sql("20270110_02_atendimento_zippy_verify.sql"));

            Guid canal = Guid.NewGuid(), lead = Guid.NewGuid();
            await cx.ExecuteAsync("INSERT INTO wa_evento VALUES (@Id, 'zippy', NOW(), @canal, NULL, 'mensagem', 'wamid.1')", new { Id = Guid.NewGuid(), canal });
            await Assert.ThrowsAsync<PostgresException>(() => cx.ExecuteAsync("INSERT INTO wa_evento VALUES (@Id, 'operacional', NOW(), @canal, NULL)", new { Id = Guid.NewGuid(), canal }));

            var config = await repo.ConfigAsync();
            Assert.Equal((false, (Guid?)null, true, 50), (config!.Ligado, config.CanalId, config.OfertaLigada, config.Vagas));
            config.Ligado = true; config.CanalId = canal; config.ResponsavelUsuarioId = 7; config.Textos["preco"] = "outro";
            await repo.SalvarConfigAsync(config, 7);
            Assert.Equal("outro", (await repo.ConfigAsync())!.Texto(TextosZippy.Preco));

            var nova = new ConversaZippy { Id = Guid.NewGuid(), CanalId = canal, TelefoneChave = "553499991234", TelefoneE164 = "+5534999991234", Origem = "x", CriadoEm = DateTime.UtcNow, UltimaMensagemEm = DateTime.UtcNow };
            var aberta = await repo.AbrirAsync(nova);
            var repetida = await repo.AbrirAsync(new ConversaZippy { Id = Guid.NewGuid(), CanalId = canal, TelefoneChave = nova.TelefoneChave, TelefoneE164 = nova.TelefoneE164, Origem = "y", CriadoEm = DateTime.UtcNow, UltimaMensagemEm = DateTime.UtcNow });
            Assert.Equal(aberta.Id, repetida.Id);
            Assert.True(await repo.JaRecebidaAsync("wamid.1"));
            Assert.False(await repo.JaRecebidaAsync("wamid.2"));
            await repo.LigarLeadAsync(aberta.Id, lead);
            await repo.TocarAsync(aberta.Id, DateTime.UtcNow);
            aberta.Negocio = "Burger"; aberta.Atencao = "Quer ver funcionando"; aberta.Estado = EstadoZippy.Humano;
            Assert.True(await repo.PassoDoRoboAsync(aberta));
            aberta.Estado = EstadoZippy.Robo;
            Assert.False(await repo.PassoDoRoboAsync(aberta)); // uma pessoa ja assumiu
            var lida = await repo.ObterAsync(aberta.Id);
            Assert.Equal(("Burger", EstadoZippy.Humano, (Guid?)lead), (lida!.Negocio, lida.Estado, lida.OportunidadeId));
            Assert.Equal("Quer ver funcionando", Assert.Single(await repo.ListarAsync()).Atencao);
            await repo.AssumirAsync(aberta.Id, DateTime.UtcNow);
            Assert.Null((await repo.ObterAsync(aberta.Id))!.Atencao);
            await repo.AvisarAsync(aberta.Id, "Mensagem sem resposta");
            await repo.EncerrarAsync(aberta.Id, DateTime.UtcNow);
            Assert.Null(await repo.AbertaAsync(canal, nova.TelefoneChave));
            Assert.Equal(EstadoZippy.Encerrada, (await repo.ObterAsync(aberta.Id))!.Estado);

            foreach (var (texto, origem) in new[]
            {
                ("Oi! Vim da página do Zippy Delivery e quero começar os 15 dias grátis. #ZIP", OrigemZippy.Pagina),
                ("Oi! Vim da página do Zippy Delivery e quero saber mais. #ZIP", OrigemZippy.Pagina),
                ("Oi! Vim do checkout do Zippy Delivery e quero começar os 15 dias grátis pelo WhatsApp. #ZIP", OrigemZippy.Checkout),
                ("Oi! Acabei de assinar o Zippy Delivery no checkout e quero receber meu acesso. #ZIP", OrigemZippy.Assinou),
                ("Oi! Vim do Instagram e quero conhecer a ZippyGo. #ZIP", OrigemZippy.Instagram)
            })
            {
                using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { text = new { body = texto } }));
                var c = await repo.AbrirAsync(new ConversaZippy { Id = Guid.NewGuid(), CanalId = canal, TelefoneChave = nova.TelefoneChave, TelefoneE164 = nova.TelefoneE164,
                    Origem = RegrasZippy.Origem(json.RootElement).Origem, CriadoEm = DateTime.UtcNow, UltimaMensagemEm = DateTime.UtcNow });
                RegrasZippy.Aplicar(c, RegrasZippy.Decidir(new ConfigZippy(), c.Etapa, null, null, texto, () => null), DateTime.UtcNow);
                Assert.True(await repo.PassoDoRoboAsync(c));
                var gravada = (await repo.ObterAsync(c.Id))!;
                Assert.Equal((origem, origem == OrigemZippy.Assinou ? EstadoZippy.Humano : EstadoZippy.Robo), (gravada.Origem, gravada.Estado));
                await repo.EncerrarAsync(c.Id, DateTime.UtcNow);
            }

            const string msg = "INSERT INTO gestao_mensagem VALUES (@Id, @Direcao, @canal, @Chave, 'oi', 'enviado', @Autor, NOW())";
            await cx.ExecuteAsync(msg, new { Id = Guid.NewGuid(), Direcao = "saida", canal, Chave = nova.TelefoneChave, Autor = (int?)null });
            Assert.False(await repo.PessoaRespondeuAsync(canal, nova.TelefoneChave, aberta.CriadoEm.AddMinutes(-1)));
            await cx.ExecuteAsync(msg, new { Id = Guid.NewGuid(), Direcao = "saida", canal, Chave = nova.TelefoneChave, Autor = (int?)7 });
            Assert.True(await repo.PessoaRespondeuAsync(canal, nova.TelefoneChave, aberta.CriadoEm.AddMinutes(-1)));
            var mensagens = await repo.MensagensAsync(canal, nova.TelefoneChave);
            Assert.Equal(new[] { true, false }, mensagens.Select(m => m.Automatica));

            await cx.ExecuteAsync("INSERT INTO canal_whatsapp VALUES (@canal, '+5534900000042', 'Zippy', 'ativo', FALSE, TRUE), (@o, '+5534900000001', 'Loja', 'ativo', FALSE, FALSE)", new { canal, o = Guid.NewGuid() });
            Assert.Equal(canal, Assert.Single(await repo.NumerosAsync()).CanalId);
            await cx.ExecuteAsync("INSERT INTO crm_oportunidade VALUES (@lead, 'marina', 'marina', 7)", new { lead });
            await repo.AtualizarLeadAsync(lead, "Burger da Marina", null);
            await repo.AtualizarLeadAsync(lead, null, "Centro");
            Assert.Equal("Burger da Marina", await cx.ExecuteScalarAsync<string>("SELECT nome_empresa FROM crm_oportunidade"));
            Assert.Equal(2, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM crm_oportunidade_historico"));

            var direct = new InstagramRepositorio(db);
            var dm = await repo.AbrirAsync(new ConversaZippy { Id = Guid.NewGuid(), Meio = MeioZippy.Instagram, CanalId = Guid.Empty, TelefoneChave = "90000000000000000001",
                TelefoneE164 = "", Origem = "Direct", CriadoEm = DateTime.UtcNow, UltimaMensagemEm = DateTime.UtcNow });
            var m = new MensagemInstagram(Guid.NewGuid(), dm.Id, "entrada", "oi", "recebida", null, "mid.1", false, DateTime.UtcNow);
            Assert.True(await direct.InserirAsync(m));
            Assert.False(await direct.InserirAsync(m with { Id = Guid.NewGuid() }));
            Assert.True(await direct.ExisteAsync("mid.1"));
            await direct.ConcluirAsync(m.Id, "recebida", null);
            Assert.Equal("oi", Assert.Single(await direct.HistoricoAsync(dm.TelefoneChave)).Texto);
            await direct.TrocarPessoaAsync(dm.Id, "90000000000000000002");
            await repo.EncerrarAsync(dm.Id, DateTime.UtcNow);
            Assert.NotNull(await direct.EncerradaEmAsync("90000000000000000002"));

            await cx.ExecuteAsync(Sql("rollback", "20270110_03_atendimento_zippy_instagram.down.sql"));
            await cx.ExecuteAsync(Sql("rollback", "20270110_01_atendimento_zippy.down.sql"));
            Assert.Null(await repo.ConfigAsync());
        }
        finally
        {
            await raiz.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }
}
