using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using APIBack.TestesNavegador;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>POST api/testes/recado (sem login): o que entra do bloco zippy_resultado e o que fica de fora. Sem banco.</summary>
public sealed class TesteRecadoRegrasTests
{
    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 17, 32, 0, TimeSpan.Zero); // 14:32 em Brasília

    private const string Bloco = """
    {
      "zippy_resultado": 1, "alcance": "area", "area": "Operação",
      "quando": "2026-12-10T14:32:00-03:00", "versao": "4b52eb5", "loja": "Zippy Teste",
      "modulos": {
        "caixa": {
          "venda-dinheiro-troco": { "situacao": "passou", "passos": [{ "ok": true }], "observacao": "Repetido no app publicado.", "ok_do_dono": "2026-12-10" },
          "sangria-acima-do-saldo": { "situacao": "defeito", "passos": [{ "ok": false, "visto": "-R$ 40,00" }], "defeito": "Aceitou.", "versao": "abcdef1" }
        },
        "pedidos": { "dois-aceitando-ao-mesmo-tempo": { "situacao": "bloqueado", "defeito": "Faltou a segunda conta." } }
      }
    }
    """;

    [Fact]
    public void Le_o_bloco_do_TESTAR_md_com_os_campos_gerais_e_os_de_cada_caminho()
    {
        var (itens, recusados) = TesteRecadoRegras.Ler(Json(Bloco));
        Assert.Empty(recusados);
        Assert.Equal(new[] { "caixa/venda-dinheiro-troco", "caixa/sangria-acima-do-saldo", "pedidos/dois-aceitando-ao-mesmo-tempo" },
            itens.Select(i => $"{i.Modulo}/{i.Caminho}"));
        Assert.All(itens, i => Assert.Equal("recado", i.Req.Origem));
        Assert.All(itens, i => Assert.Equal("Zippy Teste", i.Req.Loja));
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 17, 32, 0, TimeSpan.Zero), itens[0].Req.Quando);
        Assert.Equal("4b52eb5", itens[0].Req.Versao);
        Assert.Equal("abcdef1", itens[1].Req.Versao); // o caminho pode trocar só o dele
        Assert.Equal("""[{ "ok": true }]""", itens[0].Passos);
        Assert.Null(itens[2].Passos); // bloqueado sem passos mantém os gravados
    }

    [Theory]
    [InlineData("[]", "zippy_resultado")]
    [InlineData("""{"modulos":{}}""", "zippy_resultado")]
    [InlineData("""{"zippy_resultado":2,"modulos":{}}""", "zippy_resultado")]
    [InlineData("""{"zippy_resultado":1}""", "modulos")]
    [InlineData("""{"zippy_resultado":1,"modulos":{}}""", "nenhum caminho")]
    public void Bloco_que_nao_e_resultado_e_recusado_inteiro(string corpo, string trecho)
    {
        var ex = Assert.Throws<TesteResultadoException>(() => TesteRecadoRegras.Ler(Json(corpo)));
        Assert.Contains(trecho, ex.Message);
        Assert.Equal(400, ex.Status);
    }

    [Fact]
    public void Mais_de_100_caminhos_recusa_o_envio()
    {
        var caminhos = string.Join(",", Enumerable.Range(0, TesteRecadoRegras.MaxCaminhos + 1).Select(i => $"\"c{i}\":{{\"situacao\":\"passou\"}}"));
        var ex = Assert.Throws<TesteResultadoException>(() => TesteRecadoRegras.Ler(Json("{\"zippy_resultado\":1,\"modulos\":{\"caixa\":{" + caminhos + "}}}")));
        Assert.Contains("100", ex.Message);
    }

    [Fact]
    public void Caminho_errado_e_recusado_sozinho_e_os_outros_entram()
    {
        var (itens, recusados) = TesteRecadoRegras.Ler(Json("""
        { "zippy_resultado": 1, "modulos": {
            "Caixa": { "x": { "situacao": "passou" } },
            "caixa": {
              "bom": { "situacao": "passou" },
              "situacao-estranha": { "situacao": "ok" },
              "Id-Ruim": { "situacao": "passou" },
              "defeito-numero": { "situacao": "defeito", "defeito": 3 },
              "data-ruim": { "situacao": "passou", "quando": "ontem" },
              "versao-ruim": { "situacao": "passou", "versao": "main; drop" }
            } } }
        """));
        Assert.Equal(new[] { "bom" }, itens.Select(i => i.Caminho));
        Assert.Equal(new string?[] { null, "situacao-estranha", "Id-Ruim", "defeito-numero", "data-ruim", "versao-ruim" }, recusados.Select(r => r.Caminho));
        Assert.All(recusados, r => Assert.Equal(400, r.Status));
    }

    [Fact]
    public void Observacao_vazia_no_recado_nao_apaga_a_gravada()
    {
        var (itens, _) = TesteRecadoRegras.Ler(Json("""{"zippy_resultado":1,"modulos":{"caixa":{"a":{"situacao":"passou","observacao":"  "}}}}"""));
        Assert.Null(itens[0].Req.Observacao);
        var (req, _) = TesteRecadoRegras.Decidir(itens[0], null, "do dono", Agora);
        Assert.Null(req!.Observacao); // nulo = a store mantém "do dono"
    }

    [Fact]
    public void Caminho_com_ok_do_dono_e_recusado_com_409()
    {
        var item = TesteRecadoRegras.Ler(Json(Bloco)).Itens[0];
        var (req, recusa) = TesteRecadoRegras.Decidir(item, Agora.AddDays(-1), null, Agora);
        Assert.Null(req);
        Assert.Equal(409, recusa!.Status);
        Assert.Equal(("caixa", "venda-dinheiro-troco"), (recusa.Modulo, recusa.Caminho));
        Assert.Contains("ok do dono", recusa.Motivo);
    }

    [Fact]
    public void Observacao_e_acrescentada_com_a_data_e_nunca_substitui()
    {
        var item = TesteRecadoRegras.Ler(Json(Bloco)).Itens[0];
        var (req, recusa) = TesteRecadoRegras.Decidir(item, null, "Anotação do dono.\n", Agora);
        Assert.Null(recusa);
        Assert.Equal("Anotação do dono.\n[10/12/2026 14:32] Repetido no app publicado.", req!.Observacao);
        Assert.Equal("recado", req.Origem);

        var (primeira, _) = TesteRecadoRegras.Decidir(item, null, null, Agora);
        Assert.Equal("[10/12/2026 14:32] Repetido no app publicado.", primeira!.Observacao);
    }

    [Fact]
    public void Observacao_acumulada_longa_demais_e_recusada()
    {
        var item = TesteRecadoRegras.Ler(Json(Bloco)).Itens[0];
        var (req, recusa) = TesteRecadoRegras.Decidir(item, null, new string('x', TesteRecadoRegras.MaxObservacaoAcumulada), Agora);
        Assert.Null(req);
        Assert.Equal(400, recusa!.Status);
    }

    [Fact]
    public void Recado_nao_entra_pelo_PUT_do_dono() =>
        Assert.Throws<TesteResultadoException>(() => TesteResultadoRegras.Validar(new() { Situacao = "passou", Origem = "recado" }));

    [Fact]
    public void Rota_e_sem_login_e_o_filtro_global_deixa_passar()
    {
        var acao = typeof(TesteRecadoController).GetMethod(nameof(TesteRecadoController.Receber))!;
        Assert.NotNull(acao.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Equal("api/testes/recado", acao.GetCustomAttribute<HttpPostAttribute>()!.Template);
        Assert.NotNull(acao.GetCustomAttribute<RequestSizeLimitAttribute>());
        Assert.Equal(TesteRecadoController.Limite, acao.GetCustomAttribute<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()!.PolicyName);

        // Mesmo caminho que o MVC usa: o [AllowAnonymous] vira metadado do endpoint e o filtro global não devolve 401.
        var http = new DefaultHttpContext();
        http.SetEndpoint(new Endpoint(_ => System.Threading.Tasks.Task.CompletedTask, new EndpointMetadataCollection(new AllowAnonymousAttribute()), "recado"));
        var contexto = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), Array.Empty<IFilterMetadata>());
        new APIBack.Attributes.AuthorizeAttribute().OnAuthorization(contexto);
        Assert.Null(contexto.Result);

        // Sem o [AllowAnonymous], o mesmo pedido sem login é barrado.
        var semLogin = new AuthorizationFilterContext(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), Array.Empty<IFilterMetadata>());
        new APIBack.Attributes.AuthorizeAttribute().OnAuthorization(semLogin);
        Assert.NotNull(semLogin.Result);
    }
}
