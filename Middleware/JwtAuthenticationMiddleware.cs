using System;
using System.Linq;
using System.Threading.Tasks;
using APIBack.Model.Auth;
using APIBack.Service.Interface;
using APIBack.Service;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace APIBack.Middleware
{
    public class JwtAuthenticationMiddleware
    {
        private readonly RequestDelegate _next;

        public JwtAuthenticationMiddleware(RequestDelegate next)
        {
            _next = next ?? throw new ArgumentNullException(nameof(next));
        }

        public async Task InvokeAsync(HttpContext context, IJwtService jwtService, IConfiguration configuration)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));

            var authorizationHeader = context.Request.Headers["Authorization"].FirstOrDefault();
            var queryToken = context.Request.Query["access_token"].FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(authorizationHeader) &&
                authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var rawToken = authorizationHeader["Bearer ".Length..].Trim();
                await TryAttachPayloadAsync(context, jwtService, configuration, rawToken);
            }
            else if (!string.IsNullOrWhiteSpace(queryToken) &&
                     context.Request.Path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase))
            {
                await TryAttachPayloadAsync(context, jwtService, configuration, queryToken);
            }

#if DEBUG
            // Sem token, na maquina de desenvolvimento: entra como gestor da Zippy (veja DebugGestorZippy).
            await DebugGestorZippy.AnexarAsync(context);
