using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Dapper;
using Npgsql;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Extensions;
using APIBack.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.SignalR;

namespace APIBack.Hubs
{
    public static class DeliveryRealtimeEvents
    {
        public const string MotoboyLocationUpdated = "motoboy.location.updated";
        public const string MotoboyStatusChanged = "motoboy.status.changed";
        public const string DeliveryOrderUpdated = "delivery.order.updated";
        public const string DeliveryRouteAssigned = "delivery.route.assigned";
        public const string DeliveryQueueUpdated = "delivery.queue.updated";
        public const string DeliveryTransferUpdated = "delivery.transfer.updated";
        /// <summary>A rota do motoboy entrou em "retornando a loja".</summary>
        public const string DeliveryRouteReturning = "delivery.route.returning";
        /// <summary>O motoboy chegou a loja (raio ou acao manual): rota encerrada.</summary>
        public const string DeliveryRouteReturned = "delivery.route.returned";
        /// <summary>Mensagem interna atendente <-> motoboy presa ao pedido (Fase 5).</summary>
        public const string DeliveryMotoboyMessage = "delivery.motoboy.message";
        public const string MotoboyLinkRequested = "motoboy.link.requested";
        /// <summary>A Gestao mudou a situacao comercial da loja (bloqueio etc.): o painel recarrega a situacao e, se bloqueado, mostra "conta suspensa".</summary>
        public const string EstabelecimentoSituacaoAlterada = "estabelecimento.situacao.alterada";

        /// <summary>Um chamado mudou (mensagem, situação ou leitura): quem está olhando busca de novo.</summary>
        public const string ChamadoAtualizado = "chamado.atualizado";

        public const string ChamadosDaGestaoGroup = "chamados:gestao";
        public static string ChamadosGroup(Guid estabelecimentoId) => $"chamados:{estabelecimentoId:N}";
        /// <summary>Equipe do salão sem acesso ao Delivery (garçom, cozinha, bar): recebe só os eventos do Mesas e do ponto.</summary>
        public static string MesasGroup(Guid estabelecimentoId) => $"mesas:{estabelecimentoId:N}";
        /// <summary>Quem ouve os eventos do Mesas: o painel da loja e a equipe do salão. Cada conexão está em só um dos dois.</summary>
        public static string[] MesasGroups(Guid estabelecimentoId) => new[] { EstablishmentGroup(estabelecimentoId), MesasGroup(estabelecimentoId) };
        public static string EstablishmentGroup(Guid estabelecimentoId) => $"establishment:{estabelecimentoId:N}";
        public static string SessionGroup(Guid sessionId) => $"delivery-session:{sessionId:N}";
    }

    /// <summary>Conexoes locais que devem cair imediatamente quando a Gestao bloqueia uma loja.</summary>
    public sealed class DeliveryHubConnections
    {
        private readonly ConcurrentDictionary<string, (Guid Store, HubCallerContext Context)> _connections = new();

        public void Add(string id, Guid store, HubCallerContext context) => _connections[id] = (store, context);
        public void Remove(string id) => _connections.TryRemove(id, out _);
        public Guid[] Stores() => _connections.Values.Select(v => v.Store).Distinct().ToArray();
        public void Abort(Guid store)
        {
            foreach (var entry in _connections)
                if (entry.Value.Store == store) entry.Value.Context.Abort();
        }
    }

    /// <summary>Desconecta tambem as conexoes de outras instancias, onde a chamada da Gestao nao passou.</summary>
    public sealed class DeliveryHubBlockWorker : BackgroundService
    {
        private readonly DeliveryHubConnections _connections;
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<DeliveryHubBlockWorker> _logger;

