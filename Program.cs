using APIBack.Repository;
using APIBack.Service.Interface;
using APIBack.Service;
using APIBack.Repository.Interface;
using Dapper;
using APIBack.Middleware;
using APIBack.Options;
// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using Serilog;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Infra;
using APIBack.Automation.Services;
using APIBack.Automation.Repository;
using APIBack.Automation.Repository.Interface;
using APIBack.Automation.Services.Interface;
using APIBack.Automation.Validators;
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================
using APIBack.Payments.MercadoPago;
using APIBack.Integrations.Ifood;
using APIBack.Integrations.Ifood.Config;
using System.Net;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using APIBack.Hubs;
using APIBack.Services;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
// ================= ADIÇÕES NECESSÁRIAS (BEGIN) ========================
using Npgsql;
using APIBack.Model; // Namespace onde seu enum ReservaStatus está
// ================= ADIÇÕES NECESSÁRIAS (END) ==========================


var builder = WebApplication.CreateBuilder(args);

// Load local-only overrides when not running on Render (e.g., developer machine)
var runningOnRender = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RENDER")) ||
                      !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL"));
if (!runningOnRender)
{
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
}
else
{
    // Render Secret File support (runtime mount path for image/native services).
    // Accept both root-relative and /etc/secrets to cover different Render runtimes.
    builder.Configuration.AddJsonFile("appsettings.secrets.json", optional: true, reloadOnChange: false);
    builder.Configuration.AddJsonFile("/etc/secrets/appsettings.secrets.json", optional: true, reloadOnChange: false);
}
// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
// Serilog basic console logger
Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    // Mascara access_token (JWT do SignalR) e afins antes de qualquer log sair.
    .Enrich.With(new APIBack.Infrastructure.Logging.SensitiveQueryStringEnricher())
    // O Serilog nao le "Logging:LogLevel": sem isto cada requisicao gera varias linhas do ASP.NET. Fica uma so (UseSerilogRequestLogging).
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http.HttpClient", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console()
    .CreateLogger();
builder.Host.UseSerilog();
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================

// Dapper: snake_case -> PascalCase e conversao timestamptz -> DateTimeOffset (sem o
// handler, toda propriedade DateTimeOffset do delivery estoura InvalidCastException).
// Centralizado para os testes exercitarem exatamente o mesmo registro.
APIBack.Infrastructure.DapperConfiguration.Configure();

// ================= CONFIGURAÇÃO DO NPGSQL (BEGIN) ======================
// 1. Pega a connection string do appsettings.json
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

// IF-13: configuração central do iFood (client/secret, toggles, merchants autorizados) lida do
// banco e recarregada em runtime, por cima de appsettings/env; tela de Gestão escreve na tabela,
// os workers enxergam a mudança no próximo ciclo sem reiniciar o processo (ver IfoodOptionsMonitor).
if (!string.IsNullOrEmpty(connectionString))
    builder.Configuration.AddIfoodDatabaseConfig(connectionString);

// 2. Cria um "construtor de fonte de dados" com a connection string
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);

// 3. ✨ AQUI ESTÁ A CORREÇÃO: Mapeia o enum do C# para o tipo do PostgreSQL
dataSourceBuilder.MapEnum<ReservaStatus>();
// Abrir conexão nova custa várias idas ao banco (TCP, TLS e senha). Sem um mínimo, o pool esvazia depois de 5 minutos parado e o
// primeiro clique seguinte paga isso. Quem definir o mínimo na connection string continua mandando.
if (dataSourceBuilder.ConnectionStringBuilder.MinPoolSize == 0)
    dataSourceBuilder.ConnectionStringBuilder.MinPoolSize = Math.Min(8, dataSourceBuilder.ConnectionStringBuilder.MaxPoolSize);

// 4. Constrói a fonte de dados
var dataSource = dataSourceBuilder.Build();

// 5. Registra a fonte de dados como um singleton para ser usada em toda a aplicação
builder.Services.AddSingleton(dataSource);
// ================= CONFIGURAÇÃO DO NPGSQL (END) ========================


// Add services to the container.
builder.Services.AddControllers(options =>
{
    // Global auth by default. Use [AllowAnonymous] explicitly on public endpoints.
    options.Filters.Add(new APIBack.Attributes.AuthorizeAttribute());
});
builder.Services.AddRequestDecompression();
builder.Services.AddDeliveryRealtime();
builder.Services.AddHttpClient();
builder.Services.AddIfoodIntegration(builder.Configuration);
APIBack.Integrations.NotaFiscal.Nucleo.NotaFiscalServiceCollectionExtensions.AddNotaFiscalNucleo(builder.Services);
builder.Services.AddHttpClient("chat-media").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false});
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IAuthDecisionCache, AuthDecisionCache>();
builder.Services.AddScoped<APIBack.Service.IProntidaoService, APIBack.Service.ProntidaoService>();
builder.Services.AddScoped<APIBack.Service.IOperacaoLojaService, APIBack.Service.OperacaoLojaService>();
builder.Services.AddScoped<APIBack.Service.ISituacaoComercialService, APIBack.Service.SituacaoComercialService>();
builder.Services.AddScoped<APIBack.Service.IModulosDaLojaService, APIBack.Service.ModulosDaLojaService>();
builder.Services.AddScoped<APIBack.Service.IGestaoCentralService, APIBack.Service.GestaoCentralService>();
builder.Services.AddSingleton<APIBack.Repository.IAppMotoboyRepository, APIBack.Repository.AppMotoboyRepository>();
builder.Services.AddSingleton<APIBack.Service.IAppMotoboyService, APIBack.Service.AppMotoboyService>();
builder.Services.AddSingleton<APIBack.Service.IChamadoAnexoStorage, APIBack.Service.CloudinaryChamadoAnexoStorage>();
builder.Services.AddScoped<APIBack.Service.IChamadoAnexoService, APIBack.Service.ChamadoAnexoService>();
builder.Services.AddScoped<APIBack.Service.IChamadosService, APIBack.Service.ChamadosService>();
builder.Services.AddScoped<APIBack.Service.IPacotesComerciaisService, APIBack.Service.PacotesComerciaisService>();
builder.Services.AddSingleton<APIBack.Hubs.DeliveryHubConnections>();
builder.Services.AddHostedService<APIBack.Hubs.DeliveryHubBlockWorker>();
builder.Services.AddOptions<AuthCacheOptions>().Bind(builder.Configuration.GetSection("AuthCache"))
    .Validate(o => o.TtlSeconds is >= 0 and <= 300, "AuthCache:TtlSeconds deve estar entre 0 e 300.")
    .ValidateOnStart();
