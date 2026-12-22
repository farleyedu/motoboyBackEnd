using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Repository;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>#105: a leitura da fila do motoboy repete em conflito passageiro (40001/40P01) em vez de devolver 503.</summary>
public sealed class FilaRetrySerializacaoTests
{
    private static PostgresException Conflito(string sqlState) => new("conflito", "ERROR", "ERROR", sqlState);

    [Fact]
    public async Task Repete_e_devolve_o_valor_apos_conflito_passageiro()
    {
        var tentativas = 0;
        var valor = await PedidoQueueRepository.ComRetryDeSerializacaoAsync<int>(() =>
        {
            tentativas++;
            if (tentativas < 3) throw Conflito(PostgresErrorCodes.SerializationFailure);
            return Task.FromResult(42);
        }, CancellationToken.None);
        Assert.Equal(42, valor);
        Assert.Equal(3, tentativas);
    }

    [Fact]
    public async Task Estoura_o_conflito_persistente_depois_das_tentativas()
    {
        var tentativas = 0;
        await Assert.ThrowsAsync<PostgresException>(() =>
            PedidoQueueRepository.ComRetryDeSerializacaoAsync<int>(() =>
            {
                tentativas++;
                throw Conflito(PostgresErrorCodes.DeadlockDetected);
            }, CancellationToken.None));
        Assert.Equal(4, tentativas);
    }

    [Fact]
    public async Task Nao_repete_erro_que_nao_e_de_concorrencia()
    {
        var tentativas = 0;
        await Assert.ThrowsAsync<PostgresException>(() =>
            PedidoQueueRepository.ComRetryDeSerializacaoAsync<int>(() =>
            {
                tentativas++;
                throw Conflito("23505"); // unique_violation: não é conflito passageiro
            }, CancellationToken.None));
        Assert.Equal(1, tentativas);
    }
}
