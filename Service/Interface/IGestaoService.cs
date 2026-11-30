using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using APIBack.DTOs.Gestao;
using APIBack.DTOs.Motoboy;

namespace APIBack.Service.Interface
{
    public interface IGestaoService
    {
        Task<IReadOnlyCollection<GestaoEmpresaDto>> ListarEmpresasAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin);
        Task<GestaoEmpresaDto> CriarEmpresaAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, SalvarEmpresaRequest request);
        Task<GestaoEmpresaDto> AtualizarEmpresaAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEmpresaId, SalvarEmpresaRequest request);
        Task AtualizarStatusEmpresaAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEmpresaId, bool ativa);
        Task AtualizarPausaEmpresaAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEmpresaId, bool pausada);
        Task<IReadOnlyCollection<GestaoContatoPausadoDto>> ListarContatosPausadosAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEmpresaId);

        Task<IReadOnlyCollection<GestaoEstabelecimentoDto>> ListarEstabelecimentosAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin);
        Task<GestaoEstabelecimentoDto> CriarEstabelecimentoAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, SalvarEstabelecimentoRequest request);
        Task<GestaoEstabelecimentoDto> AtualizarEstabelecimentoAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEstabelecimentoId, SalvarEstabelecimentoRequest request);
        Task AtualizarStatusEstabelecimentoAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEstabelecimentoId, bool ativa);

        Task<IReadOnlyCollection<GestaoUsuarioDto>> ListarUsuariosAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin);
        /// <summary>Cria o gerente da empresa para uma loja que ainda nao tem acesso e devolve o link de primeiro acesso. So super admin.</summary>
        Task<GestaoCompletarCadastroDto> CompletarCadastroAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEstabelecimentoId);
        Task<AcessoLinkDto> CriarResponsavelAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, Guid targetEstabelecimentoId, ResponsavelRequest request);
        Task<GestaoUsuarioDto> CriarUsuarioAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, SalvarUsuarioRequest request, IReadOnlyDictionary<string, List<string>>? permissoesDoAtor = null);
        Task<GestaoUsuarioDto> AtualizarUsuarioAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, int targetUserId, SalvarUsuarioRequest request, IReadOnlyDictionary<string, List<string>>? permissoesDoAtor = null);
        Task AtualizarStatusUsuarioAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, int targetUserId, string status);
        Task RemoverUsuarioAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, int targetUserId);

        Task<MotoboyPerfilDto> ObterPerfilMotoboyAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, int motoboyId);
        Task<MotoboyPerfilDto> AtualizarPerfilMotoboyAsync(int userId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole, bool isSuperAdmin, int motoboyId, AtualizarMotoboyPerfilRequest request);
    }
}
