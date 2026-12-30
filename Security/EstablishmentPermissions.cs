using System.Reflection;
using System.Text.Json;
using APIBack.Attributes;
using APIBack.Model.Gestao;
using APIBack.Service;

namespace APIBack.Security;

public static class EstablishmentPermissions
{
    // Administrative capabilities are independent from commercial module activation.
    private static readonly HashSet<string> Administrative = new(StringComparer.OrdinalIgnoreCase)
        { "Configuracoes", "Usuarios", "Estabelecimentos", "Empresas" };

    /// <summary>Editar e excluir as contas ligadas a loja (Mercado Pago, InfinitePay, nota fiscal). Gerentes ja tem.</summary>
    public const string AcaoGerenciarContas = "gerenciar_contas";

    public static Dictionary<string, List<string>> Resolve(string? json, string[]? modules,
        IReadOnlyCollection<string>? funcoesDesligadas = null)
    {
        Dictionary<string, List<string>> permissions;
        try
        {
            permissions = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json ?? "{}")
                ?? new();
        }
        catch (JsonException) { permissions = new(); }
        var active = EstabelecimentoModuleMapper.ToUiModules(string.Empty, modules)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resolvidas = CardapioPermissionBridge.Apply(permissions, active.ToArray())
            .Where(p => Administrative.Contains(p.Key) || active.Contains(p.Key) || IsOrderOperation(p.Key, active)
                || IsGestaoArea(p.Key, active))
            .ToDictionary(p => p.Key, p => StripActionsOfInactiveModules(p.Key, p.Value, active), StringComparer.OrdinalIgnoreCase);
        return SemFuncoes(resolvidas, funcoesDesligadas);
    }

    /// <summary>Tira das permissoes as funcoes desligadas na loja: valem para todos os papeis.</summary>
    public static Dictionary<string, List<string>> SemFuncoes(Dictionary<string, List<string>> permissions,
        IReadOnlyCollection<string>? funcoesDesligadas)
    {
        if (permissions == null || funcoesDesligadas is not { Count: > 0 }) return permissions!;
        return permissions.ToDictionary(p => p.Key,
            p => p.Value.Where(acao => !FuncoesDaLoja.Contem(funcoesDesligadas, p.Key, acao)).ToList(),
            StringComparer.OrdinalIgnoreCase);
    }

    public static Dictionary<string, List<string>> ResolveForAccess(string? json, string[]? modules,
        string? companyRole, string? establishmentRole, IReadOnlyCollection<string>? funcoesDesligadas = null)
    {
        var normalizedCompanyRole = RoleCatalog.Normalize(companyRole);
        var normalizedEstablishmentRole = RoleCatalog.Normalize(establishmentRole);
        var isCompanyManager = normalizedCompanyRole is "dono" or "gerente_empresa";
        var isEstablishmentManager = normalizedEstablishmentRole == "gerente_estabelecimento";

        if (!isCompanyManager && !isEstablishmentManager)
            return Resolve(json, modules, funcoesDesligadas);

        var active = EstabelecimentoModuleMapper.ToUiModules(string.Empty, modules)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var catalog = Catalog();
        var permissions = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in catalog)
        {
            var allowed = string.Equals(entry.Key, "Configuracoes", StringComparison.OrdinalIgnoreCase)
                || active.Contains(entry.Key)
                || IsOrderOperation(entry.Key, active)
                || IsGestaoArea(entry.Key, active)
                || (isCompanyManager && Administrative.Contains(entry.Key));
            if (!allowed) continue;

            permissions[entry.Key] = StripActionsOfInactiveModules(entry.Key, entry.Value.ToList(), active);
        }

        return SemFuncoes(permissions, funcoesDesligadas);
    }

    // A permissao "Delivery" e a da operacao de pedidos (ver, criar, editar, imprimir, cancelar): vale para toda loja com
    // Pedidos, mesmo sem o modulo Delivery (planos Partida e Rota). O que e de motoboy fica travado por [RequireModule("Delivery")].
    private static bool IsOrderOperation(string modulo, HashSet<string> active) =>
        string.Equals(modulo, "Delivery", StringComparison.OrdinalIgnoreCase) && active.Contains("Pedidos");

    // Caixa e Estoque sao areas da gestao (GestaoPapeis): existem quando o modulo comercial Financeiro esta ativo.
    private static bool IsGestaoArea(string modulo, HashSet<string> active) =>
        (string.Equals(modulo, "Caixa", StringComparison.OrdinalIgnoreCase) || string.Equals(modulo, "Estoque", StringComparison.OrdinalIgnoreCase))
        && active.Contains("Financeiro");

    // Acoes que moram sob a permissao "Delivery", mas pertencem a um modulo comercial proprio (plano de modulos, 3.3):
    // com o modulo desligado, a acao some e os [RequirePermission] respondem 403.
    private static readonly (string Modulo, string Acao, string ModuloExigido)[] ActionModules =
    {
        ("Delivery", "gestao_motoboy", "Delivery"),
        ("Delivery", "integracao_ifood", "iFood"),
        ("Delivery", "configurar_impressao", "Impressao"),
    };

    private static List<string> StripActionsOfInactiveModules(string modulo, List<string> acoes, HashSet<string> active)
    {
        var blocked = ActionModules
            .Where(r => string.Equals(r.Modulo, modulo, StringComparison.OrdinalIgnoreCase) && !active.Contains(r.ModuloExigido))
            .Select(r => r.Acao)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return blocked.Count == 0 ? acoes : acoes.Where(a => !blocked.Contains(a)).ToList();
    }

    public static Dictionary<string, string[]> Catalog()
    {
        var attributes = typeof(RequirePermissionAttribute).Assembly.GetTypes()
            .Where(t => typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetCustomAttributes<RequirePermissionAttribute>()
                .Concat(t.GetMethods().SelectMany(m => m.GetCustomAttributes<RequirePermissionAttribute>())));
        var result = attributes.GroupBy(a => a.Modulo, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(a => a.Acao).Distinct().OrderBy(a => a).ToArray(),
                StringComparer.OrdinalIgnoreCase);
        result["Financeiro"] = new[] { "visualizar", "criar", "editar", "cancelar", "exportar", "configurar", GestaoPapeis.AcaoFecharMes };
        result["Caixa"] = GestaoPapeis.AcoesCaixa;
        result["Estoque"] = GestaoPapeis.AcoesEstoque;
        // Mesas: o papel de garçom/cozinha/caixa vem de gestao_pessoas.funcao_codigo (MesasPermissoes); daqui sai o de dono/gerente.
        result[APIBack.Mesas.Nucleo.MesasPermissoes.Modulo] = APIBack.Mesas.Nucleo.MesasPermissoes.Acoes;
        // Social: publicar e gerenciar_ia ainda não têm rota, mas já podem ser dadas (README do Social §5).
        result[APIBack.Social.Nucleo.SocialPermissoes.Modulo] = APIBack.Social.Nucleo.SocialPermissoes.Acoes;
        // "configurar" do WhatsApp (conectar/desconectar o numero da loja) e checado no CanaisWhatsappService, sem atributo.
        result["WhatsApp"] = result.GetValueOrDefault("WhatsApp", Array.Empty<string>())
            .Append("configurar").Distinct().OrderBy(a => a).ToArray();
        // Contas conectadas: conferida em ConexaoMercadoPagoAcesso, sem atributo.
        result["Configuracoes"] = result.GetValueOrDefault("Configuracoes", Array.Empty<string>())
            .Append(AcaoGerenciarContas).Distinct().OrderBy(a => a).ToArray();
        foreach (var module in new[] { "Usuarios", "Empresas", "Estabelecimentos" })
            result[module] = new[] { "visualizar", "criar", "editar", "excluir", "deletar" };
        return result;
    }

    public static string? Validate(Dictionary<string, List<string>> permissions,
        Dictionary<string, List<string>> actor, bool superAdmin,
        Dictionary<string, List<string>>? previous = null)
    {
        var catalog = Catalog();
        foreach (var entry in permissions)
        {
            var existing = previous?.FirstOrDefault(p => string.Equals(p.Key, entry.Key, StringComparison.OrdinalIgnoreCase)).Value ?? new();
            var additions = entry.Value?.Except(existing, StringComparer.OrdinalIgnoreCase).ToArray();
            if (additions == null || (additions.Length > 0 && (!catalog.TryGetValue(entry.Key, out var allowed) ||
                additions.Any(action => !allowed.Contains(action, StringComparer.OrdinalIgnoreCase)))))
                return "Módulo ou ação de permissão inválido.";
            if (!superAdmin && additions.Any(action => !actor.Any(p =>
                string.Equals(p.Key, entry.Key, StringComparison.OrdinalIgnoreCase) &&
                p.Value.Contains(action, StringComparer.OrdinalIgnoreCase))))
                return "Você não pode conceder uma permissão que não possui.";
        }
        return null;
    }
}
