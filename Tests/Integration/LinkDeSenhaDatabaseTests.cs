using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acesso;
using APIBack.ComprasZippy;
using APIBack.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Esqueci minha senha e "Receber um novo", em PostgreSQL de verdade e sem falar com o WhatsApp.</summary>
public sealed partial class ComprasZippyDatabaseTests
{
    private sealed class CarteiroFalso : ICarteiroDoLink
    {
        public List<(string Telefone, string Token)> Enviados { get; } = new();
        public string Resposta { get; set; } = "enviada";
        public Task<(string Estado, string? Motivo)> MandarAsync(string telefone, string nome, string token, CancellationToken ct)
        {
            lock (Enviados) Enviados.Add((telefone, token));
            return Task.FromResult<(string, string?)>((Resposta, Resposta == "falhou" ? "sem_numero" : null));
        }
    }

    private sealed class ComprasFalsas : IMensagemZippy
    {
        public List<Guid> Enviadas { get; } = new();
        public Task EnfileirarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid compra, string tipo, string referencia, IReadOnlyList<string> parametros, DateTimeOffset validaAte, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<string> EnviarAsync(Guid compra, string tipo, string referencia, IReadOnlyList<string> parametros, string? botao, CancellationToken ct = default)
        {
            Enviadas.Add(compra);
            return Task.FromResult("enviada");
        }
    }

    private sealed class FilaAnotada : IFilaDoLinkDeSenha
    {
        public List<int> Pedidos { get; } = new();
        public void Pedir(int usuarioId) => Pedidos.Add(usuarioId);
    }

    private sealed class Senhas(NpgsqlDataSource fonte) : IAsyncDisposable
    {
        public CarteiroFalso Carteiro { get; } = new();
        public ComprasFalsas Compras { get; } = new();
        public FilaAnotada Fila { get; } = new();
        public ComprasZippyOptions Opcoes { get; } = new() { Mensagens = true };
        public AcessoService Acesso => new(fonte, Fila);
        public EnvioDoLinkDeSenha Envio => new(fonte, Carteiro, Compras, Microsoft.Extensions.Options.Options.Create(Opcoes), NullLogger<EnvioDoLinkDeSenha>.Instance);
        public ValueTask DisposeAsync() => fonte.DisposeAsync();

        public static async Task<(Senhas S, int Dono)> Criar(Banco db)
        {
            await Comprada(db);
            await db.Execute(Sql("20270202_01_link_de_senha.sql"));
            await db.Execute(Sql("20270202_01_link_de_senha.sql"));
            return (new Senhas(NpgsqlDataSource.Create(db.Conexao)), await db.Um<int>("SELECT id FROM usuario WHERE NOT is_super_admin"));
        }
    }

    private const string Pedidos = "SELECT COUNT(*) FROM usuario_convites WHERE tipo = 'solicitacao' AND usado_em IS NULL";
    private const string Links = "SELECT COUNT(*) FROM usuario_convites WHERE tipo <> 'solicitacao' AND usado_em IS NULL";

    [DeliveryDatabaseFact]
    public async Task EsqueciMinhaSenhaMandaParaONumeroDoCadastroEEncerraOPedido()
    {
        await using var db = await Banco.Criar();
        var (s, dono) = await Senhas.Criar(db);
        await using var _ = s;
        await s.Acesso.SolicitarRedefinicaoAsync(" " + Email.ToUpperInvariant() + " ");
        await s.Acesso.SolicitarRedefinicaoAsync("ninguem@exemplo.com");
        Assert.Equal(new[] { dono }, s.Fila.Pedidos);
        Assert.Equal(1, await db.Um<int>(Pedidos));

        Assert.Equal("enviada", await s.Envio.EnviarAsync(dono));
        var (telefone, token) = Assert.Single(s.Carteiro.Enviados);
        Assert.Equal("55" + Zap, telefone);
        Assert.Equal(0, await db.Um<int>(Pedidos));
        Assert.Equal("convite", (await s.Acesso.ConsultarAsync(token)).Tipo);
        Assert.Equal(Email, await s.Acesso.DefinirSenhaAsync(token, "segredo1"));
        Assert.Equal("LINK_USADO", (await Assert.ThrowsAsync<AcessoException>(() => s.Acesso.ConsultarAsync(token))).Code);
    }

