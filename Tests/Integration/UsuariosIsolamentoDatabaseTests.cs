using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using APIBack.Attributes;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Repository;
using APIBack.Automation.Repository.Interface;
using APIBack.Controllers;
using APIBack.IdentidadeWhatsapp;
using APIBack.Repository;
using APIBack.Repository.Interface;
using APIBack.Service;
using APIBack.Service.Interface;
using Dapper;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Moq;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

public sealed class DeliveryDatabaseTheoryAttribute : TheoryAttribute
{
    public DeliveryDatabaseTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")))
            Skip = "Defina TEST_DELIVERY_DATABASE com um PostgreSQL local para executar a integracao.";
    }
}

/// <summary>
/// Isolamento de usuarios entre lojas e empresas, pelo pipeline MVC de verdade (filtros de permissao, controllers,
/// servicos e SQL reais) num schema aleatorio do PostgreSQL local de teste. So as identidades sao controladas pelo teste.
/// </summary>
public sealed class UsuariosIsolamentoDatabaseTests
{
    private const int Zippy = 1, Dono = 2, GerenteEmpresa = 3, GerenteA = 4, AtendenteA = 5, AtendenteB = 6,
        Estrangeiro = 7, Compartilhado = 8, ZippyNaLojaA = 9, MotoboyCompartilhado = 10, GerenteB = 11;

