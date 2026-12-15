using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Repository;

/// <summary>
/// Vínculo explícito pedido ↔ expediente (migração 20261224_01: <c>pedido.dia_operacional</c>). O dia operacional do pedido é o do expediente
/// efetivo na hora em que ele nasceu (<see cref="HorarioOperacaoRepository.LerEstadoAsync(NpgsqlConnection, Guid, DateTimeOffset, NpgsqlTransaction?, CancellationToken)"/>),
/// então um pedido feito às 01:30 de um expediente que virou a noite pertence ao dia anterior, sem depender só da data do calendário.
/// Gravado DEPOIS do commit da criação e nunca derruba o pedido: se falhar, a coluna fica nula e quem consulta usa a data do pedido.
/// Pedido antigo nunca é reescrito.
/// </summary>
public static class PedidoDiaOperacional
{
    private static volatile bool _colunaConhecida;

    /// <summary>A migração 20261224_01 foi aplicada? Só o "sim" fica em cache.</summary>
    public static async Task<bool> ExisteColunaAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction = null)
    {
        if (_colunaConhecida) return true;
        var presente = await connection.ExecuteScalarAsync<bool>(@"
SELECT EXISTS (SELECT 1 FROM information_schema.columns
                WHERE table_schema = current_schema() AND table_name = 'pedido' AND column_name = 'dia_operacional');", transaction: transaction);
        if (presente) _colunaConhecida = true;
        return presente;
    }

    /// <summary>Dia operacional (AAAA-MM-DD) de um instante, pela mesma regra do <c>Expediente.DiaOperacional</c> da loja; nulo se não der para calcular.</summary>
    public static async Task<DateOnly?> CalcularAsync(NpgsqlConnection connection, Guid loja, DateTimeOffset instante, CancellationToken ct = default)
    {
        var estado = await HorarioOperacaoRepository.LerEstadoAsync(connection, loja, instante, null, ct);
        return DateOnly.TryParseExact(estado.Expediente?.DiaOperacional, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var dia) ? dia : null;
    }

    /// <summary>O dia operacional do instante, ou nulo (sem a coluna, ou se der erro). Nunca lança: pode correr junto da criação do pedido.</summary>
    public static async Task<DateOnly?> PreverAsync(NpgsqlDataSource source, Guid loja, DateTimeOffset instante)
    {
        try
        {
            await using var connection = await source.OpenConnectionAsync();
            return await ExisteColunaAsync(connection) ? await CalcularAsync(connection, loja, instante) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static async Task GravarAsync(NpgsqlDataSource source, Guid loja, int pedidoId, DateOnly? previsto, ILogger? logger = null,
        CancellationToken ct = default)
    {
        if (previsto is not { } dia) return;
        try
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE pedido SET dia_operacional = @dia WHERE id = @pedidoId AND id_estabelecimento = @loja AND dia_operacional IS NULL;",
                new { dia = dia.ToDateTime(TimeOnly.MinValue), pedidoId, loja }, cancellationToken: ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger?.LogWarning("Dia operacional do pedido {Pedido} não gravado: {Erro}.", pedidoId, ex.GetType().Name);
        }
    }

    public static async Task GravarAsync(NpgsqlDataSource source, Guid loja, int pedidoId, DateTimeOffset instante, ILogger? logger = null,
        CancellationToken ct = default) => await GravarAsync(source, loja, pedidoId, await PreverAsync(source, loja, instante), logger, ct);
}