    [DeliveryDatabaseFact]
    public async Task LinkNovoNaoDerrubaOAnteriorEASenhaEncerraTodos()
    {
        await using var db = await Banco.Criar();
        var (s, dono) = await Senhas.Criar(db);
        await using var _ = s;
        await s.Envio.EnviarAsync(dono);
        await db.Execute("UPDATE usuario_link_envio SET criado_em = NOW() - INTERVAL '10 minutes'");
        await s.Envio.EnviarAsync(dono);
        await s.Acesso.ConsultarAsync(s.Carteiro.Enviados[0].Token);
        await s.Acesso.DefinirSenhaAsync(s.Carteiro.Enviados[1].Token, "segredo1");
        await Assert.ThrowsAsync<AcessoException>(() => s.Acesso.ConsultarAsync(s.Carteiro.Enviados[0].Token));
        Assert.Equal(0, await db.Um<int>(Links));
    }

    [DeliveryDatabaseFact]
    public async Task LinkVencidoOuUsadoPedeOutroEDesconhecidoNaoFazNada()
    {
        await using var db = await Banco.Criar();
        var (s, dono) = await Senhas.Criar(db);
        await using var _ = s;
        await s.Envio.EnviarAsync(dono);
        var token = s.Carteiro.Enviados[0].Token;
        await db.Execute("UPDATE usuario_convites SET expira_em = NOW() - INTERVAL '1 hour'");
        Assert.Equal("LINK_EXPIRADO", (await Assert.ThrowsAsync<AcessoException>(() => s.Acesso.ConsultarAsync(token))).Code);
        await s.Acesso.RenovarAsync(token);
        await db.Execute("UPDATE usuario_convites SET usado_em = NOW()");
        await s.Acesso.RenovarAsync(token);
        await s.Acesso.RenovarAsync("nao-existe");
        await s.Acesso.RenovarAsync("");
        Assert.Equal(new[] { dono, dono }, s.Fila.Pedidos);
    }

    [DeliveryDatabaseFact]
    public async Task PedidosJuntosMandamUmSoEODiaTemLimite()
    {
        await using var db = await Banco.Criar();
        var (s, dono) = await Senhas.Criar(db);
        await using var _ = s;
        var r = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => s.Envio.EnviarAsync(dono))));
        Assert.Single(r, x => x == "enviada");
        Assert.Equal(7, r.Count(x => x == "limite"));
        for (var i = 0; i < 10; i++)
        {
            await db.Execute("UPDATE usuario_link_envio SET criado_em = criado_em - INTERVAL '3 minutes'");
            await s.Envio.EnviarAsync(dono);
        }
        Assert.Equal(EnvioDoLinkDeSenha.PorDia, s.Carteiro.Enviados.Count);
    }

    [DeliveryDatabaseFact]
    public async Task DesligadoOuComFalhaOPedidoContinuaNaGestao()
    {
        await using var db = await Banco.Criar();
        var (s, dono) = await Senhas.Criar(db);
        await using var _ = s;
        await s.Acesso.SolicitarRedefinicaoAsync(Email);
        s.Opcoes.Mensagens = false;
        Assert.Equal("desligada", await s.Envio.EnviarAsync(dono));
        Assert.Empty(s.Carteiro.Enviados);
        s.Opcoes.Mensagens = true;
        s.Carteiro.Resposta = "falhou";
        Assert.Equal("falhou", await s.Envio.EnviarAsync(dono));
        Assert.Equal(1, await db.Um<int>(Pedidos));
        Assert.Equal(0, await db.Um<int>(Links));
    }

    [DeliveryDatabaseFact]
    public async Task SemNumeroNoCadastroSoValeACompraDeQuemNasceuDela()
    {
        await using var db = await Banco.Criar();
        var (s, dono) = await Senhas.Criar(db);
        await using var _ = s;
        await db.Execute("UPDATE usuario SET telefone_e164 = NULL WHERE NOT is_super_admin");
        Assert.Equal("enviada", await s.Envio.EnviarAsync(dono));
        Assert.Single(s.Compras.Enviadas);
        // Número digitado numa compra com o e-mail de quem já tinha painel não prova nada.
        await db.Execute("UPDATE compra_zippy SET usuario_existente = TRUE; UPDATE usuario_link_envio SET criado_em = NOW() - INTERVAL '10 minutes';");
        Assert.Equal("falhou", await s.Envio.EnviarAsync(dono));
        Assert.Single(s.Compras.Enviadas);
        Assert.Empty(s.Carteiro.Enviados);
    }

    [DeliveryDatabaseFact]
    public async Task EquipeZippyESemLojaNaoRecebemLink()
    {
        await using var db = await Banco.Criar();
        var (s, dono) = await Senhas.Criar(db);
        await using var _ = s;
        Assert.Equal("sem_acesso", await s.Envio.EnviarAsync(await db.Um<int>("SELECT id FROM usuario WHERE is_super_admin")));
        await db.Execute("UPDATE usuario_estabelecimentos SET ativo = FALSE");
        Assert.Equal("sem_acesso", await s.Envio.EnviarAsync(dono));
        Assert.Empty(s.Carteiro.Enviados);
    }
}
