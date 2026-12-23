using APIBack.Mesas.Ganhos;
using Xunit;
using R = APIBack.Mesas.Ganhos.GanhosRegras;

namespace APIBack.Tests.Unit.Mesas.Ganhos;

/// <summary>
/// Repasse da gorjeta (P15, D14): percentual direto ao garçom da mesa e o resto num fundo dividido pelas funções marcadas,
/// só quem tem ponto batido por padrão. Casos de prontidão: 100% direto, 60/40, fundo sem ninguém com ponto, regra que muda no dia.
/// </summary>
public sealed class GanhosRegrasTests
{
    private static readonly Guid GarcomMesa = Guid.NewGuid(), Garcom2 = Guid.NewGuid(), Cozinha = Guid.NewGuid();
    private static readonly Guid PontoGarcom = Guid.NewGuid(), Ponto2 = Guid.NewGuid();

    private static RegraRepasse Regra(decimal diretoPct, string divisao = "igual", bool soComPonto = true, params string[] funcoes) =>
        new(diretoPct, funcoes.Length == 0 ? new[] { "garcom" } : funcoes, soComPonto, divisao);

    private static decimal Soma(Repasse r) => r.Linhas.Sum(l => l.Valor);

    // ---------------- 100% direto ----------------

    [Fact]
    public void Cem_porcento_direto_vai_todo_ao_garcom_da_mesa()
    {
        var r = R.Repartir(10m, RegraRepasse.Padrao, GarcomMesa, PontoGarcom,
            new[] { new CandidatoFundo(GarcomMesa, "garcom", PontoGarcom) });
        Assert.Equal(10m, r.Direto);
        Assert.Equal(0m, r.Fundo);
        var linha = Assert.Single(r.Linhas);
        Assert.Equal(GarcomMesa, linha.PessoaId);
        Assert.Equal(R.Direto, linha.Tipo);
        Assert.Equal(10m, linha.Valor);
        Assert.Equal(PontoGarcom, linha.PontoId);
        Assert.Equal(10m, Soma(r));
    }

    // ---------------- 60 e 40 ----------------

    [Fact]
    public void Sessenta_direto_e_quarenta_no_fundo_dividido_por_igual()
    {
        // 60% direto ao garçom da mesa; 40% no fundo, dividido entre os dois garçons com ponto.
        var candidatos = new[]
        {
            new CandidatoFundo(GarcomMesa, "garcom", PontoGarcom),
            new CandidatoFundo(Garcom2, "garcom", Ponto2),
        };
        var r = R.Repartir(10m, Regra(60m, funcoes: "garcom"), GarcomMesa, PontoGarcom, candidatos);
        Assert.Equal(6m, r.Direto);
        Assert.Equal(4m, r.Fundo);
        Assert.Equal(10m, Soma(r));
        // Garçom da mesa: 6 direto + 2 de fundo = 8; o colega: 2 de fundo.
        Assert.Equal(8m, r.Linhas.Where(l => l.PessoaId == GarcomMesa).Sum(l => l.Valor));
        Assert.Equal(2m, r.Linhas.Where(l => l.PessoaId == Garcom2).Sum(l => l.Valor));
        Assert.Contains(r.Linhas, l => l.PessoaId == GarcomMesa && l.Tipo == R.Direto && l.Valor == 6m);
        Assert.All(r.Linhas.Where(l => l.Tipo == R.Fundo), l => Assert.Equal(2m, l.Valor));
    }

    // ---------------- fundo sem ninguém com ponto ----------------

