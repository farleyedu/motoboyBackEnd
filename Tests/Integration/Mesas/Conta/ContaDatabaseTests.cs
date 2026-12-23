using APIBack.Acontecimentos;
using APIBack.Hubs;
using APIBack.Mesas.Conta;
using APIBack.Mesas.Ganhos;
using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Pedidos;
using APIBack.Mesas.Planta;
using APIBack.Mesas.Ponte;
using APIBack.Mesas.Sessao;
using APIBack.Tests.Unit.Mesas.Planta;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration.Mesas.Conta;

/// <summary>
/// Conta, pagamentos, estorno e a ponte para o Caixa (P14) num schema isolado do PostgreSQL local. Rafa é garçom com ponto; Ana é gerente.
/// Cardápio: Picanha 89,90 (cozinha) e Chope 12 (bar). Serviço 10% ligado. Sem o livro da Gestão: a venda do Caixa no-opa; o pedido salão é criado.
/// </summary>
public sealed class ContaDatabaseTests
{
    [DeliveryDatabaseFact]
    public async Task Pagar_parcial_encerrar_gera_um_pedido_salao_fora_do_delivery()
    {
        await using var db = await Database.Create();
        var mesa = db.Mesa("1");
        await db.Abrir(mesa);
        await db.Lancar(mesa, db.Picanha, db.Chope);               // 101,90 + 10% = 112,09

        var conta = await db.Conta.ContaAsync(db.Rafa, mesa, default);
        Assert.Equal(101.90m, conta.Subtotal);
        Assert.Equal(112.09m, conta.Total);

        await db.Conta.PagarAsync(db.Rafa, new(Guid.NewGuid(), mesa, null, 50m, "dinheiro", null, null, null, null), default);
        Assert.Equal(62.09m, (await db.Conta.ContaAsync(db.Rafa, mesa, default)).Falta);
        await db.Conta.PagarAsync(db.Rafa, new(Guid.NewGuid(), mesa, null, null, "pix", null, null, null, null), default);  // paga o resto
        Assert.Equal(0m, (await db.Conta.ContaAsync(db.Rafa, mesa, default)).Falta);

        var encerrar = new EncerrarRequest(Guid.NewGuid(), mesa, await db.Versao(mesa), null, null);
        await db.Sessao.EncerrarAsync(db.Rafa, encerrar, default);

        // Um pedido salão, concluído, com os dois itens.
        Assert.Equal(1, await db.Escalar<int>("SELECT COUNT(*) FROM pedido WHERE modalidade = 'salao' AND origem = 'salao'"));
        var pedido = await db.Escalar<int>("SELECT id FROM pedido WHERE modalidade = 'salao'");
        Assert.Equal((int)APIBack.Model.Enum.StatusPedido.Concluido, await db.Escalar<int>("SELECT status_pedido FROM pedido WHERE id = @id", new { id = pedido }));
        Assert.Equal(2, await db.Escalar<int>("SELECT COUNT(*) FROM pedido_item WHERE pedido_id = @id", new { id = pedido }));
        Assert.Equal($"mesa:{await db.Escalar<Guid>("SELECT id FROM mesa_sessao WHERE mesa_id = @m ORDER BY aberta_em DESC LIMIT 1", new { m = mesa })}",
            await db.Escalar<string>("SELECT origem_ref FROM pedido WHERE id = @id", new { id = pedido }));

        // NÃO aparece na fila/mapa de delivery (mesma cláusula do leitor GetPedidosMaps).
        Assert.Equal(0, await db.Escalar<int>(
            "SELECT COUNT(*) FROM pedido WHERE id_estabelecimento = @A AND COALESCE(status_pedido,1) <> 6 AND COALESCE(modalidade,'') <> 'salao'", new { db.A }));

        // Encerrar de novo (mesmo pedido, mesma chave) é idempotente: continua um só pedido.
        await db.Sessao.EncerrarAsync(db.Rafa, encerrar, default);
        Assert.Equal(1, await db.Escalar<int>("SELECT COUNT(*) FROM pedido WHERE modalidade = 'salao'"));
    }

