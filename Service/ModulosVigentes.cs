using System;
using System.Linq;

namespace APIBack.Service;

/// <summary>
/// UNICO lugar que decide quais modulos e funcoes valem para a loja agora. A loja tem duas listas: a do teste
/// (<c>modulos_teste</c>) e a do plano (<c>modulos_ativos</c>). <c>plano_teste_uso</c> diz qual vale: NULL segue a fase
/// (implantacao e teste usam a do teste), 'sem' usa sempre a do plano e 'fixo' usa a do teste ate a Gestao tirar.
/// Loja nova nasce com a lista do plano de teste (<see cref="PlanoDeTeste"/>); sem lista gravada (lojas antigas), o teste libera tudo,
/// menos o ZippyClick, que so vale quando ligado de proposito.
/// A operacao (pedidos, delivery) segue travada ate comecar a operar (SituacaoComercialRules.OperacaoExigeInicio).
/// </summary>
public static class ModulosVigentes
{
    public static bool UsaListaDoTeste(string? situacao, string? uso = null) => uso switch
    {
        UsoDoPlanoDeTeste.Sem => false,
        UsoDoPlanoDeTeste.Fixo => true,
        _ => situacao is SituacoesComerciais.Implantacao or SituacoesComerciais.Teste,
    };

    private static string CondicaoDoTeste(string alias) =>
        $@"(CASE to_jsonb({alias}) ->> 'plano_teste_uso' WHEN 'sem' THEN FALSE WHEN 'fixo' THEN TRUE
 ELSE {alias}.situacao_comercial IN ('implantacao', 'teste') END)";

    /// <summary>
    /// Expressao SQL (<c>modulo_enum[]</c>) para a loja do alias informado (apelido ou nome da tabela estabelecimentos).
    /// Le a coluna pelo to_jsonb para o codigo publicado antes da migracao 20261215_01 continuar funcionando.
    /// </summary>
    public static string Sql(string alias)
    {
        if (string.IsNullOrWhiteSpace(alias) || !alias.All(c => char.IsLetterOrDigit(c) || c == '_'))
            throw new ArgumentException("Apelido SQL invalido.", nameof(alias));

        return $@"(CASE WHEN {CondicaoDoTeste(alias)}
 THEN COALESCE(CASE WHEN jsonb_typeof(to_jsonb({alias}) -> 'modulos_teste') = 'array'
                    THEN ARRAY(SELECT jsonb_array_elements_text(to_jsonb({alias}) -> 'modulos_teste'))::modulo_enum[] END,
               ARRAY(SELECT m FROM unnest(enum_range(NULL::modulo_enum)) AS m
                     WHERE m::text NOT IN ('EMPRESAS', 'ESTABELECIMENTO', 'USUARIOS') AND left(m::text, 3) <> 'ZC_'))
 ELSE {alias}.modulos_ativos END)";
    }

    /// <summary>Expressao SQL (<c>text[]</c>) com as funcoes desligadas na lista em vigor (ver <see cref="FuncoesDaLoja"/>).</summary>
    public static string FuncoesDesligadasSql(string alias)
    {
        _ = Sql(alias); // mesma validacao do apelido
        return $@"ARRAY(SELECT jsonb_array_elements_text(COALESCE(to_jsonb({alias}) ->
 (CASE WHEN {CondicaoDoTeste(alias)} THEN 'funcoes_desligadas_teste' ELSE 'funcoes_desligadas_plano' END),
 '[]'::jsonb)))";
    }

    /// <summary>Condicao SQL: o modulo (valor do banco, ex.: IFOOD) esta valendo para a loja.</summary>
    public static string Tem(string alias, string modulo)
    {
        if (string.IsNullOrWhiteSpace(modulo) || !modulo.All(c => char.IsAsciiLetterUpper(c) || c == '_'))
            throw new ArgumentException("Modulo invalido.", nameof(modulo));

        return $"COALESCE('{modulo}'::modulo_enum = ANY ({Sql(alias)}), FALSE)";
    }
}
