using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using APIBack.Security;
using APIBack.Service;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>
/// Regra do dono: em qualquer fase o cliente consegue configurar; antes de comecar ele so nao opera. Estes testes leem as rotas de
/// verdade do sistema: rota nova nos prefixos da operacao precisa ser classificada aqui, para nunca mais nascer travada (ou aberta)
/// por esquecimento.
/// </summary>
public sealed class ConfiguracaoNaImplantacaoTests
{
    /// <summary>Configuracao: sempre aberta antes de operar.</summary>
    private static readonly string[] Configuracao =
    {
        @"^/api/v2/delivery/(configuracoes|zonas|horarios-especiais|avisos/config|simulador-sla)(/|$)",
        @"^/api/v2/delivery/rider-work/(default|resumo|plans)$",
        @"^/api/v2/delivery/rider-work/1(/plans|/override)?$",
        @"^/api/v2/delivery/impressao/(?!pedidos/)",
        @"^/api/v2/ifood/store(/|$)",
        @"^/api/configuracoes(/|$)", @"^/api/cardapio(/|$)", @"^/api/v2/cardapio(/|$)", @"^/api/v2/atendimento(/|$)",
        @"^/api/motoboys(/|$)", @"^/api/v2/comercial(/|$)", @"^/api/v2/ifood/config(/|$)", @"^/api/estabelecimentos/permissoes(/|$)",
    };

    /// <summary>Operacao: fechada ate comecar a operar.</summary>
    private static readonly string[] Operacao =
    {
        @"^/api/v2/delivery/(pedidos|rotas|transferencias|motoboys|atencao-motoboy|cardapio-pedidos|ifood|turno-entrega|tracking-snapshot|impacto-operacional|simulator)(/|$)",
        @"^/api/v2/delivery/impressao/pedidos/",
        @"^/api/v2/delivery/rider-work/1/(periods|backfill|settlements)",
        @"^/api/(delivery|v2/simulador|v2/motoboys/me/session)(/|$)",
    };