    [DeliveryDatabaseFact]
    public async Task Encerrar_com_saldo_sem_forcar_recusa()
    {
        await using var db = await Database.Create();
        var mesa = db.Mesa("1");
        await db.Abrir(mesa);
        await db.Lancar(mesa, db.Picanha);
        var versao = await db.Versao(mesa);

        var ex = await Assert.ThrowsAsync<MesasException>(() =>
            db.Sessao.EncerrarAsync(db.Rafa, new(Guid.NewGuid(), mesa, versao, null, null), default));
        Assert.Equal("ESTADO_INVALIDO", ex.Codigo);
        Assert.Equal(0, await db.Escalar<int>("SELECT COUNT(*) FROM pedido WHERE modalidade = 'salao'"));
    }

    [DeliveryDatabaseFact]
    public async Task Estorno_pelo_gerente_devolve_o_saldo()
    {
        await using var db = await Database.Create();
        var mesa = db.Mesa("1");
        await db.Abrir(mesa);
        await db.Lancar(mesa, db.Chope);                           // 12 + 10% = 13,20
        var pago = await db.Conta.PagarAsync(db.Ana, new(Guid.NewGuid(), mesa, null, null, "cartao", null, null, null, null), default);
        Assert.Equal(0m, (await db.Conta.ContaAsync(db.Ana, mesa, default)).Falta);

        // Garçom não estorna direto (vai ao gerente); o gerente estorna.
        await db.Conta.EstornarAsync(db.Ana, new(Guid.NewGuid(), pago.PagamentoId, "Cobrado errado"), default);
        Assert.Equal(13.20m, (await db.Conta.ContaAsync(db.Ana, mesa, default)).Falta);
        Assert.Equal(1, await db.Escalar<int>("SELECT COUNT(*) FROM mesa_pagamento WHERE estorna_id IS NOT NULL"));
    }

    [DeliveryDatabaseFact]
    public async Task Dividir_item_entre_duas_comandas_e_pagar_a_minha()
    {
        await using var db = await Database.Create();
        var mesa = db.Mesa("1");
        await db.Abrir(mesa);
        var ana = await db.Sessao.IncluirPessoaAsync(db.Rafa, new(Guid.NewGuid(), mesa, "Ana", null, null, null, true, null), default);
        var bia = await db.Sessao.IncluirPessoaAsync(db.Rafa, new(Guid.NewGuid(), mesa, "Bia", null, null, null, true, null), default);
        var lancado = await db.Pedidos.LancarAsync(db.Rafa, new(Guid.NewGuid(), mesa,
            new[] { new ItemNovo(db.Picanha, 1, null, null, ana.ComandaId, null, null, null) }, null, null, null, null), default);

        // Divide a picanha 50/50 entre Ana e Bia.
        await db.Conta.DividirItemAsync(db.Rafa, new(Guid.NewGuid(), lancado.ItemIds[0], null,
            new[] { new ParteItemReq(ana.ComandaId, 50m, null), new ParteItemReq(bia.ComandaId, 50m, null) }), default);

        var conta = await db.Conta.ContaAsync(db.Rafa, mesa, default);
        var cAna = conta.PorComanda.First(c => c.Id == ana.ComandaId);
        var cBia = conta.PorComanda.First(c => c.Id == bia.ComandaId);
        Assert.Equal(44.95m, cAna.Subtotal);      // metade de 89,90
        Assert.Equal(44.95m, cBia.Subtotal);
        Assert.Equal(49.45m, cAna.Total);          // + 10% serviço

        // Ana paga só a dela e vai embora.
        var fech = await db.Conta.FecharComandaAsync(db.Ana, new(Guid.NewGuid(), ana.ComandaId, null, null, "pagar",
            new[] { new PagamentoManualReq(49.45m, "pix") }, true, null, null, null), default);
        Assert.Equal(0m, fech.Saldo);
        Assert.Equal("paga", (await db.Conta.ContaAsync(db.Ana, mesa, default)).PorComanda.First(c => c.Id == ana.ComandaId).Situacao);
    }

