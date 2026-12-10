using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Ficha da loja na Gestão: aberta/fechada na carteira e os últimos pedidos (P30, M1/M2/M5).</summary>
public sealed partial class AssinaturaDatabaseTests
{
    private const string TabelasDaFicha = @"
ALTER TABLE pedido ADD COLUMN id serial, ADD COLUMN value text, ADD COLUMN nome_cliente text, ADD COLUMN telefone_cliente text;
CREATE TABLE IF NOT EXISTS estabelecimento_horario (estabelecimento_id uuid, dia_semana int, fechado boolean, abre_as time, fecha_as time);
CREATE TABLE IF NOT EXISTS estabelecimento_horario_especial (estabelecimento_id uuid, data date, fechado boolean, abre_as time, fecha_as time);";

    [DeliveryDatabaseFact]
    public async Task FichaDaGestaoMostraPedidosComClienteSemSimuladoNemRascunho()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Execute(TabelasDaGestao);
        await db.Execute(TabelasDaFicha);
        await db.Execute(@"INSERT INTO pedido (id_estabelecimento, data_pedido, origem, status_pedido, value, nome_cliente, telefone_cliente) VALUES
 (@L, NOW(), 'cardapio', 3, '42.50', 'Ana', '11999990000'),
 (@L, NOW(), 'cardapio', 4, 'sem valor', 'Bia', NULL),
 (@L, NOW(), 'simulador', 1, '10', 'Robô', NULL),
 (@L, NOW(), 'cardapio', 6, '10', 'Rascunho', NULL),
 (gen_random_uuid(), NOW(), 'cardapio', 1, '10', 'Outra loja', NULL)", new { L = db.Loja });

        var pedidos = await db.Central().PedidosDaLojaAsync(db.Loja);

        Assert.Equal(new[] { "Bia", "Ana" }, pedidos.Select(p => p.Cliente));
        Assert.Equal("cancelado", pedidos[0].Status);
        Assert.Null(pedidos[0].Valor);
        Assert.Equal("concluido", pedidos[1].Status);
        Assert.Equal(42.50m, pedidos[1].Valor);
        Assert.Equal("11999990000", pedidos[1].Telefone);
    }

    [DeliveryDatabaseFact]
    public async Task CarteiraDizSeALojaEstaAbertaOuFechada()
    {
        await using var db = await Banco.Criar(situacao: "ativo");
        await db.Execute(TabelasDaGestao);
        await db.Execute(TabelasDaFicha);
        var central = db.Central();

        var semHorario = Assert.Single(await central.CarteiraAsync()).Funcionamento!;
        Assert.False(semHorario.Aberta);
        Assert.Equal("SEM_HORARIO", semHorario.Motivo);

        // Todos os dias de 00:00 a 23:59:59.
        await db.Execute("INSERT INTO estabelecimento_horario SELECT @L, d, FALSE, '00:00', '23:59:59.999' FROM generate_series(0, 6) d", new { L = db.Loja });
        var aberta = Assert.Single(await central.CarteiraAsync()).Funcionamento!;
        Assert.True(aberta.Aberta);
        Assert.Equal("23:59", aberta.FechaAs);
        Assert.Null(aberta.Motivo);
    }
}
