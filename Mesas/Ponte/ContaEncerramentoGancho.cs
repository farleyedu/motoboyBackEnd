using System.Text.Json.Nodes;
using APIBack.Acontecimentos;
using APIBack.GestaoLogica.Vendas;
using APIBack.Mesas.Conta;
using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Sessao;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Ponte;

/// <summary>
/// Gancho do P14 no encerrar/reabrir (registrado DEPOIS do P08, para a entrega presumida já ter rodado):
/// antes de encerrar, confere o saldo (sem <c>forcar</c> recusa; a permissão do <c>forcar</c> é do próprio encerrar) e gera a
/// ponte para o Caixa (pedido salão). Ao reabrir, estorna a venda e cancela o pedido salão, para o Caixa não ficar com venda fantasma.
/// </summary>
public sealed class ContaEncerramentoGancho(IAcontecimentosService livro) : IMesasSessaoGancho
{
    public async Task AntesDeEncerrar(NpgsqlConnection c, NpgsqlTransaction tx, MesasContexto ctx, Guid sessaoId, bool forcar, string? motivo, CancellationToken ct)
    {
        var taxas = Snapshot.LerTaxas(await Config(c, tx, ctx.Loja, ct));
        var snap = await Snapshot.Ler(c, tx, ctx.Loja, sessaoId, taxas, ct);
        if (snap.Mesa.Saldo > 0.009m && !forcar)
            throw new MesasException("ESTADO_INVALIDO", $"Ainda falta receber R$ {snap.Mesa.Saldo:0.00}.", 409)
            { Detalhes = new { saldo = snap.Mesa.Saldo } };

        await PontePedidoSalao.GerarAsync(livro, c, tx, ctx.Loja, ctx.Usuario, sessaoId, taxas, ct);
    }

    public async Task AoReabrir(NpgsqlConnection c, NpgsqlTransaction tx, MesasContexto ctx, Guid sessaoId, CancellationToken ct)
    {
        var pedidoId = await c.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT pedido_id FROM mesa_sessao WHERE id = @s", new { s = sessaoId }, tx, cancellationToken: ct));
        if (pedidoId is not int id) return;
        // A venda da mesa já foi ao Caixa: reabrir desfaz a venda e cancela o pedido salão (o encerrar de novo gera outro).
        await VendaDoPedido.EstornarAsync(livro, c, tx, ctx.Loja, id, ctx.Usuario, "Mesa reaberta", ct);
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE pedido SET status_pedido = @cancelado WHERE id = @id AND id_estabelecimento = @loja",
            new { cancelado = (int)APIBack.Model.Enum.StatusPedido.Cancelado, id, loja = ctx.Loja }, tx, cancellationToken: ct));
        await c.ExecuteAsync(new CommandDefinition(
            "UPDATE mesa_sessao SET pedido_id = NULL WHERE id = @s", new { s = sessaoId }, tx, cancellationToken: ct));
    }

    private static async Task<JsonObject> Config(NpgsqlConnection c, NpgsqlTransaction tx, Guid loja, CancellationToken ct)
    {
        var dados = await c.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT dados::text FROM mesas_config WHERE estabelecimento_id = @loja", new { loja }, tx, cancellationToken: ct));
        return MesasConfigRegras.Efetiva(dados is null ? null : JsonNode.Parse(dados) as JsonObject);
    }
}