    [DeliveryDatabaseFact]
    public async Task Dinheiro_com_o_garcom_soma_recebido_desconta_estorno_e_entrega()
    {
        await using var db = await Database.Create();
        async Task Confere(decimal recebido, decimal entregue, decimal emMaos)
        {
            var d = await db.Conta.DinheiroGarcomAsync(db.Rafa, db.RafaPessoa, default);
            Assert.Equal((db.RafaPessoa, recebido, entregue, emMaos), (d.GarcomId, d.Recebido, d.Entregue, d.EmMaos));
        }
        await Confere(0m, 0m, 0m);

        var mesa = db.Mesa("1");
        await db.Abrir(mesa);
        await db.Lancar(mesa, db.Picanha, db.Chope);               // 112,09
        await db.Conta.PagarAsync(db.Rafa, new(Guid.NewGuid(), mesa, null, 50m, "dinheiro", null, null, null, null), default);
        var errado = await db.Conta.PagarAsync(db.Rafa, new(Guid.NewGuid(), mesa, null, 20m, "dinheiro", null, null, null, null), default);
        await db.Conta.PagarAsync(db.Rafa, new(Guid.NewGuid(), mesa, null, 10m, "pix", null, null, null, null), default);
        await Confere(70m, 0m, 70m);                               // o Pix não conta

        await db.Conta.EstornarAsync(db.Ana, new(Guid.NewGuid(), errado.PagamentoId, "Cobrado errado"), default);
        await Confere(50m, 0m, 50m);

        await db.Conta.EntregarDinheiroCaixaAsync(db.Rafa, new(Guid.NewGuid(), db.RafaPessoa, 30m), default);
        await Confere(50m, 30m, 20m);
        await Assert.ThrowsAsync<MesasException>(() =>
            db.Conta.EntregarDinheiroCaixaAsync(db.Rafa, new(Guid.NewGuid(), db.RafaPessoa, 20.02m), default));

        // Entrega de outro dia sai do "entregue hoje", mas continua descontada do que está em mãos.
        await db.Execute("UPDATE mesa_entrega_caixa SET criado_em = NOW() - INTERVAL '2 days'");
        await Confere(20m, 0m, 20m);
    }

    [DeliveryDatabaseFact]
    public async Task Garcom_so_ve_o_proprio_dinheiro_e_o_gerente_ve_o_de_todos()
    {
        await using var db = await Database.Create();
        var bia = Guid.NewGuid();
        await db.Execute("""
            INSERT INTO gestao_pessoas (id, estabelecimento_id, nome, vinculo, funcao_codigo) VALUES (@bia, @A, 'Bia', 'clt', 'garcom')
            """, new { bia, db.A });

        Assert.Equal("SEM_PERMISSAO", (await Assert.ThrowsAsync<MesasException>(() => db.Conta.DinheiroGarcomAsync(db.Rafa, bia, default))).Codigo);
        Assert.Equal("SEM_PERMISSAO", (await Assert.ThrowsAsync<MesasException>(() => db.Conta.DinheiroGarcomAsync(db.Rafa, Guid.NewGuid(), default))).Codigo);
        Assert.Equal(0m, (await db.Conta.DinheiroGarcomAsync(db.Ana, bia, default)).EmMaos);
        Assert.Equal("NAO_ENCONTRADO", (await Assert.ThrowsAsync<MesasException>(() => db.Conta.DinheiroGarcomAsync(db.Ana, Guid.NewGuid(), default))).Codigo);
        var outraLoja = db.Ana with { Loja = Guid.NewGuid() };
        Assert.Equal("NAO_ENCONTRADO", (await Assert.ThrowsAsync<MesasException>(() => db.Conta.DinheiroGarcomAsync(outraLoja, db.RafaPessoa, default))).Codigo);
    }

