using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Fases;
using APIBack.Payments.Assinaturas;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>
    /// Sair da implantacao sem teste. A mesma regra vale para a passagem "Ativar direto" da Gestao e para o "Comecar a operar" da loja.
    /// </summary>
    public static class AtivacaoDireta
    {
        /// <summary>
        /// teste | direto de um acompanhamento (alias "a"): o gravado na implantacao; sem isso, a loja cadastrada sem plano de teste vai
        /// direto; "teste sem compromisso" e teste; senao o que a proposta (aceita, ou a mais nova enviada) previa; sem nada, teste.
        /// </summary>
        public const string CaminhoSql = @"COALESCE(to_jsonb(a)->>'caminho',
  (SELECT 'direto' FROM estabelecimentos el WHERE el.id = a.estabelecimento_id AND to_jsonb(el)->>'plano_teste_uso' = 'sem'),
  CASE WHEN a.teste_quando_pronta THEN 'teste' END,
  (SELECT CASE WHEN v.dados->>'comTeste' = 'false' THEN 'direto' ELSE 'teste' END
     FROM acompanhamento_proposta_versao v
    WHERE v.oportunidade_id = a.oportunidade_id AND v.status IN ('aceita', 'enviada', 'em_negociacao')
    ORDER BY (v.status = 'aceita') DESC, v.versao DESC LIMIT 1), 'teste')";

        public const string CodigoPlanoNaoDefinido = "PLANO_NAO_DEFINIDO";

        /// <summary>
        /// Loja que nunca operou: implantacao -> ativa, com o plano escolhido. A cobranca comeca no proximo vencimento (o dia do contrato;
        /// sem ele, o informado; sem nenhum, o de hoje).
        /// </summary>
        public static async Task<DateOnly> AplicarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid acompanhamentoId, Guid loja, string plano,
            string? formaPagamento, int? diaInformado, string? motivo, int? usuarioId, string origem, DateTimeOffset agora, CancellationToken ct)
        {
            var dia = await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "crm_contrato", ct)
                ? await cx.ExecuteScalarAsync<int?>(new CommandDefinition(
                    "SELECT dia_vencimento::int FROM crm_contrato WHERE estabelecimento_id = @E ORDER BY created_at DESC LIMIT 1;",
                    new { E = loja }, tx, cancellationToken: ct))
                : null;
            var hoje = FusoComercial.Data(agora);
            var primeira = ImplantacaoRegras.ProximoVencimento(hoje, dia ?? diaInformado ?? hoje.Day);
            await SituacaoComercialService.AplicarNaTransacaoAsync(cx, tx, loja, new AcaoSituacaoRequest("ativar", motivo, plano, null), usuarioId,
                origem, SituacaoComercialService.AcoesInternas.AtivacaoDireta, ct, primeiraCobranca: primeira);
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE acompanhamento SET teste_quando_pronta = FALSE, cobranca_inicia_em = @Em, forma_pagamento = COALESCE(@Forma, forma_pagamento)
 WHERE id = @Id;", new { Id = acompanhamentoId, Em = primeira.ToDateTime(TimeOnly.MinValue), Forma = formaPagamento }, tx, cancellationToken: ct));
            return primeira;
        }

        private sealed class LojaRow
        {
            public Guid Id { get; set; }
            public string? Situacao { get; set; }
            public bool JaOperou { get; set; }
            public string Caminho { get; set; } = Caminhos.Teste;
            public string? PlanoDaLoja { get; set; }
            public string? PlanoDaProposta { get; set; }
        }

        /// <summary>
        /// "Comecar a operar" clicado pela loja, respeitando o caminho escolhido. Falso = segue o teste de 15 dias (caminho com teste, ou loja
        /// sem acompanhamento). Verdadeiro = a loja ja ficou ativa nesta transacao (reimplantacao, ou caminho direto). No caminho direto sem
        /// plano do catalogo definido, recusa: a loja nao fica ativa sem se saber o que cobrar.
        /// </summary>
        public static async Task<bool> PelaLojaAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, int? usuarioId, DateTimeOffset agora,
            CancellationToken ct)
        {
            if (!await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "acompanhamento", ct)) return false;
            var a = await cx.QuerySingleOrDefaultAsync<LojaRow>(new CommandDefinition(@"
SELECT a.id AS Id, e.situacao_comercial AS Situacao, e.operacao_iniciada_em IS NOT NULL AS JaOperou,
       " + CaminhoSql + @" AS Caminho, e.plano_comercial AS PlanoDaLoja,
       (SELECT v.dados->>'plano' FROM acompanhamento_proposta_versao v
         WHERE v.oportunidade_id = a.oportunidade_id AND v.status = 'aceita' ORDER BY v.versao DESC LIMIT 1) AS PlanoDaProposta
  FROM acompanhamento a JOIN estabelecimentos e ON e.id = a.estabelecimento_id
 WHERE a.estabelecimento_id = @Loja
   FOR UPDATE OF a;", new { Loja = loja }, tx, cancellationToken: ct));
            // Fora da implantacao quem responde e a regra de sempre (OPERACAO_JA_INICIADA).
            if (a == null || a.Situacao != SituacoesComerciais.Implantacao) return false;

            if (a.JaOperou)
            {
                // Reimplantacao: sem novo teste, e a cobranca que ja seguia nao muda.
                await SituacaoComercialService.AplicarNaTransacaoAsync(cx, tx, loja,
                    new AcaoSituacaoRequest("ativar", null, string.IsNullOrWhiteSpace(a.PlanoDaLoja) ? "personalizado" : a.PlanoDaLoja, null),
                    usuarioId, OrigensSituacao.Loja, SituacaoComercialService.AcoesInternas.Nenhuma, ct, assinatura: AssinaturaNaAtivacao.Manter);
                return true;
            }

            if (a.Caminho != Caminhos.Direto) return false;
            var plano = new[] { a.PlanoDaProposta, a.PlanoDaLoja }
                    .Select(p => p?.Trim().ToLowerInvariant())
                    .FirstOrDefault(p => p != null && p != "personalizado" && SituacoesComerciais.Planos.Contains(p))
                ?? throw new SituacaoComercialException(422, CodigoPlanoNaoDefinido,
                    "Falta definir o plano da loja. Fale com a Zippy para começar a operar.");
            await AplicarAsync(cx, tx, a.Id, loja, plano, null, null, null, usuarioId, OrigensSituacao.Loja, agora, ct);
            if (await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "acompanhamento_evento", ct))
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO acompanhamento_evento (acompanhamento_id, grupo, titulo, usuario_id, em) VALUES (@Id, @Grupo, @Titulo, @Usuario, @Em);",
                    new { a.Id, Grupo = GruposHistorico.Marco, Titulo = "A loja começou a operar sem teste", Usuario = usuarioId, Em = agora.UtcDateTime },
                    tx, cancellationToken: ct));
            return true;
        }
    }
}
