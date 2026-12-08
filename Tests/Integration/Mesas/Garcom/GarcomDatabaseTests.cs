using APIBack.Mesas.Garcom;
using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Pedidos;
using APIBack.Mesas.Planta;
using APIBack.Mesas.Sessao;
using APIBack.Tests.Unit.Mesas.Planta;
using Dapper;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration.Mesas.Garcom;

/// <summary>App do garçom (P12) num schema isolado do PostgreSQL local: resumo e quem recebe o push. Rafa e Lia são garçons com ponto; Marina é gerente.</summary>
public sealed class GarcomDatabaseTests
{
    private static Guid K() => Guid.NewGuid();

    [DeliveryDatabaseFact]
    public async Task Resumo_traz_chamado_colegas_feitos_e_so_o_que_e_dele()
    {
        await using var db = await Database.Create();
        var (m1, m2) = (db.Mesa("1"), db.Mesa("2"));
        await db.Abrir(db.Rafa, m1, db.RafaPessoa);
        await db.Abrir(db.Lia, m2, db.LiaPessoa);
        var ch = await db.Sessao.ChamarGarcomAsync(db.Gerente, new(K(), m1, null, null, "Guardanapo"), default);
        await db.Sessao.ChamarGarcomAsync(db.Gerente, new(K(), m2, null, null, "Gelo"), default);

        var r = await db.Garcom.ResumoAsync(db.Rafa, default);
        Assert.Equal(db.RafaPessoa, r.PessoaId);
        Assert.Equal("Guardanapo", Assert.Single(r.Chamados).Motivo);
        Assert.Equal(m1, Assert.Single(r.Mesas).MesaId);
        Assert.Equal(new[] { "Lia Souza", "Marina Alves" }, r.Colegas.Select(c => c.Nome));
        Assert.Equal(1, r.Colegas[0].Mesas);
        Assert.Equal(0, r.Feitos.Total);
        Assert.Equal(1, r.Feitos.MesasAtendidas);
        Assert.Equal(2, (await db.Garcom.ResumoAsync(db.Gerente, default)).Chamados.Count);

        await db.Sessao.CaminhoChamadoAsync(db.Rafa, new(K(), ch.ChamadoId, null), default);
        Assert.True((await db.Garcom.ResumoAsync(db.Rafa, default)).Chamados.Single().ACaminhoMeu);
        await db.Sessao.AtenderChamadoAsync(db.Rafa, new(K(), ch.ChamadoId, null), default);
        var depois = await db.Garcom.ResumoAsync(db.Rafa, default);
        Assert.Empty(depois.Chamados);
        Assert.Equal(1, depois.Feitos.Total);
        Assert.StartsWith("Atendeu chamado", depois.Feitos.Ultimos[0].Texto);

        // Conta pedida e mesa para limpar continuam dele depois de encerrar.
        await db.Sessao.PedirContaAsync(db.Rafa, new(K(), m1, await db.Versao(m1)), default);
        Assert.NotNull((await db.Garcom.ResumoAsync(db.Rafa, default)).Mesas.Single().ContaPedidaEm);
        await db.Sessao.EncerrarAsync(db.Gerente, new(K(), m1, await db.Versao(m1), null, null), default);
        var limpar = Assert.Single((await db.Garcom.ResumoAsync(db.Rafa, default)).Mesas);
        Assert.Equal(db.RafaPessoa, limpar.LimparGarcomId);
        Assert.NotNull(limpar.LimparDesde);
        Assert.DoesNotContain((await db.Garcom.ResumoAsync(db.Lia, default)).Mesas, x => x.MesaId == m1);

        // Media para levar só conta prato que ele entregou.
        await db.Execute("UPDATE gestao_ponto SET saida = NOW() WHERE pessoa_id = @p", new { p = db.LiaPessoa });
        Assert.Equal(new[] { "Marina Alves" }, (await db.Garcom.ResumoAsync(db.Rafa, default)).Colegas.Select(c => c.Nome));
    }