    [DeliveryDatabaseFact]
    public async Task Garcom_nao_entrega_dinheiro_nem_ve_ganhos_de_colega()
    {
        await using var db = await Database.Create();
        var bia = Guid.NewGuid();
        await db.Execute("""
            INSERT INTO usuario VALUES (31, 'Bia');
            INSERT INTO gestao_pessoas (id, estabelecimento_id, nome, vinculo, usuario_id, funcao_codigo) VALUES (@bia, @A, 'Bia', 'clt', 31, 'garcom');
            """, new { bia, db.A });
        var (biaCtx, caixa, cozinha) = (new MesasContexto(db.A, 31, MesasPermissoes.PapelGarcom),
            new MesasContexto(db.A, 40, MesasPermissoes.PapelCaixa), new MesasContexto(db.A, 41, MesasPermissoes.PapelCozinha));
        var mesa = db.Mesa("1");
        await db.Abrir(mesa);
        await db.Lancar(mesa, db.Picanha);
        await db.Conta.PagarAsync(db.Rafa, new(Guid.NewGuid(), mesa, null, 50m, "dinheiro", null, null, null, null), default);

        async Task Nega(Func<Task> f) => Assert.Equal("SEM_PERMISSAO", (await Assert.ThrowsAsync<MesasException>(f)).Codigo);
        await Nega(() => db.Conta.EntregarDinheiroCaixaAsync(biaCtx, new(Guid.NewGuid(), db.RafaPessoa, 10m), default));
        Assert.Equal(0, await db.Escalar<int>("SELECT COUNT(*) FROM mesa_entrega_caixa"));
        foreach (var ctx in new[] { biaCtx, cozinha })
        {
            await Nega(() => db.Ganhos.GanhosAsync(ctx, db.RafaPessoa, null, default));
            await Nega(() => db.Ganhos.AvaliacoesAsync(ctx, db.RafaPessoa, default));
        }

        // O próprio, o caixa e o gerente continuam podendo.
        await db.Conta.EntregarDinheiroCaixaAsync(db.Rafa, new(Guid.NewGuid(), db.RafaPessoa, 10m), default);
        await db.Conta.EntregarDinheiroCaixaAsync(caixa, new(Guid.NewGuid(), db.RafaPessoa, 10m), default);
        foreach (var ctx in new[] { db.Rafa, caixa, db.Ana })
        {
            Assert.Equal(30m, (await db.Conta.DinheiroGarcomAsync(ctx, db.RafaPessoa, default)).EmMaos);
            Assert.Equal(db.RafaPessoa, (await db.Ganhos.GanhosAsync(ctx, db.RafaPessoa, null, default)).GarcomId);
            Assert.Equal(0, (await db.Ganhos.AvaliacoesAsync(ctx, db.RafaPessoa, default)).Total);
        }
    }

    [DeliveryDatabaseFact]
    public async Task Reabrir_cancela_o_pedido_salao_e_encerrar_de_novo_gera_outro()
    {
        await using var db = await Database.Create();
        var mesa = db.Mesa("1");
        await db.Abrir(mesa);
        await db.Lancar(mesa, db.Chope);
        await db.Conta.PagarAsync(db.Rafa, new(Guid.NewGuid(), mesa, null, null, "pix", null, null, null, null), default);
        await db.Sessao.EncerrarAsync(db.Rafa, new(Guid.NewGuid(), mesa, await db.Versao(mesa), null, null), default);
        var primeiro = await db.Escalar<int>("SELECT pedido_id FROM mesa_sessao WHERE mesa_id = @mesa", new { mesa });

        await db.Sessao.ReabrirAsync(db.Ana, new(Guid.NewGuid(), mesa, await db.Versao(mesa), "Voltaram"), default);
        Assert.Null(await db.Escalar<int?>("SELECT pedido_id FROM mesa_sessao WHERE mesa_id = @mesa", new { mesa }));
        Assert.Equal((int)APIBack.Model.Enum.StatusPedido.Cancelado, await db.Escalar<int>("SELECT status_pedido FROM pedido WHERE id = @primeiro", new { primeiro }));

        await db.Sessao.EncerrarAsync(db.Rafa, new(Guid.NewGuid(), mesa, await db.Versao(mesa), null, null), default);
        var segundo = await db.Escalar<int>("SELECT pedido_id FROM mesa_sessao WHERE mesa_id = @mesa", new { mesa });
        Assert.NotEqual(primeiro, segundo);
        Assert.Equal((int)APIBack.Model.Enum.StatusPedido.Concluido, await db.Escalar<int>("SELECT status_pedido FROM pedido WHERE id = @segundo", new { segundo }));
    }

