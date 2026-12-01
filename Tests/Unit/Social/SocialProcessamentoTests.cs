using System.Text.Json;
using APIBack.Social.Nucleo;
using APIBack.Social.Processamento;
using Xunit;

namespace APIBack.Tests.Unit.Social;

public sealed class SocialProcessamentoTests
{
    [Fact]
    public void DadosCorte_validos_passam_e_erro_informa_o_campo()
    {
        using var ok=JsonDocument.Parse("""{"id":"7","dur":12,"ext":{"antes":2,"depois":3},"marks":[{"k":"riso","s":4}],"falas":[{"s0":1,"s1":2,"txt":"oi","quem":"voce"}]}""");
        DadosCorteValidador.Validar(ok.RootElement);
        using var ruim=JsonDocument.Parse("""{"id":"7","dur":12,"ext":{"antes":2,"depois":3},"marks":[],"falas":[{"s0":3,"s1":2,"txt":"oi","quem":"voce"}]}""");
        var erro=Assert.Throws<SocialException>(()=>DadosCorteValidador.Validar(ruim.RootElement));
        Assert.Equal("DADOS_CORTE_INVALIDOS",erro.Codigo);
        Assert.Contains("$.falas[0].s1",erro.Message);
    }
}