    [DeliveryDatabaseFact]
    public async Task Push_do_prato_pronto_vai_so_para_quem_leva_com_ponto_e_uma_vez()
    {
        await using var db = await Database.Create();
        var m1 = db.Mesa("1");
        await db.Abrir(db.Rafa, m1, db.RafaPessoa);
        var item = (await db.Pedidos.LancarAsync(db.Rafa, new(K(), m1, new[] { new ItemNovo(db.Picanha, 1, null, null, null, null, null, null) }, null, null, null, null), default)).ItemIds[0];
        await db.Push.RegistrarAsync(db.Rafa, new("ExponentPushToken[rafa0000000]", null, null, new[] { "chamado", "inventado" }), default);
        await db.Push.RegistrarAsync(db.Lia, new("ExponentPushToken[lia00000000]", null, null, null), default);
        var aviso = new GarcomAvisoPush(db.A, "pronto", item, m1, db.RafaPessoa);
        Assert.Null(await db.Push.MontarAsync(aviso, default));                       // ainda no fogo

        await db.Pedidos.MarcarItemProntoAsync(db.Gerente, new(K(), item, null), default);
        Assert.Contains(db.Avisos, a => a is { Tipo: "pronto" } && a.Id == item && a.GarcomId == db.RafaPessoa);
        var envio = await db.Push.MontarAsync(aviso, default);
        Assert.Equal("Mesa 1: picanha pronto", envio!.Titulo);
        var destino = Assert.Single(envio.Destinos);
        Assert.Equal("ExponentPushToken[rafa0000000]", destino.Token);
        Assert.Equal(new[] { "chamado" }, destino.SemVibrar);

        // Em pausa o prato não chega; o chamado chega.
        var ponto = await db.Escalar<Guid>("SELECT id FROM gestao_ponto WHERE pessoa_id = @p", new { p = db.RafaPessoa });
        await db.Execute("INSERT INTO gestao_ponto_pausa VALUES (gen_random_uuid(), @ponto, NOW(), NULL)", new { ponto });
        Assert.Null(await db.Push.MontarAsync(aviso, default));
        var ch = await db.Sessao.ChamarGarcomAsync(db.Gerente, new(K(), m1, null, null, "Gelo"), default);
        Assert.Equal("Gelo", (await db.Push.MontarAsync(new(db.A, "chamado", ch.ChamadoId, m1, db.RafaPessoa), default))!.Texto);
        await db.Execute("UPDATE gestao_ponto_pausa SET fim = NOW()");

        // Já pegou: não avisa de novo. Sem garçom: ninguém recebe. Sem ponto: ninguém recebe.
        await db.Pedidos.PegarPratoAsync(db.Rafa, new(K(), item, null, null, null, null), default);
        Assert.Null(await db.Push.MontarAsync(aviso, default));
        Assert.Null(await db.Push.MontarAsync(aviso with { GarcomId = null }, default));
        await db.Execute("UPDATE gestao_ponto SET saida = NOW()");
        Assert.Null(await db.Push.MontarAsync(new(db.A, "conta", m1, m1, db.RafaPessoa), default));
    }

    [DeliveryDatabaseFact]
    public async Task Aparelho_tem_um_dono_e_so_o_dono_tira()
    {
        await using var db = await Database.Create();
        const string token = "ExponentPushToken[compartilhado]";
        await db.Push.RegistrarAsync(db.Rafa, new(token, null, null, null), default);
        await db.Push.RegistrarAsync(db.Lia, new(token, null, null, null), default);   // trocou de garçom no mesmo celular
        Assert.Equal(db.LiaPessoa, await db.Escalar<Guid>("SELECT pessoa_id FROM mesa_push_aparelho WHERE token = @token", new { token }));
        await db.Push.SairAsync(db.Rafa, new(token, null), default);
        Assert.Equal(1, await db.Escalar<int>("SELECT count(*)::int FROM mesa_push_aparelho"));
        await db.Push.SairAsync(db.Lia, new(token, null), default);
        Assert.Equal(0, await db.Escalar<int>("SELECT count(*)::int FROM mesa_push_aparelho"));
        var estranho = await Assert.ThrowsAsync<MesasException>(() => db.Push.RegistrarAsync(db.Gerente, new(token, null, null, null), default));
        Assert.Equal("SEM_PERMISSAO", estranho.Codigo);
    }

