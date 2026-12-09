using APIBack.Acompanhamento.Dias;
using APIBack.Acompanhamento.Fases;
using APIBack.Acompanhamento.Implantacao;
using APIBack.Acompanhamento.Relacionamento;
using APIBack.Acompanhamento.Resumo;
using APIBack.DTOs.Configuracoes;
using APIBack.DTOs.Delivery;
using APIBack.Repository;
using APIBack.Service;
using APIBack.Service.Interface;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Npgsql;
using Xunit;
using F = APIBack.Acompanhamento.Fases.FasesAcompanhamento;
using I = APIBack.Acompanhamento.Implantacao.ItensImplantacao;

namespace APIBack.Tests.Integration;

/// <summary>
/// Ficha da loja no PostgreSQL real (TEST_DELIVERY_DATABASE): migracoes repetidas, o SQL do checklist (uma coluna errada vale como "nao
/// feito" e passaria calada), caminho e pausa na jornada, ativacao sem teste pela Gestao e pela loja, aberturas, dias e resumo.
/// </summary>
public sealed class ImplantacaoDatabaseTests
{
    private const string MigracaoAbertura = "20261128_02_loja_abertura.sql";
    private const string MigracaoImplantacao = "20261128_03_acompanhamento_implantacao.sql";

    [DeliveryDatabaseFact]
    public async Task Migracoes_rodam_a_cada_inicio_e_o_rollback_desfaz()
    {
        await using var db = await Banco.Criar();
        await db.Migrar(MigracaoAbertura, MigracaoImplantacao, MigracaoAbertura, MigracaoImplantacao);
        await db.Migrar(Path.Combine("rollback", "20261128_03_acompanhamento_implantacao_rollback.sql"),
            Path.Combine("rollback", "20261128_02_loja_abertura_rollback.sql"));
        Assert.False(await db.Scalar<bool>("SELECT to_regclass('loja_abertura') IS NOT NULL OR to_regclass('acompanhamento_evento') IS NOT NULL"));
        await db.Migrar(MigracaoAbertura, MigracaoImplantacao, MigracaoAbertura, MigracaoImplantacao);
        Assert.True(await db.Scalar<bool>("SELECT to_regclass('acompanhamento_pedido_teste') IS NOT NULL"));
        // O "reagendado" do proximo passo (migracao 17) continua aceito.
        Assert.True(await db.Scalar<bool>(@"SELECT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'acompanhamento_proximo_passo'::regclass
 AND pg_get_constraintdef(oid) LIKE '%reagendado%')"));
    }

    [DeliveryDatabaseFact]
    public async Task Sem_plano_de_teste_e_o_caminho_direto_e_o_caminho_leva_os_modulos()
    {
        await using var db = await Banco.Criar();
        await db.Execute("UPDATE estabelecimentos SET plano_teste_uso = 'sem'");
        var servico = db.Implantacao();
        var modulos = new ModulosDaLojaService(db.Source, new MemoryCache(new MemoryCacheOptions()));
        Task<string?> Uso() => db.Scalar<string?>("SELECT plano_teste_uso FROM estabelecimentos");

        Assert.Equal("direto", (await servico.ObterAsync(db.Loja)).Caminho.Atual);

        var comTeste = await servico.DefinirCaminhoAsync(db.Loja, new CaminhoRequest { Caminho = "teste", Motivo = "vai testar" }, 7);
        Assert.Equal("teste", comTeste.Caminho.Atual);
        Assert.Null(await Uso());
        Assert.True(await db.Scalar<bool>("SELECT 'FINANCEIRO'::modulo_enum = ANY (modulos_teste) FROM estabelecimentos"));

        await db.Execute("UPDATE estabelecimentos SET plano_comercial = 'rota'");
        await servico.DefinirCaminhoAsync(db.Loja, new CaminhoRequest { Caminho = "direto", Motivo = "ja conhece" }, 7);
        Assert.Equal("sem", await Uso());

        await modulos.ColocarNoPlanoDeTesteAsync(db.Loja, 7);
        Assert.Equal("teste", (await servico.ObterAsync(db.Loja)).Caminho.Atual);
        await modulos.TirarDoPlanoDeTesteAsync(db.Loja, 7);
        Assert.Equal("direto", (await servico.ObterAsync(db.Loja)).Caminho.Atual);
    }

    [DeliveryDatabaseFact]
    public async Task Checklist_le_todos_os_itens_e_registra_cada_fato_uma_vez()
    {
        await using var db = await Banco.Criar();
        var servico = db.Implantacao();

        var vazio = await servico.ObterAsync(db.Loja);
        Assert.Equal(F.Implantacao, vazio.Fase);
        Assert.Equal(new[] { I.Loja }, vazio.Itens.Where(i => i.Estado == EstadosItem.Feito).Select(i => i.Chave));
        Assert.Equal("teste", vazio.Caminho.Atual);

        await db.Preparar();
        var store = new ImplantacaoPostgresStore(db.Source);
        var estado = (await db.Fases().ResolverAsync(db.Loja, default))!;
        var reserva = await store.ReservarPedidoTesteAsync(estado.Id, db.Loja, 7, default);
        Assert.NotNull(reserva);
        Assert.Null(await store.ReservarPedidoTesteAsync(estado.Id, db.Loja, 7, default));
        await db.Execute("INSERT INTO pedido (id, id_estabelecimento, data_pedido, status_pedido, origem) VALUES (900, @L, CURRENT_DATE, 3, 'simulador')",
            new { L = db.Loja });
        await db.Execute("INSERT INTO pedido_notificacao (pedido_id, status, enviada_em) VALUES (900, 'enviada', NOW())");
        await store.VincularPedidoTesteAsync(reserva!.Value, 900, default);
        var registro = await store.PedidoTesteAsync(estado.Id, null, default);
        Assert.Equal(900, registro!.PedidoId);
        Assert.NotNull(registro.NotificadoEm);
        foreach (var etapa in EtapasPedidoTeste.Todas.Skip(1)) await store.MarcarEtapaAsync(reserva.Value, etapa, DateTimeOffset.UtcNow, default);

        var pronto = await servico.ObterAsync(db.Loja);
        await servico.ObterAsync(db.Loja);

        Assert.Equal(Array.Empty<string>(), pronto.Itens.Where(i => i.Estado != EstadosItem.Feito).Select(i => i.Chave));
        Assert.Equal(0, pronto.Pendentes);
        Assert.True(pronto.Caminho.Liberado);
        Assert.Equal(9, await db.Scalar<long>("SELECT count(*) FROM acompanhamento_evento WHERE chave LIKE 'item:%'"));
        Assert.Equal("Dono", (await store.UsuariosAsync(db.Loja, default)).Single().Nome);
        Assert.Equal("Rua A", (await store.DadosPedidoAsync(db.Loja, default))!.Rua);
    }

    [DeliveryDatabaseFact]
    public async Task Caminho_e_pausa_gravam_e_aparecem_na_jornada()
    {
        await using var db = await Banco.Criar();
        var servico = db.Implantacao();

        var direto = await servico.DefinirCaminhoAsync(db.Loja, new CaminhoRequest { Caminho = "direto", Motivo = "ja conhece" }, 7);
        Assert.Equal("direto", direto.Caminho.Atual);
        var pausada = await servico.PausarAsync(db.Loja,
            new PausaImplantacaoRequest { Ate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)), Motivo = "obra" }, 7);
        Assert.False(pausada.Pausa!.Vencida);
        await db.Execute("UPDATE acompanhamento SET implantacao_pausa_ate = CURRENT_DATE - 5");
        Assert.True((await servico.ObterAsync(db.Loja)).Pausa!.Vencida);
        Assert.Null((await servico.RetomarAsync(db.Loja, 7)).Pausa);