    private static readonly Guid Empresa1 = Guid.Parse("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Empresa2 = Guid.Parse("11111111-0000-0000-0000-000000000002");
    private static readonly Guid LojaA = Guid.Parse("22222222-0000-0000-0000-00000000000a");
    private static readonly Guid LojaB = Guid.Parse("22222222-0000-0000-0000-00000000000b");
    private static readonly Guid LojaC = Guid.Parse("22222222-0000-0000-0000-00000000000c");

    private const string Hash = "hash-que-nunca-pode-sair";

    // ---- listagens -------------------------------------------------------------------------------------------

    [DeliveryDatabaseFact]
    public Task SuperadminVeTodasAsContasInclusiveOutrosSuperadmins() => Com(async app =>
    {
        var ids = await app.Ids("/api/gestao/usuarios", "zippy");
        Assert.Superset(new HashSet<int> { Zippy, ZippyNaLojaA, GerenteA, AtendenteB, Estrangeiro }, ids);
    });

    [DeliveryDatabaseFact]
    public Task GerenteDaLojaVeSoAPropriaLojaESemSuperadmin() => Com(async app =>
    {
        var esperados = new HashSet<int> { Dono, GerenteEmpresa, GerenteA, AtendenteA, Compartilhado, MotoboyCompartilhado };
        // Dono e gerente de empresa so aparecem porque tem vinculo com a loja A.
        Assert.Equal(esperados, await app.Ids("/api/gestao/usuarios", "gerenteA"));
        var equipe = await app.Ids("/api/configuracoes/estabelecimento/equipe", "gerenteA", "membros", "usuarioId");
        Assert.Equal(esperados, equipe);
        // A rota administrativa antiga exige a permissao Usuarios, que o gerente de loja nao recebe.
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Enviar(HttpMethod.Get, "/api/admin/usuarios", "gerenteA")).StatusCode);
        Assert.Equal(esperados, await app.Ids("/api/admin/usuarios", "dono", "items", "id"));
    });

    [DeliveryDatabaseFact]
    public Task SuperadminVinculadoApareceSoParaSuperadmin() => Com(async app =>
    {
        Assert.Contains(ZippyNaLojaA, await app.Ids("/api/configuracoes/estabelecimento/equipe", "zippyNaLoja", "membros", "usuarioId"));
        Assert.Contains(ZippyNaLojaA, await app.Ids("/api/admin/usuarios", "zippyNaLoja", "items", "id"));
        foreach (var ator in new[] { "gerenteA", "dono", "gerenteEmpresa" })
        {
            Assert.DoesNotContain(ZippyNaLojaA, await app.Ids("/api/gestao/usuarios", ator));
            Assert.DoesNotContain(ZippyNaLojaA, await app.Ids("/api/configuracoes/estabelecimento/equipe", ator, "membros", "usuarioId"));
            if (ator != "gerenteA") Assert.DoesNotContain(ZippyNaLojaA, await app.Ids("/api/admin/usuarios", ator, "items", "id"));
        }
    });

    [DeliveryDatabaseFact]
    public Task DonoEGerenteDeEmpresaVeemSoAsLojasDaPropriaEmpresa() => Com(async app =>
    {
        foreach (var ator in new[] { "dono", "gerenteEmpresa" })
        {
            var ids = await app.Ids("/api/gestao/usuarios", ator);
            Assert.Superset(new HashSet<int> { GerenteA, AtendenteA, AtendenteB, GerenteB, Compartilhado }, ids);
            Assert.DoesNotContain(Estrangeiro, ids);
            Assert.DoesNotContain(Zippy, ids);
        }
    });

    [DeliveryDatabaseFact]
    public Task TokenDeGestorSemEmpresaNaoViraConsultaGlobal() => Com(async app =>
    {
        var resposta = await app.Enviar(HttpMethod.Get, "/api/gestao/usuarios", "gerenteSemEmpresa");
        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
    });

    // ---- escrita fora do escopo -------------------------------------------------------------------------------

    [DeliveryDatabaseTheory]
    [InlineData("gerenteA", ZippyNaLojaA)]
    [InlineData("gerenteA", Zippy)]
    [InlineData("dono", ZippyNaLojaA)]
    [InlineData("gerenteA", AtendenteB)]      // outra loja da mesma empresa
    [InlineData("gerenteA", Estrangeiro)]     // outra empresa
    [InlineData("dono", Estrangeiro)]
    [InlineData("gerenteEmpresa", Estrangeiro)]
    [InlineData("gerenteA", Compartilhado)]   // tambem trabalha na loja B: conta compartilhada
    [InlineData("gerenteA", GerenteEmpresa)]  // acima do nivel
    [InlineData("gerenteA", Dono)]
    [InlineData("gerenteEmpresa", Dono)]
    public Task AlvoForaDoAlcanceNaoEEditadoDesativadoNemExcluido(string ator, int alvo) => Com(async app =>
    {
        var antes = await app.Conta(alvo);
        var editar = await app.Enviar(HttpMethod.Put, $"/api/gestao/usuarios/{alvo}", ator, Cadastro("invasor@teste.local", "atendente", LojaA, senha: "senha-nova-123"));
        var status = await app.Enviar(HttpMethod.Patch, $"/api/gestao/usuarios/{alvo}/status", ator, new { status = "inativo" });
        var excluir = await app.Enviar(HttpMethod.Delete, $"/api/gestao/usuarios/{alvo}", ator);
        var whatsapp = await app.Enviar(HttpMethod.Post, $"/api/gestao/usuarios/{alvo}/whatsapp/revogacao", ator);

        Assert.All(new[] { editar, status, excluir, whatsapp }, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(antes, await app.Conta(alvo));
    });

    [DeliveryDatabaseFact]
    public Task GerenteAdministraSubordinadoExclusivoDaLoja() => Com(async app =>
    {
        var editar = await app.Enviar(HttpMethod.Put, $"/api/gestao/usuarios/{AtendenteA}", "gerenteA", Cadastro("atendente.a@teste.local", "atendente", LojaA, nome: "Nome novo"));
        Assert.Equal(HttpStatusCode.OK, editar.StatusCode);
        var status = await app.Enviar(HttpMethod.Patch, $"/api/gestao/usuarios/{AtendenteA}/status", "gerenteA", new { status = "inativo" });
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        var excluir = await app.Enviar(HttpMethod.Delete, $"/api/gestao/usuarios/{AtendenteA}", "gerenteA");
        Assert.Equal(HttpStatusCode.OK, excluir.StatusCode);
    });

    [DeliveryDatabaseTheory]
    [InlineData("dono", Compartilhado)]
    [InlineData("gerenteEmpresa", Compartilhado)]
    [InlineData("dono", GerenteB)]
    [InlineData("dono", GerenteEmpresa)]
    [InlineData("gerenteEmpresa", AtendenteB)]
    [InlineData("zippy", Estrangeiro)]
    [InlineData("zippy", ZippyNaLojaA)]
    public Task GestorDeEmpresaESuperadminAdministramOQueEDeles(string ator, int alvo) => Com(async app =>
    {
        var status = await app.Enviar(HttpMethod.Patch, $"/api/gestao/usuarios/{alvo}/status", ator, new { status = "inativo" });
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
    });

    [DeliveryDatabaseFact]
    public Task CadastroDoMotoboyCompartilhadoESoLeituraParaOGerenteDaLoja() => Com(async app =>
    {
        var ler = await app.Enviar(HttpMethod.Get, "/api/gestao/usuarios/motoboys/100/perfil", "gerenteA");
        Assert.Equal(HttpStatusCode.OK, ler.StatusCode);
        var corpo = await ler.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Loja C", corpo);
        var gravar = await app.Enviar(HttpMethod.Put, "/api/gestao/usuarios/motoboys/100/perfil", "gerenteA", new { nome = "Outro", pixChave = "invasor@pix" });
        Assert.Equal(HttpStatusCode.Forbidden, gravar.StatusCode);
        // Motoboy de teste sem conta, de outra empresa.
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Enviar(HttpMethod.Get, "/api/gestao/usuarios/motoboys/101/perfil", "gerenteA")).StatusCode);
    });

    // ---- permissoes ---------------------------------------------------------------------------------------------

    [DeliveryDatabaseFact]
    public Task PermissoesDeSuperadminNaoSaoLidasNemAlteradasPorGestorDaLoja() => Com(async app =>
    {
        var url = $"/api/estabelecimentos/permissoes/{Vinculo(ZippyNaLojaA, LojaA)}";
        Assert.Equal(HttpStatusCode.NotFound, (await app.Enviar(HttpMethod.Get, url, "gerenteA")).StatusCode);
        var gravar = await app.Enviar(HttpMethod.Patch, url, "gerenteA", new { permissoes = new Dictionary<string, string[]>() });
        Assert.Equal(HttpStatusCode.Forbidden, gravar.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.Enviar(HttpMethod.Get, url, "zippy")).StatusCode);
    });

    [DeliveryDatabaseFact]
    public Task PermissoesDeOutraLojaSaoRecusadas() => Com(async app =>
    {
        var url = $"/api/estabelecimentos/permissoes/{Vinculo(AtendenteB, LojaB)}";
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Enviar(HttpMethod.Get, url, "gerenteA")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Enviar(HttpMethod.Patch, url, "gerenteA", new { permissoes = new Dictionary<string, string[]>() })).StatusCode);
    });

    [DeliveryDatabaseTheory]
    [InlineData("super_admin")]
    [InlineData("dono")]
    [InlineData("gerente_empresa")]
    [InlineData("admin")]
    [InlineData("gerente_estabelecimento")]
    [InlineData("gerente")]
    public Task GerenteNaoCriaNemPromoveParaPapelDeGestao(string papel) => Com(async app =>
    {
        var criar = await app.Enviar(HttpMethod.Post, "/api/gestao/usuarios", "gerenteA", Cadastro("novo@teste.local", papel, LojaA, senha: "senha-123456"));
        var promover = await app.Enviar(HttpMethod.Put, $"/api/gestao/usuarios/{AtendenteA}", "gerenteA", Cadastro("atendente.a@teste.local", papel, LojaA));
        var admin = await app.Enviar(HttpMethod.Post, "/api/admin/usuarios", "dono", Cadastro("novo2@teste.local", papel, LojaA, senha: "senha-123456"));
        Assert.All(new[] { criar, promover, admin }, r => Assert.True(r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.UnprocessableEntity, r.StatusCode.ToString()));
        Assert.Equal(0, await app.Escalar<int>("SELECT COUNT(*)::int FROM usuario WHERE email LIKE 'novo%'"));
        Assert.Equal("atendente", await app.Escalar<string>($"SELECT tipo_acesso FROM usuario_estabelecimentos WHERE id_usuario = {AtendenteA} AND ativo"));
    });

    [DeliveryDatabaseFact]
    public Task GerenteNaoCriaUsuarioEmOutraLojaNemEmOutraEmpresa() => Com(async app =>
    {
        foreach (var (empresa, loja) in new[] { (Empresa1, LojaB), (Empresa2, LojaC), (Empresa1, LojaC) })
        {
            var criar = await app.Enviar(HttpMethod.Post, "/api/gestao/usuarios", "gerenteA", Cadastro("novo@teste.local", "atendente", loja, empresa, "senha-123456"));
            Assert.False(criar.IsSuccessStatusCode);
        }
        Assert.Equal(0, await app.Escalar<int>("SELECT COUNT(*)::int FROM usuario WHERE email = 'novo@teste.local'"));
    });

    [DeliveryDatabaseFact]
    public Task GerenteDaLojaNaoEntregaPermissaoQueNaoTem() => Com(async app =>
    {
        var pedido = Cadastro("novo@teste.local", "atendente", LojaA, senha: "senha-123456", permissoes: new()
        {
            ["Empresas"] = ["criar", "excluir"],
            ["Usuarios"] = ["excluir"],
            ["Delivery"] = ["visualizar", "confirmar_entrega"],
        });
        var criar = await app.Enviar(HttpMethod.Post, "/api/gestao/usuarios", "gerenteA", pedido);
        Assert.Equal(HttpStatusCode.Created, criar.StatusCode);
        var gravadas = await app.Escalar<string>("SELECT ue.permissoes_customizadas::text FROM usuario_estabelecimentos ue JOIN usuario u ON u.id = ue.id_usuario WHERE u.email = 'novo@teste.local'");
        var mapa = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(gravadas)!;
        Assert.Empty(mapa["Empresas"]);
        Assert.Empty(mapa["Usuarios"]);
        Assert.Contains("visualizar", mapa["Delivery"]);
        Assert.Contains("confirmar_entrega", mapa["Delivery"]);
    });

    // ---- usuario comum e endpoints legados ----------------------------------------------------------------------

    [DeliveryDatabaseFact]
    public Task UsuarioComumNaoUsaEndpointsAdministrativos() => Com(async app =>
    {
        foreach (var url in new[] { "/api/gestao/usuarios", "/api/admin/usuarios", "/api/admin/usuarios/contexto",
                     "/api/configuracoes/estabelecimento/equipe", $"/api/estabelecimentos/permissoes/{Vinculo(AtendenteA, LojaA)}", "/api/Usuario" })
        {
            var resposta = await app.Enviar(HttpMethod.Get, url, "atendente");
            Assert.True(resposta.StatusCode == HttpStatusCode.Forbidden, $"{url}: {resposta.StatusCode}");
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Enviar(HttpMethod.Get, "/api/gestao/usuarios", null)).StatusCode);
    });

    [DeliveryDatabaseTheory]
    [InlineData("gerenteA")]
    [InlineData("dono")]
    public Task EndpointLegadoGlobalESoDoSuperadmin(string ator) => Com(async app =>
    {
        var corpo = new { nome = "X", email = "x@teste.local", senha = "senha-123456" };
        var respostas = new[]
        {
            await app.Enviar(HttpMethod.Get, "/api/Usuario", ator),
            await app.Enviar(HttpMethod.Get, $"/api/Usuario/{Estrangeiro}", ator),
            await app.Enviar(HttpMethod.Post, "/api/Usuario", ator, corpo),
            await app.Enviar(HttpMethod.Put, $"/api/Usuario/{Zippy}", ator, corpo),
            await app.Enviar(HttpMethod.Delete, $"/api/Usuario/{Zippy}", ator),
        };
        Assert.All(respostas, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    });

    [DeliveryDatabaseFact]
    public Task NenhumaRespostaTrazSenhaOuHash() => Com(async app =>
    {
        var chamadas = new (HttpMethod, string, string, object?)[]
        {
            (HttpMethod.Get, "/api/Usuario", "zippy", null),
            (HttpMethod.Get, $"/api/Usuario/{AtendenteA}", "zippy", null),
            (HttpMethod.Post, "/api/Usuario", "zippy", new { nome = "Legado", email = "legado@teste.local", senha = "senha-123456" }),
            (HttpMethod.Get, "/api/gestao/usuarios", "zippy", null),
            (HttpMethod.Get, "/api/admin/usuarios", "dono", null),
            (HttpMethod.Get, "/api/admin/usuarios/contexto", "dono", null),
            (HttpMethod.Get, "/api/configuracoes/estabelecimento/equipe", "gerenteA", null),
            (HttpMethod.Post, "/api/gestao/usuarios", "gerenteA", Cadastro("resposta@teste.local", "atendente", LojaA, senha: "senha-123456")),
            (HttpMethod.Post, "/api/admin/usuarios", "dono", Cadastro("resposta2@teste.local", "atendente", LojaA, senha: "senha-123456")),
        };
        foreach (var (metodo, url, ator, corpo) in chamadas)
        {
            var resposta = await app.Enviar(metodo, url, ator, corpo);
            var texto = await resposta.Content.ReadAsStringAsync();
            Assert.True(resposta.IsSuccessStatusCode, $"{metodo} {url}: {(int)resposta.StatusCode} {texto}");
            Assert.DoesNotContain(Hash, texto);
            Assert.DoesNotContain("senha-123456", texto);
            Assert.DoesNotContain("\"senha", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("$2", texto);
        }
    });

    // ---- apoio --------------------------------------------------------------------------------------------------

    private static object Cadastro(string email, string papel, Guid loja, Guid? empresa = null, string? senha = null,
        string nome = "Pessoa", Dictionary<string, List<string>>? permissoes = null) => new
    {
        nome, email, tipoUsuario = papel, empresaId = empresa ?? Empresa1,
        estabelecimentoIds = new[] { loja }, senhaInicial = senha, permissoes = permissoes ?? new(),
    };

    private static Guid Vinculo(int usuario, Guid loja) =>
        new(usuario, 0, 0, loja.ToByteArray()[15], 0, 0, 0, 0, 0, 0, 1);

    private sealed record Ator(int Usuario, bool Zippy, Guid? Empresa, Guid? Loja, string PapelEmpresa, string Papel);

    private static readonly Dictionary<string, Ator> Atores = new()
    {
        ["zippy"] = new(Zippy, true, null, null, "", ""),
        ["zippyNaLoja"] = new(ZippyNaLojaA, true, Empresa1, LojaA, "colaborador", "atendente"),
        ["dono"] = new(Dono, false, Empresa1, LojaA, "dono", "gerente_estabelecimento"),
        ["gerenteEmpresa"] = new(GerenteEmpresa, false, Empresa1, LojaA, "gerente_empresa", "gerente_estabelecimento"),
        ["gerenteA"] = new(GerenteA, false, Empresa1, LojaA, "colaborador", "gerente_estabelecimento"),
        ["gerenteSemEmpresa"] = new(GerenteA, false, null, null, "dono", ""),
        ["atendente"] = new(AtendenteA, false, Empresa1, LojaA, "colaborador", "atendente"),
    };

    private sealed class App(HttpClient client, NpgsqlDataSource source)
    {
        public async Task<HttpResponseMessage> Enviar(HttpMethod metodo, string url, string? ator, object? corpo = null)
        {
            var pedido = new HttpRequestMessage(metodo, url);
            if (ator is not null) pedido.Headers.Add("X-Test-Actor", ator);
            if (corpo is not null) pedido.Content = JsonContent.Create(corpo);
            return await client.SendAsync(pedido);
        }

        public async Task<HashSet<int>> Ids(string url, string ator, string? lista = null, string campo = "id")
        {
            var resposta = await Enviar(HttpMethod.Get, url, ator);
            var texto = await resposta.Content.ReadAsStringAsync();
            Assert.True(resposta.IsSuccessStatusCode, $"{url}: {(int)resposta.StatusCode} {texto}");
            var dados = JsonDocument.Parse(texto).RootElement.GetProperty("data");
            if (lista is not null) dados = dados.GetProperty(lista);
            return dados.EnumerateArray().Select(item => item.GetProperty(campo).GetInt32()).ToHashSet();
        }

        public async Task<T> Escalar<T>(string sql)
        {
            await using var connection = await source.OpenConnectionAsync();
            return (await connection.ExecuteScalarAsync<T>(sql))!;
        }

        public Task<string> Conta(int usuario) => Escalar<string>($@"
SELECT concat_ws('|', u.nome, u.email, u.senha, u.deleted_at,
  (SELECT string_agg(concat_ws(':', id_estabelecimento, tipo_acesso, ativo, status), ',' ORDER BY id_estabelecimento) FROM usuario_estabelecimentos WHERE id_usuario = u.id),
  (SELECT string_agg(concat_ws(':', id_empresa, tipo_acesso, ativo, status), ',' ORDER BY id_empresa) FROM usuario_empresas WHERE id_usuario = u.id))
  FROM usuario u WHERE u.id = {usuario}");
    }

    private static async Task Com(Func<App, Task> teste)
    {
        var baseOptions = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")!);
        if (baseOptions.Host != "127.0.0.1" && baseOptions.Host != "localhost") throw new InvalidOperationException("Use apenas PostgreSQL local para estes testes.");
        var schema = "usuarios_" + Guid.NewGuid().ToString("N");
        await using var admin = NpgsqlDataSource.Create(baseOptions.ConnectionString);
        await using (var connection = await admin.OpenConnectionAsync()) await connection.ExecuteAsync($"CREATE SCHEMA {schema}");
        var options = new NpgsqlConnectionStringBuilder(baseOptions.ConnectionString) { SearchPath = schema };
        await using var source = NpgsqlDataSource.Create(options.ConnectionString);
        APIBack.Infrastructure.DapperConfiguration.Configure(); // o mesmo mapeamento do boot
        try
        {
            await Semear(source);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Configuration["ConnectionStrings:DefaultConnection"] = options.ConnectionString;
            builder.Services.AddSingleton(source);
            builder.Services.AddScoped<IGestaoRepository, GestaoRepository>();
            builder.Services.AddScoped<IAdminUsuariosRepository, AdminUsuariosRepository>();
            builder.Services.AddScoped<IUsuarioRepository, UsuarioRepository>();
            builder.Services.AddScoped<IEstabelecimentoSelectionRepository, EstabelecimentoSelectionRepository>();
            builder.Services.AddScoped<IGestaoService>(sp => new GestaoService(sp.GetRequiredService<IGestaoRepository>(),
                sp.GetRequiredService<ILogger<GestaoService>>()));
            builder.Services.AddScoped<IIdentidadeWhatsappEscopo>(sp => (GestaoService)sp.GetRequiredService<IGestaoService>());
            builder.Services.AddScoped<IAdminUsuariosService, AdminUsuariosService>();
            builder.Services.AddScoped<IUsuarioService, UsuarioService>();
            builder.Services.AddSingleton(Mock.Of<IAgenteRepository>());
            builder.Services.AddSingleton(Mock.Of<IIdentidadeWhatsappService>());
            builder.Services.AddControllers(o => o.Filters.Add(new APIBack.Attributes.AuthorizeAttribute()))
                .AddApplicationPart(typeof(UsuarioController).Assembly);
            await using var app = builder.Build();
            // Identidades controladas pelo teste: nenhuma sessao ou credencial real.
            app.Use(async (context, next) =>
            {
                if (Atores.TryGetValue(context.Request.Headers["X-Test-Actor"].ToString(), out var ator))
                {
                    context.Items["UserId"] = ator.Usuario;
                    context.Items["IsSuperAdmin"] = ator.Zippy;
                    context.Items["EmpresaId"] = ator.Empresa;
                    context.Items["EstabelecimentoId"] = ator.Loja;
                    context.Items["TipoAcessoEmpresa"] = ator.PapelEmpresa;
                    context.Items["TipoAcesso"] = ator.Papel;
                    context.Items["Permissoes"] = APIBack.Security.EstablishmentPermissions.ResolveForAccess(
                        null, new[] { "PEDIDOS", "DELIVERY" }, ator.PapelEmpresa, ator.Papel);
                }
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
CREATE TABLE usuario (id serial PRIMARY KEY, nome text, email text, senha text, telefone_e164 text, is_super_admin boolean DEFAULT FALSE,
  senha_pendente boolean DEFAULT FALSE, ultimo_estabelecimento_acessado uuid, provider text, created_at timestamptz DEFAULT NOW(), updated_at timestamptz, deleted_at timestamptz);
CREATE TABLE empresas (id uuid PRIMARY KEY, id_int serial, nome_fantasia text, razao_social text, cnpj text, email text, telefone text, site text,
  ativo boolean NOT NULL DEFAULT TRUE, pausada boolean NOT NULL DEFAULT FALSE, data_criacao timestamptz DEFAULT NOW(), data_atualizacao timestamptz DEFAULT NOW());
CREATE TABLE tipo_estabelecimento (id int PRIMARY KEY, nome text, slug text);
CREATE TABLE estabelecimentos (id uuid PRIMARY KEY, id_empresa uuid, id_tipo_estabelecimento int, nome_fantasia text, ativo boolean DEFAULT TRUE,
  status text DEFAULT 'ativo', modulos_ativos text[] DEFAULT '{PEDIDOS,DELIVERY}', cidade text, tipo_unidade text);
CREATE TABLE usuario_empresas (id uuid PRIMARY KEY, id_usuario int, id_empresa uuid, tipo_acesso text, status text, convidado_por int, aprovado_por int,
  data_convite timestamptz, data_aprovacao timestamptz, data_remocao timestamptz, ativo boolean, created_at timestamptz, updated_at timestamptz,
  UNIQUE (id_usuario, id_empresa));
CREATE TABLE usuario_estabelecimentos (id uuid PRIMARY KEY, id_usuario int, id_estabelecimento uuid, tipo_acesso text, status text, convidado_por int, aprovado_por int,
  data_convite timestamptz, data_aprovacao timestamptz, data_remocao timestamptz, permissoes_customizadas jsonb, ativo boolean, created_at timestamptz, updated_at timestamptz,
  UNIQUE (id_usuario, id_estabelecimento));
CREATE TABLE modulos_disponiveis (id int PRIMARY KEY, nome text);
CREATE TABLE permissoes_padrao (tipo_acesso text, id_modulo int, permissoes jsonb);
CREATE TABLE motoboy (id int PRIMARY KEY, id_usuario int, canonical_motoboy_id int, nome text, avatar text, telefone text, cpf text, data_nascimento date,
  cep text, logradouro text, numero text, complemento text, bairro text, cidade text, uf text, tipo_veiculo text, placa_moto text, marca_moto text,
  modelo_moto text, renavam_moto text, cnh_numero text, cnh_categoria text, cnh_validade date, pix_tipo text, pix_chave text, banco_nome text,
  banco_agencia text, banco_conta text, status_cadastro text, is_simulated boolean DEFAULT FALSE, id_estabelecimento uuid, status int);
CREATE TABLE motoboy_estabelecimento (motoboy_id int, estabelecimento_id uuid, ativo boolean, disabled_at_utc timestamptz, updated_at_utc timestamptz);
CREATE TABLE motoboy_active_sessions (motoboy_id int, id_estabelecimento uuid, ended_at_utc timestamptz, expires_at_utc timestamptz);
");
        await connection.ExecuteAsync(@"
INSERT INTO empresas (id, nome_fantasia) VALUES (@Empresa1, 'Empresa 1'), (@Empresa2, 'Empresa 2');
INSERT INTO tipo_estabelecimento VALUES (1, 'restaurante', 'restaurante');
INSERT INTO estabelecimentos (id, id_empresa, id_tipo_estabelecimento, nome_fantasia) VALUES
  (@LojaA, @Empresa1, 1, 'Loja A'), (@LojaB, @Empresa1, 1, 'Loja B'), (@LojaC, @Empresa2, 1, 'Loja C');", new { Empresa1, Empresa2, LojaA, LojaB, LojaC });

        async Task Pessoa(int id, string email, bool zippy, string? papelEmpresa, Guid empresa, params (Guid Loja, string Papel)[] lojas)
        {
            await connection.ExecuteAsync("INSERT INTO usuario (id, nome, email, senha, is_super_admin) VALUES (@id, @email, @email, @Hash, @zippy)", new { id, email, Hash, zippy });
            if (papelEmpresa is not null)
                await connection.ExecuteAsync("INSERT INTO usuario_empresas (id, id_usuario, id_empresa, tipo_acesso, status, ativo) VALUES (gen_random_uuid(), @id, @empresa, @papelEmpresa, 'ativo', TRUE)", new { id, empresa, papelEmpresa });
            foreach (var (loja, papel) in lojas)
                await connection.ExecuteAsync("INSERT INTO usuario_estabelecimentos (id, id_usuario, id_estabelecimento, tipo_acesso, status, ativo) VALUES (@Id, @id2, @loja, @papel, 'ativo', TRUE)",
                    new { Id = Vinculo(id, loja), id2 = id, loja, papel });
        }

        await Pessoa(Zippy, "zippy@teste.local", true, null, Empresa1);
        await Pessoa(Dono, "dono@teste.local", false, "dono", Empresa1, (LojaA, "gerente_estabelecimento"), (LojaB, "gerente_estabelecimento"));
        await Pessoa(GerenteEmpresa, "gerente.empresa@teste.local", false, "gerente_empresa", Empresa1, (LojaA, "gerente_estabelecimento"));
        await Pessoa(GerenteA, "gerente.a@teste.local", false, "colaborador", Empresa1, (LojaA, "gerente_estabelecimento"));
        await Pessoa(GerenteB, "gerente.b@teste.local", false, "colaborador", Empresa1, (LojaB, "gerente_estabelecimento"));
        await Pessoa(AtendenteA, "atendente.a@teste.local", false, "colaborador", Empresa1, (LojaA, "atendente"));
        await Pessoa(AtendenteB, "atendente.b@teste.local", false, "colaborador", Empresa1, (LojaB, "atendente"));
        await Pessoa(Estrangeiro, "estrangeiro@teste.local", false, "colaborador", Empresa2, (LojaC, "atendente"));
        await Pessoa(Compartilhado, "compartilhado@teste.local", false, "colaborador", Empresa1, (LojaA, "atendente"), (LojaB, "atendente"));
        await Pessoa(ZippyNaLojaA, "zippy.loja@teste.local", true, "colaborador", Empresa1, (LojaA, "atendente"));
        await Pessoa(MotoboyCompartilhado, "motoboy@teste.local", false, "colaborador", Empresa1, (LojaA, "motoboy"));
        await connection.ExecuteAsync("SELECT setval(pg_get_serial_sequence('usuario', 'id'), 1000)");
        await connection.ExecuteAsync(@"
INSERT INTO motoboy (id, id_usuario, canonical_motoboy_id, nome) VALUES (100, @MotoboyCompartilhado, 100, 'Moto'), (101, NULL, 101, 'Simulado');
INSERT INTO motoboy_estabelecimento (motoboy_id, estabelecimento_id, ativo) VALUES (100, @LojaA, TRUE), (100, @LojaC, TRUE), (101, @LojaC, TRUE);",
            new { MotoboyCompartilhado, LojaA, LojaC });
    }
}
