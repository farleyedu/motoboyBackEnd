namespace APIBack.Repository.Interface;

/// <summary>De quem é um código de link do cardápio e até quando ele abre sessão.</summary>
public sealed record LinkCardapioCliente(Guid ClienteId, string Telefone, DateTimeOffset ExpiraEm)
{
    public bool Valido => ExpiraEm > DateTimeOffset.UtcNow;
}

/// <summary>Espera do checkout em outro aparelho (P47): se o dono do WhatsApp já liberou e se a sessão já foi entregue.</summary>
public sealed record EsperaLinkCardapio(DateTimeOffset ExpiraEm, bool Liberada, bool Recusada, bool Entregue)
{
    public bool Aguardando => !Liberada && !Recusada && !Entregue && ExpiraEm > DateTimeOffset.UtcNow;
}

public interface IClienteLinkCardapioRepository
{
    /// <summary>Cliente (cadastro da loja) da conversa do WhatsApp; nulo se a conversa não é da loja.</summary>
    Task<Guid?> ObterClienteDaConversaAsync(Guid estabelecimentoId, Guid conversaId);

    Task CriarAsync(Guid estabelecimentoId, Guid clienteId, Guid? conversaId, string hash, string origem, DateTimeOffset expiraEm, TimeSpan guardarVencidoPor);

    /// <summary>O código, válido ou vencido há menos de <paramref name="reconhecerVencidoPor"/>; nulo se desconhecido, de outra loja ou velho demais.</summary>
    Task<LinkCardapioCliente?> ObterAsync(Guid estabelecimentoId, string hash, TimeSpan reconhecerVencidoPor);

    /// <summary>Registra um pedido de link para o número; falso (e nada registrado) se já houve <paramref name="limite"/> na janela.</summary>
    Task<bool> RegistrarPedidoAsync(Guid estabelecimentoId, string telefoneDigitos, int limite, TimeSpan janela);

    /// <summary>O link já foi enviado: a próxima mensagem do cliente não precisa disparar outro.</summary>
    Task MarcarAtendidoAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes);

    /// <summary>Há pedido de link ainda não atendido para o número, feito dentro da janela? Marca como atendido.</summary>
    Task<bool> ConsumirPendenteAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes, TimeSpan janela);

    /// <summary>A tela que pediu o link guarda o token; aqui fica só o hash, o telefone e o código de conferência.</summary>
    Task CriarEsperaAsync(Guid estabelecimentoId, string hash, string telefoneDigitos, string conferencia, DateTimeOffset expiraEm);

    /// <summary>Código de conferência da espera mais recente ainda aguardando para o número; nulo se não há.</summary>
    Task<string?> ConferenciaAguardandoAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes);

    /// <summary>O dono do WhatsApp (sessão aberta pelo link) liberou a espera com aquele código. Falso se não havia.</summary>
    Task<bool> LiberarEsperaAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes, string conferencia, Guid clienteId);

    /// <summary>"Não fui eu": a espera com aquele código para o número deixa de valer.</summary>
    Task<bool> RecusarEsperaAsync(Guid estabelecimentoId, IReadOnlyList<string> variantes, string conferencia);

    Task<EsperaLinkCardapio?> ObterEsperaAsync(Guid estabelecimentoId, string hash);

    /// <summary>Espera liberada, dentro do prazo e ainda não entregue: marca como entregue e devolve o cliente. Uma vez só.</summary>
    Task<Guid?> EntregarEsperaAsync(Guid estabelecimentoId, string hash);
}