    private static IReadOnlyList<(string Metodo, string Path)> Rotas() =>
        typeof(SituacaoComercialRules).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t =>
            {
                var bases = t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).DefaultIfEmpty(string.Empty).ToList();
                return t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>().SelectMany(h => h.HttpMethods.SelectMany(verbo =>
                        bases.Select(b => (verbo, Montar(t, b, h.Template))))));
            })
            .Distinct().ToList();

    private static string Montar(Type controller, string prefixo, string? modelo)
    {
        var rota = modelo != null && (modelo.StartsWith('/') || modelo.StartsWith("~/")) ? modelo.TrimStart('~') : $"{prefixo}/{modelo}";
        rota = rota.Replace("[controller]", controller.Name.Replace("Controller", string.Empty));
        return ("/" + Regex.Replace(rota, @"\{[^}]*\}", "1").Trim('/')).ToLowerInvariant();
    }

    private static bool Casa(IEnumerable<string> padroes, string path) => padroes.Any(p => Regex.IsMatch(path, p));

    [Fact]
    public void Toda_rota_de_configuracao_abre_antes_de_operar()
    {
        var rotas = Rotas().Where(r => Casa(Configuracao, r.Path)).ToList();
        Assert.True(rotas.Count > 100, $"Poucas rotas lidas: {rotas.Count}");
        var travadas = rotas.Where(r => SituacaoComercialRules.OperacaoExigeInicio(r.Path, r.Metodo)).Select(r => $"{r.Metodo} {r.Path}").ToList();
        Assert.True(travadas.Count == 0, "Configuração travada: " + string.Join("; ", travadas));
    }

    [Fact]
    public void Toda_rota_de_operacao_segue_fechada_antes_de_operar()
    {
        var rotas = Rotas().Where(r => Casa(Operacao, r.Path)).ToList();
        Assert.True(rotas.Count > 80, $"Poucas rotas lidas: {rotas.Count}");
        var abertas = rotas.Where(r => !SituacaoComercialRules.OperacaoExigeInicio(r.Path, r.Metodo)).Select(r => $"{r.Metodo} {r.Path}").ToList();
        Assert.True(abertas.Count == 0, "Operação aberta: " + string.Join("; ", abertas));
    }

    [Fact]
    public void Rota_nova_do_delivery_precisa_ser_classificada()
    {
        var semClasse = Rotas()
            .Where(r => Regex.IsMatch(r.Path, "^/api/(v2/delivery|v2/ifood/store|v2/simulador|delivery)(/|$)"))
            .Where(r => Casa(Configuracao, r.Path) == Casa(Operacao, r.Path))
            .Select(r => $"{r.Metodo} {r.Path}").ToList();
        Assert.True(semClasse.Count == 0, "Classifique como configuração ou operação: " + string.Join("; ", semClasse));
    }

    /// <summary>O que a lista "Falta fazer" manda a loja corrigir tem destino, e o gerente tem permissao para corrigir.</summary>
    [Theory]
    [InlineData("GERAL,CARDAPIO,CARDAPIOWEB,PEDIDOS,CLIENTES,IMPRESSAO,IFOOD,WHATSAPP")]
    [InlineData("GERAL,CARDAPIO,CARDAPIOWEB,PEDIDOS,CLIENTES,IMPRESSAO,IFOOD,WHATSAPP,MAPA")]
    [InlineData("GERAL,CARDAPIO,CARDAPIOWEB,PEDIDOS,CLIENTES,IMPRESSAO,IFOOD,WHATSAPP,MAPA,DELIVERY,REMUNERACAO")]
    [InlineData("GERAL,PEDIDOS,MAPA,DELIVERY,REMUNERACAO,IMPRESSAO,MESAS,CARDAPIO,CARDAPIOWEB,WHATSAPP,IFOOD,CLIENTES,FINANCEIRO")]
    [InlineData("GERAL,CARDAPIO,CARDAPIOWEB,PEDIDOS")]
    public void Todo_item_que_a_loja_resolve_tem_destino_e_permissao(string modulos)
    {
        var ativos = modulos.Split(',');
        var permissoes = EstablishmentPermissions.ResolveForAccess(null, ativos, null, "gerente_estabelecimento");
        bool Tem(string modulo, string acao) => permissoes.TryGetValue(modulo, out var a) && a.Contains(acao, StringComparer.OrdinalIgnoreCase);

        var prontidao = ProntidaoRegras.ComQuemPode(
            ProntidaoRegras.Avaliar(new ProntidaoDados { Modulos = ativos }, visaoGestao: false, DateTimeOffset.UtcNow), Tem, superAdmin: false);

        foreach (var item in prontidao.Itens.Where(i =>
                     i.QuemResolve == QuemResolve.Loja && (i.Status == ProntidaoRegras.Pendente || i.Status == ProntidaoRegras.Aviso)))
        {
            Assert.True(item.PodeResolver, $"{item.Codigo}: o gerente não tem permissão ({modulos})");
            Assert.True(item.Correcao.Area != null || item.Correcao.Rota != null, $"{item.Codigo}: sem destino");
        }
    }

    [Fact]
    public void Sem_o_modulo_de_atendimento_o_whatsapp_e_da_zippy_e_nao_um_botao_que_nao_abre()
    {
        var item = ProntidaoRegras.Avaliar(new ProntidaoDados { Modulos = new[] { "CARDAPIO", "CARDAPIOWEB", "PEDIDOS" } }, false, DateTimeOffset.UtcNow)
            .Itens.Single(i => i.Codigo == ProntidaoRegras.WhatsappRecebendo);
        Assert.Equal(QuemResolve.Zippy, item.QuemResolve);
        Assert.Null(item.Correcao.Area);
        Assert.Null(item.Correcao.Rota);
    }

    [Theory]
    [InlineData("Administrativo")]
    [InlineData("Restaurante / Delivery")]
    public void Tipo_fora_da_tabela_nao_impede_montar_a_equipe(string tipo) =>
        Assert.True(RoleCatalog.IsAllowedForEstablishmentType("atendente", tipo));
}
