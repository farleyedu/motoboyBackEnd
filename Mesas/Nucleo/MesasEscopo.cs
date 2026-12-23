using Dapper;
using Npgsql;

namespace APIBack.Mesas.Nucleo;

/// <summary>
/// Dinheiro e ganhos são de cada um: garçom e cozinha só alcançam a própria pessoa da Equipe. Caixa, gerente e dono alcançam todas.
/// </summary>
public static class MesasEscopo
{
    public static bool SoOProprio(string papel) => papel is not (MesasPermissoes.PapelDono or MesasPermissoes.PapelGerente or MesasPermissoes.PapelCaixa);

    public static async Task ExigirProprio(NpgsqlConnection c, NpgsqlTransaction? tx, MesasContexto ctx, Guid pessoaId, string mensagem, CancellationToken ct)
    {
        if (!SoOProprio(ctx.Papel)) return;
        var minha = await c.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM gestao_pessoas WHERE id = @pessoaId AND estabelecimento_id = @loja AND usuario_id = @usuario AND ativo)
            """, new { pessoaId, loja = ctx.Loja, usuario = ctx.Usuario }, tx, cancellationToken: ct));
        if (!minha) throw MesasException.SemPermissao(mensagem);
    }
}
