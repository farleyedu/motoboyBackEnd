using APIBack.DTOs.Cardapio;

namespace APIBack.DTOs.Clientes;

public class ClienteEnderecoRequest : CriarCardapioPedidoPublicoEnderecoRequest
{
    public string? Apelido { get; set; }
    public bool Principal { get; set; }
}

public sealed class ClienteEnderecoDto : ClienteEnderecoRequest
{
    public Guid Id { get; set; }
}

public sealed class ClienteSessaoDto
{
    public bool Autenticado { get; set; }
    public string? Token { get; set; }
    public DateTimeOffset? ExpiraEm { get; set; }
    public Guid? ClienteId { get; set; }
    public string? Nome { get; set; }
    public string? Telefone { get; set; }
    public string? WhatsappUrl { get; set; }
    /// <summary>O link (código) venceu: o site oferece "receber um novo" no WhatsApp do dono, sem mostrar dado nenhum.</summary>
    public bool LinkVencido { get; set; }
    /// <summary>Pedido de link aceito. Mesma resposta para todo número: não revela se há cadastro.</summary>
    public bool LinkEnviado { get; set; }
    /// <summary>P47: token da espera, só para a tela que pediu o link. Ela consulta com ele até o dono do WhatsApp liberar.</summary>
    public string? Espera { get; set; }
    /// <summary>Código curto mostrado nas duas telas para o cliente conferir antes de liberar.</summary>
    public string? Conferencia { get; set; }
    public DateTimeOffset? EsperaExpiraEm { get; set; }
    /// <summary>Abriu o link e há uma tela esperando por este WhatsApp: o código dela, para perguntar "liberar?". Nunca libera sozinho.</summary>
    public string? OutraTelaAguardando { get; set; }
    /// <summary>Resposta da consulta da espera: aguardando, confirmada (com Token) ou encerrada (vencida, recusada ou já entregue).</summary>
    public string? SituacaoDaEspera { get; set; }
    public IReadOnlyList<ClienteEnderecoDto> Enderecos { get; set; } = Array.Empty<ClienteEnderecoDto>();
}

public sealed class ClientePedirLinkRequest
{
    public Guid EstabelecimentoId { get; set; }
    public string Telefone { get; set; } = string.Empty;
}

/// <summary>A tela que pediu o link pergunta se o dono do WhatsApp já liberou.</summary>
public sealed class ClienteEsperaRequest
{
    public Guid EstabelecimentoId { get; set; }
    public string Espera { get; set; } = string.Empty;
}

/// <summary>O dono do WhatsApp (sessão aberta pelo link) libera ou recusa a tela com este código.</summary>
public sealed class ClienteConferenciaRequest
{
    public string Conferencia { get; set; } = string.Empty;
}

/// <summary>Código do link do cardápio (?c=): para trocar por sessão ou, vencido, para pedir um link novo.</summary>
public sealed class ClienteCodigoLinkRequest
{
    public Guid EstabelecimentoId { get; set; }
    public string Codigo { get; set; } = string.Empty;
}

public sealed record ClienteSessao(Guid ClienteId, Guid EstabelecimentoId, string Telefone, string Nome, DateTimeOffset ExpiraEm);