    private sealed class TempoRealFalso(List<GarcomAvisoPush> avisos) : IMesasTempoReal, IPlantaTempoReal, ICozinhaTempoReal
    {
        public Task MesaMudou(Guid loja, Guid mesaId, int versao) => Task.CompletedTask;
        public Task SalaoMudou(Guid loja, int versaoPlanta) => Task.CompletedTask;
        public Task PendenciasMudou(Guid loja, string tipo, Guid? garcomId) => Task.CompletedTask;
        public Task Aviso(Guid loja, string tipo, Guid id, Guid? mesaId, Guid? garcomId) { avisos.Add(new(loja, tipo, id, mesaId, garcomId)); return Task.CompletedTask; }
        public Task SolicitacaoMudou(Guid loja, Guid id, string estado) => Task.CompletedTask;
        public Task CozinhaMudou(Guid loja, IEnumerable<string> estacaoIds, Guid? pedidoId) => Task.CompletedTask;
    }

    [DeliveryDatabaseFact]
    public async Task Cardapio_do_garcom_e_itens_da_mesa_com_a_conta_de_cada_um()
    {
        await using var db = await Database.Create();
        var (bebidas, chope, ponto) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await db.Execute("""
            ALTER TABLE cardapio_categoria ADD COLUMN emoji text, ADD COLUMN imagem_url text, ADD COLUMN ordem int NOT NULL DEFAULT 0,
              ADD COLUMN ativo boolean NOT NULL DEFAULT true, ADD COLUMN deleted_at timestamptz;
            ALTER TABLE cardapio_produto ADD COLUMN descricao text, ADD COLUMN descricao_curta text, ADD COLUMN ordem int NOT NULL DEFAULT 0;
            CREATE TABLE cardapio_grupo_adicional (id uuid PRIMARY KEY, id_estabelecimento uuid, nome text, min_selecionados int, max_selecionados int,
              ordem int DEFAULT 0, ativo boolean DEFAULT true, deleted_at timestamptz);
            CREATE TABLE cardapio_grupo_adicional_item (id uuid PRIMARY KEY, id_grupo uuid, nome text, preco numeric(10,2) DEFAULT 0, ordem int DEFAULT 0,
              ativo boolean DEFAULT true);
            CREATE TABLE cardapio_produto_grupo (id_produto uuid, id_grupo uuid, ordem int);
            INSERT INTO cardapio_categoria (id, id_estabelecimento, nome, slug) VALUES (@bebidas, @A, 'Bebidas', 'bebidas');
            INSERT INTO cardapio_produto (id, id_estabelecimento, categoria_id, nome, preco_base) VALUES (@chope, @A, @bebidas, 'Chope', 14.90);
            INSERT INTO cardapio_grupo_adicional (id, id_estabelecimento, nome, min_selecionados, max_selecionados) VALUES (@ponto, @A, 'Ponto da carne', 1, 1);
            INSERT INTO cardapio_grupo_adicional_item (id, id_grupo, nome, ordem) VALUES (gen_random_uuid(), @ponto, 'Ao ponto', 1),
              (gen_random_uuid(), @ponto, 'Bem passada', 2);
            INSERT INTO cardapio_produto_grupo VALUES (@picanha, @ponto, 1);
            """, new { bebidas, db.A, chope, ponto, picanha = db.Picanha });
        var m1 = db.Mesa("1");
        await db.Abrir(db.Rafa, m1, db.RafaPessoa);
        var lucas = await db.Sessao.IncluirPessoaAsync(db.Rafa, new(K(), m1, "Lucas", null, null, null, null, null), default);
        var req = new LancarPedidoRequest(K(), m1, new[]
        {
            new ItemNovo(db.Picanha, 2, "Ao ponto", "castanha", null, new[] { lucas.ComandaId!.Value }, null, null),
            new ItemNovo(chope, 2, null, null, null, null, null, null)
        }, null, null, null, null);
        var um = await db.Pedidos.LancarAsync(db.Rafa, req, default);
        Assert.Equal(um.PedidoId, (await db.Pedidos.LancarAsync(db.Rafa, req, default)).PedidoId);   // a rede voltou e reenviou: não duplica

        var servico = new GarcomCardapioService(db.Source);
        var mesa = await servico.ItensAsync(db.Lia, m1, default);
        Assert.Equal(2, mesa.Itens.Count);
        var picanha = mesa.Itens.Single(i => i.ProdutoId == db.Picanha);
        Assert.Equal(new[] { lucas.ComandaId!.Value }, picanha.ComandaIds);
        Assert.Equal(("castanha", 89.90m, false), (picanha.Alergia, picanha.Preco, picanha.Bebida));
        Assert.True(mesa.Itens.Single(i => i.ProdutoId == chope).Bebida);
        Assert.Empty((await servico.ItensAsync(db.Rafa, db.Mesa("2"), default)).Itens);

        var card = await servico.CardapioAsync(db.Rafa, default);
        Assert.Equal(new[] { "outro:True", "principal:False" }, card.Categorias.Select(c => $"{c.Tipo}:{c.Bebida}").Order());
        var p = card.Produtos.Single(x => x.Id == db.Picanha);
        Assert.Equal((2m, false, "Ponto da carne", 1), (p.PedidosHoje, p.Acabou, p.Grupos.Single().Nome, p.Grupos.Single().Min));
        Assert.Equal(("gerente", "motivo", "sozinho"),
            (card.Autonomia.Regras["cortesia"], card.Autonomia.Regras["cancelarAntes"], card.Autonomia.Regras["itemPessoa"]));
        await db.Execute("UPDATE cardapio_produto SET disponivel = false WHERE id = @chope", new { chope });
        Assert.True((await servico.CardapioAsync(db.Rafa, default)).Produtos.Single(x => x.Id == chope).Acabou);

        // Cortesia do garçom: pede o gerente, marca o item e não muda nada.
        var versao = await db.Versao(m1);
        Assert.Equal("AGUARDANDO_GERENTE", (await Assert.ThrowsAsync<MesasException>(
            () => db.Pedidos.CortesiaAsync(db.Rafa, new(K(), picanha.Id, versao, "Demorou"), default))).Codigo);
        picanha = (await servico.ItensAsync(db.Rafa, m1, default)).Itens.Single(i => i.ProdutoId == db.Picanha);
        Assert.Equal((true, false), (picanha.EsperandoGerente, picanha.Cortesia));
    }

