using System.Text.Json;
using APIBack.TestesNavegador;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Gestão > Testes: o que entra na tabela teste_resultado e quando o ok do dono cai. Regras puras, sem banco.</summary>
public sealed class TesteResultadoRegrasTests
{
    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();

    [Theory]
    [InlineData("caixa", true)]
    [InlineData("ponta-a-ponta", true)]
    [InlineData("abrir-com-troco-2", true)]
    [InlineData("", false)]
    [InlineData("Caixa", false)]
    [InlineData("-caixa", false)]
    [InlineData("caixa/../x", false)]
    [InlineData("caixa com espaço", false)]
    public void Ids_so_minusculas_numeros_e_hifen(string id, bool valido) => Assert.Equal(valido, TesteResultadoRegras.IdValido(id));

    [Theory]
    [InlineData("passou")]
    [InlineData("defeito")]
    [InlineData("testando")]
    [InlineData("bloqueado")]
    public void Aceita_as_quatro_situacoes(string situacao) => Assert.Null(TesteResultadoRegras.Validar(new() { Situacao = situacao }));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ok")]
    [InlineData("PASSOU")]
    public void Recusa_situacao_fora_da_lista(string? situacao) =>
        Assert.Throws<TesteResultadoException>(() => TesteResultadoRegras.Validar(new() { Situacao = situacao }));

    [Fact]
    public void Passos_precisam_ser_lista_e_voltam_como_json()
    {
        Assert.Equal("""[{"ok":true}]""", TesteResultadoRegras.Validar(new() { Situacao = "passou", Passos = Json("""[{"ok":true}]""") }));
        Assert.Throws<TesteResultadoException>(() => TesteResultadoRegras.Validar(new() { Situacao = "passou", Passos = Json("""{"ok":true}""") }));
    }

    [Fact]
    public void Passos_nulos_mantem_os_gravados() =>
        Assert.Null(TesteResultadoRegras.Validar(new() { Situacao = "defeito", Passos = Json("null") }));

    [Fact]
    public void Recusa_observacao_longa_versao_estranha_e_origem_desconhecida()
    {
        Assert.Throws<TesteResultadoException>(() => TesteResultadoRegras.Validar(new() { Situacao = "passou", Observacao = new string('x', TesteResultadoRegras.MaxTexto + 1) }));
        Assert.Throws<TesteResultadoException>(() => TesteResultadoRegras.Validar(new() { Situacao = "passou", Versao = "main; drop" }));
        Assert.Throws<TesteResultadoException>(() => TesteResultadoRegras.Validar(new() { Situacao = "passou", Origem = "robo" }));
        Assert.Null(TesteResultadoRegras.Validar(new() { Situacao = "passou", Versao = "4b6c162", Origem = "ia" }));
    }

    [Fact]
    public void Texto_nulo_mantem_vazio_apaga()
    {
        Assert.Equal((true, (string?)null), TesteResultadoRegras.Texto(null));
        Assert.Equal((false, (string?)null), TesteResultadoRegras.Texto("   "));
        Assert.Equal((false, (string?)"anotei"), TesteResultadoRegras.Texto(" anotei "));
    }

    [Theory]
    [InlineData("passou", "abc1234", "passou", "abc1234", true)]   // o dono só mudou a observação
    [InlineData("passou", "abc1234", "passou", "def5678", false)]  // testado de novo noutra versão
    [InlineData("passou", "abc1234", "defeito", "abc1234", false)] // deixou de passar
    [InlineData("defeito", "abc1234", "passou", "abc1234", false)] // não tinha ok para manter
    public void Ok_do_dono_vale_para_o_teste_que_ele_viu(string antes, string versaoAntes, string nova, string versaoNova, bool mantem) =>
        Assert.Equal(mantem, TesteResultadoRegras.MantemOk(antes, versaoAntes, nova, versaoNova));
}

/// <summary>Gestão > Testes: quando dá para abrir uma nova bateria de um módulo.</summary>
public sealed class TesteBateriaRegrasTests
{

    [Fact]
    public void Abre_quando_todos_os_caminhos_do_plano_passaram() =>
        Assert.Null(TesteBateriaRegras.MotivoDeRecusa(3, new[] { "passou", "passou", "passou" }));

    [Fact]
    public void Recusa_quando_falta_caminho_sem_resultado() =>
        Assert.Contains("Faltam 1", TesteBateriaRegras.MotivoDeRecusa(3, new[] { "passou", "passou" }));

    [Theory]
    [InlineData("defeito")]
    [InlineData("testando")]
    [InlineData("bloqueado")]
    public void Recusa_quando_algum_nao_passou(string situacao) =>
        Assert.Contains("1 caminho(s) ainda não passaram", TesteBateriaRegras.MotivoDeRecusa(2, new[] { "passou", situacao }));

    [Fact]
    public void Recusa_total_invalido_e_resultado_demais()
    {
        Assert.NotNull(TesteBateriaRegras.MotivoDeRecusa(0, Array.Empty<string>()));
        Assert.NotNull(TesteBateriaRegras.MotivoDeRecusa(1, new[] { "passou", "passou" }));
    }
}