builder.Services.AddScoped<IUsuarioRepository, UsuarioRepository>();
builder.Services.AddScoped<IUsuarioService, UsuarioService>();
builder.Services.AddScoped<ICrmRepository, CrmRepository>();
builder.Services.AddScoped<ICrmService, CrmService>();
builder.Services.AddScoped<APIBack.Acompanhamento.Fases.IAcompanhamentoStore, APIBack.Acompanhamento.Fases.AcompanhamentoPostgresStore>();
builder.Services.AddScoped<APIBack.Acompanhamento.Fases.IAcompanhamentoService, APIBack.Acompanhamento.Fases.AcompanhamentoService>();
builder.Services.AddScoped<APIBack.Acompanhamento.Implantacao.IImplantacaoStore, APIBack.Acompanhamento.Implantacao.ImplantacaoPostgresStore>();
builder.Services.AddScoped<APIBack.Acompanhamento.Implantacao.IImplantacaoAcoes, APIBack.Acompanhamento.Implantacao.ImplantacaoAcoes>();
builder.Services.AddScoped<APIBack.Acompanhamento.Implantacao.IImplantacaoService, APIBack.Acompanhamento.Implantacao.ImplantacaoService>();
builder.Services.AddScoped<APIBack.Acompanhamento.Implantacao.IImplantacaoPendencias>(sp =>
    sp.GetRequiredService<APIBack.Acompanhamento.Implantacao.IImplantacaoService>());
builder.Services.AddScoped<IAdminUsuariosRepository, AdminUsuariosRepository>();
builder.Services.AddScoped<IAdminUsuariosService, AdminUsuariosService>();
builder.Services.AddScoped<APIBack.Service.IAcessoService, APIBack.Service.AcessoService>();
APIBack.Acesso.AcessoRegistro.AddAcesso(builder.Services, builder.Configuration);
builder.Services.AddScoped<IGestaoOperacaoRepository, GestaoOperacaoRepository>();
builder.Services.AddScoped<IGestaoOperacaoService, GestaoOperacaoService>();
builder.Services.AddScoped<IGestaoRepository, GestaoRepository>();
builder.Services.AddScoped<IGestaoService, GestaoService>();
// Identidade por WhatsApp: vinculo verificado do telefone do usuario interno (docs/crm-inteligente/02-backend-whatsapp-ia.md, A1).
builder.Services.AddScoped<APIBack.IdentidadeWhatsapp.IIdentidadeWhatsappRepository, APIBack.IdentidadeWhatsapp.IdentidadeWhatsappRepository>();
builder.Services.AddScoped<APIBack.IdentidadeWhatsapp.IIdentidadeWhatsappEnviador, APIBack.IdentidadeWhatsapp.MetaIdentidadeWhatsappEnviador>();
builder.Services.AddScoped<APIBack.IdentidadeWhatsapp.IIdentidadeWhatsappService, APIBack.IdentidadeWhatsapp.IdentidadeWhatsappService>();
builder.Services.AddScoped<APIBack.IdentidadeWhatsapp.IIdentidadeWhatsappEscopo>(sp => (GestaoService)sp.GetRequiredService<IGestaoService>());
builder.Services.AddScoped<IExperienceRepository, ExperienceRepository>();
builder.Services.AddScoped<ExperienceService>();
builder.Services.AddScoped<MotoboyContaService>();
builder.Services.AddScoped<MotoboyWorkService>();
builder.Services.AddScoped<MotoboyRouteHistoryService>();
builder.Services.AddScoped<IEstabelecimentoFaqRepository, EstabelecimentoFaqRepository>();
builder.Services.AddScoped<ICardapioRepository, CardapioRepository>();
builder.Services.AddScoped<IPedidoRepository, PedidoRepository>();
builder.Services.AddScoped<IEstabelecimentoServicoRepository, EstabelecimentoServicoRepository>();
builder.Services.AddScoped<IConfiguracaoCarroRepository, ConfiguracaoCarroRepository>();
builder.Services.AddScoped<IEstabelecimentoAgendamentoConfigRepository, EstabelecimentoAgendamentoConfigRepository>();
builder.Services.AddScoped<IAgendaDisponibilidadeRepository, AgendaDisponibilidadeRepository>();
builder.Services.AddScoped<IPedidoService, PedidoService>();
builder.Services.AddScoped<IMotoboyRepository, MotoboyRepository>();
builder.Services.AddScoped<ITrackingRepository, TrackingRepository>();
builder.Services.AddScoped<IOperationalSessionRepository, OperationalSessionRepository>();
builder.Services.AddSingleton<DeliverySyncMetrics>();
builder.Services.AddSingleton<IDeliveryOutboxRepository, DeliveryOutboxRepository>();
builder.Services.AddScoped<IPedidoQueueRepository, PedidoQueueRepository>();
builder.Services.AddScoped<IPedidoQueueService, PedidoQueueService>();
builder.Services.AddScoped<DisconnectIncidentRepository>();
builder.Services.AddScoped<DisconnectIncidentService>();
builder.Services.AddScoped<IPedidoCoreService, PedidoCoreService>();
builder.Services.AddScoped<APIBack.Printing.PrintStore>();
builder.Services.AddScoped<APIBack.Printing.PrintDispatcher>();
builder.Services.AddScoped<IProdutoAtendimentoRepository, ProdutoAtendimentoRepository>();
builder.Services.AddScoped<IIngredienteRepository, IngredienteRepository>();
builder.Services.AddScoped<IIngredienteService, IngredienteService>();
// Livro de acontecimentos da gestao (docs/zippy-gestao/CONTRATOS.md).
builder.Services.AddScoped<APIBack.Acontecimentos.IAcontecimentosService, APIBack.Acontecimentos.AcontecimentosService>();
// Tempo real da gestao (6C4): so invalidacao, depois do commit, por loja e area (ver GestaoTempoReal).
builder.Services.AddSingleton<APIBack.Acontecimentos.IGestaoTempoRealPublisher, APIBack.Acontecimentos.GestaoTempoRealPublisher>();
builder.Services.AddSingleton<APIBack.Acontecimentos.IAcontecimentoAssinante, APIBack.Acontecimentos.GestaoTempoRealAssinante>();
builder.Services.AddHostedService<APIBack.Acontecimentos.GestaoTempoRealOuvinte>();
builder.Services.AddScoped<APIBack.GestaoLogica.Documentos.ILeitorCupomFoto, APIBack.GestaoLogica.Documentos.LeitorCupomClaude>();
// Assistente da Zippy (chat do painel): catálogo validado no boot, ações com confirmação, limpeza de 30 dias.
APIBack.Assistente.AssistenteRegistro.AddAssistente(builder.Services);
builder.Services.AddScoped<APIBack.GestaoLogica.Documentos.IDocumentosService, APIBack.GestaoLogica.Documentos.DocumentosService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Vinculos.IVinculosService, APIBack.GestaoLogica.Vinculos.VinculosService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Vinculos.ICuradoriaService, APIBack.GestaoLogica.Vinculos.CuradoriaService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Vinculos.ICuradoriaDecisoesService, APIBack.GestaoLogica.Vinculos.CuradoriaDecisoesService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Vinculos.ICuradoriaGlobalService, APIBack.GestaoLogica.Vinculos.CuradoriaGlobalService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Compras.IComprasService, APIBack.GestaoLogica.Compras.ComprasService>();
// Sem ficha técnica no backend ainda: todo pedido fica "sem ficha" até a Gestão e Inteligência registrar a sua leitura.
builder.Services.AddScoped<APIBack.GestaoLogica.Estoque.IFichaTecnicaLeitor, APIBack.GestaoLogica.Vendas.FichaTecnicaLeitorPostgres>();
builder.Services.AddScoped<APIBack.GestaoLogica.Vendas.IItensVendidosLeitor, APIBack.GestaoLogica.Vendas.ItensVendidosLeitor>();
builder.Services.AddScoped<APIBack.GestaoLogica.Vendas.IVendasCatalogoService, APIBack.GestaoLogica.Vendas.VendasCatalogoService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Estoque.IEstoqueService, APIBack.GestaoLogica.Estoque.EstoqueService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Estoque.IEstoquePoliticasService, APIBack.GestaoLogica.Estoque.EstoquePoliticasService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Equipe.IEquipeService, APIBack.GestaoLogica.Equipe.EquipeService>();
// Zippy Social R01: editor (cortes, receitas, arquivos) e armazenamento R2. Sem Social__R2__* as rotas de arquivo respondem 503.
builder.Services.Configure<APIBack.Options.SocialR2Options>(builder.Configuration.GetSection(APIBack.Options.SocialR2Options.Secao));
builder.Services.AddSingleton<APIBack.Social.Arquivos.IArmazenamento, APIBack.Social.Arquivos.R2Armazenamento>();
builder.Services.AddScoped<APIBack.Social.Editor.ISocialEditorService, APIBack.Social.Editor.SocialEditorService>();
builder.Services.AddScoped<APIBack.Social.Arquivos.ISocialArquivosService, APIBack.Social.Arquivos.SocialArquivosService>();
// Zippy Social R13: registro dos vídeos gerados (no navegador ou na máquina) e URL do R2 para publicar.
builder.Services.AddScoped<APIBack.Social.Editor.ISocialRendersService, APIBack.Social.Editor.SocialRendersService>();
// Zippy Social R14: máquinas com o zippy-render, pareamento, fila (rotas /api/social/worker, sem JWT) e avisos pelo SignalR.
builder.Services.Configure<APIBack.Options.SocialMaquinasOptions>(builder.Configuration.GetSection(APIBack.Options.SocialMaquinasOptions.Secao));
builder.Services.AddSingleton<APIBack.Social.Fila.ISocialTempoReal, APIBack.Social.Fila.SocialTempoReal>();
builder.Services.AddScoped<APIBack.Social.Fila.ISocialMaquinasService, APIBack.Social.Fila.SocialMaquinasService>();
builder.Services.AddScoped<APIBack.Social.Fila.ISocialLojaLiberada, APIBack.Social.Fila.SocialLojaPelaSituacao>();
builder.Services.AddScoped<APIBack.Social.Fila.ISocialWorkerService, APIBack.Social.Fila.SocialWorkerService>();
builder.Services.AddScoped<APIBack.Social.Processamento.ISocialProcessamentoService, APIBack.Social.Processamento.SocialProcessamentoService>();
builder.Services.AddHostedService<APIBack.Social.Arquivos.ArquivosLimpezaWorker>();
// Zippy Social R10: camada de IA (créditos, cota da Zippy ou chave própria) e serviço de voz. Chaves em Social__Ia__Chaves__<provedor>.
// Em desenvolvimento, sem chave, usa o provedor falso (áudio em silêncio) para o editor funcionar.
builder.Services.Configure<APIBack.Options.SocialIaOptions>(builder.Configuration.GetSection(APIBack.Options.SocialIaOptions.Secao));
if (builder.Environment.IsDevelopment())
    builder.Services.PostConfigure<APIBack.Options.SocialIaOptions>(o => o.FalsoSemChave = builder.Configuration.GetValue<bool?>("Social:Ia:FalsoSemChave") ?? true);
