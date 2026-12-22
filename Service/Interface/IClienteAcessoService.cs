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
    /// <summary>P47: a tela que pediu o link consulta a espera; recebe sessão uma vez, só depois que o dono do WhatsApp liberou.</summary>
    Task<ClienteSessaoDto> ConsultarEsperaAsync(Guid estabelecimentoId, string? espera);
    /// <summary>Sessão aberta pelo link libera a outra tela que mostra o mesmo código.</summary>
    Task<bool> LiberarOutraTelaAsync(Guid estabelecimentoId, string? token, string? conferencia);
    Task<bool> RecusarOutraTelaAsync(Guid estabelecimentoId, string? token, string? conferencia);
    /// <summary>
    /// O cliente escreveu na conversa o código de conferência que o site mostra? Devolve o que o robô responde (basta tocar no
    /// link); nulo se a mensagem não é o código de uma espera aberta deste número. Não libera nada.
    /// </summary>
    Task<string?> RespostaAoCodigoDeConferenciaAsync(Guid estabelecimentoId, string telefone, string? texto);
    Task<ClienteSessao> RequireAsync(Guid estabelecimentoId, string? token, string? telefone = null);
    Task<ClienteSessaoDto> ProfileAsync(Guid estabelecimentoId, string? token);
    Task LogoutAsync(Guid estabelecimentoId, string? token);
}
