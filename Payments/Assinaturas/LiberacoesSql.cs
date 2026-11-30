using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace APIBack.Payments.Assinaturas
{
    public static class TiposLiberacao
    {
        public const string Plano = "plano";
        public const string Modulo = "modulo";
        public const string Funcao = "funcao";
        public const string Extra = "extra";
    }

    public static class SituacoesLiberacao
    {
        public const string Aguardando = "aguardando_pagamento";
        public const string Ativa = "ativa";
        public const string Vencida = "vencida";
        public const string Removida = "removida";
    }

    public sealed class LiberacaoRow
    {
        public Guid Id { get; set; }
        public Guid IdEstabelecimento { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string Chave { get; set; } = string.Empty;
        public string Nome { get; set; } = string.Empty;
        public string Lista { get; set; } = "plano";
        public decimal PrecoNormal { get; set; }
        public decimal PrecoCobrado { get; set; }
        public DateTimeOffset? ValidoAte { get; set; }
        public int? Mensalidades { get; set; }
        public bool Recorrente { get; set; }
        public Guid? IdCobranca { get; set; }
        public Guid? IdCompra { get; set; }
        public string Situacao { get; set; } = SituacoesLiberacao.Ativa;
    }

    /// <summary>
    /// O que o dinheiro e o calendário fazem com as liberações: entrar nas mensalidades, valer depois de pagar e vencer.
    /// Os ganchos não fazem nada enquanto a migration 20261217_01 não existe.
    /// </summary>
    public static class LiberacoesSql
    {
        /// <summary>Extra sem data para acabar: quem encerra é a liberação.</summary>
        public static readonly DateTimeOffset SemFim = new(2999, 12, 31, 3, 0, 0, TimeSpan.Zero);

        public const string Colunas = @"id, id_estabelecimento, tipo, chave, nome, lista, preco_normal, preco_cobrado, valido_ate, mensalidades, recorrente,
id_cobranca, id_compra, situacao";

        public static int Meses(string periodicidade) => periodicidade == Periodicidades.Anual ? 12 : 1;

        public static Task<bool> ExisteAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, CancellationToken ct) =>
            cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT to_regclass('comercial_liberacao') IS NOT NULL", transaction: tx, cancellationToken: ct));

        /// <summary>Quantas mensalidades a liberação já ocupou: as que a levaram e a cobrança avulsa do começo.</summary>
        public static string SqlUsadas(string l) => $@"((SELECT COUNT(*) FROM comercial_liberacao_ciclo lu JOIN assinatura_ciclo cu ON cu.id = lu.id_ciclo
     WHERE lu.id_liberacao = {l}.id AND cu.status <> 'cancelado')
 + CASE WHEN {l}.id_cobranca IS NOT NULL AND NOT EXISTS (SELECT 1 FROM comercial_cobranca cb JOIN comercial_liberacao_ciclo lb ON lb.id_ciclo = cb.id_ciclo
     WHERE cb.id = {l}.id_cobranca AND lb.id_liberacao = {l}.id) THEN 1 ELSE 0 END)";

        public static Task HistoricoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid id, int? usuarioId, string texto, CancellationToken ct) =>
            cx.ExecuteAsync(new CommandDefinition(@"
UPDATE comercial_liberacao SET atualizada_em = NOW(), historico = historico || jsonb_build_array(jsonb_build_object(
       'em', NOW(), 'autor', COALESCE((SELECT nome FROM usuario WHERE id = @U), 'Sistema'), 'texto', CAST(@T AS text)))
 WHERE id = @Id", new { Id = id, U = usuarioId, T = texto }, tx, cancellationToken: ct));

        // ---------- mensalidades ----------

        /// <summary>Coloca no ciclo novo as liberações que ainda valem nele. O item mensal soma o preço; o plano só conta.</summary>
        public static async Task LigarAoCicloAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, Guid ciclo, string plano, decimal preco,
            string periodicidade, DateTimeOffset inicio, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, tx, ct)) return;
            var p = new { Loja = loja, C = ciclo, Plano = plano, Preco = preco, Meses = Meses(periodicidade), Inicio = inicio };
            await cx.ExecuteAsync(new CommandDefinition("DELETE FROM comercial_liberacao_ciclo WHERE id_ciclo = @C", p, tx, cancellationToken: ct));
            await cx.ExecuteAsync(new CommandDefinition($@"
INSERT INTO comercial_liberacao_ciclo (id_liberacao, id_ciclo, valor)
SELECT l.id, @C, CASE WHEN l.tipo <> 'plano' AND l.recorrente THEN l.preco_cobrado * @Meses ELSE 0 END
  FROM comercial_liberacao l
 WHERE l.id_estabelecimento = @Loja AND l.situacao = 'ativa' AND (l.valido_ate IS NULL OR l.valido_ate > @Inicio)
   AND ((l.tipo = 'plano' AND l.chave = @Plano AND l.preco_cobrado = @Preco)
     OR (l.tipo <> 'plano' AND (l.recorrente OR l.mensalidades IS NOT NULL)))
   AND (l.mensalidades IS NULL OR {SqlUsadas("l")} < l.mensalidades)", p, tx, cancellationToken: ct));
        }

        public static async Task<decimal> ItensDoCicloAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid ciclo, CancellationToken ct) =>
            await ExisteAsync(cx, tx, ct)
                ? await cx.ExecuteScalarAsync<decimal>(new CommandDefinition(
                    "SELECT COALESCE(SUM(valor), 0) FROM comercial_liberacao_ciclo WHERE id_ciclo = @C", new { C = ciclo }, tx, cancellationToken: ct))
                : 0;

        /// <summary>Preço do plano no ciclo que começa em <paramref name="inicio"/>: o desconto ou a cortesia que acabou volta ao normal.</summary>
        public static async Task<decimal> PrecoDoPlanoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string plano, decimal preco,
            DateTimeOffset inicio, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, tx, ct)) return preco;
            var l = await cx.QueryFirstOrDefaultAsync<(decimal Normal, bool Acabou)?>(new CommandDefinition($@"
SELECT l.preco_normal, COALESCE(l.valido_ate <= @Inicio, FALSE) OR COALESCE({SqlUsadas("l")} >= l.mensalidades, FALSE)
  FROM comercial_liberacao l
 WHERE l.id_estabelecimento = @Loja AND l.tipo = 'plano' AND l.situacao IN ('ativa', 'vencida') AND l.chave = @Plano
   AND l.preco_cobrado = @Preco AND l.preco_normal <> l.preco_cobrado
 ORDER BY l.criada_em DESC LIMIT 1", new { Loja = loja, Plano = plano, Preco = preco, Inicio = inicio }, tx, cancellationToken: ct));
            return l is { Acabou: true } achada ? achada.Normal : preco;
        }

        // ---------- pagamento e cancelamento ----------

        /// <summary>A cobrança foi paga (ou dispensada): o que esperava por ela passa a valer.</summary>
        public static async Task AoPagarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid cobranca, int? usuarioId, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, tx, ct)) return;
            var esperando = (await cx.QueryAsync<LiberacaoRow>(new CommandDefinition(
                $"SELECT {Colunas} FROM comercial_liberacao WHERE id_cobranca = @Id AND situacao = 'aguardando_pagamento' FOR UPDATE",
                new { Id = cobranca }, tx, cancellationToken: ct))).ToList();
            foreach (var l in esperando)
            {
                await LigarAcessoAsync(cx, tx, l, ct);
                await cx.ExecuteAsync(new CommandDefinition(
                    "UPDATE comercial_liberacao SET situacao = 'ativa', ativada_em = NOW() WHERE id = @Id", new { l.Id }, tx, cancellationToken: ct));
                await HistoricoAsync(cx, tx, l.Id, usuarioId, "Cobrança quitada: liberada.", ct);
            }
        }

        /// <summary>Sem a cobrança avulsa não há o que pagar: a liberação que esperava por ela sai.</summary>
        public static async Task AoCancelarCobrancaAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CobrancaRow c, int? usuarioId, CancellationToken ct)
        {
            if (c.Tipo == TiposCobranca.Ciclo || !await ExisteAsync(cx, tx, ct)) return;
            var ids = (await cx.QueryAsync<Guid>(new CommandDefinition(@"
UPDATE comercial_liberacao SET situacao = 'removida', encerrada_em = NOW()
 WHERE id_cobranca = @Id AND situacao = 'aguardando_pagamento' RETURNING id", new { c.Id }, tx, cancellationToken: ct))).ToList();
            foreach (var id in ids) await HistoricoAsync(cx, tx, id, usuarioId, "Cobrança cancelada sem pagamento.", ct);
        }

        // ---------- acesso ----------

        /// <summary>Liga o módulo ou a função. O extra liga pela compra e o plano pela cobrança da assinatura.</summary>
        public static async Task LigarAcessoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, LiberacaoRow l, CancellationToken ct)
        {
            if (l.Tipo == TiposLiberacao.Modulo)
                await ModulosDaLojaService.AplicarModuloAsync(cx, tx, l.IdEstabelecimento, l.Chave, l.Lista, true, ct);
            else if (l.Tipo == TiposLiberacao.Funcao)
                await ModulosDaLojaService.AplicarFuncaoAsync(cx, tx, l.IdEstabelecimento, l.Chave, l.Lista, true, ct);
        }

        /// <summary>
        /// Tira só o que esta liberação deu. O que vem do plano, de um extra valendo ou de outra liberação continua.
        /// </summary>
        public static async Task DesligarAcessoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, LiberacaoRow l, bool vencida, CancellationToken ct)
        {
            if (l.Tipo == TiposLiberacao.Extra)
            {
                if (l.IdCompra == null) return;
                var modulos = await cx.QueryFirstOrDefaultAsync<string[]?>(new CommandDefinition(@"
UPDATE compra_extra SET status = @S, vigencia_fim = LEAST(vigencia_fim, NOW()), cancelada_em = CASE WHEN @S = 'cancelada' THEN NOW() END,
       versao = versao + 1, updated_at = NOW()
 WHERE id = @C AND status = 'ativa' RETURNING modulos_ativos", new { C = l.IdCompra, S = vencida ? "expirada" : "cancelada" }, tx, cancellationToken: ct));
                if (modulos == null) return;
                await cx.ExecuteAsync(new CommandDefinition(
                    "UPDATE motoboy_pacotes SET fim_utc = GREATEST(NOW(), inicio_utc) WHERE id_compra_extra = @C AND fim_utc > NOW()",
                    new { C = l.IdCompra }, tx, cancellationToken: ct));
                await AssinaturaSql.TirarModulosDoExtraAsync(cx, tx, l.IdEstabelecimento, modulos, ct);
                return;
            }
            if (l.Tipo == TiposLiberacao.Plano) return;
            if (await cx.ExecuteScalarAsync<bool>(new CommandDefinition(@"
SELECT EXISTS (SELECT 1 FROM comercial_liberacao WHERE id_estabelecimento = @IdEstabelecimento AND id <> @Id AND tipo = @Tipo AND chave = @Chave
   AND lista = @Lista AND situacao = 'ativa')", l, tx, cancellationToken: ct))) return;
            if (l.Tipo == TiposLiberacao.Funcao)
            {
                await ModulosDaLojaService.AplicarFuncaoAsync(cx, tx, l.IdEstabelecimento, l.Chave, l.Lista, false, ct);
                return;
            }
            if (l.Lista == ModulosDaLojaService.ListaPlano
                && await ModulosDaLojaService.VemDoPlanoOuExtraAsync(cx, tx, l.IdEstabelecimento, l.Chave, ct)) return;
            try { await ModulosDaLojaService.AplicarModuloAsync(cx, tx, l.IdEstabelecimento, l.Chave, l.Lista, false, ct); }
            // Outro módulo ligado depende deste: fica ligado e a Gestão decide.
            catch (ModuloDaLojaException ex) when (ex.Codigo == ModulosDaLojaService.CodigoExigido) { }
        }

        // ---------- vencimento ----------

        /// <summary>Passou a data, acabaram as mensalidades ou o item mensal ficou sem assinatura para ser cobrado.</summary>
        public static async Task VencerAsync(NpgsqlDataSource db, IMemoryCache cache, DateTimeOffset agora, CancellationToken ct)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            if (!await ExisteAsync(cx, null, ct)) return;
            var condicao = $@"(
 (l.situacao = 'ativa' AND (COALESCE(l.valido_ate <= @Agora, FALSE)
   OR (l.mensalidades IS NOT NULL AND {SqlUsadas("l")} >= l.mensalidades
       AND COALESCE((SELECT MAX(cf.fim) FROM comercial_liberacao_ciclo lf JOIN assinatura_ciclo cf ON cf.id = lf.id_ciclo
                      WHERE lf.id_liberacao = l.id AND cf.status <> 'cancelado'), l.ativada_em + INTERVAL '1 month') <= @Agora)
   OR (l.tipo <> 'plano' AND l.recorrente AND l.preco_cobrado > 0 AND NOT EXISTS (SELECT 1 FROM assinatura a
        WHERE a.id_estabelecimento = l.id_estabelecimento AND a.status IN ('pendente', 'ativa')))))
 OR (l.situacao = 'aguardando_pagamento' AND (COALESCE(l.valido_ate <= @Agora, FALSE)
   OR (l.tipo = 'plano' AND NOT EXISTS (SELECT 1 FROM assinatura a
        WHERE a.id_estabelecimento = l.id_estabelecimento AND a.status IN ('pendente', 'ativa'))))))";
            var lista = (await cx.QueryAsync<(Guid Id, Guid Loja)>(new CommandDefinition(
                $"SELECT l.id, l.id_estabelecimento FROM comercial_liberacao l WHERE {condicao}", new { Agora = agora }, cancellationToken: ct))).ToList();
            foreach (var (id, loja) in lista)
            {
                await using var tx = await cx.BeginTransactionAsync(ct);
                await cx.ExecuteAsync(new CommandDefinition("SELECT 1 FROM estabelecimentos WHERE id = @Loja FOR UPDATE", new { Loja = loja }, tx, cancellationToken: ct));
                var l = await cx.QueryFirstOrDefaultAsync<LiberacaoRow>(new CommandDefinition(
                    $"SELECT {Colunas} FROM comercial_liberacao l WHERE l.id = @Id AND {condicao} FOR UPDATE", new { Id = id, Agora = agora }, tx,
                    cancellationToken: ct));
                if (l == null) continue;
                var ativa = l.Situacao == SituacoesLiberacao.Ativa;
                await cx.ExecuteAsync(new CommandDefinition("UPDATE comercial_liberacao SET situacao = @S, encerrada_em = NOW() WHERE id = @Id",
                    new { l.Id, S = ativa ? SituacoesLiberacao.Vencida : SituacoesLiberacao.Removida }, tx, cancellationToken: ct));
                if (ativa)
                {
                    await DesligarAcessoAsync(cx, tx, l, true, ct);
                    await AssinaturaSql.AvisarAsync(cx, tx, loja, null, $"liberacao:{l.Id:N}:vencida", "liberacao_vencida",
                        l.Tipo == TiposLiberacao.Plano ? $"A condição especial do plano {l.Nome} terminou." : $"A liberação de \"{l.Nome}\" terminou.", ct);
                }
                else if (l.Tipo != TiposLiberacao.Plano && l.IdCobranca.HasValue
                    && await AssinaturaSql.CobrancaAsync(cx, tx, l.IdCobranca.Value, true, ct) is { } c && StatusCobrancaComercial.EmAberto(c.Status))
                    await AssinaturaOperacoes.CancelarCobrancaAsync(cx, tx, c, "liberacao_vencida", null, ct);
                await HistoricoAsync(cx, tx, l.Id, null, ativa ? "Venceu." : "Prazo acabou sem pagamento.", ct);
                await tx.CommitAsync(ct);
                cache.Remove(SituacaoComercialService.CacheKey(loja));
            }
        }
    }
}
