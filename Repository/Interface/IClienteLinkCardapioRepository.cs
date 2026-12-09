namespace APIBack.Repository.Interface;

/// <summary>De quem é um código de link do cardápio e até quando ele abre sessão.</summary>
public sealed record LinkCardapioCliente(Guid ClienteId, string Telefone, DateTimeOffset ExpiraEm)
{
    public bool Valido => ExpiraEm > DateTimeOffset.UtcNow;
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
}
