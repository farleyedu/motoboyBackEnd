#if DEBUG
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.Model.Auth;
using APIBack.Security;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Middleware
{
    /// <summary>
    /// So em build Debug (o Dockerfile publica Release: isto nao existe em producao). Pedido sem Authorization, vindo do
    /// proprio computador e com o ambiente Development entra como gestor da Zippy: o primeiro super admin ativo do banco,
    /// na loja central (<see cref="PlatformAdministration.EstablishmentId"/>). Mandar um Bearer usa o login de verdade.
    /// </summary>
    internal static class DebugGestorZippy
    {
        private sealed record Gestor(int Id, string Nome, string Email, Guid? EmpresaId, string? EmpresaNome, string? LojaNome);

        private static Gestor? _gestor;

        public static async Task AnexarAsync(HttpContext context)
        {
            if (context.Items.ContainsKey("UserId")) return;
            if (!string.IsNullOrWhiteSpace(context.Request.Headers.Authorization.ToString())) return;
            if (context.RequestServices.GetService<IHostEnvironment>()?.IsDevelopment() != true) return;
            var ip = context.Connection.RemoteIpAddress;
            if (ip != null && !System.Net.IPAddress.IsLoopback(ip)) return;

            var g = _gestor ??= await LerAsync(context);
            if (g == null) return;

            var payload = new JwtPayload
            {
                UserId = g.Id, Nome = g.Nome, Email = g.Email, IsSuperAdmin = true,
                EmpresaId = g.EmpresaId, EmpresaNome = g.EmpresaNome, TipoAcessoEmpresa = "dono",
                EstabelecimentoId = PlatformAdministration.EstablishmentId, EstabelecimentoNome = g.LojaNome,
                TipoAcesso = "dono", Permissoes = new Dictionary<string, List<string>>(),
                IssuedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddHours(1),
            };
            context.Items["JwtPayload"] = payload;
            context.Items["UserId"] = payload.UserId;
            context.Items["UserEmail"] = payload.Email;
            context.Items["UserNome"] = payload.Nome;
            context.Items["IsSuperAdmin"] = true;
            context.Items["EmpresaId"] = payload.EmpresaId;
            context.Items["EmpresaNome"] = payload.EmpresaNome;
            context.Items["TipoAcessoEmpresa"] = payload.TipoAcessoEmpresa;
            context.Items["EstabelecimentoId"] = payload.EstabelecimentoId;
            context.Items["EstabelecimentoNome"] = payload.EstabelecimentoNome;
            context.Items["EstabelecimentoModulosAtivos"] = payload.EstabelecimentoModulosAtivos;
            context.Items["TipoAcesso"] = payload.TipoAcesso;
            context.Items["Permissoes"] = payload.Permissoes;
        }

        private static async Task<Gestor?> LerAsync(HttpContext context)
        {
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("DebugGestorZippy");
            var db = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
            await using var cx = await db.OpenConnectionAsync(context.RequestAborted);
            var g = await cx.QueryFirstOrDefaultAsync<Gestor>(new CommandDefinition(@"
SELECT u.id AS Id, COALESCE(u.nome, '') AS Nome, COALESCE(u.email, '') AS Email,
       e.id_empresa AS EmpresaId, emp.nome_fantasia::text AS EmpresaNome, e.nome_fantasia::text AS LojaNome
  FROM usuario u
  LEFT JOIN estabelecimentos e ON e.id = @Central
  LEFT JOIN empresas emp ON emp.id = e.id_empresa
 WHERE COALESCE(u.is_super_admin, FALSE) AND u.deleted_at IS NULL
 ORDER BY u.id LIMIT 1;", new { Central = PlatformAdministration.EstablishmentId }, cancellationToken: context.RequestAborted));
            if (g == null) logger?.LogWarning("[debug] nenhum super admin no banco: o login automatico de gestor ficou desligado.");
            else logger?.LogWarning("[debug] pedidos sem token entram como gestor Zippy: {Nome} (id {Id}).", g.Nome, g.Id);
            return g;
        }
    }
}
#endif
