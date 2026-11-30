using System;
using System.Linq;

namespace APIBack.Service;

/// <summary>
/// UNICO lugar que decide quais modulos e funcoes valem para a loja agora. A loja tem duas listas: a do teste
/// (<c>modulos_teste</c>, vale na implantacao e no teste) e a do plano (<c>modulos_ativos</c>, vale quando opera).
/// Na implantacao, antes de confirmar os "Modulos do teste", a loja tem so o basico (nenhum modulo). Sem lista do teste
/// definida, o teste libera tudo.
/// </summary>
public static class ModulosVigentes
{
    public static bool UsaListaDoTeste(string? situacao) =>
        situacao is SituacoesComerciais.Implantacao or SituacoesComerciais.Teste;

    /// <summary>
    /// Expressao SQL (<c>modulo_enum[]</c>) para a loja do alias informado (apelido ou nome da tabela estabelecimentos).
    /// Le a coluna pelo to_jsonb para o codigo publicado antes da migracao 20261215_01 continuar funcionando.
    /// </summary>
    public static string Sql(string alias)
    {
        if (string.IsNullOrWhiteSpace(alias) || !alias.All(c => char.IsLetterOrDigit(c) || c == '_'))
            throw new ArgumentException("Apelido SQL invalido.", nameof(alias));

        return $@"(CASE WHEN {alias}.situacao_comercial = 'implantacao' AND (to_jsonb({alias}) ->> 'modulos_teste_confirmado_em') IS NULL
 THEN ARRAY[]::modulo_enum[]
 WHEN {alias}.situacao_comercial IN ('implantacao', 'teste')
 THEN COALESCE(CASE WHEN jsonb_typeof(to_jsonb({alias}) -> 'modulos_teste') = 'array'
                    THEN ARRAY(SELECT jsonb_array_elements_text(to_jsonb({alias}) -> 'modulos_teste'))::modulo_enum[] END,
               enum_range(NULL::modulo_enum))
 ELSE {alias}.modulos_ativos END)";
    }

    /// <summary>Expressao SQL (<c>text[]</c>) com as funcoes desligadas na lista em vigor (ver <see cref="FuncoesDaLoja"/>).</summary>
    public static string FuncoesDesligadasSql(string alias)
    {
        _ = Sql(alias); // mesma validacao do apelido
        return $@"ARRAY(SELECT jsonb_array_elements_text(COALESCE(to_jsonb({alias}) ->
 (CASE WHEN {alias}.situacao_comercial IN ('implantacao', 'teste') THEN 'funcoes_desligadas_teste' ELSE 'funcoes_desligadas_plano' END),
 '[]'::jsonb)))";
    }

    /// <summary>Condicao SQL: o modulo (valor do banco, ex.: IFOOD) esta valendo para a loja.</summary>
    public static string Tem(string alias, string modulo)
    {
        if (string.IsNullOrWhiteSpace(modulo) || !modulo.All(c => char.IsAsciiLetterUpper(c)))
            throw new ArgumentException("Modulo invalido.", nameof(modulo));

        return $"COALESCE('{modulo}'::modulo_enum = ANY ({Sql(alias)}), FALSE)";
    }
}