    [DeliveryDatabaseFact]
    public async Task Migracao_repete_sem_erro_passa_na_verificacao_e_desfaz()
    {
        await using var db = await Database.Create();
        string Ler(params string[] partes) => File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory, "Migrations", "Delivery" }.Concat(partes).ToArray()));
        const string tipo = "SELECT format_type(atttypid, NULL) FROM pg_attribute WHERE attrelid = 'mesa_sessao'::regclass AND attname = 'pedido_id'";

        await db.Execute(Ler("20270105_01_mesas_conta.sql"));
        await using (var c = await db.Source.OpenConnectionAsync())
            Assert.All(await c.QueryAsync<(string Item, bool Ok)>(Ler("20270105_02_mesas_conta_verify.sql")), x => Assert.True(x.Ok, x.Item));
        await db.Execute(Ler("rollback", "20270105_01_mesas_conta.down.sql"));
        Assert.Equal("uuid", await db.Escalar<string>(tipo));
        await db.Execute(Ler("20270105_01_mesas_conta.sql"));
        Assert.Equal("integer", await db.Escalar<string>(tipo));
    }

    // ================================================================ harness

    private sealed class Database : IAsyncDisposable
    {
        public NpgsqlDataSource Source { get; private set; } = null!;
        public SessaoService Sessao { get; private set; } = null!;
        public PedidosService Pedidos { get; private set; } = null!;
        public ContaService Conta { get; private set; } = null!;
        public GanhosService Ganhos { get; private set; } = null!;
        public Guid A { get; } = Guid.NewGuid();
        public Guid RafaPessoa { get; } = Guid.NewGuid();
        public Guid Picanha { get; } = Guid.NewGuid();
        public Guid Chope { get; } = Guid.NewGuid();
        public MesasContexto Ana => new(A, 10, MesasPermissoes.PapelGerente);
        public MesasContexto Rafa => new(A, 30, MesasPermissoes.PapelGarcom);
        private readonly Dictionary<string, Guid> _mesas = new();
        private readonly string _schema = "mesas_conta_" + Guid.NewGuid().ToString("N");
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
            var tempo = new TempoRealFalso();
            var comandos = new MesasComandos(db.Source, tempo);
            var livro = new AcontecimentosService(db.Source, Array.Empty<IAcontecimentoAssinante>(), NullLogger<AcontecimentosService>.Instance);
            db.Pedidos = new PedidosService(db.Source, comandos, tempo);
            db.Conta = new ContaService(comandos, db.Source);
            db.Ganhos = new GanhosService(comandos, db.Source, livro);
            // Gancho do P08 (entrega presumida) e depois o do P14 (saldo + ponte), como no Program.cs.
            db.Sessao = new SessaoService(comandos, new IMesasSessaoGancho[] { new PedidosSessaoGancho(tempo), new ContaEncerramentoGancho(livro) });

            await db.Execute("""
                CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, nome_fantasia text, modulos_ativos text[],
                  aceita_pedidos boolean DEFAULT true, timezone_iana text DEFAULT 'America/Sao_Paulo');
                CREATE TABLE usuario (id integer PRIMARY KEY, nome text);
                CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
                CREATE TABLE gestao_pessoas (id uuid PRIMARY KEY, estabelecimento_id uuid NOT NULL REFERENCES estabelecimentos (id),
                  nome varchar(120) NOT NULL, funcao varchar(60) NOT NULL DEFAULT '', vinculo varchar(12) NOT NULL,
                  usuario_id integer REFERENCES usuario (id), ativo boolean NOT NULL DEFAULT true,
                  atualizado_por integer, atualizado_em timestamptz NOT NULL DEFAULT now());
                CREATE TABLE gestao_ponto (id uuid PRIMARY KEY, estabelecimento_id uuid NOT NULL, pessoa_id uuid NOT NULL,
                  entrada timestamptz NOT NULL, saida timestamptz NULL);
                CREATE TABLE gestao_ponto_pausa (ponto_id uuid NOT NULL, inicio timestamptz NOT NULL, fim timestamptz NULL);
                CREATE TABLE cardapio_categoria (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, nome text NOT NULL, slug text NOT NULL);
                CREATE TABLE cardapio_produto (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, categoria_id uuid NOT NULL REFERENCES cardapio_categoria (id),
                  nome text NOT NULL, preco_base numeric(10,2) NOT NULL, imagem_url text, ativo boolean NOT NULL DEFAULT true,
                  disponivel boolean NOT NULL DEFAULT true, deleted_at timestamptz);
                CREATE TABLE cardapio_grupo_adicional (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, nome text NOT NULL,
                  max_selecionados int NOT NULL DEFAULT 1, ativo boolean NOT NULL DEFAULT true, deleted_at timestamptz);
                CREATE TABLE cardapio_grupo_adicional_item (id uuid PRIMARY KEY, id_grupo uuid NOT NULL, nome text NOT NULL,
                  preco numeric(10,2) NOT NULL DEFAULT 0, ativo boolean NOT NULL DEFAULT true);
                CREATE TABLE cardapio_produto_grupo (id_produto uuid NOT NULL, id_grupo uuid NOT NULL);
                CREATE FUNCTION gestao_bloqueia_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'imutavel'; END $$;
                CREATE FUNCTION gestao_bloqueia_exclusao() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'sem exclusao'; END $$;
                CREATE TABLE estabelecimento_horario (estabelecimento_id uuid, dia_semana smallint, fechado bool, abre_as time, fecha_as time);
                CREATE TABLE estabelecimento_horario_especial (estabelecimento_id uuid, data date, fechado bool, abre_as time, fecha_as time, motivo text);
                -- pedido/pedido_item legados (a ponte escreve aqui). Os CHECK batem com 20260925_05 e 20261128_01 (antes do 'salao').
                CREATE TABLE pedido (id serial PRIMARY KEY, id_estabelecimento uuid NOT NULL, nome_cliente text, status_pedido integer,
                  status_pagamento text, modalidade text, origem text NOT NULL DEFAULT 'atendente', origem_ref text,
                  value numeric(12,2), subtotal numeric(12,2), tipo_pagamento text, data_pedido text,
                  CONSTRAINT ck_pedido_modalidade CHECK (modalidade IS NULL OR modalidade IN ('retirada','delivery')),
                  CONSTRAINT ck_pedido_origem CHECK (origem IN ('atendente','cardapio_web','ifood','ia_whatsapp','simulador')));
                CREATE TABLE pedido_item (id bigserial PRIMARY KEY, pedido_id integer NOT NULL REFERENCES pedido (id) ON DELETE CASCADE,
                  produto_id uuid NULL, nome text NOT NULL, quantidade integer NOT NULL CHECK (quantidade > 0),
                  preco_unitario numeric(12,2) NOT NULL CHECK (preco_unitario >= 0), observacao text NULL,
                  adicionais jsonb NOT NULL DEFAULT '[]'::jsonb, ordem integer NOT NULL DEFAULT 0);
                INSERT INTO estabelecimentos (id, nome_fantasia, modulos_ativos) VALUES (@A, 'Loja A', ARRAY['MESAS']);
                INSERT INTO usuario VALUES (10, 'Ana Gerente'), (30, 'Rafa Lima');
                INSERT INTO estabelecimento_horario SELECT e.id, dia, false, TIME '00:00', TIME '23:59:59' FROM estabelecimentos e, generate_series(0, 6) dia;
                """, new { db.A });
            Dapper.SqlMapper.AddTypeHandler(new APIBack.Infrastructure.DateOnlyTypeHandler());

            foreach (var arquivo in new[] { "20261203_03_mesas_nucleo.sql", "20261205_05_mesas_planta.sql", "20261206_01_mesas_sessao.sql",
                         "20261207_01_mesas_pedidos.sql", "20261227_01_mesas_item_adicionais.sql", "20270105_01_mesas_conta.sql",
                         "20270106_01_mesas_gorjeta.sql" })
                await db.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", arquivo)));

            var (pratos, bebidas) = (Guid.NewGuid(), Guid.NewGuid());
            await db.Execute("""
                INSERT INTO gestao_pessoas (id, estabelecimento_id, nome, vinculo, usuario_id, funcao_codigo) VALUES
                  (@rafa, @A, 'Rafa Lima', 'clt', 30, 'garcom');
                INSERT INTO gestao_ponto VALUES (gen_random_uuid(), @A, @rafa, NOW() - INTERVAL '1 hour', NULL);
                INSERT INTO cardapio_categoria VALUES (@pratos, @A, 'Pratos', 'pratos'), (@bebidas, @A, 'Bebidas', 'bebidas');
                INSERT INTO cardapio_produto (id, id_estabelecimento, categoria_id, nome, preco_base) VALUES
                  (@picanha, @A, @pratos, 'Picanha', 89.90), (@chope, @A, @bebidas, 'Chope', 12);
                INSERT INTO mesas_config (estabelecimento_id, ativo, dados) VALUES (@A, true, '{}'::jsonb);
                """, new { db.A, rafa = db.RafaPessoa, pratos, bebidas, picanha = db.Picanha, chope = db.Chope });

            var planta = new PlantaService(db.Source, tempo);
            var salvo = await planta.SalvarRascunhoAsync(db.Ana, new(null, PlantaRegrasTests.Planta(), null), default);
            await planta.PublicarAsync(db.Ana, new(null, salvo.VersaoRascunho), default);
            await using var c = await db.Source.OpenConnectionAsync();
            foreach (var (numero, id) in await c.QueryAsync<(string, Guid)>("SELECT numero, id FROM mesa")) db._mesas[numero] = id;
            return db;
        }

        public async Task Abrir(Guid mesa) =>
            await Sessao.AbrirMesaAsync(Rafa, new(Guid.NewGuid(), mesa, await Versao(mesa), 2, RafaPessoa, null, null, null, null), default);

        public Task<PedidoLancadoDto> Lancar(Guid mesa, params Guid[] produtos) =>
            Pedidos.LancarAsync(Rafa, new(Guid.NewGuid(), mesa, produtos.Select(p => new ItemNovo(p, 1, null, null, null, null, null, null)).ToList(), null, null, null, null), default);

        public Task<int> Versao(Guid mesa) => Escalar<int>("SELECT versao FROM mesa_estado WHERE mesa_id = @mesa", new { mesa });

        public async Task<T> Escalar<T>(string sql, object? args = null)
        {
            await using var cx = await Source.OpenConnectionAsync();
            return (await cx.ExecuteScalarAsync<T>(sql, args))!;
        }

        public async Task Execute(string sql, object? args = null) { await using var cx = await Source.OpenConnectionAsync(); await cx.ExecuteAsync(sql, args); }

        public async ValueTask DisposeAsync()
        {
            await Source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base); await cx.OpenAsync(); await cx.ExecuteAsync($"DROP SCHEMA {_schema} CASCADE");
        }
    }

    private sealed class TempoRealFalso : IMesasTempoReal, IPlantaTempoReal, ICozinhaTempoReal
    {
        public Task MesaMudou(Guid loja, Guid mesaId, int versao) => Task.CompletedTask;
        public Task PendenciasMudou(Guid loja, string tipo, Guid? garcomId) => Task.CompletedTask;
        public Task Aviso(Guid loja, string tipo, Guid id, Guid? mesaId, Guid? garcomId) => Task.CompletedTask;
        public Task SolicitacaoMudou(Guid loja, Guid id, string estado) => Task.CompletedTask;
        public Task SalaoMudou(Guid loja, int versaoPlanta) => Task.CompletedTask;
        public Task CozinhaMudou(Guid loja, IEnumerable<string> estacaoIds, Guid? pedidoId) => Task.CompletedTask;
    }
}