builder.Services.AddSingleton<APIBack.Social.Ia.LimiteIaZippy>();
builder.Services.AddScoped<APIBack.Social.Ia.IContaIa, APIBack.Social.Ia.ContaIaPelaSituacao>();
builder.Services.AddScoped<APIBack.Social.Ia.SocialIa>();
builder.Services.AddSingleton<APIBack.Social.Ia.IFabricaTexto, APIBack.Social.Ia.FabricaTexto>();
builder.Services.AddHttpClient(APIBack.Social.Voz.FabricaVoz.ClienteHttp, c => c.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddSingleton<APIBack.Social.Voz.IFabricaVoz, APIBack.Social.Voz.FabricaVoz>();
builder.Services.AddScoped<APIBack.Social.Voz.ISocialVozService, APIBack.Social.Voz.SocialVozService>();
builder.Services.AddScoped<APIBack.Social.Voz.ISocialTextosService, APIBack.Social.Voz.SocialTextosService>();
// Mesas P01: configuracao, funcoes da equipe e /api/me/funcoes.
builder.Services.AddScoped<APIBack.Mesas.Nucleo.IMesasNucleoService, APIBack.Mesas.Nucleo.MesasNucleoService>();
// Mesas P02: ponto em tempo real da equipe (/api/v2/equipe/ponto).
builder.Services.AddScoped<APIBack.Equipe.Ponto.IPontoEquipe, APIBack.Equipe.Ponto.PontoEquipe>();
builder.Services.AddSingleton<APIBack.Equipe.Ponto.IPontoTempoReal, APIBack.Equipe.Ponto.PontoTempoReal>();
builder.Services.AddScoped<APIBack.Equipe.Ponto.IPontoService, APIBack.Equipe.Ponto.PontoService>();
// Mesas P05: planta (rascunho, publicar, historico), cadastro de mesas e bloqueio (/api/v2/mesas/planta, /salao).
builder.Services.AddSingleton<APIBack.Mesas.Planta.IPlantaTempoReal, APIBack.Mesas.Planta.PlantaTempoReal>();
builder.Services.AddScoped<APIBack.Mesas.Planta.IPlantaService, APIBack.Mesas.Planta.PlantaService>();
// Mesas P07: sessao da mesa, pessoas, chamados, leitura do salao e auditoria (/api/v2/mesas/sessoes, /salao, /auditoria).
// Ganchos (IMesasSessaoGancho) e fontes de alerta (IMesasAlertaFonte) do P08/P14 entram com AddScoped da interface.
builder.Services.AddSingleton<APIBack.Mesas.Sessao.IMesasTempoReal, APIBack.Mesas.Sessao.MesasTempoReal>();
builder.Services.AddScoped<APIBack.Mesas.Sessao.MesasComandos>();
builder.Services.AddScoped<APIBack.Mesas.Sessao.ISessaoService, APIBack.Mesas.Sessao.SessaoService>();
builder.Services.AddScoped<APIBack.Mesas.Sessao.ISalaoService, APIBack.Mesas.Sessao.SalaoService>();
builder.Services.AddScoped<APIBack.Mesas.Auditoria.IAuditoriaService, APIBack.Mesas.Auditoria.AuditoriaService>();
builder.Services.AddHostedService<APIBack.Mesas.Sessao.MesaComandoLimpezaWorker>();
// Mesas P08: pedidos, itens, cozinha e entrega (/api/v2/mesas/pedidos, /api/v2/mesas/cozinha); escalonamento, presumida e atraso a cada 30 s.
builder.Services.AddSingleton<APIBack.Mesas.Pedidos.ICozinhaTempoReal, APIBack.Mesas.Pedidos.CozinhaTempoReal>();
builder.Services.AddScoped<APIBack.Mesas.Pedidos.PedidosService>();
builder.Services.AddScoped<APIBack.Mesas.Nucleo.IMesasAcaoExecutor>(sp => sp.GetRequiredService<APIBack.Mesas.Pedidos.PedidosService>());
// Mesas: o gerente responde o que o garcom pediu (/api/v2/mesas/sessoes/autorizacoes e /responder-autorizacao).
builder.Services.AddScoped<APIBack.Mesas.Nucleo.IMesasAcaoExecutor>(sp => (APIBack.Mesas.Sessao.SessaoService)sp.GetRequiredService<APIBack.Mesas.Sessao.ISessaoService>());
builder.Services.AddScoped<APIBack.Mesas.Sessao.AutorizacaoService>();
builder.Services.AddScoped<APIBack.Mesas.Pedidos.CozinhaService>();
builder.Services.AddScoped<APIBack.Mesas.Pedidos.PedidosSistema>();
builder.Services.AddScoped<APIBack.Mesas.Sessao.IMesasSessaoGancho, APIBack.Mesas.Pedidos.PedidosSessaoGancho>();
builder.Services.AddScoped<APIBack.Mesas.Sessao.IMesasAlertaFonte, APIBack.Mesas.Pedidos.PedidosAlertaFonte>();
builder.Services.AddHostedService<APIBack.Mesas.Pedidos.PedidosWorker>();
// Mesas P14: conta, divisao, pagamentos manuais e a ponte para o Caixa (/api/v2/mesas/conta). O gancho de encerrar/reabrir entra
// DEPOIS do P08 (entrega presumida roda antes do saldo e da ponte). ContaService tambem responde a autorizacao do gerente (desconto/estorno/taxa).
builder.Services.AddScoped<APIBack.Mesas.Conta.ContaService>();
builder.Services.AddScoped<APIBack.Mesas.Nucleo.IMesasAcaoExecutor>(sp => sp.GetRequiredService<APIBack.Mesas.Conta.ContaService>());
builder.Services.AddScoped<APIBack.Mesas.Sessao.IMesasSessaoGancho, APIBack.Mesas.Ponte.ContaEncerramentoGancho>();
// Mesas P15: gorjeta, avaliacao, repasse (D14) e ganhos do garcom (/api/v2/mesas/ganhos, /relatorios). Lanca o repasse no livro/Equipe.
builder.Services.AddScoped<APIBack.Mesas.Ganhos.GanhosService>();
builder.Services.AddScoped<APIBack.Mesas.Relatorios.RelatoriosService>();
// Mesas P12: resumo do app do garcom e avisos (push) no celular dele (/api/v2/mesas/garcom).
builder.Services.AddSingleton<APIBack.Mesas.Garcom.GarcomPushFila>();
builder.Services.AddSingleton<APIBack.Mesas.Garcom.GarcomPushService>();
builder.Services.AddScoped<APIBack.Mesas.Garcom.GarcomService>();
builder.Services.AddScoped<APIBack.Mesas.Garcom.GarcomCardapioService>();
builder.Services.AddHostedService<APIBack.Mesas.Garcom.GarcomPushWorker>();
builder.Services.AddScoped<APIBack.GestaoLogica.Caixa.ICaixaService, APIBack.GestaoLogica.Caixa.CaixaService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Caixa.IExtratoDoCaixa, APIBack.GestaoLogica.Caixa.CaixaService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Caixa.IComparativoDoCaixa, APIBack.GestaoLogica.Caixa.CaixaService>();
// 6C6: presenca do motoboy no Caixa pela posicao que o rastreio ja recebe (so destaque; nunca confirma acerto).
builder.Services.AddScoped<APIBack.GestaoLogica.Caixa.IChegadaService, APIBack.GestaoLogica.Caixa.ChegadaService>();
builder.Services.AddScoped<APIBack.GestaoLogica.CaixaListas.ICaixaListasService, APIBack.GestaoLogica.CaixaListas.CaixaListasService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Despesas.IRecorrenciasService, APIBack.GestaoLogica.Despesas.RecorrenciasService>();
builder.Services.AddHostedService<APIBack.GestaoLogica.Despesas.ContasFixasWorker>();
builder.Services.AddScoped<APIBack.GestaoLogica.Despesas.IFinalidadesService, APIBack.GestaoLogica.Despesas.FinalidadesService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Despesas.IEquipamentosService, APIBack.GestaoLogica.Despesas.EquipamentosService>();
// Integração 6B: catálogo da loja/global, lista e compra à mão, agregados do Financeiro.
builder.Services.AddScoped<APIBack.GestaoLogica.Catalogo.ICatalogoService, APIBack.GestaoLogica.Catalogo.CatalogoService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Compras.IComprasListaService, APIBack.GestaoLogica.Compras.ComprasListaService>();
builder.Services.AddScoped<APIBack.GestaoLogica.Financeiro.IFinanceiroService, APIBack.GestaoLogica.Financeiro.FinanceiroService>();
Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(builder.Services, TimeProvider.System);
builder.Services.AddScoped<CardapioMotoboyAttentionRepository>();
builder.Services.AddScoped<IfoodProdutoVinculoRepository>();
builder.Services.AddScoped<IPedidoConsultaRepository, PedidoConsultaRepository>();
builder.Services.AddScoped<IAtendimentoRepository, AtendimentoRepository>();
builder.Services.AddScoped<IRastreioRepository, RastreioRepository>();
builder.Services.AddScoped<ITrackingNoticeSender, ConversationNoticeSender>();
builder.Services.AddScoped<IAtendenteConfirmacaoSender, AtendenteConfirmacaoService>();
builder.Services.AddScoped<TrackingNoticeService>();
builder.Services.AddHostedService<TrackingNoticeWorker>();
builder.Services.AddScoped<APIBack.Automation.Services.IConversationCloser>(sp => sp.GetRequiredService<ConversationManagementService>());
builder.Services.AddScoped<ConversationAutoCloseService>();
builder.Services.AddHostedService<ConversationAutoCloseWorker>();
builder.Services.AddScoped<EncerramentoService>();
builder.Services.AddHostedService<PedidoEncerramentoWorker>();
builder.Services.AddHostedService<OfertaRotaWorker>();
builder.Services.AddScoped<AtendimentoService>();
builder.Services.AddScoped<APIBack.Repository.CommunicationRepository>();
builder.Services.AddSingleton<CommunicationAudioConverter>();
builder.Services.AddScoped<CommunicationService>();
builder.Services.AddScoped<APIBack.Repository.ClientCommunicationRepository>();
builder.Services.AddScoped<ClientCommunicationService>();
builder.Services.AddScoped<ChatPushService>();
builder.Services.AddScoped<WebOfferPushService>();
builder.Services.AddHttpClient("web-offer-push", client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHostedService<APIBack.Services.WebOfferPushWorker>();
builder.Services.AddHostedService<ChatPushWorker>();
builder.Services.AddHostedService<APIBack.Services.WebChatPushWorker>();
builder.Services.AddHostedService<APIBack.Services.DeliveryOfferPushWorker>();
builder.Services.AddScoped<MotoboyPedidoService>();
builder.Services.AddScoped<ICardapioFichaService, CardapioFichaService>();
builder.Services.AddScoped<IPedidoHistoricoRepository, PedidoHistoricoRepository>();
builder.Services.AddScoped<IRestaurantSettingsRepository, RestaurantSettingsRepository>();
builder.Services.AddScoped<IDeliveryZonaRepository, DeliveryZonaRepository>();
builder.Services.AddScoped<IHorarioOperacaoRepository, HorarioOperacaoRepository>();
builder.Services.AddScoped<IClienteCadastroRepository, ClienteCadastroRepository>();
builder.Services.AddScoped<IClienteEnderecoRepository, ClienteEnderecoRepository>();
builder.Services.AddScoped<IClienteAcessoService, ClienteAcessoService>();
builder.Services.AddScoped<IClienteLinkCardapioRepository, ClienteLinkCardapioRepository>();
builder.Services.AddScoped<IClienteLinkCardapioService, ClienteLinkCardapioService>();
builder.Services.AddScoped<ISimulatedCustomerGuard, SimulatedCustomerGuard>();
builder.Services.AddScoped<IClienteSimulatorService, ClienteSimulatorService>();
builder.Services.AddScoped<IReservaRepository, ReservaRepository>();
builder.Services.AddScoped<ISimuladorRepository, SimuladorRepository>();
builder.Services.AddScoped<ISimuladorPedidoService, SimuladorPedidoService>();
builder.Services.AddScoped<ISimuladorIntegracoes, SimuladorIntegracoes>();
builder.Services.AddScoped<IMotoboyService, MotoboyService>();
builder.Services.AddSingleton<IGoogleUsoContador, GoogleUsoContador>();
builder.Services.AddScoped<ILocalizacaoService, LocalizacaoService>();
builder.Services.AddScoped<APIBack.Service.Endereco.IEnderecoService, APIBack.Service.Endereco.EnderecoService>();
builder.Services.AddScoped<ITrackingService, TrackingService>();
builder.Services.AddScoped<IOperationalSessionService, OperationalSessionService>();
// Turnos de entrega (créditos de motoboy) e registro de interesse da loja.
builder.Services.AddScoped<APIBack.Interesse.IInteresseService, APIBack.Interesse.InteresseService>();
builder.Services.AddScoped<APIBack.Turnos.ITurnoEntregaService, APIBack.Turnos.TurnoEntregaService>();
builder.Services.AddScoped<APIBack.Turnos.ITurnoEntregaVarredura>(sp => sp.GetRequiredService<APIBack.Turnos.ITurnoEntregaService>());
builder.Services.AddHostedService<APIBack.Turnos.TurnoEntregaWorker>();
// Gestão > Banco: SQL direto no banco (desligado por padrão; ConsoleSql__Habilitado e ConsoleSql__ChaveSeguranca).
builder.Services.Configure<APIBack.ConsoleSql.ConsoleSqlOptions>(builder.Configuration.GetSection(APIBack.ConsoleSql.ConsoleSqlOptions.Secao));
builder.Services.AddSingleton<APIBack.ConsoleSql.PapelDeLeitura>();
builder.Services.AddScoped<APIBack.ConsoleSql.ExecutorSql>();
builder.Services.AddScoped<APIBack.ConsoleSql.EsquemaSql>();
builder.Services.AddScoped<APIBack.ConsoleSql.ConsoleSqlHistorico>();
builder.Services.AddScoped<APIBack.ConsoleSql.ConsoleSqlSeguranca>();
builder.Services.AddScoped<APIBack.ConsoleSql.IConsoleSqlWhatsapp, APIBack.ConsoleSql.ConsoleSqlWhatsapp>();
builder.Services.AddScoped<APIBack.ConsoleSql.ConsoleSqlConfirmacao>();
// Gestão > Testes: resultados dos testes no navegador (o plano fica no repositório do painel).
builder.Services.AddScoped<APIBack.TestesNavegador.TesteResultadoStore>();
builder.Services.AddScoped<IEstabelecimentoFaqService, EstabelecimentoFaqService>();
builder.Services.AddScoped<ICardapioService, CardapioService>();
builder.Services.AddScoped<ICardapioPedidoWebRepository, CardapioPedidoWebRepository>();
builder.Services.AddScoped<ICardapioPedidoWebService, CardapioPedidoWebService>();
builder.Services.AddScoped<ICardapioPublicService, CardapioPublicService>();
builder.Services.AddScoped<ICardapioPagamentoService, CardapioPagamentoService>();
builder.Services.AddHostedService<CardapioPagamentoWorker>();
builder.Services.AddScoped<ICardapioContractService, CardapioContractService>();
builder.Services.AddScoped<CardapioImagemService>();
builder.Services.AddScoped<IPedidosAbertosService, PedidosAbertosService>();
builder.Services.AddScoped<IEstabelecimentoServicoService, EstabelecimentoServicoService>();
builder.Services.AddScoped<IConfiguracaoCarroService, ConfiguracaoCarroService>();
builder.Services.AddScoped<IEstabelecimentoAgendamentoConfigService, EstabelecimentoAgendamentoConfigService>();
builder.Services.AddScoped<IAgendaDisponibilidadeService, AgendaDisponibilidadeService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<IJwtService, JwtService>();
builder.Services.Configure<GoogleOAuthOptions>(builder.Configuration.GetSection("GoogleOAuth"));
builder.Services.Configure<DeliveryTrackingOptions>(builder.Configuration.GetSection(DeliveryTrackingOptions.SectionName));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("print-pairing", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Pareamento do zippy-render: sem login, só o código de 6 dígitos.
    options.AddPolicy(APIBack.Controllers.SocialWorkerController.LimitePareamento, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Recado do teste no navegador (sem login): 30 por minuto por cliente. Atrás do proxy da hospedagem vale o primeiro
    // endereço do X-Forwarded-For (só quando a conexão vem da rede privada, como no cardápio público).
    options.AddPolicy(APIBack.TestesNavegador.TesteRecadoController.Limite, context => RateLimitPartition.GetFixedWindowLimiter(
        APIBack.Controllers.LimitePublicoDoCardapio.EnderecoEncaminhado(context, context.Connection.RemoteIpAddress)
            ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        var body = APIBack.DTOs.Common.ApiResponse<object>.Fail(
            "Muitas requisicoes em pouco tempo. Aguarde e tente novamente.",
            "RATE_LIMITED");
        await context.HttpContext.Response.WriteAsync(
            System.Text.Json.JsonSerializer.Serialize(body),
            cancellationToken);
    };
    // Link publico de rastreio: sem login, entao limita por IP (protege contra varredura de tokens).
    options.AddPolicy("public-tracking", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("delivery-location", httpContext =>
    {
        var payload = httpContext.Items.TryGetValue("JwtPayload", out var rawPayload)
            ? rawPayload as APIBack.Model.Auth.JwtPayload
            : null;
        var partitionKey = payload?.MotoboySessionId?.ToString("N")
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        return RateLimitPartition.GetTokenBucketLimiter(
            partitionKey,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = 10,
                TokensPerPeriod = 10,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                AutoReplenishment = true,
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            });
    });
    // O lote aceita ate 20 pontos: limitar requisicoes separadamente evita multiplicar
    // por 20 a taxa permitida ao endpoint legado.
    options.AddPolicy("delivery-location-batch", httpContext =>
    {
        var payload = httpContext.Items.TryGetValue("JwtPayload", out var raw)
            ? raw as APIBack.Model.Auth.JwtPayload : null;
        return RateLimitPartition.GetTokenBucketLimiter(
            payload?.MotoboySessionId?.ToString("N") ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new TokenBucketRateLimiterOptions { TokenLimit = 5, TokensPerPeriod = 1,
                ReplenishmentPeriod = TimeSpan.FromSeconds(2), AutoReplenishment = true, QueueLimit = 0 });
    });
    // Login/refresh/esqueci-senha (bloco B da auditoria): trava forca-bruta por IP e, quando ha e-mail no corpo,
    // por IP+e-mail. A chave reutiliza o X-Forwarded-For so quando vem do proxy (rede privada).
    options.AddPolicy(APIBack.Seguranca.RateLimitAutenticacao.Politica, APIBack.Seguranca.RateLimitAutenticacao.Particionar);
});
builder.Services.AddHostedService<DeliveryMigrationHostedService>();
builder.Services.AddHostedService<APIBack.Printing.PrintWorker>();
builder.Services.AddHostedService<DeliveryTrackingMaintenanceWorker>();
builder.Services.AddHostedService<DeliveryOutboxPublisher>();


// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
// Automation DI
builder.Services.Configure<AutomationOptions>(builder.Configuration.GetSection("Automation"));
builder.Services.AddScoped<IConversationRepository, SqlConversationRepository>();
builder.Services.AddScoped<IMessageRepository, SqlMessageRepository>();
builder.Services.AddScoped<IWabaPhoneRepository, SqlWabaPhoneRepository>();
// Atendimento (modulo novo: catalogo de servicos e numeros de WhatsApp por loja)
builder.Services.AddSingleton<APIBack.Atendimento.ITokenProtector, APIBack.Atendimento.TokenProtector>();
builder.Services.AddScoped<APIBack.Atendimento.ICatalogoRepository, APIBack.Atendimento.SqlCatalogoRepository>();
builder.Services.AddScoped<APIBack.Atendimento.ICanalRepository, APIBack.Atendimento.SqlCanalRepository>();
builder.Services.AddScoped<APIBack.Atendimento.IServicosDaLojaService, APIBack.Atendimento.ServicosDaLojaService>();
builder.Services.AddScoped<APIBack.Atendimento.IChatRealtimePublisher, APIBack.Atendimento.ChatRealtimePublisher>();
builder.Services.AddScoped<APIBack.Atendimento.ICanalVerificador, APIBack.Atendimento.CanalVerificador>();
builder.Services.AddScoped<APIBack.Atendimento.IWebhookRegistrador, APIBack.Atendimento.MetaWebhookRegistrador>();
builder.Services.AddScoped<APIBack.Atendimento.ICanalWebhookService, APIBack.Atendimento.CanalWebhookService>();
builder.Services.AddScoped<APIBack.Atendimento.ICanaisWhatsappService, APIBack.Atendimento.CanaisWhatsappService>();
builder.Services.AddScoped<APIBack.Atendimento.ICanalCentralService, APIBack.Atendimento.CanalCentralService>();
builder.Services.AddScoped<APIBack.Atendimento.ConexaoMeta.IConexaoMetaRepository, APIBack.Atendimento.ConexaoMeta.SqlConexaoMetaRepository>();
builder.Services.AddScoped<APIBack.Atendimento.ConexaoMeta.IMetaOnboardingApi, APIBack.Atendimento.ConexaoMeta.MetaOnboardingApi>();
builder.Services.AddScoped<APIBack.Atendimento.ConexaoMeta.IConexaoMetaService, APIBack.Atendimento.ConexaoMeta.ConexaoMetaService>();
// Modelos oficiais (templates) da Meta por loja: Graph API pela WABA do numero
builder.Services.AddScoped<APIBack.Atendimento.Templates.ITemplateRepository, APIBack.Atendimento.Templates.SqlTemplateRepository>();
builder.Services.AddScoped<APIBack.Atendimento.Templates.IMetaTemplatesApi, APIBack.Atendimento.Templates.MetaTemplatesApi>();
builder.Services.AddScoped<APIBack.Atendimento.Templates.ITemplatesWhatsappService, APIBack.Atendimento.Templates.TemplatesWhatsappService>();
builder.Services.AddScoped<IEstabelecimentoRepository, SqlEstabelecimentoRepository>();
builder.Services.AddScoped<IClienteRepository, SqlClienteRepository>();
builder.Services.AddScoped<IWebhookSignatureValidator, WebhookSignatureValidator>();
builder.Services.AddScoped<IEstabelecimentoSelectionRepository, EstabelecimentoSelectionRepository>();
builder.Services.AddScoped<IEstabelecimentoSelectionService, EstabelecimentoSelectionService>();
builder.Services.AddScoped<EstabelecimentoSelectionValidator>();




// Provedor de token do WhatsApp em memória (permite atualizar via endpoint)
builder.Services.AddSingleton<IWhatsAppTokenProvider, InMemoryWhatsAppTokenProvider>();
builder.Services.AddScoped<IAgenteRepository, SqlAgenteRepository>();
builder.Services.AddScoped<AgenteService>();
builder.Services.AddScoped<ConversationService>();
builder.Services.AddScoped<ConversationManagementService>();
builder.Services.AddScoped<ConversaAnexoService>();
// Chat novo: R2 próprio do atendimento (Chat__R2__*), mídia recebida, envio idempotente, reações, anexos autenticados e fila com espera.
builder.Services.Configure<APIBack.Atendimento.Chat.ChatR2Options>(builder.Configuration.GetSection(APIBack.Atendimento.Chat.ChatR2Options.Secao));
builder.Services.AddSingleton<APIBack.Atendimento.Chat.IArmazenamentoDoAtendimento, APIBack.Atendimento.Chat.ArmazenamentoDoAtendimento>();
builder.Services.AddScoped<APIBack.Atendimento.Chat.MidiaRepositorio>();
builder.Services.AddScoped<APIBack.Atendimento.Chat.EnvioRepositorio>();
builder.Services.AddScoped<APIBack.Atendimento.Chat.ReacoesDoChat>();
builder.Services.AddScoped<APIBack.Atendimento.Chat.IReacoesDoChat>(sp => sp.GetRequiredService<APIBack.Atendimento.Chat.ReacoesDoChat>());
builder.Services.AddScoped<APIBack.Atendimento.Chat.ArquivosDoChatRepositorio>();
builder.Services.AddScoped<APIBack.Atendimento.Chat.ChatConversaService>();
// Chat novo, pedido e cliente: pronto, troca de endereço, resumo do cliente e lista de conversas do assistente.
builder.Services.AddScoped<IPedidoNoChat, PedidoQueueRepository>();
builder.Services.AddScoped<APIBack.Atendimento.Chat.ResumoDoClienteRepositorio>();
builder.Services.AddScoped<APIBack.Assistente.ConversasDoAssistente>();
builder.Services.AddScoped<APIBack.Atendimento.Chat.IPessoasDaLoja, APIBack.Atendimento.Chat.PessoasDaLoja>();
builder.Services.AddSingleton<APIBack.Atendimento.Chat.IFilaDoChat, APIBack.Atendimento.Chat.FilaDoChatRepositorio>();
builder.Services.AddHostedService<APIBack.Atendimento.Chat.MidiaWorker>();
builder.Services.AddScoped<IMessageService, MessageService>();
builder.Services.AddScoped<WebhookValidatorService>();
builder.Services.AddScoped<WhatsAppSender>();
// Webhook do WhatsApp: evento gravado em wa_evento (Postgres) e processado pelo worker, sem fila em memoria.
builder.Services.AddScoped<APIBack.Atendimento.IWaEventoRepository, APIBack.Atendimento.SqlWaEventoRepository>();
builder.Services.AddScoped<APIBack.Atendimento.IWaWebhookIngestor, APIBack.Atendimento.WaWebhookIngestor>();
builder.Services.AddScoped<APIBack.GestaoMensagens.IGestaoMensagensStore, APIBack.GestaoMensagens.GestaoMensagensPostgresStore>();
builder.Services.AddScoped<APIBack.GestaoMensagens.IGestaoEnviadorMeta, APIBack.GestaoMensagens.GestaoEnviadorMeta>();
builder.Services.AddScoped<APIBack.GestaoMensagens.IGestaoPainel, APIBack.GestaoMensagens.GestaoPainelChamados>();
builder.Services.AddScoped<APIBack.GestaoMensagens.IGestaoMarcos, APIBack.GestaoMensagens.GestaoMarcosRelacionamento>();
builder.Services.AddScoped<APIBack.GestaoMensagens.IGestaoMensagensService, APIBack.GestaoMensagens.GestaoMensagensService>();
builder.Services.AddScoped<APIBack.GestaoMensagens.IGestaoMensagensRetorno, APIBack.GestaoMensagens.GestaoMensagensRetorno>();
// Atendimento automatico de quem quer comprar a Zippy (AtendimentoZippy/).
builder.Services.AddScoped<APIBack.AtendimentoZippy.IAtendimentoZippyRepositorio, APIBack.AtendimentoZippy.AtendimentoZippyRepositorio>();
builder.Services.AddScoped<APIBack.AtendimentoZippy.IClassificadorZippy, APIBack.AtendimentoZippy.ClassificadorZippy>();
builder.Services.AddScoped<APIBack.AtendimentoZippy.IAtendimentoZippy, APIBack.AtendimentoZippy.AtendimentoZippyServico>();
builder.Services.AddScoped<APIBack.AtendimentoZippy.IAtendimentoZippyPainel, APIBack.AtendimentoZippy.AtendimentoZippyPainel>();
builder.Services.AddSingleton<APIBack.AtendimentoZippy.InstagramCredenciais>();
builder.Services.AddHttpClient<APIBack.AtendimentoZippy.IInstagramApi, APIBack.AtendimentoZippy.InstagramApi>();
builder.Services.AddScoped<APIBack.AtendimentoZippy.IInstagramRepositorio, APIBack.AtendimentoZippy.InstagramRepositorio>();
builder.Services.AddScoped<APIBack.AtendimentoZippy.IAtendimentoInstagram, APIBack.AtendimentoZippy.AtendimentoInstagramServico>();
APIBack.AtendimentoZippy.AtendimentoZippyRegistro.AddAtendimentoZippyVendas(builder.Services, builder.Configuration);
builder.Services.AddScoped<APIBack.Acompanhamento.Relacionamento.ILeadStore>(sp => sp.GetRequiredService<ICrmRepository>());
// Assistente de visitas por audio (docs/crm-inteligente/02-backend-whatsapp-ia.md, Parte B). Processamento externo desligado ate a configuracao
// CrmAssistente:Audio estar completa (fornecedor, modelo, custos, teto, limites); o worker so le a fila do banco.
builder.Services.Configure<APIBack.AssistenteComercial.Audio.AssistenteAudioOptions>(builder.Configuration.GetSection(APIBack.AssistenteComercial.Audio.AssistenteAudioOptions.Secao));
builder.Services.AddHttpClient("crm-assistente-audio", client => client.Timeout = System.Threading.Timeout.InfiniteTimeSpan);
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.IAudioStore, APIBack.AssistenteComercial.Audio.AudioPostgresStore>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.IAudioCrm, APIBack.AssistenteComercial.Audio.AudioCrmRepositorio>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.IVerificacaoFuncionario, APIBack.AssistenteComercial.Audio.VerificacaoFuncionario>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.IMidiaAudio, APIBack.AssistenteComercial.Audio.MidiaAudioMeta>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.ITranscritor, APIBack.AssistenteComercial.Audio.TranscritorOpenAiCompat>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.IInterpretador, APIBack.AssistenteComercial.Audio.InterpretadorClaude>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.IRetornoWhatsapp, APIBack.AssistenteComercial.Audio.RetornoWhatsappMeta>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Audio.IAudioService, APIBack.AssistenteComercial.Audio.AudioService>();
// Ocupa o assistente interno do pipeline so se ninguem registrou outro (o assistente geral e de outra etapa).
Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<APIBack.Atendimento.IAssistenteInternoWhatsapp, APIBack.AssistenteComercial.Audio.AudioAssistenteInterno>(builder.Services);
builder.Services.AddHostedService<APIBack.AssistenteComercial.Audio.AudioWorker>();
// Objecoes, recomendacoes e coaching (tarefa 16). Redator de IA desligado ate existir um fornecedor configurado; descontos/regras financeiras nao existem.
builder.Services.Configure<APIBack.AssistenteComercial.Inteligencia.InteligenciaOptions>(builder.Configuration.GetSection(APIBack.AssistenteComercial.Inteligencia.InteligenciaOptions.Secao));
builder.Services.AddScoped<APIBack.AssistenteComercial.Inteligencia.IInteligenciaStore, APIBack.AssistenteComercial.Inteligencia.InteligenciaPostgresStore>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Inteligencia.ICatalogoComercial, APIBack.AssistenteComercial.Inteligencia.CatalogoComercialPacotes>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Inteligencia.IRedatorRecomendacao, APIBack.AssistenteComercial.Inteligencia.RedatorDesligado>();
builder.Services.AddScoped<APIBack.AssistenteComercial.Inteligencia.IInteligenciaService, APIBack.AssistenteComercial.Inteligencia.InteligenciaService>();
builder.Services.AddScoped<APIBack.Atendimento.IWaEventoProcessor, APIBack.Atendimento.WaEventoProcessor>();
builder.Services.AddScoped<APIBack.Atendimento.IIngressoDeConversa>(sp => sp.GetRequiredService<ConversationService>());
builder.Services.AddScoped<APIBack.Atendimento.IPipelineDeMensagem, APIBack.Atendimento.PipelineDeMensagem>();
builder.Services.AddScoped<APIBack.Atendimento.Motor.IContextoPedidoAtendimento, APIBack.Atendimento.Motor.ContextoPedidoAtendimento>();
builder.Services.AddScoped<APIBack.Atendimento.Motor.IExecucaoAtendimentoRepository, APIBack.Atendimento.Motor.ExecucaoAtendimentoRepository>();
// Motor de atendimento: decisao pura (AtendimentoMotor) + fluxos por servico + executor com banco e envio.
builder.Services.AddSingleton<APIBack.Atendimento.Motor.IFluxoDeServico, APIBack.Atendimento.Motor.FluxoCardapioWeb>();
builder.Services.AddSingleton<APIBack.Atendimento.Motor.IFluxoDeServico, APIBack.Atendimento.Motor.FluxoDelivery>();
builder.Services.AddSingleton<APIBack.Atendimento.Motor.IFluxoDeServico, APIBack.Atendimento.Motor.FluxoAgendamento>();
builder.Services.AddSingleton<APIBack.Atendimento.Motor.AtendimentoMotor>();
builder.Services.AddScoped<APIBack.Atendimento.Motor.IFluxoEstadoRepository, APIBack.Atendimento.Motor.SqlFluxoEstadoRepository>();
builder.Services.AddScoped<APIBack.Atendimento.Motor.IEnviadorDeRespostas, APIBack.Atendimento.Motor.EnviadorDeRespostas>();
builder.Services.AddScoped<APIBack.Atendimento.Motor.IExecutorDeAtendimento, APIBack.Atendimento.Motor.ExecutorDeAtendimento>();
builder.Services.AddHostedService<APIBack.Atendimento.WaEventoWorker>();
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================

// ================= PAYMENTS SECTION (BEGIN) ===================
// Mercado Pago (Pix/cartao, webhook, conciliador, outbox). O Asaas saiu do caminho ativo; tabelas checkout_* ficam como historico.
// Contrato para as demais sessoes: docs/pagamentos/CONTRATOS.md.
builder.Services.AddPagamentosMercadoPago(builder.Configuration);
// Cakto: modulo apartado (Payments/Cakto), nao depende do nucleo de pagamentos acima
APIBack.Payments.Cakto.CaktoRegistro.AddCakto(builder.Services, builder.Configuration);
// Gestao > Produtos: repassa ao servidor dos apps do dono (usa o sistema ja cadastrado em Payments:Apps)
APIBack.GestaoProdutos.ProdutosDigitaisRegistro.AddProdutosDigitais(builder.Services);
// InfinitePay: checkout hospedado + webhook sem assinatura (confirma por /payment_check). Depende das migrations 20261129_*; sem elas o worker so registra aviso.
APIBack.Payments.InfinitePay.InfinitePayRegistro.AddPagamentosInfinitePay(builder.Services, builder.Configuration);
APIBack.Payments.Assinaturas.AssinaturasRegistro.AddAssinaturasZippy(builder.Services);
// Venda da Zippy pelo site (ComprasZippy/): a compra cria a loja e a cobranca. Nasce desligada.
APIBack.ComprasZippy.ComprasZippyRegistro.AddComprasZippy(builder.Services, builder.Configuration);
// Cobranca Pix do atendente no chat (sessao 5, CONTRATOS.md §8.5). Depois do nucleo: o efeito do chat roda apos o ChatCobrancaEfeito.
APIBack.Payments.Chat.CobrancaChatDependencias.AddCobrancaChat(builder.Services);
// ================= PAYMENTS SECTION (END) ===================


// Configurar CORS
// O hub SignalR (/hubs/delivery) negocia com credentials mode 'include', e o navegador
// recusa 'Access-Control-Allow-Origin: *' nesse caso. Por isso a politica lista origens
// explicitas e habilita AllowCredentials em vez de AllowAnyOrigin.
var corsAllowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? new[]
    {
        "https://zippy-admin-one.vercel.app",
        "http://localhost:3000",
        "http://127.0.0.1:3000",
        "http://localhost:8081",
        "http://127.0.0.1:8081"
    };

// Em producao o CORS aceita apenas Cors:AllowedOrigins; fora de producao tambem libera preview da Vercel e localhost (bloco F).
var ehProducaoCors = builder.Environment.IsProduction();
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
              {
                  if (string.IsNullOrWhiteSpace(origin)) return false;
                  if (corsAllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase)) return true;

                  if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;

                  // Fora da lista explicita, em producao nada mais e aceito (sem preview da Vercel nem localhost).
                  if (ehProducaoCors) return false;

                  // Deploys de preview da Vercel trocam de subdominio a cada build.
                  if (uri.Scheme == Uri.UriSchemeHttps && uri.Host.EndsWith(".vercel.app", StringComparison.OrdinalIgnoreCase))
                      return true;

                  // Libera qualquer porta local (apps/paginas rodando na maquina de quem acessa,
                  // ex. Expo web do app motoboy). Nao depende de configurar Cors:AllowedOrigins
                  // a cada porta nova de dev; so quem roda algo na propria maquina usa essa origem.
                  return uri.Scheme == Uri.UriSchemeHttp &&
                         (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host == "127.0.0.1");
              })
              .AllowAnyMethod()
              .AllowAnyHeader()
              .WithExposedHeaders("X-Servidor-Agora")
              // Sem isto o navegador repete a pergunta de permissão (OPTIONS) antes de quase toda chamada: uma volta a mais por clique.
              .SetPreflightMaxAge(TimeSpan.FromHours(2))
              .AllowCredentials();
    });
});

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SupportNonNullableReferenceTypes();
    options.CustomSchemaIds(type => (type.FullName ?? type.Name).Replace("+", "."));

    var securityScheme = new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Cole apenas o JWT (sem aspas e sem o prefixo Bearer).",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new Microsoft.OpenApi.Models.OpenApiReference
        {
            Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
            Id = "Bearer"
        }
    };

    options.AddSecurityDefinition("Bearer", securityScheme);
    options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        { securityScheme, Array.Empty<string>() }
    });
});