#endif

            await _next(context);
        }

        private static async Task TryAttachPayloadAsync(HttpContext context, IJwtService jwtService, IConfiguration configuration, string rawToken)
        {
            var token = ExtractJwt(rawToken);

            if (string.IsNullOrWhiteSpace(token))
            {
                return;
            }

            JwtPayload payload;
            try
            {
                payload = jwtService.ValidateToken(token);
            }
            catch
            {
                // Apenas a validacao criptografica pode tratar a falha como token invalido.
                return;
            }

            if (payload.MotoboyLoginSessionId.HasValue)
            {
                async Task<bool> ActiveLogin()
                {
                    if (!payload.UserId.HasValue) return false;
                    var dataSource = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
                    await using var connection = await dataSource.OpenConnectionAsync(context.RequestAborted);
                    return await MotoboyLoginSessions.IsActiveAsync(connection,
                        payload.UserId.Value, payload.MotoboyLoginSessionId.Value, context.RequestAborted);
                }
                if (!await CachedAllowed(context, payload, "login", ActiveLogin))
                {
                    context.Items["AuthenticationFailureCode"] = "SESSION_REPLACED";
                    return;
                }
            }

            // Resolve permissions from the current membership on every request: old JWTs
            // must not keep revoked grants or access to a disabled membership.
            var motoboyIdentity = string.Equals(payload.TipoAcesso, "motoboy", StringComparison.OrdinalIgnoreCase)
                && payload.UserId.HasValue && payload.EstabelecimentoId.HasValue;
            string[]? funcoesDesligadas = null;
            var funcoesLidas = false;
            if (!payload.IsSuperAdmin && !payload.MotoboySessionId.HasValue && (payload.VinculoId.HasValue || motoboyIdentity))
            {
                var repository = context.RequestServices.GetRequiredService<APIBack.Automation.Repository.Interface.IEstabelecimentoSelectionRepository>();
                // Vinculos legados de motoboy podem nao ter uma linha em usuario_estabelecimentos.
                // Validar pelo mesmo usuario/loja usado na selecao, nunca pelo Guid.Empty de compatibilidade.
                // As tres leituras usam so o que esta no token e andam juntas (em serie, cada uma custava uma ida ao banco em TODA requisicao).
                // Nada vale antes das conferencias abaixo: o vinculo precisa ser deste usuario e desta loja.
                var membershipTask = motoboyIdentity
                    ? repository.ObterVinculoAsync(payload.UserId!.Value, payload.EstabelecimentoId!.Value)
                    : repository.ObterVinculoPorIdAsync(payload.VinculoId!.Value);
                var userTask = payload.UserId.HasValue ? repository.ObterUsuarioAsync(payload.UserId.Value) : null;
                var establishmentTask = payload.EstabelecimentoId.HasValue ? repository.ObterEstabelecimentoDetalheAsync(payload.EstabelecimentoId.Value) : null;
                await Task.WhenAll(new Task?[] { membershipTask, userTask, establishmentTask }.OfType<Task>());
                var membership = await membershipTask;
                var user = userTask is null ? null : await userTask;
                if (membership == null || user == null || !user.IsAtivo ||
                    membership.UsuarioId != payload.UserId || membership.EstabelecimentoId != payload.EstabelecimentoId ||
                    membership.VinculoAtivo == false || !string.Equals(membership.Status, "ativo", StringComparison.OrdinalIgnoreCase))
                    return;
                var establishment = establishmentTask is null ? null : await establishmentTask;
                if (establishment == null || establishment.Ativo == false) return;
                payload.TipoAcesso = APIBack.Security.RoleCatalog.Normalize(membership.TipoAcesso);
                payload.EstabelecimentoNome = establishment.Nome;
                payload.EstabelecimentoModulosAtivos = APIBack.Model.Gestao.EstabelecimentoModuleMapper.ToUiModules(establishment.Nome, establishment.ModulosAtivosRaw);
                // Mesma regra do login e da troca de loja (ResolveForAccess): dono e gerentes recebem Configuracoes e o resto do
                // catalogo. Com Resolve, o /api/auth/me tirava essas permissoes logo depois do login.
                var companyAccess = motoboyIdentity ? null : await repository.ObterVinculoEmpresaAsync(membership.UsuarioId, establishment.EmpresaId);
                var companyRole = companyAccess?.VinculoAtivo == true && string.Equals(companyAccess.Status, "ativo", StringComparison.OrdinalIgnoreCase)
                    ? companyAccess.TipoAcesso
                    : null;
                payload.Permissoes = APIBack.Security.EstablishmentPermissions.ResolveForAccess(
                    membership.PermissoesCustomizadas, establishment.ModulosAtivosRaw, companyRole, membership.TipoAcesso);
                funcoesDesligadas = establishment.FuncoesDesligadas;
                funcoesLidas = true;
            }

            // Super admin e acesso sem vinculo proprio: as funcoes desligadas da loja valem do mesmo jeito.
            if (!funcoesLidas && !payload.MotoboySessionId.HasValue && payload.EstabelecimentoId is Guid lojaDaSessao &&
                context.RequestServices.GetService<APIBack.Automation.Repository.Interface.IEstabelecimentoSelectionRepository>() is { } lojas)
                funcoesDesligadas = (await lojas.ObterEstabelecimentoDetalheAsync(lojaDaSessao))?.FuncoesDesligadas;
            if (funcoesDesligadas is { Length: > 0 })
                payload.Permissoes = APIBack.Security.EstablishmentPermissions.SemFuncoes(payload.Permissoes, funcoesDesligadas);

            var allowEndedOperationalSession =
                HttpMethods.IsDelete(context.Request.Method) &&
                string.Equals(
                    context.Request.Path.Value,
                    "/api/v2/motoboys/me/session",
                    StringComparison.OrdinalIgnoreCase);

            context.RequestAborted.ThrowIfCancellationRequested();
            // A permissão de renovar presença/encerrar é diferente da permissão de operar a fila.
            var renewal = (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/api/v2/motoboys/me/session") ||
                (HttpMethods.IsPost(context.Request.Method) && context.Request.Path == "/api/v2/motoboys/me/session/heartbeat");
            var decision = $"context:{allowEndedOperationalSession}:{renewal}";
            if (!await CachedAllowed(context, payload, decision,
                () => IsPayloadStillAllowedAsync(payload, context, allowEndedOperationalSession)))
            {
                context.Items["AuthenticationFailureCode"] = "TOKEN_CONTEXT_REJECTED";
                return;
            }

            context.Items["JwtPayload"] = payload;
            context.Items["UserId"] = payload.UserId;
            context.Items["UserEmail"] = payload.Email;
            context.Items["UserNome"] = payload.Nome;
            context.Items["IsSuperAdmin"] = payload.IsSuperAdmin;
            context.Items["EmpresaId"] = payload.EmpresaId;
            context.Items["EmpresaNome"] = payload.EmpresaNome;
            context.Items["TipoAcessoEmpresa"] = payload.TipoAcessoEmpresa;
            context.Items["EmpresaVinculoId"] = payload.EmpresaVinculoId;
            context.Items["EstabelecimentoId"] = payload.EstabelecimentoId;
            context.Items["EstabelecimentoNome"] = payload.EstabelecimentoNome;
            context.Items["TipoEstabelecimento"] = payload.TipoEstabelecimento;
            context.Items["EstabelecimentoModulosAtivos"] = payload.EstabelecimentoModulosAtivos;
            context.Items["TipoAcesso"] = payload.TipoAcesso;
            context.Items["VinculoId"] = payload.VinculoId;
            context.Items["Permissoes"] = payload.Permissoes;
            context.Items[APIBack.Service.FuncoesDaLoja.ItemContexto] = funcoesDesligadas;

        }

        private static Task<bool> CachedAllowed(HttpContext context, JwtPayload payload,
            string check, Func<Task<bool>> evaluate) =>
            context.RequestServices.GetService<IAuthDecisionCache>()?.IsAllowedAsync(AuthDecisionKey.From(payload, check), evaluate)
            ?? evaluate();

        private static async Task<bool> IsPayloadStillAllowedAsync(
            JwtPayload payload,
            HttpContext context,
            bool allowEndedOperationalSession)
        {
            if (payload.MotoboySessionId.HasValue)
            {
                var sessionAllowed = await IsMotoboySessionAllowedAsync(
                    payload,
                    context,
                    allowEndedOperationalSession);
                if (!sessionAllowed)
                {
                    return false;
                }
            }

            if (payload.IsSuperAdmin || !payload.EmpresaId.HasValue)
            {
                return true;
            }

            var dataSource = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
            await using var connection = await dataSource.OpenConnectionAsync(context.RequestAborted);
            var allowed = await connection.ExecuteScalarAsync<bool?>(new CommandDefinition(@"
SELECT COALESCE(emp.ativo, TRUE) = TRUE
   AND COALESCE(emp.pausada, FALSE) = FALSE
   AND (
    @EstabelecimentoId IS NULL
    OR EXISTS (
        SELECT 1
          FROM estabelecimentos e
         WHERE e.id = @EstabelecimentoId
           AND e.id_empresa = emp.id
           AND COALESCE(e.ativo, TRUE) = TRUE
           AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')
    )
   )
  FROM empresas emp
 WHERE emp.id = @EmpresaId
 LIMIT 1;",
                new
                {
                    EmpresaId = payload.EmpresaId,
                    EstabelecimentoId = payload.EstabelecimentoId
                }, commandTimeout: 10, cancellationToken: context.RequestAborted));

            return allowed == true;
        }

        private static async Task<bool> IsMotoboySessionAllowedAsync(
            JwtPayload payload,
            HttpContext context,
            bool allowEndedOperationalSession)
        {
            if (!payload.MotoboySessionId.HasValue || !payload.MotoboyId.HasValue)
            {
                return true;
            }

            var dataSource = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
            await using var connection = await dataSource.OpenConnectionAsync(context.RequestAborted);
            var active = await connection.ExecuteScalarAsync<bool?>(new CommandDefinition(@"
SELECT TRUE
  FROM motoboy_active_sessions s
 WHERE s.session_id = @SessionId
   AND s.motoboy_id = COALESCE(
   (SELECT m.canonical_motoboy_id FROM motoboy m WHERE m.id = @MotoboyId),
   @MotoboyId)
   AND (@SessionEpoch IS NULL OR s.session_epoch = @SessionEpoch)
   AND (@EstabelecimentoId IS NULL OR s.id_estabelecimento = @EstabelecimentoId)
   AND (
   @AllowEndedOperationalSession = TRUE
   OR (
       s.ended_at_utc IS NULL
       AND s.revoked_at IS NULL
       -- Mobile: expires_at_utc é o fim do turno por inatividade (7 h). Heartbeat atrasado não derruba o token.
       AND s.expires_at_utc > NOW()
       AND EXISTS (
           SELECT 1
             FROM motoboy_estabelecimento me
             JOIN estabelecimentos e ON e.id = me.estabelecimento_id
             JOIN motoboy m ON m.id = me.motoboy_id
            WHERE me.motoboy_id = s.motoboy_id
              AND me.estabelecimento_id = s.id_estabelecimento
              AND me.ativo = TRUE
              AND COALESCE(e.ativo, TRUE) = TRUE
              AND LOWER(COALESCE(e.status, 'ativo')) IN ('ativo', 'trial')
              AND (e.id_empresa IS NULL OR EXISTS (
                  SELECT 1 FROM empresas emp WHERE emp.id = e.id_empresa
                    AND COALESCE(emp.ativo, TRUE) AND NOT COALESCE(emp.pausada, FALSE)))
              AND (
                  (s.origin = 'simulator' AND me.simulator_enabled = TRUE AND m.is_simulated = TRUE)
                  OR (
                      s.origin = 'mobile'
                      AND EXISTS (
                          SELECT 1
                            FROM motoboy owner
                           WHERE owner.id_usuario = s.id_usuario
                             AND COALESCE(owner.canonical_motoboy_id, owner.id) = s.motoboy_id
                      )
                  )
              )
       )
   )
   )
 LIMIT 1;",
                new
                {
                    SessionId = payload.MotoboySessionId,
                    MotoboyId = payload.MotoboyId,
                    SessionEpoch = payload.SessionEpoch,
                    EstabelecimentoId = payload.EstabelecimentoId,
                    AllowEndedOperationalSession = allowEndedOperationalSession
                }, commandTimeout: 10, cancellationToken: context.RequestAborted));

            return active == true;
        }

        private static string ExtractJwt(string rawToken)
        {
            if (string.IsNullOrWhiteSpace(rawToken))
            {
                return string.Empty;
            }

            // Be tolerant with malformed inputs copied from tools (e.g. trailing JSON fragments).
            // Valid JWT chars are base64url + dots.
            var validChars = rawToken
                .TakeWhile(ch =>
                    (ch >= 'a' && ch <= 'z') ||
                    (ch >= 'A' && ch <= 'Z') ||
                    (ch >= '0' && ch <= '9') ||
                    ch == '-' ||
                    ch == '_' ||
                    ch == '.')
                .ToArray();

            return new string(validChars);
        }
    }
}
