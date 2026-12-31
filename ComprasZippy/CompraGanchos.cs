using System;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.Assinaturas;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.ComprasZippy
{
    /// <summary>
    /// O que a assinatura avisa à compra, dentro da mesma transação. Loja que não nasceu da compra: não faz nada (as atuais seguem como antes).
    /// </summary>
    public static class CompraGanchos
    {
        private static async Task<CompraRowZippy?> DaAssinaturaAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid? assinatura, CancellationToken ct)
        {
            if (assinatura == null || !await CompraSql.ExisteAsync(cx, tx, ct)) return null;
            var id = await cx.ExecuteScalarAsync<Guid?>(new CommandDefinition("SELECT compra FROM compra_zippy WHERE id_assinatura = @A", new { A = assinatura }, tx, cancellationToken: ct));
            return id == null ? null : await CompraSql.TravarAsync(cx, tx, id.Value, ct);
        }

        /// <summary>Mensalidade paga, por qualquer meio: libera a reserva, ou volta a loja pausada na hora.</summary>
        public static async Task<bool> AoPagarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid? assinatura, Guid? ciclo, Guid cobranca, CancellationToken ct)
        {
            if (ciclo == null) return false;
            var c = await DaAssinaturaAsync(cx, tx, assinatura, ct);
            if (c == null || c.Fase == FaseCompra.Devolvida || c.DevolucaoPedidaEm != null) return false;
            var hoje = FusoComercial.Data(DateTimeOffset.UtcNow);

            if (c.Fase == FaseCompra.Desistida) return false;
            if (c.Fase != FaseCompra.Liberada)
            {
                // Pix (ou cartão sem teste) pago: o mês conta do dia do pagamento.
                if (c.TesteAte == null) await CompraSql.MoverPrimeiroCicloAsync(cx, tx, c.IdAssinatura!.Value, hoje, ct);
                await CompraSql.MudarAsync(cx, tx, c.Compra, "comprada_em = CASE WHEN teste_ate IS NULL THEN NOW() ELSE comprada_em END, fase = 'aceita', aceita_em = COALESCE(aceita_em, NOW())", new { }, ct);
                c.Fase = FaseCompra.Aceita;
                await TentarLiberarAsync(cx, tx, c, ct);
                return true;
            }

            await CompraSql.MudarAsync(cx, tx, c.Compra, "falha_em = NULL, falha_cobranca = NULL", new { }, ct);
            var a = (await AssinaturaSql.PorIdAsync(cx, tx, c.IdAssinatura!.Value, true, ct))!;
            var pago = await AssinaturaSql.CicloAsync(cx, tx, ciclo.Value, ct);
            // Cartão ligado depois do vencimento: o Mercado Pago passa a cobrar neste dia do mês, e o período acompanha.
            var cartaoNovo = pago != null && a.MpPreapprovalStatus == "authorized" && a.RenovacaoAutorizadaEm is { } aut && FusoComercial.Data(aut) > FusoComercial.Data(pago.Inicio);
            var atrasado = pago != null && a.IdCicloAtual == pago.Id && FusoComercial.Data(pago.Inicio) < hoje;
            if (c.PausadaEm == null || c.PausaMotivo != PausaMotivo.SemPagamento || c.ContestadaEm != null)
            {
                if (atrasado && cartaoNovo && c.PausadaEm == null) await CompraSql.MoverPrimeiroCicloAsync(cx, tx, a.Id, hoje, ct);
                return false;
            }
            var devendo = await cx.ExecuteScalarAsync<bool>(new CommandDefinition(@"
SELECT EXISTS (SELECT 1 FROM comercial_cobranca WHERE id_assinatura = @A AND tipo = 'ciclo' AND status IN ('aberta', 'processando') AND vencimento < @Hoje)",
                new { A = c.IdAssinatura, Hoje = FusoComercial.InicioDoDia(hoje) }, tx, cancellationToken: ct));
            if (devendo || !await CompraSql.VoltarAsync(cx, tx, c, ct)) return false;

            // O cartão do Mercado Pago segue o calendário dele; sem cartão ligado, o período parado não é cobrado: o mês começa hoje.
            if (atrasado && (cartaoNovo || a.MpPreapprovalStatus != "authorized" || pago!.Fim <= DateTimeOffset.UtcNow))
                await CompraSql.MoverPrimeiroCicloAsync(cx, tx, a.Id, hoje, ct);

            // O plano pago durante a pausa entra agora, se o teste já acabou. O pagamento já marcou o ciclo como aplicado, mas com a loja
            // bloqueada o plano não entrou de verdade: por isso aplicado_em não conta aqui.
            var pendente = await cx.ExecuteScalarAsync<string?>(new CommandDefinition(@"
SELECT ci.plano_chave FROM assinatura_ciclo ci JOIN assinatura a ON a.id_ciclo_atual = ci.id WHERE ci.id = @C AND ci.status = 'pago' AND ci.inicio <= NOW()",
                new { C = ciclo }, tx, cancellationToken: ct));
            if (pendente != null && await AssinaturaSql.PodeEntrarEmVigorAsync(cx, tx, c.EstabelecimentoId, ct))
            {
                await AssinaturaSql.AplicarPlanoSeMudouAsync(cx, tx, c.EstabelecimentoId, pendente, "sistema", null, ct);
                await cx.ExecuteAsync(new CommandDefinition("UPDATE assinatura_ciclo SET aplicado_em = COALESCE(aplicado_em, NOW()) WHERE id = @C", new { C = ciclo }, tx, cancellationToken: ct));
            }
            await CompraSql.FilaAsync(cx, tx, c.Compra, TiposMensagemZippy.LojaVoltou, $"loja_voltou:{c.Compra:N}:{cobranca:N}", new[] { c.Nome },
                DateTimeOffset.UtcNow.AddDays(1), ct);
            return true;
        }

        /// <summary>Se a liberação falhar, o pagamento continua registrado e a conferência tenta de novo.</summary>
        private static async Task TentarLiberarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, CancellationToken ct)
        {
            await tx.SaveAsync("liberar_compra", ct);
            try { await CompraSql.LiberarAsync(cx, tx, c, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await tx.RollbackAsync("liberar_compra", ct);
                c.Fase = FaseCompra.Aceita;
                await CompraSql.AlertarAsync(cx, tx, c, "paga_sem_loja", "O pagamento está certo, mas a loja ainda não ficou pronta. O sistema tenta de novo sozinho.", ct);
            }
        }

        /// <summary>O Mercado Pago recusou a mensalidade: avisa uma vez por mensalidade.</summary>
        public static async Task AoRecusarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid assinatura, CancellationToken ct)
        {
            var c = await DaAssinaturaAsync(cx, tx, assinatura, ct);
            if (c == null) return;
            var k = await cx.QueryFirstOrDefaultAsync<(Guid Id, DateTimeOffset Vence)>(new CommandDefinition(@"
SELECT id, vencimento FROM comercial_cobranca WHERE id_assinatura = @A AND tipo = 'ciclo' AND status IN ('aberta', 'processando') ORDER BY vencimento LIMIT 1",
                new { A = assinatura }, tx, cancellationToken: ct));
            if (k.Id == Guid.Empty) return;
            if (c.Fase != FaseCompra.Liberada)
            {
                await CompraSql.MudarAsync(cx, tx, c.Compra, "tentativa = 'recusada', motivo = @M", new { M = "O banco não aprovou este cartão. Tente outro cartão." }, ct);
                return;
            }
            await AvisarFalhaAsync(cx, tx, c, k.Id, k.Vence, ct);
        }

        public static async Task AvisarFalhaAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, Guid cobranca, DateTimeOffset vence, CancellationToken ct)
        {
            await CompraSql.MudarAsync(cx, tx, c.Compra, "falha_em = CASE WHEN falha_cobranca = @K THEN falha_em ELSE NOW() END, falha_cobranca = @K", new { K = cobranca }, ct);
            var ultimo = CompraRegras.UltimoDia(vence);
            await CompraSql.FilaAsync(cx, tx, c.Compra, TiposMensagemZippy.CobrancaFalhou, $"cobranca_falhou:{c.Compra:N}:{cobranca:N}",
                new[] { c.Nome, ultimo.ToString("dd/MM") }, FusoComercial.InicioDoDia(ultimo.AddDays(1)), ct);
        }

        /// <summary>
        /// Assinatura no cartão que o Mercado Pago criou, mas cuja resposta se perdeu. True = agora é a desta compra.
        /// </summary>
        public static async Task<bool> AdotarCartaoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, AssinaturaRow a, MpPreapproval pre, CancellationToken ct)
        {
            if (a.MpPreapprovalId != null && a.MpPreapprovalStatus is "authorized" or "pending" || pre.Status is not ("authorized" or "pending")) return false;
            var c = await DaAssinaturaAsync(cx, tx, a.Id, ct);
            if (c == null || c.Fase is not (FaseCompra.Reservada or FaseCompra.Aceita) || c.Tentativa != TentativaCartao.Incerta) return false;
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE assinatura SET mp_preapproval_id = @P, mp_preapproval_status = @S, preapproval_valor = @V, renovacao_automatica = TRUE, metodo = 'cartao',
       renovacao_autorizada_em = NOW(), cartao_bandeira = @B, versao = versao + 1, updated_at = NOW() WHERE id = @A;
UPDATE comercial_cobranca SET status = 'processando', meio = 'cartao_recorrente', versao = versao + 1, updated_at = NOW()
 WHERE id_assinatura = @A AND tipo = 'ciclo' AND status = 'aberta';",
                new { P = pre.Id, S = pre.Status, V = pre.AutoRecurring?.TransactionAmount ?? c.Valor, B = pre.PaymentMethodId, A = a.Id }, tx, cancellationToken: ct));
            (a.MpPreapprovalId, a.MpPreapprovalStatus) = (pre.Id, pre.Status);
            await AoResponderCartaoAsync(cx, tx, c, pre.Status, ct);
            return true;
        }

        /// <summary>Resposta do cartão, venha pela tela, pelo aviso ou pela conferência. Com teste, autorizado basta; sem teste, só o pagamento libera.</summary>
        public static async Task AoResponderCartaoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, string? status, CancellationToken ct)
        {
            if (c.Fase is not (FaseCompra.Reservada or FaseCompra.Aceita)) return;
            if (status == "authorized" && c.Gratis)
            {
                // Aceito fica gravado antes de liberar: se liberar falhar, a conferência termina.
                await CompraSql.MudarAsync(cx, tx, c.Compra, "fase = 'aceita', tentativa = 'aceita', motivo = NULL, aceita_em = COALESCE(aceita_em, NOW())", new { }, ct);
                c.Fase = FaseCompra.Aceita;
                await TentarLiberarAsync(cx, tx, c, ct);
            }
            else if (status is "authorized" or "pending")
                await CompraSql.MudarAsync(cx, tx, c.Compra, "tentativa = 'em_analise', motivo = NULL", new { }, ct);
            else
                await CompraSql.MudarAsync(cx, tx, c.Compra, "tentativa = 'recusada', motivo = @M", new { M = "O cartão não foi aceito. Tente outro cartão." }, ct);
        }

        public static async Task AoMudarCartaoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid assinatura, string? status, CancellationToken ct)
        {
            var c = await DaAssinaturaAsync(cx, tx, assinatura, ct);
            if (c != null) await AoResponderCartaoAsync(cx, tx, c, status, ct);
        }

        /// <summary>Contestação no banco: pausa e avisa o dono. Não volta sozinha.</summary>
        public static async Task AoContestarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid? assinatura, CancellationToken ct)
        {
            var c = await DaAssinaturaAsync(cx, tx, assinatura, ct);
            if (c == null || c.Fase != FaseCompra.Liberada || c.ContestadaEm != null || c.DevolucaoPedidaEm != null) return;
            await CompraSql.MudarAsync(cx, tx, c.Compra, "contestada_em = NOW()", new { }, ct);
            if (!await CompraSql.PausarAsync(cx, tx, c, PausaMotivo.Contestacao, null, ct) && c.PausadaEm != null)
                await CompraSql.MudarAsync(cx, tx, c.Compra, "pausa_motivo = 'contestacao'", new { }, ct);
            await CompraSql.AlertarAsync(cx, tx, c, "contestacao", "O cliente contestou o pagamento no banco. A loja foi pausada e só volta por você.", ct);
        }

        /// <summary>
        /// "Começar a operar" numa loja da compra: o teste termina no dia combinado na compra, não 15 dias depois de começar. False = loja comum.
        /// </summary>
        public static async Task<bool> IniciarOperacaoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, CancellationToken ct)
        {
            var c = await CompraSql.DaLojaAsync(cx, tx, loja, ct);
            if (c == null) return false;
            var agora = DateTimeOffset.UtcNow;
            var fim = c.Origem == "demonstracao" ? c.DemonstracaoAte ?? agora : c.TesteAte ?? agora;
            await cx.ExecuteAsync(new CommandDefinition(
                "UPDATE estabelecimentos SET situacao_comercial = 'teste', operacao_iniciada_em = COALESCE(operacao_iniciada_em, NOW()), teste_termina_em = @Fim WHERE id = @L",
                new { Fim = fim, L = loja }, tx, cancellationToken: ct));
            if (fim > agora || c.IdAssinatura == null) return true;
            // Sem teste a cumprir: pago entra no plano já; devendo, espera o pagamento dentro da tolerância.
            var pago = await cx.QueryFirstOrDefaultAsync<(Guid Id, string? Plano)>(new CommandDefinition(@"
SELECT ci.id, ci.plano_chave FROM assinatura a JOIN assinatura_ciclo ci ON ci.id = a.id_ciclo_atual
 WHERE a.id = @A AND a.status = 'ativa' AND ci.inicio <= NOW()", new { A = c.IdAssinatura }, tx, cancellationToken: ct));
            if (pago.Plano == null) return true;
            await AssinaturaSql.AplicarPlanoAsync(cx, tx, loja, pago.Plano, "sistema", null, ct);
            await cx.ExecuteAsync(new CommandDefinition("UPDATE assinatura_ciclo SET aplicado_em = COALESCE(aplicado_em, NOW()) WHERE id = @C", new { C = pago.Id }, tx, cancellationToken: ct));
            return true;
        }
    }
}