// Explicit Kestrel binding: HTTP on port 7137
builder.WebHost.ConfigureKestrel(options =>
{
    // Listen on all network interfaces (IPv4/IPv6) on port 7137 using HTTP
    options.ListenAnyIP(7137);
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment() || app.Environment.IsProduction())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}


// Do not force HTTPS redirection; webhook expects HTTP on port 7137

// Usar o middleware de CORS
app.UseSerilogRequestLogging();
app.UseRouting();
app.UseRequestDecompression();
app.UseCors("AllowAll");
app.UseMiddleware<DeliverySyncMetricsMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStaticFiles();

app.UseMiddleware<JwtAuthenticationMiddleware>();
// Loja bloqueada pela Gestao: 403 em tudo, menos login e o fim das entregas em rota (docs do plano, secao 3.2).
app.UseMiddleware<APIBack.Middleware.SituacaoComercialMiddleware>();
// Modulo comercial valendo no servidor para as rotas sem [RequireModule] (ModuleEnforcement: warn por padrao, enforce, off).
app.UseMiddleware<APIBack.Middleware.ModuloPorRotaMiddleware>();
// Coleta o e-mail do corpo (login/esqueci-senha) antes do rate limiter, para particionar por IP+e-mail (bloco B).
app.UseMiddleware<APIBack.Seguranca.RateLimitAutenticacao.EmailMiddleware>();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapHub<DeliveryHub>("/hubs/delivery");

// Log bound URLs at startup
app.Lifetime.ApplicationStarted.Register(() =>
{
    try
    {
        var server = app.Services.GetRequiredService<IServer>();
        var feature = server.Features.Get<IServerAddressesFeature>();
        var addresses = feature?.Addresses ?? new List<string>();
        app.Logger.LogInformation("Environment: {Env}", app.Environment.EnvironmentName);
        app.Logger.LogInformation("Listening on: {Addresses}", string.Join(", ", addresses));
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Unable to enumerate server addresses");
    }
});

app.Run();
