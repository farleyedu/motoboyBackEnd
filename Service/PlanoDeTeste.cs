using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Fases;
using APIBack.Model.Gestao;
using Dapper;
using Npgsql;

namespace APIBack.Service;

/// <summary>Como a loja nova nasce: com o plano de teste padrao, com modulos escolhidos pela Gestao ou sem plano de teste.</summary>
public static class ModosDoTeste
{
    public const string Padrao = "padrao";
    public const string Personalizado = "personalizado";
    public const string Nenhum = "nenhum";

    public static string? Normalizar(string? modo)
    {
        var m = (modo ?? string.Empty).Trim().ToLowerInvariant();
        return m.Length == 0 ? Padrao : m is Padrao or Personalizado or Nenhum ? m : null;
    }
}

/// <summary>Valores de <c>estabelecimentos.plano_teste_uso</c>; NULL segue a fase.</summary>
public static class UsoDoPlanoDeTeste
{
    public const string Sem = "sem";
    public const string Fixo = "fixo";
}

/// <summary>
/// O plano de teste padrao: uma lista de modulos so da Gestao (tabela plano_teste_padrao, fora do catalogo de planos a venda).
/// Mudar a lista vale para quem receber o plano dali em diante: cada loja guarda a propria copia em <c>modulos_teste</c>.
/// </summary>
public static class PlanoDeTeste
{
    private const string Geral = "GERAL";

    /// <summary>Fecha as dependencias e inclui GERAL, no formato do banco.</summary>
    public static string[] Completar(IEnumerable<string> modulosDoBanco) =>
        ModuleDependencies.Close(modulosDoBanco.Append(Geral)).OrderBy(m => m, StringComparer.Ordinal).ToArray();

    /// <summary>O nome (do painel) corresponde a um modulo de verdade.</summary>
    public static bool ModuloConhecido(string? nome) =>
        !string.IsNullOrWhiteSpace(nome) &&
        EstabelecimentoModuleMapper.ToDatabaseModules(new[] { nome }, null).Any(m => m != Geral);

    /// <summary>Falso = migracao 20261219_01 ainda nao aplicada.</summary>
    public static Task<bool> DisponivelAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, CancellationToken ct = default) =>
        AcompanhamentoSql.TabelaExisteAsync(cx, tx, "plano_teste_padrao", ct);

    public static async Task<string[]?> LerAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, CancellationToken ct = default) =>
        await DisponivelAsync(cx, tx, ct)
            ? await cx.QueryFirstOrDefaultAsync<string[]?>(new CommandDefinition(
                "SELECT modulos_ativos::text[] FROM plano_teste_padrao", transaction: tx, cancellationToken: ct))
            : null;

    /// <summary>
    /// Grava na loja recem-criada a escolha do cadastro, na mesma transacao. Devolve a lista do teste gravada (vazia em "nenhum").
    /// <paramref name="modulosDaLoja"/>: os do plano; a loja ZippyClick testa os modulos dela, nao os de restaurante.
    /// Sem a migracao, o cadastro padrao segue como antes e as outras escolhas sao recusadas.
    /// </summary>
    public static async Task<string[]> AplicarNaCriacaoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string modo,
        string[]? escolhidos, CancellationToken ct = default, IReadOnlyCollection<string>? modulosDaLoja = null)
    {
        var padrao = await LerAsync(cx, tx, ct);
        if (padrao == null)
        {
            if (modo != ModosDoTeste.Padrao)
                throw new InvalidOperationException("A migracao do plano de teste ainda nao foi aplicada.");
            return Array.Empty<string>();
        }

        if (modo == ModosDoTeste.Nenhum)
        {
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos SET plano_teste_uso = 'sem', modulos_teste_confirmado_em = NOW() WHERE id = @Loja",
                new { Loja = loja }, tx, cancellationToken: ct));
            return Array.Empty<string>();
        }

        var teste = Completar(modo == ModosDoTeste.Personalizado ? (escolhidos ?? Array.Empty<string>()).Union(ZippyClickModulos.So(modulosDaLoja))
            : ZippyClickModulos.ListaDoTeste(padrao, modulosDaLoja));
        // A confirmacao deixou de ser um passo: a loja ja nasce com os modulos escolhidos.
        await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos
   SET modulos_teste = CAST(@Teste AS text[])::modulo_enum[], modulos_teste_conjunto = @Conjunto, modulos_teste_confirmado_em = NOW()
 WHERE id = @Loja", new { Loja = loja, Teste = teste, Conjunto = modo }, tx, cancellationToken: ct));
        return teste;
    }
}
