using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;

namespace APIBack.Service;

/// <summary>Uma funcao que a Gestao liga ou desliga em cada lista. A chave e "Area.acao" (os nomes das permissoes).</summary>
public sealed record FuncaoDaLoja(string Chave, string Nome, string Modulo);

/// <summary>
/// Funcoes desligadas por loja (lista em vigor na fase). Ficam fora das permissoes resolvidas e travadas na API para qualquer
/// usuario, super admin inclusive: pelo <c>[RequirePermission]</c> e, onde o papel passa por cima da permissao (caixa, estoque,
/// impressao), pela rota ou pelo proprio controller. Padrao: ligadas.
/// </summary>
public static class FuncoesDaLoja
{
    public const string Codigo = "FUNCAO_DESLIGADA";
    public const string Mensagem = "Esta função está desligada nesta loja.";
    public const string ItemContexto = "FuncoesDesligadas";

    public const string CriarPedido = "Delivery.criar_pedido";
    public const string ConfigurarImpressao = "Delivery.configurar_impressao";
    public const string CaixaLancar = "Caixa.lancar";
    public const string CaixaFechar = "Caixa.fechar";
    public const string EstoqueContar = "Estoque.contar";
    public const string EstoqueConfirmar = "Estoque.confirmar";

    public static readonly IReadOnlyList<FuncaoDaLoja> Catalogo = new FuncaoDaLoja[]
    {
        new(CriarPedido, "Criar pedido", "Pedidos"),
        new("Delivery.editar_pedido", "Editar pedido", "Pedidos"),
        new("Delivery.gestao_motoboy", "Gerir motoboys", "Delivery"),
        new("Delivery.atribuir_motoboy", "Atribuir motoboy", "Delivery"),
        new("Delivery.integracao_ifood", "Integração com o iFood", "iFood"),
        new(ConfigurarImpressao, "Configurar impressão", "Impressao"),
        new("CardapioWeb.configurar", "Configurar o cardápio web", "CardapioWeb"),
        new("CardapioWeb.publicar", "Publicar o cardápio web", "CardapioWeb"),
        new(CaixaLancar, "Lançar no caixa", "Financeiro"),
        new(CaixaFechar, "Fechar o caixa", "Financeiro"),
        new(EstoqueContar, "Contar o estoque", "Financeiro"),
        new(EstoqueConfirmar, "Confirmar o estoque", "Financeiro"),
    };

    /// <summary>A chave do catalogo (grafia oficial), ou null.</summary>
    public static string? Chave(string? chave) =>
        Catalogo.FirstOrDefault(f => string.Equals(f.Chave, chave?.Trim(), StringComparison.OrdinalIgnoreCase))?.Chave;

    public static bool Contem(IEnumerable<string>? desligadas, string modulo, string acao) =>
        desligadas != null && desligadas.Contains($"{modulo}.{acao}", StringComparer.OrdinalIgnoreCase);

    public static bool FuncaoDesligada(this HttpContext context, string modulo, string acao) =>
        Contem(context.Items.TryGetValue(ItemContexto, out var v) ? v as IEnumerable<string> : null, modulo, acao);

    public static bool FuncaoDesligada(this HttpContext context, string chave)
    {
        var partes = chave.Split('.', 2);
        return context.FuncaoDesligada(partes[0], partes[1]);
    }

    /// <summary>Funcoes que a rota executa quando nao ha um <c>[RequirePermission]</c> proprio (caixa e estoque da gestao).</summary>
    public static IReadOnlyList<string> PorRota(string? path, string? method)
    {
        if (HttpMethods.IsGet(method ?? string.Empty) || HttpMethods.IsHead(method ?? string.Empty) ||
            HttpMethods.IsOptions(method ?? string.Empty)) return Array.Empty<string>();
        var s = (path ?? string.Empty).ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (s.Length < 4 || s[0] != "api" || s[1] != "gestao") return Array.Empty<string>();

        switch (s[2])
        {
            case "caixa":
                if (s[3] == "config") return Array.Empty<string>();
                if (s[3] is "fechar" or "contagem" or "reabrir" or "fechamentos") return new[] { CaixaFechar };
                // A venda de balcao cria um pedido.
                return s[3] == "balcao" ? new[] { CaixaLancar, CriarPedido } : new[] { CaixaLancar };
            case "estoque":
                if (s[3] is "perdas" or "inventario" or "contagem-em-andamento") return new[] { EstoqueContar };
                // A previa da baixa so calcula.
                return s[3] == "baixa-vendas" && s.Length == 4 ? new[] { EstoqueConfirmar } : Array.Empty<string>();
            case "compras":
                return s[^1] == "conferencia" ? new[] { EstoqueConfirmar } : Array.Empty<string>();
            default:
                return Array.Empty<string>();
        }
    }
}
