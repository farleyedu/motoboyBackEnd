using System;
using System.Linq;
using APIBack.Extensions;
using APIBack.Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace APIBack.Attributes
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class RequirePermissionAttribute : Attribute, IAuthorizationFilter
    {
        private readonly string _modulo;
        private readonly string _acao;
        public string Modulo => _modulo;
        public string Acao => _acao;
        /// <summary>Segunda permissao que tambem libera (ex.: quem mexe em Configuracoes cuida do endereco sem o modulo de pedidos).</summary>
        public string? OuModulo { get; set; }
        public string? OuAcao { get; set; }

        public RequirePermissionAttribute(string modulo, string acao)
        {
            _modulo = modulo ?? string.Empty;
            _acao = acao ?? string.Empty;
        }

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));

            var logger = context.HttpContext.RequestServices
                .GetService<ILoggerFactory>()
                ?.CreateLogger<RequirePermissionAttribute>();

            if (context.Filters.Any(f => f is IAllowAnonymousFilter))
            {
                return;
            }

            if (context.HttpContext.GetEndpoint()?.Metadata?.GetMetadata<IAllowAnonymous>() != null)
            {
                return;
            }

            var userId = context.HttpContext.GetUserId();
            if (!userId.HasValue || userId.Value <= 0)
            {
                logger?.LogWarning(
                    "Auth denied (401) for permission check. Module={Modulo} Action={Acao} Path={Path} Method={Method}",
                    _modulo, _acao, context.HttpContext.Request.Path, context.HttpContext.Request.Method);

                context.Result = new JsonResult(new
                {
                    success = false,
                    error = "Não autorizado.",
                    code = "UNAUTHENTICATED"
                })
                {
                    StatusCode = StatusCodes.Status401Unauthorized
                };
                return;
            }

            // Funcao desligada na loja vale para todos, super admin inclusive.
            if (context.HttpContext.FuncaoDesligada(_modulo, _acao) &&
                !(OuModulo != null && OuAcao != null && context.HttpContext.TemPermissao(OuModulo, OuAcao)))
            {
                context.Result = new JsonResult(new
                {
                    success = false,
                    error = FuncoesDaLoja.Mensagem,
                    code = FuncoesDaLoja.Codigo
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }

            if (context.HttpContext.IsSuperAdmin())
            {
                return;
            }

            if (context.HttpContext.TemPermissao(_modulo, _acao) ||
                (OuModulo != null && OuAcao != null && context.HttpContext.TemPermissao(OuModulo, OuAcao)))
            {
                return;
            }

            logger?.LogWarning(
                "Permission denied (403). UserId={UserId} TipoAcesso={TipoAcesso} EstabelecimentoId={EstabelecimentoId} Module={Modulo} Action={Acao} Path={Path} Method={Method}",
                userId.Value,
                context.HttpContext.GetTipoAcesso(),
                context.HttpContext.GetEstabelecimentoId(),
                _modulo,
                _acao,
                context.HttpContext.Request.Path,
                context.HttpContext.Request.Method);

            context.Result = new JsonResult(new
            {
                success = false,
                error = "Acesso negado.",
                code = "PERMISSION_DENIED"
            })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}