    [Fact]
    public void Fundo_sem_ninguem_com_ponto_volta_ao_garcom_da_mesa()
    {
        // Fundo é só da cozinha, e ninguém da cozinha bateu ponto (PontoId = null). O fundo não some: fica com o garçom presente.
        var candidatos = new[] { new CandidatoFundo(Cozinha, "cozinha", null) };
        var r = R.Repartir(10m, Regra(60m, soComPonto: true, funcoes: "cozinha"), GarcomMesa, PontoGarcom, candidatos);
        Assert.Equal(6m, r.Direto);
        Assert.Equal(4m, r.Fundo);
        Assert.Equal(10m, Soma(r));                               // nada de dinheiro perdido
        Assert.All(r.Linhas, l => Assert.Equal(GarcomMesa, l.PessoaId));
        Assert.Contains(r.Linhas, l => l.Tipo == R.Fundo && l.Valor == 4m && l.PessoaId == GarcomMesa);
    }

    [Fact]
    public void Fundo_sem_ponto_mas_sem_exigir_ponto_divide_entre_as_funcoes()
    {
        // Com soComPonto = false, a cozinha sem ponto ainda entra no fundo.
        var candidatos = new[] { new CandidatoFundo(Cozinha, "cozinha", null) };
        var r = R.Repartir(10m, Regra(60m, soComPonto: false, funcoes: "cozinha"), GarcomMesa, PontoGarcom, candidatos);
        Assert.Equal(6m, r.Linhas.Where(l => l.PessoaId == GarcomMesa).Sum(l => l.Valor));
        Assert.Equal(4m, r.Linhas.Where(l => l.PessoaId == Cozinha).Sum(l => l.Valor));
        Assert.Equal(10m, Soma(r));
    }

    // ---------------- regra que muda no meio do dia ----------------

    [Fact]
    public void Regra_que_muda_no_meio_do_dia_vale_por_gorjeta()
    {
        var candidatos = new[]
        {
            new CandidatoFundo(GarcomMesa, "garcom", PontoGarcom),
            new CandidatoFundo(Garcom2, "garcom", Ponto2),
        };
        // De manhã: 100% direto.
        var manha = R.Repartir(10m, Regra(100m, funcoes: "garcom"), GarcomMesa, PontoGarcom, candidatos);
        Assert.Equal(10m, manha.Direto);
        Assert.Equal(0m, manha.Fundo);
        // À tarde o gerente muda para 50/50: a gorjeta nova usa a regra nova, sem mexer na da manhã.
        var tarde = R.Repartir(10m, Regra(50m, funcoes: "garcom"), GarcomMesa, PontoGarcom, candidatos);
        Assert.Equal(5m, tarde.Direto);
        Assert.Equal(5m, tarde.Fundo);
        Assert.Equal(2.50m, tarde.Linhas.Single(l => l.PessoaId == Garcom2).Valor);   // 5 de fundo / 2 = 2,50
        Assert.Equal(10m, Soma(tarde));
    }

    // ---------------- arredondamento do fundo ----------------

    [Fact]
    public void Fundo_reparte_centavos_pelo_maior_resto()
    {
        var partes = R.RepartirCentavos(10m, new[] { 1m, 1m, 1m });
        Assert.Equal(10m, partes.Sum());
        Assert.Equal(new[] { 3.34m, 3.33m, 3.33m }, partes);     // a sobra de 1 centavo vai ao primeiro
    }

    [Fact]
    public void Fundo_por_pontos_usa_os_pesos()
    {
        var candidatos = new[]
        {
            new CandidatoFundo(GarcomMesa, "garcom", PontoGarcom, 3m),
            new CandidatoFundo(Garcom2, "garcom", Ponto2, 1m),
        };
        var r = R.Repartir(10m, Regra(0m, divisao: "pontos", funcoes: "garcom"), GarcomMesa, PontoGarcom, candidatos);
        Assert.Equal(0m, r.Direto);
        Assert.Equal(10m, r.Fundo);
        Assert.Equal(7.50m, r.Linhas.Single(l => l.PessoaId == GarcomMesa).Valor);   // 3/4
        Assert.Equal(2.50m, r.Linhas.Single(l => l.PessoaId == Garcom2).Valor);      // 1/4
    }
}