        public DeliveryHubBlockWorker(DeliveryHubConnections connections, IServiceScopeFactory scopes, ILogger<DeliveryHubBlockWorker> logger)
        {
            _connections = connections;
            _scopes = scopes;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var scope = _scopes.CreateAsyncScope();
                    var situacoes = scope.ServiceProvider.GetRequiredService<ISituacaoComercialService>();
                    foreach (var store in _connections.Stores())
                    {
                        var situacao = await situacoes.ObterAsync(store, stoppingToken);
                        if (situacao?.Situacao == SituacoesComerciais.Bloqueado) _connections.Abort(store);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { _logger.LogWarning(ex, "Falha ao verificar conexoes de lojas bloqueadas."); }
                try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    /// <summary>
    /// Avisa os chamados que mudaram. Le o banco, entao cobre qualquer caminho (pagamento, cartao, outra instancia) e so depois
    /// da gravacao confirmada; cada instancia avisa as proprias conexoes.
    /// </summary>
    public sealed class ChamadosTempoRealWorker : BackgroundService
    {
        private readonly DeliveryHubConnections _connections;
        private readonly NpgsqlDataSource _db;
        private readonly IHubContext<DeliveryHub> _hub;
        private readonly ILogger<ChamadosTempoRealWorker> _logger;
        private readonly Dictionary<long, DateTime> _avisados = new();

        public ChamadosTempoRealWorker(DeliveryHubConnections connections, NpgsqlDataSource db, IHubContext<DeliveryHub> hub,
            ILogger<ChamadosTempoRealWorker> logger)
        {
            _connections = connections;
            _db = db;
            _hub = hub;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try { if (_connections.Stores().Length > 0) await AvisarAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { _logger.LogWarning(ex, "Falha ao avisar chamados atualizados."); }
                try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        public async Task AvisarAsync(CancellationToken ct)
        {
            // A folga cobre a transacao que confirmou depois da ultima volta; o dicionario evita repetir.
            await using var cx = await _db.OpenConnectionAsync(ct);
            var mudaram = (await cx.QueryAsync<(long Id, Guid Loja, DateTime Em)>(new CommandDefinition(
                "SELECT id, estabelecimento_id, atualizado_em FROM chamado WHERE atualizado_em > NOW() - INTERVAL '30 seconds' ORDER BY atualizado_em",
                cancellationToken: ct))).ToList();
            foreach (var c in mudaram)
            {
                if (_avisados.TryGetValue(c.Id, out var em) && em == c.Em) continue;
                await _hub.Clients.Groups(DeliveryRealtimeEvents.ChamadosGroup(c.Loja), DeliveryRealtimeEvents.ChamadosDaGestaoGroup)
                    .SendAsync(DeliveryRealtimeEvents.ChamadoAtualizado, new { chamadoId = c.Id }, ct);
                _avisados[c.Id] = c.Em;
            }
            var vivos = mudaram.Select(c => c.Id).ToHashSet();
            foreach (var id in _avisados.Keys.Where(k => !vivos.Contains(k)).ToList()) _avisados.Remove(id);
        }
    }

    public class DeliveryHub : Hub
    {
        private readonly ISituacaoComercialService _situacoes;
        private readonly DeliveryHubConnections _connections;

        public DeliveryHub(ISituacaoComercialService situacoes, DeliveryHubConnections connections)
        {
            _situacoes = situacoes;
            _connections = connections;
        }

        public override async Task OnConnectedAsync()
        {
            var httpContext = Context.GetHttpContext();
            var userId = httpContext?.GetUserId();
            var estabelecimentoId = httpContext?.GetEstabelecimentoId();

            if (!userId.HasValue || !estabelecimentoId.HasValue || estabelecimentoId.Value == Guid.Empty)
            {
                Context.Abort();
                return;
            }

            var situacao = await _situacoes.ObterAsync(estabelecimentoId.Value, httpContext!.RequestAborted);
            if (situacao?.Situacao == SituacoesComerciais.Bloqueado)
            {
                Context.Abort();
                return;
            }

            var payload = httpContext!.GetJwtPayload();
            if (string.Equals(payload.TokenUse, "delivery_operational", StringComparison.Ordinal) &&
                payload.MotoboySessionId.HasValue)
            {
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    DeliveryRealtimeEvents.SessionGroup(payload.MotoboySessionId.Value));
                _connections.Add(Context.ConnectionId, estabelecimentoId.Value, Context);
                await base.OnConnectedAsync();
                return;
            }

            var canViewDelivery = httpContext!.IsSuperAdmin() || httpContext.TemPermissao("Delivery", "visualizar") || httpContext.TemPermissao("Delivery", "gestao_motoboy");
            var canViewChat = httpContext.IsSuperAdmin() || httpContext.TemPermissao("WhatsApp", "visualizar");
            // Gestao (6C4): um grupo por area que o papel alcanca. O operador de caixa nao entra no do Financeiro.
            var gestao = APIBack.Security.GestaoPapeis.Resolver(httpContext.TemPermissao, httpContext.IsSuperAdmin()).Areas
                .Intersect(APIBack.Acontecimentos.GestaoTempoReal.Recursos).ToList();
            // Zippy Social (R14): andamento dos videos gerados nas maquinas.
            var canViewSocial = httpContext.IsSuperAdmin() || httpContext.TemPermissao(
                APIBack.Social.Nucleo.SocialPermissoes.Modulo, APIBack.Social.Nucleo.SocialPermissoes.Visualizar);
            // Chamados sao de qualquer usuario do painel da loja; a Gestao acompanha os de todas.
            await Groups.AddToGroupAsync(Context.ConnectionId, DeliveryRealtimeEvents.ChamadosGroup(estabelecimentoId.Value));
            if (httpContext!.IsSuperAdmin())
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, DeliveryRealtimeEvents.ChamadosDaGestaoGroup);
            }

            // Cada grupo exige a sua permissao: quem so ve o delivery nao recebe o texto das conversas, e vice-versa.
            if (canViewDelivery)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, DeliveryRealtimeEvents.EstablishmentGroup(estabelecimentoId.Value));
            }
            else if (await DaEquipeDoSalaoAsync(httpContext, estabelecimentoId.Value, userId.Value))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, DeliveryRealtimeEvents.MesasGroup(estabelecimentoId.Value));
            }

            if (canViewChat)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, APIBack.Atendimento.ChatRealtimeEvents.Group(estabelecimentoId.Value));
            }

            if (canViewSocial)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, APIBack.Social.Fila.SocialTempoReal.Grupo(estabelecimentoId.Value));
            }

            foreach (var area in gestao)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, APIBack.Acontecimentos.GestaoTempoReal.Grupo(estabelecimentoId.Value, area));
            }

            _connections.Add(Context.ConnectionId, estabelecimentoId.Value, Context);
            await base.OnConnectedAsync();
        }

        /// <summary>Garçom, cozinha, bar e caixa do salão (P12). Nunca derruba a conexão: sem resposta, o app relê a cada 15 s.</summary>
        private static async Task<bool> DaEquipeDoSalaoAsync(Microsoft.AspNetCore.Http.HttpContext http, Guid loja, int usuario)
        {
            try
            {
                if (http.TemPermissao(APIBack.Mesas.Nucleo.MesasPermissoes.Modulo, APIBack.Mesas.Nucleo.MesasPermissoes.Ver)) return true;
                var nucleo = http.RequestServices.GetService<APIBack.Mesas.Nucleo.IMesasNucleoService>();
                return nucleo is not null && await nucleo.FuncaoDoUsuarioAsync(loja, usuario, http.RequestAborted) is not null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return false;
            }
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            _connections.Remove(Context.ConnectionId);
            await base.OnDisconnectedAsync(exception);
        }
    }
}
