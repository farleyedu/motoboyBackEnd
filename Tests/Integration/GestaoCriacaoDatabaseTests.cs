using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using APIBack.Controllers;
using APIBack.Repository;
using APIBack.Repository.Interface;
using APIBack.Service;
using APIBack.Service.Interface;
using Dapper;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// Criar empresa e loja pela Gestao (P1, P2, P6 do teste de ponta a ponta de 07/12/2026), pelo pipeline MVC de verdade: controllers,
/// GestaoService e o SQL do GestaoRepository num schema aleatorio do PostgreSQL local. O schema segue o de producao no que importa para
/// o P1: estabelecimentos tem data_criacao e NAO tem created_at (nenhuma migration cria created_at nessa tabela).
/// </summary>
public sealed class GestaoCriacaoDatabaseTests
{
    private const int Zippy = 1;

    // Cadastro minimo do modal "Nova loja": nome, cidade e tipo; o WhatsApp vem no padrao ("o cliente conecta depois").
    private static object LojaMinima(string nome, string modo = "proprio", string? cnpj = null, Guid? empresa = null, string? planoTeste = null) => new
    {
        empresaId = empresa,
        nomeFantasia = nome,
        cidade = "Uberlandia",
        cnpjLoja = cnpj,
        tipoEstabelecimentoId = "tipo-restaurante", // o painel manda esse texto; o LenientGuidConverter vira null e vale o slug
        tipoEstabelecimentoSlug = "restaurante",
        tipoEstabelecimentoNome = "Restaurante / Delivery",
        modulosAtivos = new[] { "Usuarios", "Pedidos", "Delivery", "Mapa", "Clientes", "Cardapio", "CardapioWeb", "Whatsapp" },
        planoTeste,
        whatsapp = new { modo }
    };