    [DeliveryDatabaseFact]
    public async Task Cada_item_vai_ao_gerente_e_repetir_o_mesmo_nao_duplica()
    {
        await using var db = await Database.Create();
        var m1 = db.Mesa("1");
        await db.Abrir(db.Rafa, m1, db.RafaPessoa);
        var um = new ItemNovo(db.Picanha, 1, null, null, null, null, null, null);
        var itens = (await db.Pedidos.LancarAsync(db.Rafa, new(K(), m1, new[] { um, um }, null, null, null, null), default)).ItemIds;
        var versao = await db.Versao(m1);
        async Task<int> Pedir(Guid item, string motivo)
        {
            Assert.Equal("AGUARDANDO_GERENTE", (await Assert.ThrowsAsync<MesasException>(
                () => db.Pedidos.CortesiaAsync(db.Rafa, new(K(), item, versao, motivo), default))).Codigo);
            return await db.Escalar<int>("SELECT count(*)::int FROM mesa_solicitacao WHERE estado = 'pendente'");
        }

        Assert.Equal(1, await Pedir(itens[0], "Demorou"));
        Assert.Equal(2, await Pedir(itens[1], "Demorou"));           // outro item = outro pedido ao gerente
        Assert.Equal(2, await Pedir(itens[0], "Outro motivo"));      // o mesmo item de novo = o mesmo pedido
        Assert.Equal(2, await db.Escalar<int>("SELECT count(DISTINCT item_id)::int FROM mesa_solicitacao WHERE estado = 'pendente'"));
        Assert.All((await new GarcomCardapioService(db.Source).ItensAsync(db.Rafa, m1, default)).Itens, i => Assert.True(i.EsperandoGerente));

        // Cancelar depois que a cozinha começou segue a mesma regra.
        foreach (var i in itens) await db.Pedidos.AvancarEtapaAsync(db.Gerente, new(K(), i, null), default);
        foreach (var i in itens)
            Assert.Equal("AGUARDANDO_GERENTE", (await Assert.ThrowsAsync<MesasException>(
                () => db.Pedidos.CancelarItemAsync(db.Rafa, new(K(), i, "Cliente desistiu"), default))).Codigo);
        Assert.Equal(4, await db.Escalar<int>("SELECT count(*)::int FROM mesa_solicitacao WHERE estado = 'pendente'"));
    }

