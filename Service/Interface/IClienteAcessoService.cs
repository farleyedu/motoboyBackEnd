using APIBack.DTOs.Clientes;

namespace APIBack.Service.Interface;

public interface IClienteAcessoService
{
    /// <summary>Código do link do robô → sessão (7 dias). Vencido: LinkVencido, sem dados. Desconhecido ou de outra loja: 404.</summary>
    Task<ClienteSessaoDto> TrocarCodigoAsync(Guid estabelecimentoId, string? codigo);
    /// <summary>Telefone digitado no site: manda o link para aquele WhatsApp. Nunca devolve dados nem diz se há cadastro.</summary>
    Task<ClienteSessaoDto> PedirLinkAsync(Guid estabelecimentoId, string telefone);
    /// <summary>Link vencido: manda um novo para o WhatsApp do dono do código (um toque, sem digitar o número).</summary>
    Task<ClienteSessaoDto> ReenviarLinkAsync(Guid estabelecimentoId, string? codigoVencido);
    Task<ClienteSessao> RequireAsync(Guid estabelecimentoId, string? token, string? telefone = null);
    Task<ClienteSessaoDto> ProfileAsync(Guid estabelecimentoId, string? token);
    Task LogoutAsync(Guid estabelecimentoId, string? token);
}
