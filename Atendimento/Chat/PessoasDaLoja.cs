using System;
using System.Threading.Tasks;
using APIBack.Automation.Repository.Interface;
using APIBack.Security;

namespace APIBack.Atendimento.Chat;

/// <summary>Quem pode receber uma conversa: alguém ativo nesta loja com permissão de responder no WhatsApp (mesma regra do login).</summary>
public interface IPessoasDaLoja
{
    Task<bool> PodeAtenderAsync(Guid loja, int usuarioId);
}

public sealed class PessoasDaLoja(IEstabelecimentoSelectionRepository repositorio) : IPessoasDaLoja
{
    public async Task<bool> PodeAtenderAsync(Guid loja, int usuarioId)
    {
        var usuario = await repositorio.ObterUsuarioAsync(usuarioId);
        if (usuario == null || !usuario.IsAtivo || usuario.IsSuperAdmin) return false;
        var loja_ = await repositorio.ObterEstabelecimentoDetalheAsync(loja);
        if (loja_ == null || loja_.Ativo == false) return false;
        var vinculo = await repositorio.ObterVinculoAsync(usuarioId, loja);
        var empresa = await repositorio.ObterVinculoEmpresaAsync(usuarioId, loja_.EmpresaId);
        var papelEmpresa = empresa?.VinculoAtivo == true && string.Equals(empresa.Status, "ativo", StringComparison.OrdinalIgnoreCase) ? empresa.TipoAcesso : null;
        var vinculoAtivo = vinculo != null && vinculo.VinculoAtivo != false && string.Equals(vinculo.Status, "ativo", StringComparison.OrdinalIgnoreCase);
        if (!vinculoAtivo && RoleCatalog.Normalize(papelEmpresa) is not ("dono" or "gerente_empresa")) return false;
        if (vinculoAtivo && RoleCatalog.Normalize(vinculo!.TipoAcesso) == "motoboy") return false;
        var permissoes = EstablishmentPermissions.ResolveForAccess(vinculoAtivo ? vinculo!.PermissoesCustomizadas : null, loja_.ModulosAtivosRaw,
            papelEmpresa, vinculoAtivo ? vinculo!.TipoAcesso : null, loja_.FuncoesDesligadas);
        return permissoes.TryGetValue("WhatsApp", out var acoes) && acoes.Exists(a => string.Equals(a, "enviar_mensagem", StringComparison.OrdinalIgnoreCase));
    }
}