    private sealed class Database : IAsyncDisposable
    {
        public NpgsqlDataSource Source { get; private set; } = null!;
        public SessaoService Sessao { get; private set; } = null!;
        public PedidosService Pedidos { get; private set; } = null!;
        public GarcomService Garcom { get; private set; } = null!;
        public GarcomPushService Push { get; private set; } = null!;
        public List<GarcomAvisoPush> Avisos { get; } = new();
        public Guid A { get; } = Guid.NewGuid();
        public Guid RafaPessoa { get; } = Guid.NewGuid();
        public Guid LiaPessoa { get; } = Guid.NewGuid();
        public Guid Picanha { get; } = Guid.NewGuid();
        public MesasContexto Gerente => new(A, 10, MesasPermissoes.PapelGerente);
        public MesasContexto Rafa => new(A, 30, MesasPermissoes.PapelGarcom);
        public MesasContexto Lia => new(A, 40, MesasPermissoes.PapelGarcom);
        private readonly Dictionary<string, Guid> _mesas = new();
        private readonly string _schema = "mesas_garcom_" + Guid.NewGuid().ToString("N");
        private string _base = "";

        public Guid Mesa(string numero) => _mesas[numero];

        public static async Task<Database> Create()
        {
            DefaultTypeMap.MatchNamesWithUnderscores = true;
            var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
            if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
            var db = new Database { _base = options.ConnectionString };
            await using (var cx = new NpgsqlConnection(db._base)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {db._schema}"); }
            options.SearchPath = db._schema;
            db.Source = NpgsqlDataSource.Create(options.ConnectionString);
            var tempo = new TempoRealFalso(db.Avisos);
            var comandos = new MesasComandos(db.Source, tempo);
            db.Sessao = new SessaoService(comandos, new IMesasSessaoGancho[] { new PedidosSessaoGancho(tempo) });
            db.Pedidos = new PedidosService(db.Source, comandos, tempo);
            db.Garcom = new GarcomService(db.Source);
            db.Push = new GarcomPushService(db.Source);
            await db.Execute("""
                CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, nome_fantasia text, modulos_ativos text[], situacao_comercial text NOT NULL DEFAULT 'ativo');
                CREATE TABLE usuario (id integer PRIMARY KEY, nome text);
                CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
                CREATE TABLE gestao_pessoas (id uuid PRIMARY KEY, estabelecimento_id uuid NOT NULL REFERENCES estabelecimentos (id),
                  nome varchar(120) NOT NULL, funcao varchar(60) NOT NULL DEFAULT '', vinculo varchar(12) NOT NULL,
                  usuario_id integer REFERENCES usuario (id), ativo boolean NOT NULL DEFAULT true,
                  atualizado_por integer, atualizado_em timestamptz NOT NULL DEFAULT now());
                CREATE TABLE gestao_ponto (id uuid PRIMARY KEY, estabelecimento_id uuid NOT NULL, pessoa_id uuid NOT NULL,
                  entrada timestamptz NOT NULL, saida timestamptz NULL);
                CREATE TABLE gestao_ponto_pausa (id uuid PRIMARY KEY, ponto_id uuid NOT NULL, inicio timestamptz NOT NULL, fim timestamptz NULL);
                CREATE TABLE cardapio_categoria (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, nome text NOT NULL, slug text NOT NULL);
                CREATE TABLE cardapio_produto (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, categoria_id uuid NOT NULL REFERENCES cardapio_categoria (id),
                  nome text NOT NULL, preco_base numeric(10,2) NOT NULL, imagem_url text, ativo boolean NOT NULL DEFAULT true,
                  disponivel boolean NOT NULL DEFAULT true, deleted_at timestamptz);
                CREATE FUNCTION gestao_bloqueia_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'imutavel'; END $$;
                CREATE FUNCTION gestao_bloqueia_exclusao() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'sem exclusao'; END $$;
                INSERT INTO estabelecimentos VALUES (@A, 'Loja A', ARRAY['MESAS']);
                INSERT INTO usuario VALUES (10, 'Ana Gerente'), (30, 'Rafa Lima'), (40, 'Lia Souza'), (60, 'Marina Alves');
                """, new { db.A });
            Dapper.SqlMapper.AddTypeHandler(new APIBack.Infrastructure.DateOnlyTypeHandler()); // registrado pela API na subida
            // Mesa nova só abre com a loja aberta: loja de teste aberta o dia todo.
            await db.Execute("""
                ALTER TABLE estabelecimentos ADD COLUMN aceita_pedidos boolean DEFAULT true, ADD COLUMN timezone_iana text DEFAULT 'America/Sao_Paulo';
                CREATE TABLE estabelecimento_horario (estabelecimento_id uuid, dia_semana smallint, fechado bool, abre_as time, fecha_as time);
                CREATE TABLE estabelecimento_horario_especial (estabelecimento_id uuid, data date, fechado bool, abre_as time, fecha_as time, motivo text);
                INSERT INTO estabelecimento_horario SELECT e.id, dia, false, TIME '00:00', TIME '23:59:59' FROM estabelecimentos e, generate_series(0, 6) dia;
                """);
            foreach (var arquivo in new[] { "20261203_03_mesas_nucleo.sql", "20261205_05_mesas_planta.sql", "20261206_01_mesas_sessao.sql",
                         "20261207_01_mesas_pedidos.sql", "20261227_01_mesas_item_adicionais.sql", "20261218_01_mesas_push_garcom.sql", "20261218_01_mesas_push_garcom.sql" })
                await db.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", arquivo)));
            var pratos = Guid.NewGuid();
            await db.Execute("""
                INSERT INTO gestao_pessoas (id, estabelecimento_id, nome, vinculo, usuario_id, funcao_codigo) VALUES
                  (@rafa, @A, 'Rafa Lima', 'clt', 30, 'garcom'), (@lia, @A, 'Lia Souza', 'clt', 40, 'garcom'),
                  (@marina, @A, 'Marina Alves', 'clt', 60, 'gerente_salao');
                INSERT INTO gestao_ponto SELECT gen_random_uuid(), @A, id, NOW() - INTERVAL '1 hour', NULL FROM gestao_pessoas;
                INSERT INTO cardapio_categoria VALUES (@pratos, @A, 'Pratos principais', 'pratos-principais');
                INSERT INTO cardapio_produto (id, id_estabelecimento, categoria_id, nome, preco_base) VALUES (@picanha, @A, @pratos, 'Picanha', 89.90);
                INSERT INTO mesas_config (estabelecimento_id, ativo, dados) VALUES (@A, true, '{}');
                """, new { db.A, rafa = db.RafaPessoa, lia = db.LiaPessoa, marina = Guid.NewGuid(), pratos, picanha = db.Picanha });
            var planta = new PlantaService(db.Source, tempo);
            var salvo = await planta.SalvarRascunhoAsync(db.Gerente, new(null, PlantaRegrasTests.Planta(), null), default);
            await planta.PublicarAsync(db.Gerente, new(null, salvo.VersaoRascunho), default);
            await using var c = await db.Source.OpenConnectionAsync();
            foreach (var (numero, id) in await c.QueryAsync<(string, Guid)>("SELECT numero, id FROM mesa")) db._mesas[numero] = id;
            return db;
        }

        public async Task Abrir(MesasContexto ctx, Guid mesa, Guid garcom) =>
            await Sessao.AbrirMesaAsync(ctx, new(K(), mesa, await Versao(mesa), 2, garcom, null, null, null, null), default);

        public Task<int> Versao(Guid mesa) => Escalar<int>("SELECT versao FROM mesa_estado WHERE mesa_id = @mesa", new { mesa });

        public async Task<T> Escalar<T>(string sql, object? args = null)
        {
            await using var cx = await Source.OpenConnectionAsync();
            return await cx.ExecuteScalarAsync<T>(sql, args) ?? throw new InvalidOperationException("Sem resultado: " + sql);
        }

        public async Task Execute(string sql, object? args = null) { await using var cx = await Source.OpenConnectionAsync(); await cx.ExecuteAsync(sql, args); }

        public async ValueTask DisposeAsync()
        {
            await Source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base); await cx.OpenAsync(); await cx.ExecuteAsync($"DROP SCHEMA {_schema} CASCADE");
        }
    }
}
