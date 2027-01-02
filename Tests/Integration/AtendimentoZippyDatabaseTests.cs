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
CREATE TABLE canal_whatsapp (id uuid PRIMARY KEY, numero_e164 text, nome text, status text, central boolean, teste boolean, id_estabelecimento uuid);
CREATE TABLE compra_zippy (compra uuid PRIMARY KEY, demonstracao_compra uuid);
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, nome_fantasia text);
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
            // Uma conversa de antes continua sendo da loja da Zippy, e as 24 h contam da ultima mensagem dela.
            await cx.ExecuteAsync("INSERT INTO atendimento_zippy_conversa (id, id_canal, telefone_chave, telefone_e164, origem, ultima_mensagem_em) VALUES (@Id, @Canal, 'antiga', '+55', 'x', NOW() - INTERVAL '3 days')", new { Id = Guid.NewGuid(), Canal = Guid.NewGuid() });
            Assert.Null(await repo.ConfigDoCanalAsync(Guid.NewGuid())); // sem a tabela nova, o numero de outra loja segue como hoje
            foreach (var _ in new[] { 1, 2 }) await cx.ExecuteAsync(Sql("20270203_01_interessados_por_loja.sql"));
            await cx.ExecuteAsync(Sql("20270203_02_interessados_por_loja_verify.sql"));
            Assert.Null(Assert.Single(await repo.ListarAsync(null)).LojaId);
            Assert.True(await cx.ExecuteScalarAsync<bool>("SELECT ultima_do_cliente_em < NOW() - INTERVAL '2 days' FROM atendimento_zippy_conversa"));
            await cx.ExecuteAsync("DELETE FROM atendimento_zippy_conversa");

            Guid canal = Guid.NewGuid(), lead = Guid.NewGuid(), canalA = Guid.NewGuid(), lojaA = Guid.NewGuid(), lojaB = Guid.NewGuid();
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
            Assert.Equal("Quer ver funcionando", Assert.Single(await repo.ListarAsync(null)).Atencao);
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
                RegrasZippy.Aplicar(c, RegrasZippy.Decidir(new ConfigZippy(), c, texto, () => null), DateTime.UtcNow);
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
            var mensagens = await repo.MensagensAsync(nova);
            Assert.Equal(new[] { true, false }, mensagens.Select(m => m.Automatica));

            await cx.ExecuteAsync("INSERT INTO canal_whatsapp VALUES (@canal, '+5534900000042', 'Zippy', 'ativo', FALSE, TRUE, NULL), (@o, '+5534900000001', 'Loja', 'ativo', FALSE, FALSE, @lojaA)", new { canal, o = canalA, lojaA });
            Assert.Equal(canal, Assert.Single(await repo.NumerosAsync()).CanalId);
            Assert.Equal(canalA, Assert.Single(await repo.NumerosDaLojaAsync(lojaA)).CanalId);
            Assert.Empty(await repo.NumerosDaLojaAsync(lojaB));
            await PorLojaAsync(repo, cx, canalA, lojaA, lojaB);
            await VinteEQuatroHorasAsync(repo, cx, canal);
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

            await cx.ExecuteAsync(Sql("rollback", "20270203_01_interessados_por_loja.down.sql"));
            Assert.False(await cx.ExecuteScalarAsync<bool>("SELECT to_regclass('atendimento_zippyclick_config') IS NOT NULL"));
            await cx.ExecuteAsync(Sql("rollback", "20270110_03_atendimento_zippy_instagram.down.sql"));
            await cx.ExecuteAsync(Sql("rollback", "20270110_01_atendimento_zippy.down.sql"));
            Assert.Null(await repo.ConfigAsync());
        }
        finally
        {
            await raiz.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }

    private static ConversaZippy Nova(Guid canal, string pessoa, Guid? loja = null, string estado = EstadoZippy.Robo, string etapa = EtapaZippy.Conversa, string? atencao = null) => new()
    {
        Id = Guid.NewGuid(), LojaId = loja, CanalId = canal, TelefoneChave = pessoa, TelefoneE164 = "+55", Origem = "x", Estado = estado, Etapa = etapa, Atencao = atencao,
        CriadoEm = DateTime.UtcNow, UltimaMensagemEm = DateTime.UtcNow
    };

    /// <summary>Configuracao, conversas e mensagens de uma loja nunca aparecem para a outra nem para a Zippy.</summary>
    private static async Task PorLojaAsync(AtendimentoZippyRepositorio repo, NpgsqlConnection cx, Guid canalA, Guid lojaA, Guid lojaB)
    {
        var a = (await repo.ConfigDaLojaAsync(lojaA))!;
        Assert.Equal((false, lojaA), (a.Ligado, a.LojaId!.Value)); // nasce desligada
        (a.Ligado, a.CanalId) = (true, canalA);
        await repo.SalvarConfigAsync(a, 7);
        await repo.SalvarConfigAsync(a, 7);
        Assert.Equal(lojaA, (await repo.ConfigDoCanalAsync(canalA))!.LojaId);
        Assert.Null((await repo.ConfigAsync())!.LojaId);
        await Assert.ThrowsAsync<PostgresException>(() => repo.SalvarConfigAsync(new ConfigZippy { LojaId = lojaB, CanalId = canalA }, 7));

        await cx.ExecuteAsync("INSERT INTO gestao_mensagem VALUES (@Id, 'entrada', @canalA, 'p1', 'de outro dono do numero', 'recebida', NULL, NOW() - INTERVAL '9 days'), (@Id2, 'entrada', @canalA, 'p1', 'oi', 'recebida', NULL, NOW())",
            new { Id = Guid.NewGuid(), Id2 = Guid.NewGuid(), canalA });
        var antes = (await repo.ListarAsync(null)).Count;
        var c = await repo.AbrirAsync(Nova(canalA, "p1", lojaA));
        Assert.Equal(c.Id, Assert.Single(await repo.ListarAsync(lojaA)).Id);
        Assert.Empty(await repo.ListarAsync(lojaB));
        Assert.Equal(antes, (await repo.ListarAsync(null)).Count);
        Assert.Null(await repo.UltimaAsync(canalA, "p1", lojaB));
        Assert.Equal("oi", Assert.Single(await repo.MensagensAsync(c)).Texto);
    }

    /// <summary>So encerra quem nao espera ninguem; quem espera vira aviso, uma vez; quem volta reencontra a mesma conversa.</summary>
    private static async Task VinteEQuatroHorasAsync(AtendimentoZippyRepositorio repo, NpgsqlConnection cx, Guid canal)
    {
        var agora = DateTime.UtcNow;
        async Task<Guid> Parada(string pessoa, string estado = EstadoZippy.Robo, string etapa = EtapaZippy.Conversa, string? atencao = null, int horas = 25)
        {
            var c = await repo.AbrirAsync(Nova(canal, pessoa, null, estado, etapa, atencao));
            await repo.TocarAsync(c.Id, agora.AddHours(-horas));
            return c.Id;
        }
        Task<(int, int)> Passar() => repo.EncerrarParadasAsync(agora, agora - RegrasZippy.FimDaConversa);
        async Task<ConversaZippy> Ler(Guid id) => (await repo.ObterAsync(id))!;

        var robo = await Parada("robo", etapa: EtapaZippy.Vende);
        var informada = await Parada("informada", atencao: RegrasZippy.DemoCriada);
        var recente = await Parada("recente", horas: 23);
        var respondida = await Parada("respondida", EstadoZippy.Humano, EtapaZippy.Assumida);
        var esperando = await Parada("esperando", EstadoZippy.Humano, EtapaZippy.Fim, "Quer falar com uma pessoa");
        var semResposta = await Parada("sem-resposta", EstadoZippy.Humano, EtapaZippy.Assumida, RegrasZippy.SemResposta);
        var vista = await Parada("vista", EstadoZippy.Humano, EtapaZippy.Fim);
        var naoEnviada = await Parada("nao-enviada", atencao: RegrasZippy.NaoEnviada);
        // A equipe respondeu agora, mas a ultima mensagem do CLIENTE e que conta.
        await repo.AssumirAsync(respondida, agora);

        Assert.Equal((3, 4), await Passar());
        foreach (var id in new[] { robo, informada, respondida }) Assert.NotNull((await Ler(id)).EncerradaEm);
        foreach (var id in new[] { recente, esperando, semResposta, vista, naoEnviada }) Assert.Null((await Ler(id)).EncerradaEm);
        Assert.Equal(RegrasZippy.Esperando + " · Quer falar com uma pessoa", (await Ler(esperando)).Atencao);
        Assert.Equal(RegrasZippy.Esperando, (await Ler(vista)).Atencao);
        Assert.Equal((0, 0), await Passar()); // avisa uma vez so

        // O cliente cobrou de novo: outro aviso so depois de mais 24 h.
        await repo.TocarAsync(esperando, agora);
        Assert.Equal((0, 0), await Passar());
        // A equipe respondeu: a espera acabou e ela pode encerrar.
        await repo.AssumirAsync(naoEnviada, agora);
        Assert.Equal((1, 0), await Passar());

        var desde = agora - RegrasZippy.Parada;
        Task<ConversaZippy?> Voltar(string pessoa) => repo.ReabrirAsync(canal, pessoa, null, agora, desde);
        var voltou = (await Voltar("robo"))!;
        Assert.Equal((robo, EstadoZippy.Robo, EtapaZippy.Vende, (DateTime?)null), (voltou.Id, voltou.Estado, voltou.Etapa, voltou.EncerradaEm));
        Assert.Equal((respondida, EstadoZippy.Humano), ((await Voltar("respondida"))!.Id, (await Ler(respondida)).Estado));
        Assert.Equal((0, 0), await Passar());
        // Encerrada por alguem, ou parada ha mais de 7 dias, nao volta sozinha.
        await repo.EncerrarAsync(robo, agora);
        Assert.Null(await Voltar("robo"));
        await cx.ExecuteAsync("UPDATE atendimento_zippy_conversa SET ultima_mensagem_em = NOW() - INTERVAL '8 days' WHERE id = @informada", new { informada });
        Assert.Null(await Voltar("informada"));

        // Pedido do link da compra: aparece dentro da janela, e so uma chamada pega.
        await repo.AvisarAsync(recente, RegrasZippy.PediuLink);
        Assert.Equal(recente, Assert.Single(await repo.PediramLinkAsync(agora.AddHours(-24))).Id);
        Assert.Empty(await repo.PediramLinkAsync(agora.AddHours(-1)));
        Assert.True(await repo.PegarPedidoDeLinkAsync(recente, RegrasZippy.LinkEnviado));
        Assert.False(await repo.PegarPedidoDeLinkAsync(recente, RegrasZippy.LinkEnviado));
        Assert.Equal((RegrasZippy.LinkEnviado, 0), ((await Ler(recente)).Atencao, (await repo.PediramLinkAsync(agora.AddHours(-24))).Count));

        await repo.GuardarDemonstracaoAsync(recente, "DEMO1");
        Assert.Equal(("DEMO1", RegrasZippy.DemoCriada), ((await Ler(recente)).DemonstracaoCodigo, (await Ler(recente)).Atencao));
        await repo.GuardarDemonstracaoAsync(recente, null);
        Assert.Null((await Ler(recente)).DemonstracaoCodigo);
        Guid compra = Guid.NewGuid(), loja = Guid.NewGuid();
        await cx.ExecuteAsync("INSERT INTO compra_zippy VALUES (@compra, NULL); INSERT INTO estabelecimentos VALUES (@loja, 'x')", new { compra, loja });
        Assert.False(await repo.DemonstracaoCompradaAsync(compra));
        await cx.ExecuteAsync("UPDATE compra_zippy SET demonstracao_compra = @Id", new { Id = Guid.NewGuid() });
        Assert.True(await repo.DemonstracaoCompradaAsync(compra));
        await repo.NomearLojaAsync(loja, "Burger");
        Assert.Equal("Burger", await cx.ExecuteScalarAsync<string>("SELECT nome_fantasia FROM estabelecimentos WHERE id = @loja", new { loja }));
    }
}