    [DeliveryDatabaseFact]
    public async Task Empresa_nova_com_cadastro_minimo_nasce_com_loja_modulos_e_gerente()
    {
        await Com(async app =>
        {
            var resposta = await app.Post("/api/gestao/empresas", new { nomeFantasia = "Lanchonete QA", cidadeBase = "Uberlandia", initialEstablishment = LojaMinima("Lanchonete QA") });
            var corpo = await resposta.Content.ReadAsStringAsync();
            Assert.True(resposta.StatusCode == HttpStatusCode.Created, $"{(int)resposta.StatusCode} {corpo}");

            Assert.Equal(1, await app.Escalar<int>("SELECT count(*)::int FROM empresas"));
            Assert.Equal("Lanchonete QA|lanchonete-qa|restaurante", await app.Escalar<string>(@"
SELECT e.nome_fantasia || '|' || e.slug || '|' || te.slug FROM estabelecimentos e JOIN tipo_estabelecimento te ON te.id = e.id_tipo_estabelecimento"));
            var modulos = await app.Escalar<string[]>("SELECT modulos_ativos::text[] FROM estabelecimentos");
            Assert.Contains("PEDIDOS", modulos);
            Assert.Contains("DELIVERY", modulos);
            // Plano de teste padrao aplicado na criacao.
            Assert.Equal("padrao", await app.Escalar<string>("SELECT modulos_teste_conjunto FROM estabelecimentos"));
            // Servico padrao do tipo ligado (modulos_exigidos e TEXT[], o segundo suspeito do P1).
            Assert.Contains("cardapio_web", await app.Escalar<string>("SELECT string_agg(servico_codigo, ',') FROM estabelecimento_servico"));

            // Gerente padrao criado, ligado a empresa e a loja; o link do primeiro acesso vem na resposta (ou o motivo de nao vir).
            Assert.Equal("gerente_empresa|gerente_estabelecimento|true", await app.Escalar<string>(@"
SELECT ue.tipo_acesso || '|' || us.tipo_acesso || '|' || u.senha_pendente FROM usuario u
  JOIN usuario_empresas ue ON ue.id_usuario = u.id JOIN usuario_estabelecimentos us ON us.id_usuario = u.id WHERE u.is_super_admin = FALSE"));
            var dados = JsonDocument.Parse(corpo).RootElement.GetProperty("data");
            Assert.Equal("Lanchonete QA", dados.GetProperty("nomeFantasia").GetString());
            Assert.True(dados.TryGetProperty("acessoResponsavelErro", out var erro) && erro.GetString() is { Length: > 0 },
                "sem servico de acesso no teste: a resposta diz como gerar o link depois");
        });
    }

    [DeliveryDatabaseFact]
    public async Task Loja_em_empresa_existente_aceita_proprio_e_proprio_depois_e_vincula_o_gerente_da_empresa()
    {
        await Com(async app =>
        {
            var empresa = await app.CriarEmpresa("Rede QA", "Loja Um");

            foreach (var (nome, modo) in new[] { ("Loja Dois", "proprio"), ("Loja Tres", "proprio_depois") })
            {
                var resposta = await app.Post("/api/gestao/estabelecimentos", LojaMinima(nome, modo, empresa: empresa));
                var corpo = await resposta.Content.ReadAsStringAsync();
                Assert.True(resposta.StatusCode == HttpStatusCode.Created, $"{modo}: {(int)resposta.StatusCode} {corpo}");
            }

            Assert.Equal(3, await app.Escalar<int>("SELECT count(*)::int FROM estabelecimentos WHERE id_empresa = '" + empresa + "'"));
            // Um gerente so (o da empresa), ligado as tres lojas; nenhum gerente novo.
            Assert.Equal("1|3", await app.Escalar<string>(@"
SELECT count(DISTINCT u.id) || '|' || count(us.*) FROM usuario u JOIN usuario_estabelecimentos us ON us.id_usuario = u.id WHERE u.is_super_admin = FALSE"));
        });
    }

    [DeliveryDatabaseFact]
    public async Task Whatsapp_com_modo_desconhecido_e_recusado_nas_duas_rotas_sem_gravar_nada()
    {
        await Com(async app =>
        {
            // Antes do P2 a rota de empresa ignorava o bloco whatsapp; agora valida igual a de loja.
            var empresaNova = await app.Post("/api/gestao/empresas", new { nomeFantasia = "Empresa X", initialEstablishment = LojaMinima("Loja X", "xyz") });
            Assert.True((int)empresaNova.StatusCode is >= 400 and < 500, await empresaNova.Content.ReadAsStringAsync());
            Assert.Equal(0, await app.Escalar<int>("SELECT count(*)::int FROM empresas"));

            var empresa = await app.CriarEmpresa("Rede QA", "Loja Um");
            var loja = await app.Post("/api/gestao/estabelecimentos", LojaMinima("Loja Dois", "xyz", empresa: empresa));
            Assert.True((int)loja.StatusCode is >= 400 and < 500, await loja.Content.ReadAsStringAsync());
            Assert.Equal(1, await app.Escalar<int>("SELECT count(*)::int FROM estabelecimentos"));
        });
    }

    [DeliveryDatabaseFact]
    public async Task Duplicado_vira_409_com_codigo_proprio_e_mensagem_em_portugues()
    {
        await Com(async app =>
        {
            var primeira = await app.Post("/api/gestao/empresas", new { nomeFantasia = "Rede QA", cnpj = "11.222.333/0001-81", initialEstablishment = LojaMinima("Loja Um", cnpj: "11222333000181") });
            Assert.Equal(HttpStatusCode.Created, primeira.StatusCode);

            var repetida = await app.Post("/api/gestao/empresas", new { nomeFantasia = "Rede QA 2", cnpj = "11222333000181", initialEstablishment = LojaMinima("Loja Dois") });
            var corpo = JsonDocument.Parse(await repetida.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
            Assert.Equal("EMPRESA_DUPLICADA", corpo.GetProperty("code").GetString());
            Assert.Contains("Já existe uma empresa com este CNPJ", corpo.GetProperty("error").GetString());
            Assert.Equal("empresas_cnpj_key", corpo.GetProperty("details").GetProperty("restricao").GetString());
            // Uma transacao so: nem empresa nem loja da tentativa repetida.
            Assert.Equal("1|1", await app.Escalar<string>("SELECT (SELECT count(*) FROM empresas) || '|' || (SELECT count(*) FROM estabelecimentos)"));

            var empresa = await app.Escalar<Guid>("SELECT id FROM empresas");
            var lojaRepetida = await app.Post("/api/gestao/estabelecimentos", LojaMinima("Loja Dois", cnpj: "11222333000181", empresa: empresa));
            var corpoLoja = JsonDocument.Parse(await lojaRepetida.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(HttpStatusCode.Conflict, lojaRepetida.StatusCode);
            Assert.Equal("ESTABELECIMENTO_DUPLICADO", corpoLoja.GetProperty("code").GetString());
            Assert.Equal("Já existe uma loja com este CNPJ.", corpoLoja.GetProperty("error").GetString());
            Assert.Equal(1, await app.Escalar<int>("SELECT count(*)::int FROM estabelecimentos"));
        });
    }

    [DeliveryDatabaseFact]
    public async Task Empresa_inexistente_plano_de_teste_invalido_e_falha_de_banco_dizem_o_que_houve_e_nao_gravam_nada()
    {
        await Com(async app =>
        {
            var semEmpresa = await app.Post("/api/gestao/estabelecimentos", LojaMinima("Loja Solta", empresa: Guid.NewGuid()));
            Assert.Equal(HttpStatusCode.NotFound, semEmpresa.StatusCode);
            Assert.Equal("EMPRESA_NAO_ENCONTRADA", JsonDocument.Parse(await semEmpresa.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());

            var planoRuim = await app.Post("/api/gestao/empresas", new { nomeFantasia = "Empresa Y", initialEstablishment = LojaMinima("Loja Y", planoTeste: "xyz") });
            var corpoPlano = await planoRuim.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.UnprocessableEntity, planoRuim.StatusCode); // validacao da Gestao responde 422
            Assert.Contains("planoTeste", corpoPlano);
            Assert.Equal(0, await app.Escalar<int>("SELECT count(*)::int FROM empresas"));

            // Falha de banco no meio (coluna que o INSERT da loja usa): 500 com a etapa e o codigo do PostgreSQL, e nada gravado.
            await app.Executar("ALTER TABLE estabelecimentos DROP COLUMN tempo_preparo_min");
            var quebrada = await app.Post("/api/gestao/empresas", new { nomeFantasia = "Empresa Z", initialEstablishment = LojaMinima("Loja Z") });
            var corpo = JsonDocument.Parse(await quebrada.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(HttpStatusCode.InternalServerError, quebrada.StatusCode);
            Assert.Equal("EMPRESA_CRIACAO_FALHOU", corpo.GetProperty("code").GetString());
            Assert.Equal("inserir_loja", corpo.GetProperty("details").GetProperty("etapa").GetString());
            Assert.Equal(PostgresErrorCodes.UndefinedColumn, corpo.GetProperty("details").GetProperty("sqlState").GetString());
            Assert.Contains("Nada foi gravado", corpo.GetProperty("error").GetString());
            Assert.Equal("0|0|0", await app.Escalar<string>(
                "SELECT (SELECT count(*) FROM empresas) || '|' || (SELECT count(*) FROM estabelecimentos) || '|' || (SELECT count(*) FROM usuario WHERE NOT is_super_admin)"));
        });
    }

    private static object LojaZippyClick(Guid empresa, string nome, params string[] modulos) => new
    {
        empresaId = empresa, nomeFantasia = nome, tipoEstabelecimentoId = "tipo-zippyclick", tipoEstabelecimentoSlug = "zippyclick",
        tipoEstabelecimentoNome = "ZippyClick", modulosAtivos = modulos, planoTeste = "padrao", whatsapp = new { modo = "proprio_depois" }
    };

    private static readonly string[] Sete = { "ZC_CHECKOUT", "ZC_PAGINA", "ZC_OFERTAS", "ZC_DIVULGAR", "ZC_ENTREGA", "ZC_ASSINATURAS", "ZC_CHAT" };

    private static async Task<string> Migracao(params string[] caminho) =>
        await File.ReadAllTextAsync(Path.Combine(new[] { AppContext.BaseDirectory, "Migrations", "Delivery" }.Concat(caminho).ToArray()));

    [DeliveryDatabaseFact]
    public async Task Loja_ZippyClick_nasce_com_os_sete_e_reabrir_salvar_e_trocar_de_plano_mantem()
    {
        await Com(async app =>
        {
            await app.CriarEmpresa("Zippy", "Lanchonete");
            var empresa = await app.Escalar<Guid>("SELECT id FROM empresas");
            var resposta = await app.Post("/api/gestao/estabelecimentos", LojaZippyClick(empresa, "Cursos", Sete));
            Assert.True(resposta.StatusCode == HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync());
            const string DaLoja = " FROM estabelecimentos WHERE nome_fantasia LIKE 'Cursos%'";
            var id = await app.Escalar<Guid>("SELECT id" + DaLoja);
            var ativos = await app.Escalar<string[]>("SELECT modulos_ativos::text[]" + DaLoja);
            Assert.All(Sete, m => Assert.Contains(m, ativos));
            Assert.DoesNotContain("PEDIDOS", ativos);
            var teste = await app.Escalar<string[]>("SELECT modulos_teste::text[]" + DaLoja);
            Assert.All(Sete, m => Assert.Contains(m, teste));
            Assert.DoesNotContain("PEDIDOS", teste);
            Assert.Equal(0, await app.Escalar<int>($"SELECT count(*)::int FROM estabelecimento_servico WHERE id_estabelecimento = '{id}'"));

            // Salvar de novo o cadastro e trocar de plano (outro codigo escreve modulos_ativos): os sete continuam.
            var salvar = await app.Put($"/api/gestao/estabelecimentos/{id}", LojaZippyClick(empresa, "Cursos 2", Sete));
            Assert.True(salvar.IsSuccessStatusCode, await salvar.Content.ReadAsStringAsync());
            await app.Executar($"UPDATE estabelecimentos SET modulos_ativos = '{{GERAL,PEDIDOS}}' WHERE id = '{id}'");
            ativos = await app.Escalar<string[]>("SELECT modulos_ativos::text[]" + DaLoja);
            Assert.All(Sete, m => Assert.Contains(m, ativos));

            // Loja que ja existia nao ganhou modulo.
            Assert.DoesNotContain(await app.Escalar<string[]>("SELECT modulos_ativos::text[] FROM estabelecimentos WHERE nome_fantasia = 'Lanchonete'"), m => m.StartsWith("ZC_"));
        });
    }

    [DeliveryDatabaseFact]
    public async Task ZippyClick_sem_checkout_e_sem_pagina_nao_salva_e_explica()
    {
        await Com(async app =>
        {
            await app.CriarEmpresa("Zippy", "Lanchonete");
            var empresa = await app.Escalar<Guid>("SELECT id FROM empresas");
            var resposta = await app.Post("/api/gestao/estabelecimentos", LojaZippyClick(empresa, "Cursos", "ZC_CHAT"));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
            Assert.Contains("Checkout ou P", await resposta.Content.ReadAsStringAsync());
            Assert.Equal(1, await app.Escalar<int>("SELECT count(*)::int FROM estabelecimentos"));
        });
    }

    [DeliveryDatabaseFact]
    public async Task Desligar_o_checkout_leva_os_dependentes_e_o_ultimo_nao_desliga()
    {
        await Com(async app =>
        {
            await app.CriarEmpresa("Zippy", "Lanchonete");
            var empresa = await app.Escalar<Guid>("SELECT id FROM empresas");
            await app.Post("/api/gestao/estabelecimentos", LojaZippyClick(empresa, "Cursos", Sete));
            var id = await app.Escalar<Guid>("SELECT id FROM estabelecimentos WHERE nome_fantasia = 'Cursos'");
            var servico = new ModulosDaLojaService(app.Source, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));
            foreach (var (lista, coluna) in new[] { ("teste", "modulos_teste"), ("plano", "modulos_ativos") })
            {
                await servico.AlterarAsync(id, "ZC_CHECKOUT", new AlterarModuloRequest { Ligado = false, Lista = lista }, Zippy);
                var ficou = (await app.Escalar<string[]>($"SELECT {coluna}::text[] FROM estabelecimentos WHERE id = '{id}'")).Where(m => m.StartsWith("ZC_")).OrderBy(m => m);
                Assert.Equal(new[] { "ZC_CHAT", "ZC_DIVULGAR", "ZC_PAGINA" }, ficou);
                var ex = await Assert.ThrowsAsync<ModuloDaLojaException>(() =>
                    servico.AlterarAsync(id, "ZC_PAGINA", new AlterarModuloRequest { Ligado = false, Lista = lista }, Zippy));
                Assert.Contains("Checkout ou P", ex.Message);
            }
        });
    }

    [DeliveryDatabaseFact]
    public async Task As_migracoes_do_ZippyClick_repetem_conferem_e_desfazem()
    {
        await Com(async app =>
        {
            foreach (var arquivo in new[] { "20270112_01_modulos_zippyclick.sql", "20270112_02_tipo_zippyclick.sql" }) await app.Executar(await Migracao(arquivo));
            var conferir = (await Migracao("20270112_03_zippyclick_verify.sql")).TrimEnd().TrimEnd(';');
            Assert.Equal("4|t", await app.Escalar<string>("SELECT count(*) || '|' || (bool_and(ok))::text FROM (" + conferir + ") v").ContinueWith(t => t.Result.Replace("true", "t")));

            await app.CriarEmpresa("Zippy", "Lanchonete");
            var empresa = await app.Escalar<Guid>("SELECT id FROM empresas");
            await app.Post("/api/gestao/estabelecimentos", LojaZippyClick(empresa, "Cursos", Sete));
            var antes = await app.Escalar<string>("SELECT modulos_ativos::text FROM estabelecimentos WHERE nome_fantasia = 'Lanchonete'");
            foreach (var arquivo in new[] { "20270112_02_tipo_zippyclick.down.sql", "20270112_01_modulos_zippyclick.down.sql" }) await app.Executar(await Migracao("rollback", arquivo));
            Assert.DoesNotContain("ZC_", await app.Escalar<string>("SELECT string_agg(modulos_ativos::text || coalesce(modulos_teste::text, '') || modulos_ligados_gestao::text, '') FROM estabelecimentos"));
            Assert.Equal(antes, await app.Escalar<string>("SELECT modulos_ativos::text FROM estabelecimentos WHERE nome_fantasia = 'Lanchonete'"));
            Assert.Equal("false", await app.Escalar<string>("SELECT ativo::text FROM tipo_estabelecimento WHERE slug = 'zippyclick'"));
        });
    }

    private sealed class App(HttpClient client, NpgsqlDataSource source)
    {
        public NpgsqlDataSource Source => source;

        public Task<HttpResponseMessage> Put(string url, object corpo) => client.PutAsJsonAsync(url, corpo);

        public Task<HttpResponseMessage> Post(string url, object corpo) => client.PostAsJsonAsync(url, corpo);

        public async Task<Guid> CriarEmpresa(string nome, string loja)
        {
            var resposta = await Post("/api/gestao/empresas", new { nomeFantasia = nome, initialEstablishment = LojaMinima(loja) });
            var corpo = await resposta.Content.ReadAsStringAsync();
            Assert.True(resposta.StatusCode == HttpStatusCode.Created, $"{(int)resposta.StatusCode} {corpo}");
            return JsonDocument.Parse(corpo).RootElement.GetProperty("data").GetProperty("id").GetGuid();
        }

        public async Task<T> Escalar<T>(string sql)
        {
            await using var connection = await source.OpenConnectionAsync();
            return (await connection.ExecuteScalarAsync<T>(sql))!;
        }

        public async Task Executar(string sql)
        {
            await using var connection = await source.OpenConnectionAsync();
            await connection.ExecuteAsync(sql);
        }
    }

    private static async Task Com(Func<App, Task> teste)
    {
        var baseOptions = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")!);
        if (baseOptions.Host != "127.0.0.1" && baseOptions.Host != "localhost") throw new InvalidOperationException("Use apenas PostgreSQL local para estes testes.");
        var schema = "gestao_criacao_" + Guid.NewGuid().ToString("N");
        await using var admin = NpgsqlDataSource.Create(baseOptions.ConnectionString);
        await using (var connection = await admin.OpenConnectionAsync()) await connection.ExecuteAsync($"CREATE SCHEMA {schema}");
        var options = new NpgsqlConnectionStringBuilder(baseOptions.ConnectionString) { SearchPath = schema };
        await using var source = NpgsqlDataSource.Create(options.ConnectionString);
        APIBack.Infrastructure.DapperConfiguration.Configure();
        try
        {
            await Semear(source);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Configuration["ConnectionStrings:DefaultConnection"] = options.ConnectionString;
            builder.Services.AddScoped<IGestaoRepository, GestaoRepository>();
            builder.Services.AddScoped<IGestaoService>(sp => new GestaoService(sp.GetRequiredService<IGestaoRepository>(), sp.GetRequiredService<ILogger<GestaoService>>()));
            builder.Services.AddControllers()
                .AddApplicationPart(typeof(GestaoEmpresasController).Assembly);
            await using var app = builder.Build();
            app.Use(async (context, next) =>
            {
                context.Items["UserId"] = Zippy;
                context.Items["IsSuperAdmin"] = true;
                await next();
            });
            app.MapControllers();
            await app.StartAsync();
            try
            {
                var endereco = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                using var client = new HttpClient { BaseAddress = new Uri(endereco) };
                await teste(new App(client, source));
            }
            finally { await app.StopAsync(); }
        }
        finally
        {
            await using var connection = await admin.OpenConnectionAsync();
            await connection.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }

    private static async Task Semear(NpgsqlDataSource source)
    {
        await using var connection = await source.OpenConnectionAsync();
        await connection.ExecuteAsync(@"
CREATE TYPE modulo_enum AS ENUM ('GERAL','USUARIOS','CARDAPIO','CARDAPIOWEB','PEDIDOS','CLIENTES','IMPRESSAO','IFOOD','WHATSAPP','MAPA','DELIVERY',
  'REMUNERACAO','INTELIGENCIA','FINANCEIRO','MESAS','SIMULADOR','SERVICOS','FAQ','DISPONIBILIDADE','EXPERIENCE','SOCIAL');
CREATE TYPE tipo_unidade_enum AS ENUM ('matriz', 'filial');
CREATE TABLE usuario (id serial PRIMARY KEY, nome text, email text UNIQUE, senha text, telefone_e164 text, is_super_admin boolean DEFAULT FALSE,
  senha_pendente boolean DEFAULT FALSE, ultimo_estabelecimento_acessado uuid, provider text, created_at timestamptz DEFAULT NOW(), updated_at timestamptz, deleted_at timestamptz);
CREATE TABLE empresas (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), id_int serial, nome_fantasia text NOT NULL, razao_social text,
  cnpj text CONSTRAINT empresas_cnpj_key UNIQUE, email text, telefone text, site text, timezone_iana text, ativo boolean NOT NULL DEFAULT TRUE, pausada boolean NOT NULL DEFAULT FALSE,
  data_criacao timestamptz DEFAULT NOW(), data_atualizacao timestamptz DEFAULT NOW());
CREATE TABLE tipo_estabelecimento (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), nome text, slug text, ativo boolean DEFAULT TRUE);
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), id_empresa uuid NOT NULL REFERENCES empresas(id),
  tipo_unidade tipo_unidade_enum, nome_fantasia text NOT NULL, cnpj_loja text CONSTRAINT estabelecimentos_cnpj_loja_key UNIQUE,
  inscricao_estadual text, inscricao_municipal text, telefone text, whatsapp_e164 text, email text, logradouro text, numero text, complemento text,
  bairro text, cidade text, uf text, cep text, latitude double precision, longitude double precision, url_logo text, ativo boolean DEFAULT TRUE,
  aceita_pedidos boolean DEFAULT TRUE, timezone_iana text, raio_entrega_km numeric, pedido_minimo numeric, taxa_entrega_fixa numeric,
  taxa_entrega_por_km numeric, tempo_preparo_min int, modulos_ativos modulo_enum[] NOT NULL DEFAULT '{}', plano_comercial text,
  motoboys_base int NOT NULL DEFAULT 0, id_tipo_estabelecimento uuid REFERENCES tipo_estabelecimento(id), slug text CONSTRAINT estabelecimentos_slug_key UNIQUE,
  status text, situacao_comercial text NOT NULL DEFAULT 'implantacao', operacao_iniciada_em timestamptz, teste_termina_em timestamptz,
  bloqueado_em timestamptz, bloqueado_por int, bloqueado_motivo text,
  data_criacao timestamptz DEFAULT NOW(), data_atualizacao timestamptz DEFAULT NOW());
CREATE TABLE usuario_empresas (id uuid PRIMARY KEY, id_usuario int, id_empresa uuid, tipo_acesso text, status text, convidado_por int, aprovado_por int,
  data_convite timestamptz, data_aprovacao timestamptz, data_remocao timestamptz, ativo boolean, created_at timestamptz, updated_at timestamptz,
  UNIQUE (id_usuario, id_empresa));
CREATE TABLE usuario_estabelecimentos (id uuid PRIMARY KEY, id_usuario int, id_estabelecimento uuid, tipo_acesso text, status text, convidado_por int, aprovado_por int,
  data_convite timestamptz, data_aprovacao timestamptz, data_remocao timestamptz, permissoes_customizadas jsonb, ativo boolean, created_at timestamptz, updated_at timestamptz,
  UNIQUE (id_usuario, id_estabelecimento));
CREATE TABLE modulos_disponiveis (id int PRIMARY KEY, nome text);
CREATE TABLE permissoes_padrao (tipo_acesso text, id_modulo int, permissoes jsonb);
INSERT INTO modulos_disponiveis VALUES (1, 'Pedidos');
INSERT INTO permissoes_padrao VALUES ('gerente_estabelecimento', 1, '[""visualizar"",""editar""]');
CREATE TABLE servico_catalogo (codigo text PRIMARY KEY, ativo boolean DEFAULT TRUE, modulos_exigidos text[] NOT NULL DEFAULT '{}');
CREATE TABLE tipo_servico (id_tipo_estabelecimento uuid, servico_codigo text, padrao boolean);
CREATE TABLE estabelecimento_servico (id_estabelecimento uuid, servico_codigo text, PRIMARY KEY (id_estabelecimento, servico_codigo));
INSERT INTO tipo_estabelecimento (nome, slug) VALUES ('Restaurante', 'restaurante');
INSERT INTO servico_catalogo VALUES ('cardapio_web', TRUE, '{CARDAPIOWEB}'), ('mesas', TRUE, '{MESAS}');
INSERT INTO tipo_servico SELECT id, 'cardapio_web', TRUE FROM tipo_estabelecimento UNION ALL SELECT id, 'mesas', TRUE FROM tipo_estabelecimento;
INSERT INTO usuario (id, nome, email, is_super_admin) VALUES (1, 'Zippy', 'zippy@teste.local', TRUE);
SELECT setval(pg_get_serial_sequence('usuario', 'id'), 100);
-- O que as migrations do teste e da ficha leem e alteram.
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
INSERT INTO pacotes_comerciais VALUES ('turbo','Turbo','{GERAL,PEDIDOS,MAPA,DELIVERY}',3,349,3490,null,null,null,false,3);");
        foreach (var arquivo in new[] { "20261031_01_mercadopago_nucleo.sql", "20261102_60_mercadopago_orders.sql", "20261101_40_assinaturas.sql",
                     "20261104_10_pagamentos_multigateway.sql", "20261210_01_assinatura_regras.sql", "20261213_01_modulos_da_gestao.sql",
                     "20261215_01_modulos_do_teste.sql", "20261216_01_fases_e_funcoes.sql", "20261219_01_plano_teste_padrao.sql",
                     "20270112_01_modulos_zippyclick.sql", "20270112_02_tipo_zippyclick.sql" })
            await connection.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", arquivo)));
    }
}