        var id = (await db.Fases().ResolverAsync(db.Loja, default))!.Id;
        var jornada = (await new RelacionamentoPostgresStore(db.Source, db.Fases()).JornadaAsync(id, null, 50, default)).Select(JornadaRegras.Item).ToList();
        foreach (var titulo in new[] { "Vai direto para operar", "Implantação pausada", "Implantação retomada", "Loja criada" })
            Assert.Single(jornada, x => x.Titulo == titulo);
        Assert.Equal("Farley", jornada.Single(x => x.Titulo == "Vai direto para operar").Autor.Nome);
    }

    [DeliveryDatabaseFact]
    public async Task Dados_da_loja_e_horario_sao_gravados_pelo_criar_loja()
    {
        await using var db = await Banco.Criar();
        var pedido = new CriarLojaRequest
        {
            Nome = "Pizzaria Nova", Cnpj = "11.222.333/0001-81", Telefone = "(34) 99148-0112", Logradouro = "Rua B", Cidade = "Uberlandia", Uf = "mg",
            Latitude = -18.9, Longitude = -48.2,
            Horario = new() { new() { DiaSemana = 0, Abre = "18:00", Fecha = "23:00" }, new() { DiaSemana = 1, Fechado = true } }
        };

        Assert.False((await db.Implantacao().CriarLojaAsync(db.Loja, pedido, 7)).Criada);
        await db.Implantacao().CriarLojaAsync(db.Loja, pedido, 7);

        Assert.Equal("Pizzaria Nova|MG|11222333000181", await db.Scalar<string>("SELECT nome_fantasia || '|' || uf || '|' || cnpj_loja FROM estabelecimentos"));
        Assert.Equal(2, await db.Scalar<long>("SELECT count(*) FROM estabelecimento_horario"));
    }

    [DeliveryDatabaseFact]
    public async Task Ativar_direto_cria_a_assinatura_com_a_cobranca_no_proximo_vencimento()
    {
        await using var db = await Banco.Criar();
        await db.Preparar(pedidoTesteEntregue: true);
        await db.Implantacao().DefinirCaminhoAsync(db.Loja, new CaminhoRequest { Caminho = "direto", Motivo = "ja conhece" }, 7);
        var dia = Math.Min(DateTime.UtcNow.AddDays(10).Day, 28);
        await db.Execute("INSERT INTO crm_contrato (estabelecimento_id, dia_vencimento) VALUES (@L, @D)", new { L = db.Loja, D = dia });

        var r = await db.Passagens().ExecutarAsync(db.Loja, F.Operando,
            new DadosPassagem { ChaveIdempotencia = "d", Plano = "rota" }, 7, AutoresPassagem.Usuario);

        Assert.Equal(F.Operando, r.FaseAtual);
        Assert.Equal("ativo|rota", await db.Scalar<string>("SELECT situacao_comercial || '|' || plano_comercial FROM estabelecimentos"));
        var primeira = ImplantacaoRegras.ProximoVencimento(APIBack.Payments.Assinaturas.FusoComercial.Data(DateTimeOffset.UtcNow), dia);
        Assert.Equal(primeira.ToString("yyyy-MM-dd"), await db.Scalar<string>("SELECT cobranca_inicia_em::text FROM acompanhamento"));
        Assert.Equal(primeira.ToString("yyyy-MM-dd"), await db.Scalar<string>("SELECT ancora::text FROM assinatura"));
        Assert.Equal(249m, await db.Scalar<decimal>("SELECT preco FROM assinatura"));
    }

    [DeliveryDatabaseFact]
    public async Task Comecar_a_operar_pela_loja_segue_o_teste_no_caminho_com_teste()
    {
        await using var db = await Banco.Criar();
        await db.Fases().ResolverAsync(db.Loja, default);

        var r = await db.Situacao().IniciarOperacaoAsync(db.Loja, 7, OrigensSituacao.Loja);

        Assert.Equal("teste", r.Situacao.Situacao);
        Assert.Equal(("teste", SituacaoComercialRules.DiasTeste), (r.Caminho, r.DiasTeste));
    }

    [DeliveryDatabaseFact]
    public async Task Comecar_a_operar_pela_loja_no_caminho_direto_exige_o_plano_e_nao_comeca_teste()
    {
        await using var db = await Banco.Criar();
        await db.Implantacao().DefinirCaminhoAsync(db.Loja, new CaminhoRequest { Caminho = "direto", Motivo = "ja conhece" }, 7);
        var situacao = db.Situacao();

        var semPlano = await Assert.ThrowsAsync<SituacaoComercialException>(() => situacao.IniciarOperacaoAsync(db.Loja, 7, OrigensSituacao.Loja));
        Assert.Equal(AtivacaoDireta.CodigoPlanoNaoDefinido, semPlano.Code);
        Assert.Equal("implantacao", await db.Scalar<string>("SELECT situacao_comercial FROM estabelecimentos"));

        await db.Execute("UPDATE estabelecimentos SET plano_comercial = 'rota'");
        var r = await situacao.IniciarOperacaoAsync(db.Loja, 7, OrigensSituacao.Loja);

        Assert.Equal(("ativo", "direto", 0), (r.Situacao.Situacao, r.Caminho, r.DiasTeste));
        Assert.Null(r.TesteTerminaEm);
        Assert.Equal(F.Operando, (await db.Implantacao().ObterAsync(db.Loja)).Fase);
        Assert.Equal(1, await db.Scalar<long>("SELECT count(*) FROM acompanhamento_evento WHERE titulo = 'A loja começou a operar sem teste'"));
    }

    [DeliveryDatabaseFact]
    public async Task Caminho_direto_da_proposta_vale_sem_ninguem_marcar_e_reimplantacao_volta_sem_teste()
    {
        await using var db = await Banco.Criar();
        var oportunidade = Guid.NewGuid();
        await db.Execute(@"
INSERT INTO crm_oportunidade (id, status) VALUES (@O, 'fechado');
INSERT INTO acompanhamento (oportunidade_id, estabelecimento_id, fase) VALUES (@O, @L, 'implantacao');
INSERT INTO acompanhamento_proposta_versao (oportunidade_id, versao, status, valor_mensal, dados)
VALUES (@O, 1, 'aceita', 249, '{""comTeste"": false, ""plano"": ""rota""}');", new { O = oportunidade, L = db.Loja });
        Assert.Equal("direto", (await db.Fases().ResolverAsync(db.Loja, default))!.Caminho);

        var r = await db.Situacao().IniciarOperacaoAsync(db.Loja, 7, OrigensSituacao.Loja);
        Assert.Equal("ativo", r.Situacao.Situacao);

        // Reimplantacao: volta a operar sem teste e sem mexer na assinatura.
        await db.Passagens().ExecutarAsync(db.Loja, F.Implantacao,
            new DadosPassagem { ChaveIdempotencia = "r", Motivo = "recomeco" }, 7, AutoresPassagem.Usuario);
        var versao = await db.Scalar<long>("SELECT versao FROM assinatura");
        var volta = await db.Situacao().IniciarOperacaoAsync(db.Loja, 7, OrigensSituacao.Loja);
        Assert.Equal("ativo", volta.Situacao.Situacao);
        Assert.Equal(versao, await db.Scalar<long>("SELECT versao FROM assinatura"));
    }

    [DeliveryDatabaseFact]
    public async Task Aberturas_dias_e_resumo_rodam_no_sql_real()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Preparar();
        await db.Execute(@"
INSERT INTO estabelecimento_horario (estabelecimento_id, dia_semana, fechado, abre_as, fecha_as)
SELECT @L, d, FALSE, '00:00', '23:59' FROM generate_series(0, 6) d;
INSERT INTO pedido (id, id_estabelecimento, data_pedido, status_pedido, origem, value) VALUES (1, @L, to_char(CURRENT_DATE - 1 + TIME '19:30', 'YYYY-MM-DD HH24:MI:SS'), 3, 'atendente', 50);
INSERT INTO pedido (id, id_estabelecimento, data_pedido, status_pedido, origem, value) VALUES (2, @L, to_char(CURRENT_DATE - 1, 'YYYY-MM-DD'), 3, 'atendente', 0);
INSERT INTO pedido_item (pedido_id, produto_id, nome, quantidade) SELECT 1, id, nome, 2 FROM cardapio_produto;", new { L = db.Loja });
        var horarios = new HorarioOperacaoRepository(db.Source);

        await horarios.RegistrarAberturaPorPedidoAsync(db.Loja, 7);
        await horarios.RegistrarAberturaPorPedidoAsync(db.Loja, 8);

        Assert.Equal("7|pedido", await db.Scalar<string>("SELECT string_agg(usuario_id || '|' || origem, ',') FROM loja_abertura"));
        await using (var cx = await db.Source.OpenConnectionAsync())
        {
            var hoje = APIBack.Payments.Assinaturas.FusoComercial.Data(DateTimeOffset.UtcNow);
            var dias = await DiasOperacaoSql.MontarAsync(cx, db.Loja, hoje.AddDays(-6), hoje, DateTimeOffset.UtcNow, default);
            Assert.Equal(7, dias.Dias.Count);
            Assert.Equal("Farley", dias.Dias[^1].QuemAbriu);
        }
        var resumo = await ResumoLojaSql.MontarAsync(db.Source, db.Loja, 7, DateTimeOffset.UtcNow, default);
        Assert.Equal(2, resumo.Totais.Pedidos);
        Assert.Equal(50m, resumo.Totais.Vendas);
        // pedido nao tem created_at: o mapa sai de data_pedido (texto no horario da loja); data sem hora (ha pedidos assim no banco) fica de fora.
        var ontem = DateTime.Today.AddDays(-1);
        var celula = Assert.Single(resumo.Mapa);
        Assert.Equal(((int)ontem.DayOfWeek, 19, 1), (celula.DiaSemana, celula.Hora, celula.Pedidos));
    }

    [DeliveryDatabaseFact]
    public async Task Pedido_cancelado_nao_conta_nos_dias_nem_no_resumo()
    {
        // P30: cancelado (status 4) entrava como venda e como dia operado.
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Preparar();
        await db.Execute(@"
INSERT INTO estabelecimento_horario (estabelecimento_id, dia_semana, fechado, abre_as, fecha_as)
SELECT @L, d, FALSE, '00:00', '23:59' FROM generate_series(0, 6) d;
INSERT INTO pedido (id, id_estabelecimento, data_pedido, status_pedido, origem, value) VALUES
  (1, @L, to_char(CURRENT_DATE - 1 + TIME '19:30', 'YYYY-MM-DD HH24:MI:SS'), 3, 'atendente', 50),
  (2, @L, to_char(CURRENT_DATE - 1 + TIME '20:00', 'YYYY-MM-DD HH24:MI:SS'), 4, 'atendente', 999),
  (3, @L, to_char(CURRENT_DATE - 2 + TIME '20:00', 'YYYY-MM-DD HH24:MI:SS'), 4, 'atendente', 999);", new { L = db.Loja });

        var resumo = await ResumoLojaSql.MontarAsync(db.Source, db.Loja, 7, DateTimeOffset.UtcNow, default);
        Assert.Equal(1, resumo.Totais.Pedidos);
        Assert.Equal(50m, resumo.Totais.Vendas);

        await using var cx = await db.Source.OpenConnectionAsync();
        var hoje = APIBack.Payments.Assinaturas.FusoComercial.Data(DateTimeOffset.UtcNow);
        var dias = await DiasOperacaoSql.MontarAsync(cx, db.Loja, hoje.AddDays(-6), hoje, DateTimeOffset.UtcNow, default);
        Assert.Equal(1, dias.Dias.Single(d => d.Data == hoje.AddDays(-1)).Pedidos);
        Assert.Equal(0, dias.Dias.Single(d => d.Data == hoje.AddDays(-2)).Pedidos);
    }

    [DeliveryDatabaseFact]
    public async Task Clicar_em_abrir_a_loja_registra_quem_abriu()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        var horarios = new HorarioOperacaoRepository(db.Source);
        var local = HorarioRegras.ParaHorarioLocal(DateTime.UtcNow, "America/Sao_Paulo");

        await horarios.AbrirHojeAsync(db.Loja, 7, new OpenStoreTodayRequest
        {
            EstabelecimentoId = db.Loja, DataLocal = local.ToString("yyyy-MM-dd"), FechaAs = local.AddHours(2).ToString("HH:mm")
        });

        Assert.Equal("7|abrir_loja", await db.Scalar<string>("SELECT usuario_id || '|' || origem FROM loja_abertura"));
    }

    private sealed class Banco : IAsyncDisposable
    {
        public Guid Loja { get; } = Guid.NewGuid();
        public NpgsqlDataSource Source { get; private set; } = null!;
        private readonly string _schema = "implantacao_" + Guid.NewGuid().ToString("N");
        private string _base = "";

        public static async Task<Banco> Criar(string situacao = "implantacao")
        {
            APIBack.Infrastructure.DapperConfiguration.Configure();
            var options = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE"));
            if (options.Host is not ("localhost" or "127.0.0.1")) throw new InvalidOperationException("Use somente PostgreSQL local.");
            var db = new Banco { _base = options.ConnectionString };
            await using (var cx = new NpgsqlConnection(db._base)) { await cx.OpenAsync(); await cx.ExecuteAsync($"CREATE SCHEMA {db._schema}"); }
            options.SearchPath = db._schema;
            db.Source = NpgsqlDataSource.Create(options.ConnectionString);

            await db.Execute(@"
CREATE TYPE modulo_enum AS ENUM ('GERAL','CARDAPIO','CARDAPIOWEB','PEDIDOS','CLIENTES','IMPRESSAO','IFOOD','WHATSAPP','MAPA','DELIVERY','REMUNERACAO','INTELIGENCIA','FINANCEIRO','MESAS');
CREATE TYPE crm_oportunidade_status AS ENUM ('ativo', 'perdido', 'fechado');
CREATE TYPE crm_kanban_col AS ENUM ('conversa', 'reuniao', 'proposta', 'quase', 'aguardando');
CREATE TABLE empresas (id uuid PRIMARY KEY, nome_fantasia text, cnpj text);
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, id_empresa uuid, nome_fantasia text, situacao_comercial text NOT NULL, plano_comercial text,
  motoboys_base int NOT NULL DEFAULT 0, modulos_ativos modulo_enum[] NOT NULL DEFAULT '{}', operacao_iniciada_em timestamptz, teste_termina_em timestamptz,
  bloqueado_em timestamptz, bloqueado_por int, bloqueado_motivo text, data_atualizacao timestamptz, data_criacao timestamptz DEFAULT NOW(),
  url_logo text, status text, cnpj_loja text, telefone text, whatsapp_e164 text, logradouro text, numero text, complemento text, bairro text,
  cidade text, uf text, cep text, latitude double precision, longitude double precision, raio_entrega_km numeric, timezone_iana text,
  aceita_pedidos boolean DEFAULT TRUE);
CREATE TABLE usuario (id int PRIMARY KEY, nome text, email text, telefone_e164 text, is_super_admin boolean, deleted_at timestamptz);
INSERT INTO usuario (id, nome, is_super_admin) VALUES (7, 'Farley', TRUE), (8, 'Socio', TRUE);
INSERT INTO usuario (id, nome, email, telefone_e164, is_super_admin) VALUES (20, 'Dono', 'dono@exemplo.com', '+5534991480112', FALSE);
CREATE TABLE usuario_estabelecimentos (id_usuario int, id_estabelecimento uuid, tipo_acesso text, ativo boolean, status text,
  created_at timestamptz DEFAULT NOW(), convidado_por int);
CREATE TABLE usuario_empresas (id_usuario int, id_empresa uuid, tipo_acesso text, ativo boolean, status text);
CREATE TABLE usuario_refresh_tokens (id_usuario int, created_at timestamptz DEFAULT NOW());
CREATE TABLE cardapio_produto (id uuid PRIMARY KEY, id_estabelecimento uuid, nome text, imagem_url text, emoji text, preco_base numeric(10,2),
  ativo boolean DEFAULT TRUE, disponivel boolean DEFAULT TRUE, created_at timestamptz DEFAULT NOW(), updated_at timestamptz DEFAULT NOW(), deleted_at timestamptz);
CREATE TABLE delivery_zona (estabelecimento_id uuid, ativo boolean);
CREATE TABLE canal_whatsapp (id_estabelecimento uuid, status text, numero_e164 text, updated_at_utc timestamptz DEFAULT NOW());
CREATE TABLE motoboy (id int PRIMARY KEY, is_simulated boolean);
CREATE TABLE motoboy_estabelecimento (motoboy_id int, estabelecimento_id uuid, ativo boolean);
CREATE TABLE impressao_estacao (estabelecimento_id uuid, ativa boolean, revogada_em timestamptz);
CREATE TABLE pedido (id int PRIMARY KEY, id_estabelecimento uuid, data_pedido varchar, status_pedido int, origem text, value numeric,
  itens_json jsonb, ifood_order_id text);
CREATE TABLE pedido_item (id bigserial PRIMARY KEY, pedido_id int, produto_id uuid, nome text, quantidade numeric, ordem int DEFAULT 0);
CREATE TABLE pedido_notificacao (pedido_id int, status text, enviada_em timestamptz);
CREATE TABLE estabelecimento_horario (id bigserial PRIMARY KEY, estabelecimento_id uuid, dia_semana smallint, fechado boolean NOT NULL DEFAULT FALSE,
  abre_as time, fecha_as time, UNIQUE (estabelecimento_id, dia_semana));
CREATE TABLE estabelecimento_horario_especial (estabelecimento_id uuid, data date, fechado boolean NOT NULL DEFAULT FALSE, abre_as time, fecha_as time,
  motivo text, UNIQUE (estabelecimento_id, data));
CREATE TABLE gestao_nota (id bigserial PRIMARY KEY, estabelecimento_id uuid, texto text, autor_id int, criado_em timestamptz DEFAULT NOW());
CREATE TABLE chamado (id bigserial PRIMARY KEY, estabelecimento_id uuid, status text, criado_em timestamptz DEFAULT NOW(), prazo_em timestamptz);
CREATE TABLE chamado_mensagem (chamado_id bigint, da_zippy boolean, criado_em timestamptz DEFAULT NOW());
CREATE TABLE crm_oportunidade (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), nome_empresa text NOT NULL DEFAULT 'Bistrô', nome_contato text NOT NULL DEFAULT 'Ana',
  telefone text NOT NULL DEFAULT '+5534991480112', email text, cnpj text, tipo text DEFAULT 'saas', responsavel_usuario_id int,
  coluna crm_kanban_col NOT NULL DEFAULT 'conversa', status crm_oportunidade_status NOT NULL DEFAULT 'ativo', proposta_json jsonb,
  proposta_enviada_em timestamptz, valor_mensal_est numeric, valor_impl_est numeric, deleted_at timestamptz, closed_at timestamptz, updated_at timestamptz DEFAULT NOW());
CREATE TABLE crm_oportunidade_historico (id bigserial PRIMARY KEY, id_oportunidade uuid, id_usuario int NOT NULL, acao text, detalhe text);
CREATE TABLE crm_contrato (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), id_oportunidade uuid, estabelecimento_id uuid, responsavel_usuario_id int,
  dia_vencimento int, created_at timestamptz DEFAULT NOW());
CREATE TABLE gestao_acao_log (id bigserial PRIMARY KEY, usuario_id int, estabelecimento_id uuid, acao text NOT NULL, detalhe text, criado_em timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE conversas (id uuid PRIMARY KEY);
CREATE TABLE clientes (id uuid PRIMARY KEY);
CREATE TABLE cardapio_pedido_publico (id uuid PRIMARY KEY, id_estabelecimento uuid, status_pagamento text, updated_at timestamptz);
CREATE TABLE cardapio_web_config (id_estabelecimento uuid PRIMARY KEY, nome_publico text);
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
CREATE TABLE estabelecimento_situacao_log (id bigserial PRIMARY KEY, estabelecimento_id uuid, acao text, situacao_antes text, situacao_depois text,
  motivo text, usuario_id int, detalhes jsonb, criado_em timestamptz DEFAULT NOW());
CREATE TABLE pacotes_comerciais (chave text PRIMARY KEY, nome text, modulos_ativos modulo_enum[], motoboys_base int, preco numeric(10,2), preco_anual numeric(10,2),
  cor text, icone text, frase text, arquivado boolean DEFAULT FALSE, ordem int DEFAULT 1, atualizado_em timestamptz, atualizado_por int, pacotes_motoboy_base int);
CREATE TABLE produtos_avulsos (id bigserial PRIMARY KEY, nome text, preco numeric(10,2), modulos_ativos modulo_enum[] DEFAULT '{}', motoboys int DEFAULT 0,
  cor text, arquivado boolean DEFAULT FALSE, atualizado_em timestamptz);
CREATE TABLE motoboy_pacotes (id bigserial PRIMARY KEY, estabelecimento_id uuid, quantidade int, periodicidade text, inicio_utc timestamptz,
  fim_utc timestamptz, lancado_por int, lancado_em timestamptz DEFAULT NOW(), cancelado_em timestamptz, cancelado_por int);
INSERT INTO pacotes_comerciais VALUES ('rota','Rota','{GERAL,PEDIDOS,MAPA}',0,249,2490,null,null,null,false,2);
INSERT INTO estabelecimentos (id, nome_fantasia, situacao_comercial, operacao_iniciada_em, logradouro, numero, cidade, uf)
VALUES (@L, 'Loja', @S, CASE WHEN @S = 'implantacao' THEN NULL ELSE NOW() - INTERVAL '30 days' END, 'Rua A', '1', 'Uberlandia', 'MG');",
                new { L = db.Loja, S = situacao });
            await db.Migrar("20261031_01_mercadopago_nucleo.sql", "20261102_60_mercadopago_orders.sql", "20261101_40_assinaturas.sql",
                "20261104_10_pagamentos_multigateway.sql", "20261210_01_assinatura_regras.sql", "20261213_01_modulos_da_gestao.sql", "20261215_01_modulos_do_teste.sql",
                "20261216_01_fases_e_funcoes.sql", "20261219_01_plano_teste_padrao.sql", "20261223_01_ficha_da_loja.sql",
                "20261127_01_acompanhamento_fases.sql", "20261127_02_acompanhamento_saude.sql", "20261127_03_acompanhamento_incidentes.sql",
                "20261127_04_crm_relacionamento.sql", "20261127_17_crm_jornada_comercial.sql", MigracaoAbertura, MigracaoImplantacao);
            return db;
        }

        /// <summary>Tudo o que o checklist le: dono que ja entrou, cardapio, area, WhatsApp, motoboy e impressora.</summary>
        public async Task Preparar(bool pedidoTesteEntregue = false)
        {
            await Execute(@"
INSERT INTO usuario_estabelecimentos (id_usuario, id_estabelecimento, tipo_acesso, ativo, status, convidado_por) VALUES (20, @L, 'gerente_estabelecimento', TRUE, 'ativo', 7);
INSERT INTO usuario_refresh_tokens (id_usuario) VALUES (20);
INSERT INTO cardapio_produto (id, id_estabelecimento, nome, preco_base) VALUES (gen_random_uuid(), @L, 'Pizza', 50);
UPDATE estabelecimentos SET raio_entrega_km = 5;
INSERT INTO canal_whatsapp (id_estabelecimento, status, numero_e164) VALUES (@L, 'ativo', '+5534991480112');
INSERT INTO motoboy (id, is_simulated) VALUES (1, FALSE);
INSERT INTO motoboy_estabelecimento (motoboy_id, estabelecimento_id, ativo) VALUES (1, @L, TRUE);
INSERT INTO impressao_estacao (estabelecimento_id, ativa) VALUES (@L, TRUE);", new { L = Loja });
            if (!pedidoTesteEntregue) return;
            var id = (await Fases().ResolverAsync(Loja, default))!.Id;
            // O pedido de teste vale a partir da entrada em implantacao.
            await Execute(@"INSERT INTO acompanhamento_pedido_teste (acompanhamento_id, estabelecimento_id, criado_por, criado_em, entregue_em)
VALUES (@A, @L, 7, NOW() + INTERVAL '1 second', NOW() + INTERVAL '2 seconds')", new { A = id, L = Loja });
        }

        public AcompanhamentoPostgresStore Fases() => new(Source, new MemoryCache(new MemoryCacheOptions()));

        public ImplantacaoService Implantacao() =>
            new(Fases(), new ImplantacaoPostgresStore(Source), Mock.Of<IImplantacaoAcoes>(), Mock.Of<ICrmService>());

        public AcompanhamentoService Passagens() => new(Fases(), Mock.Of<IProntidaoService>(), Mock.Of<ICrmService>(), null, Implantacao());

        public SituacaoComercialService Situacao()
        {
            var prontidao = new Mock<IProntidaoService>();
            prontidao.Setup(p => p.ObterAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ProntidaoDto("implantacao", 100, true, 0, null, null, Array.Empty<ProntidaoItemDto>()));
            return new SituacaoComercialService(Source, new MemoryCache(new MemoryCacheOptions()), prontidao.Object);
        }

        public async Task Migrar(params string[] arquivos)
        {
            foreach (var arquivo in arquivos)
                await Execute(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", arquivo)));
        }

        public async Task Execute(string sql, object? args = null)
        {
            await using var cx = await Source.OpenConnectionAsync();
            await cx.ExecuteAsync(sql, args);
        }

        public async Task<T> Scalar<T>(string sql)
        {
            await using var cx = await Source.OpenConnectionAsync();
            return (await cx.ExecuteScalarAsync<T>(sql))!;
        }

        public async ValueTask DisposeAsync()
        {
            await Source.DisposeAsync();
            await using var cx = new NpgsqlConnection(_base);
            await cx.OpenAsync();
            await cx.ExecuteAsync($"DROP SCHEMA IF EXISTS {_schema} CASCADE");
        }
    }
}
