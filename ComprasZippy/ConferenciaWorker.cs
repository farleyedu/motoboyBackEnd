using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.ComprasZippy
{
    /// <summary>
    /// A conferência das compras, a cada 5 minutos: termina o que ficou no meio, pausa quem não pagou depois da tolerância, manda os avisos do teste e
    /// conta ao dono o que não dá para resolver sozinho. Uma compra com problema não impede as outras.
    /// </summary>
    public sealed class CompraConferencia(NpgsqlDataSource db, CompraZippyService compras, IAssinaturaService assinaturas, AssinaturaWebhookHandler assinaturaMp,
        IMercadoPagoPreapprovalClient preapprovals, IMercadoPagoClient mp, IMercadoPagoCredencialResolver credenciais, MensagemZippy mensagens, IMemoryCache cache,
        ILogger<CompraConferencia> log)
    {
        private static CommandDefinition Cmd(string sql, object? p = null, NpgsqlTransaction? tx = null, CancellationToken ct = default) => new(sql, p, tx, cancellationToken: ct);

        public async Task RodarAsync(DateTimeOffset agora, CancellationToken ct)
        {
            await using (var cx = await db.OpenConnectionAsync(ct))
            {
                if (!await CompraSql.ExisteAsync(cx, null, ct)) return;
                var ids = (await cx.QueryAsync<Guid>(Cmd(@"
SELECT compra FROM compra_zippy WHERE fase IN ('reservada', 'aceita', 'liberada') OR (fase = 'desistida' AND atualizada_em > NOW() - INTERVAL '10 days') ORDER BY criada_em", ct: ct))).ToList();
                foreach (var id in ids)
                {
                    try { await UmaAsync(id, agora, ct); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        log.LogWarning("[compras.conferencia] ev=compra_falhou compra={Compra} erro={Erro} msg={Msg}", id, ex.GetType().Name, ex.Message);
                    }
                }
                await SemCompraAsync(cx, ct);
                foreach (var id in ids) await CompraSql.SituacaoAsync(cx, id, agora, ct);
            }
            await mensagens.MandarFilaAsync(agora, ct);
        }

        private async Task UmaAsync(Guid id, DateTimeOffset agora, CancellationToken ct)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            var c = (await CompraSql.LerAsync(cx, null, id, ct))!;
            // Quem está comprando agora tem a vez: a próxima volta confere.
            await using (var livre = await db.OpenConnectionAsync(ct))
            {
                var chave = "compra_zippy:" + id.ToString("N");
                if (!await livre.ExecuteScalarAsync<bool>(Cmd("SELECT pg_try_advisory_lock(hashtextextended(@K, 0))", new { K = chave }, ct: ct))) return;
                try
                {
                    if (c.Origem == "demonstracao") { await DemonstracaoAsync(cx, c, agora, ct); return; }
                    if (c.Fase == FaseCompra.Reservada) await ReservadaAsync(cx, c, agora, ct);
                    c = (await CompraSql.LerAsync(cx, null, id, ct))!;
                    if (c.Fase == FaseCompra.Aceita) await AceitaAsync(cx, c, agora, ct);
                    c = (await CompraSql.LerAsync(cx, null, id, ct))!;
                    if (c.DevolucaoPedidaEm != null && c.DevolvidaEm == null) await compras.ConcluirDevolucaoAsync(id);
                    else if (c.Fase == FaseCompra.Liberada) await LiberadaAsync(cx, c, agora, ct);
                    await CobrancasAMaisAsync(cx, c, agora, ct);
                }
                finally { await livre.ExecuteAsync("SELECT pg_advisory_unlock(hashtextextended(@K, 0))", new { K = chave }); }
            }
        }

        // ---------- reserva ----------

        private async Task ReservadaAsync(NpgsqlConnection cx, CompraRowZippy c, DateTimeOffset agora, CancellationToken ct)
        {
            var ha = agora - (c.TentativaEm ?? c.CompradaEm);
            var a = c.IdAssinatura is { } ida ? await AssinaturaSql.PorIdAsync(cx, null, ida, false, ct) : null;
            if (c.Forma == FormasCompra.Cartao && a != null)
            {
                if (c.Tentativa == TentativaCartao.Incerta)
                {
                    foreach (var p in (await assinaturas.CartoesNoMercadoPagoAsync(a.Id, c.TentativaEm, ct)).Where(p => p.Status is "authorized" or "pending").OrderBy(p => p.DateCreated).Take(1))
                        // Gravada, mas sem a resposta aplicada (o servidor caiu entre as duas): aplica agora.
                        if (p.Id == a.MpPreapprovalId) await NaTransacaoAsync(cx, c.Compra, (tx, x) => CompraGanchos.AoResponderCartaoAsync(cx, tx, x, p.Status, ct), ct);
                        else await assinaturaMp.AplicarPreapprovalAsync(p, "conciliador", ct);
                    c = (await CompraSql.LerAsync(cx, null, c.Compra, ct))!;
                    if (c.Tentativa != TentativaCartao.Incerta) return;
                    if (ha >= CompraRegras.EsperaSemResposta)
                        await NaTransacaoAsync(cx, c.Compra, (tx, x) => CompraSql.MudarAsync(cx, tx, x.Compra, "tentativa = 'recusada', motivo = @M",
                            new { M = "Não conseguimos confirmar o cartão. Informe o cartão de novo." }, ct), ct);
                    return;
                }
                if (c.Tentativa == TentativaCartao.EmAnalise && a.MpPreapprovalId != null)
                {
                    var cred = await credenciais.RecebedorZippyAsync(null, ct);
                    var pre = await preapprovals.ObterAsync(cred, a.MpPreapprovalId, ct);
                    if (pre.Status != a.MpPreapprovalStatus) await assinaturaMp.AplicarPreapprovalAsync(pre, "conciliador", ct);
                    if (!c.Gratis) await BuscarCobrancasAsync(cred, a.MpPreapprovalId, ct);
                    c = (await CompraSql.LerAsync(cx, null, c.Compra, ct))!;
                    if (c.Fase != FaseCompra.Reservada) return;
                    if (ha < CompraRegras.PrazoDaAnalise) { if (c.Tentativa == TentativaCartao.EmAnalise) return; }
                    else await compras.DesistirAsync(c.Compra, "O pagamento não foi confirmado a tempo. Tente de novo.");
                }
                // Recusado: a assinatura que ficou no Mercado Pago não pode cobrar mais tarde.
                if (c.Tentativa == TentativaCartao.Recusada && a.MpPreapprovalId != null)
                {
                    a = (await AssinaturaSql.PorIdAsync(cx, null, a.Id, false, ct))!;
                    if (a.MpPreapprovalStatus is "authorized" or "pending") await assinaturas.CancelarCartaoNoMercadoPagoAsync(a.MpPreapprovalId!, ct);
                }
            }
            if (ha < CompraRegras.PrazoDaReserva) return;
            // Pagamento em análise no banco não perde a reserva.
            if (await cx.ExecuteScalarAsync<bool>(Cmd(@"
SELECT EXISTS (SELECT 1 FROM pagamento_intent i JOIN comercial_cobranca k ON k.id = i.origem_ref_id WHERE k.id_assinatura = @A AND i.status = 'processando')", new { A = c.IdAssinatura }, ct: ct))) return;
            await compras.DesistirAsync(c.Compra, c.Forma == FormasCompra.Pix ? "O Pix venceu sem pagamento." : "O prazo para concluir a compra terminou.");
        }

        private async Task AceitaAsync(NpgsqlConnection cx, CompraRowZippy c, DateTimeOffset agora, CancellationToken ct)
        {
            try { await NaTransacaoAsync(cx, c.Compra, (tx, x) => x.Fase == FaseCompra.Aceita ? CompraSql.LiberarAsync(cx, tx, x, ct) : Task.CompletedTask, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "[compras.conferencia] ev=liberar_falhou compra={Compra}", c.Compra);
                if (agora - (c.AceitaEm ?? agora) >= CompraRegras.PrazoParaPreparar)
                    await CompraSql.AlertarAsync(cx, null, c, "paga_sem_loja", "O pagamento está certo, mas a loja ainda não ficou pronta. O sistema tenta de novo sozinho.", ct);
            }
        }

        // ---------- loja liberada ----------

        private async Task LiberadaAsync(NpgsqlConnection cx, CompraRowZippy c, DateTimeOffset agora, CancellationToken ct)
        {
            await GestaoVoltouAsync(cx, c, ct);
            var f = (await CompraSql.FatosAsync(cx, null, c, ct))?.Com(c);
            if (f == null) return;
            await DatasAsync(cx, c, f, agora, ct);

            var a = c.IdAssinatura is { } ida ? await AssinaturaSql.PorIdAsync(cx, null, ida, false, ct) : null;
            // Cobrança do cartão cujo aviso se perdeu, aprovada ou recusada.
            if (a?.MpPreapprovalId != null && f.CobrancaMeio == "cartao_recorrente" && f.CobrancaVence <= agora)
            {
                try { await BuscarCobrancasAsync(await credenciais.RecebedorZippyAsync(null, ct), a.MpPreapprovalId, ct); }
                catch (Exception ex) when (ex is MercadoPagoApiException or PagamentoException) { log.LogWarning("[compras.conferencia] ev=cartao_sem_resposta compra={Compra}", c.Compra); }
            }
            c = (await CompraSql.LerAsync(cx, null, c.Compra, ct))!;
            f = (await CompraSql.FatosAsync(cx, null, c, ct))!.Com(c);
            var cancelada = c.CanceladaEm != null || f.CancelamentoEm != null || f.AssinaturaStatus == StatusAssinatura.Encerrada;

            if (c.PausadaEm == null)
            {
                // Venceu e não pagou: avisa no dia seguinte (o cartão recusado avisa na hora) e pausa depois da tolerância.
                if (f.CobrancaAberta is { } k && f.CobrancaVence is { } vence && f.AssinaturaStatus != StatusAssinatura.Encerrada && FusoComercial.Data(agora) > FusoComercial.Data(vence))
                {
                    await NaTransacaoAsync(cx, c.Compra, (tx, x) => CompraGanchos.AvisarFalhaAsync(cx, tx, x, k, vence, ct), ct);
                    if (CompraRegras.PassouDaTolerancia(vence, agora) && await SemPedidosAbertosAsync(cx, c, FusoComercial.InicioDoDia(CompraRegras.UltimoDia(vence).AddDays(1)), agora, ct))
                        await PausarAsync(cx, c, PausaMotivo.SemPagamento, k, ct);
                }
                var fim = f.AssinaturaStatus == StatusAssinatura.Ativa ? f.PeriodoFim : await FimPagoAsync(cx, c, ct);
                if (c.PausadaEm == null && cancelada && fim <= agora && await SemPedidosAbertosAsync(cx, c, fim!.Value, agora, ct))
                    await PausarAsync(cx, c, PausaMotivo.FimDaAssinatura, null, ct);
            }
            // Pausada e o mês acabou: o cartão não pode seguir cobrando uma loja parada.
            else if (a?.MpPreapprovalStatus is "authorized" or "pending" && a.PeriodoFim <= agora) await assinaturas.CancelarCartaoNoMercadoPagoAsync(a.MpPreapprovalId!, ct);

            // Últimos 5 dias do teste: um aviso por dia, depois das 9h. Quem cancelou não recebe.
            if (!cancelada && c.PausadaEm == null && c.TesteAte is { } t && f.AssinaturaStatus == StatusAssinatura.Pendente && CompraRegras.DiasParaAvisar(t, agora) is { } dias)
            {
                var hoje = FusoComercial.Data(agora);
                var inicio = FusoComercial.InicioDoDia(hoje);
                if (agora >= inicio.AddHours(9))
                    await CompraSql.FilaAsync(cx, null, c.Compra, TiposMensagemZippy.TesteAcabando, $"teste_acabando:{c.Compra:N}:{hoje:yyyyMMdd}",
                        new[] { c.Nome, dias == 1 ? "Falta 1 dia" : $"Faltam {dias} dias", FusoComercial.Data(t).ToString("dd/MM"), Proporcional.Brl(c.Valor) }, inicio.AddHours(21), ct);
            }

            if (!CompraRegras.JaEntrou(f) && agora - (c.LiberadaEm ?? agora) >= TimeSpan.FromHours(24))
                await CompraSql.AlertarAsync(cx, null, c, "sem_entrar", "O acesso está pronto há mais de 24 horas e o cliente ainda não entrou.", ct);
            else if (CompraRegras.JaEntrou(f)) await CompraSql.ResolverAlertaAsync(cx, null, c.Compra, "sem_entrar", ct);
            if (c.PromocaoAte is { } p && !cancelada && FusoComercial.Data(agora) >= p.AddDays(-30))
                await CompraSql.AlertarAsync(cx, null, c, "preco_vence", $"O preço combinado vale até {p:dd/MM/yyyy}. O valor não muda sozinho: decida o que fazer.", ct);
            await ContestacoesAsync(cx, c, agora, ct);
        }

        /// <summary>O último dia pago; sem nada pago, o fim do teste.</summary>
        private static async Task<DateTimeOffset?> FimPagoAsync(NpgsqlConnection cx, CompraRowZippy c, CancellationToken ct) =>
            await cx.ExecuteScalarAsync<DateTimeOffset?>(Cmd(@"
SELECT GREATEST(@T, (SELECT MAX(ci.fim) FROM assinatura_ciclo ci WHERE ci.id_assinatura = @A AND ci.status = 'pago'))", new { T = c.TesteAte, A = c.IdAssinatura }, ct: ct)) ?? c.CanceladaEm;

        /// <summary>Teste, primeira cobrança e fim do teste no painel contam do mesmo dia. Diferença é corrigida sozinha antes de cobrar.</summary>
        private async Task DatasAsync(NpgsqlConnection cx, CompraRowZippy c, FatosDaCompra f, DateTimeOffset agora, CancellationToken ct)
        {
            if (c.TesteAte is not { } t || t <= agora) return;
            if (f.SituacaoLoja == SituacoesComerciais.Teste)
            {
                var mudou = await cx.ExecuteAsync(Cmd("UPDATE estabelecimentos SET teste_termina_em = @T WHERE id = @L AND situacao_comercial = 'teste' AND teste_termina_em IS DISTINCT FROM @T",
                    new { T = t, L = c.EstabelecimentoId }, ct: ct));
                if (mudou > 0) cache.Remove(SituacaoComercialService.CacheKey(c.EstabelecimentoId));
            }
            if (f.AssinaturaStatus == StatusAssinatura.Pendente && f.CobrancaVence is { } v && FusoComercial.Data(v) != FusoComercial.Data(t))
                await NaTransacaoAsync(cx, c.Compra, (tx, x) => CompraSql.MoverPrimeiroCicloAsync(cx, tx, x.IdAssinatura!.Value, FusoComercial.Data(t), ct), ct);
        }

        /// <summary>A Gestão desbloqueou à mão: respeita, e a mesma causa não pausa de novo.</summary>
        private async Task GestaoVoltouAsync(NpgsqlConnection cx, CompraRowZippy c, CancellationToken ct)
        {
            if (c.PausadaEm == null) return;
            await NaTransacaoAsync(cx, c.Compra, async (tx, x) =>
            {
                var situacao = await cx.ExecuteScalarAsync<string?>(Cmd("SELECT situacao_comercial FROM estabelecimentos WHERE id = @L", new { L = x.EstabelecimentoId }, tx, ct));
                if (x.PausadaEm == null || situacao == SituacoesComerciais.Bloqueado) return;
                await CompraSql.MudarAsync(cx, tx, x.Compra, "pausada_em = NULL, pausa_motivo = NULL, pausa_dispensada = @D, contestada_em = CASE WHEN pausa_motivo = 'contestacao' THEN NULL ELSE contestada_em END",
                    new { D = CompraSql.ChaveDaPausa(x, x.PausaMotivo ?? "", x.FalhaCobranca) }, ct);
            }, ct);
            var nova = (await CompraSql.LerAsync(cx, null, c.Compra, ct))!;
            (c.PausadaEm, c.PausaMotivo, c.PausaDispensada, c.ContestadaEm) = (nova.PausadaEm, nova.PausaMotivo, nova.PausaDispensada, nova.ContestadaEm);
        }

        /// <summary>Pedido em andamento termina antes da pausa. Um pedido esquecido não segura a pausa por mais de 6 horas.</summary>
        private static async Task<bool> SemPedidosAbertosAsync(NpgsqlConnection cx, CompraRowZippy c, DateTimeOffset desde, DateTimeOffset agora, CancellationToken ct) =>
            agora - desde >= CompraRegras.EsperaPedidosAbertos || !await cx.ExecuteScalarAsync<bool>(Cmd(
                "SELECT EXISTS (SELECT 1 FROM pedido WHERE id_estabelecimento = @L AND status_pedido NOT IN (3, 4, 6, 7))", new { L = c.EstabelecimentoId }, ct: ct));

        private async Task PausarAsync(NpgsqlConnection cx, CompraRowZippy c, string motivo, Guid? cobranca, CancellationToken ct)
        {
            await NaTransacaoAsync(cx, c.Compra, async (tx, x) =>
            {
                // Pago entre a leitura e agora: não pausa.
                if (motivo == PausaMotivo.SemPagamento && !await cx.ExecuteScalarAsync<bool>(Cmd(
                    "SELECT EXISTS (SELECT 1 FROM comercial_cobranca WHERE id = @K AND status IN ('aberta', 'processando'))", new { K = cobranca }, tx, ct))) return;
                if (await CompraSql.PausarAsync(cx, tx, x, motivo, cobranca, ct)) (c.PausadaEm, c.PausaMotivo) = (x.PausadaEm, x.PausaMotivo);
            }, ct);
            cache.Remove(SituacaoComercialService.CacheKey(c.EstabelecimentoId));
        }

        private async Task DemonstracaoAsync(NpgsqlConnection cx, CompraRowZippy c, DateTimeOffset agora, CancellationToken ct)
        {
            await GestaoVoltouAsync(cx, c, ct);
            if (c.DemonstracaoCompra != null || c.PausadaEm != null || c.DemonstracaoAte is not { } fim || fim > agora) return;
            // Comprou antes de o site criar loja: a cobrança dele corre fora da Gestão. Quem decide é o dono, a loja não pausa sozinha.
            if (c.Forma != null)
            {
                await CompraSql.AlertarAsync(cx, null, c, "compra_antiga", "O teste desta loja acabou, e a cobrança dela é a da compra antiga, fora da Gestão. Confira em Vendas se o pagamento entrou e passe a loja para a assinatura da Gestão.", ct);
                return;
            }
            if (await SemPedidosAbertosAsync(cx, c, fim, agora, ct)) await PausarAsync(cx, c, PausaMotivo.DemonstracaoVencida, null, ct);
        }

        // ---------- Mercado Pago ----------

        private async Task BuscarCobrancasAsync(CredencialRecebedora cred, string preapproval, CancellationToken ct)
        {
            foreach (var ap in (await preapprovals.ListarCobrancasAsync(cred, preapproval, ct)).OrderBy(x => x.DebitDate))
                if (ap.Payment?.Status is "approved" or "rejected" || ap.Status == "recycling") await assinaturaMp.AplicarCobrancaRecorrenteAsync(cred, ap, "conciliador", ct);
        }

        /// <summary>Contestação de cobrança feita pelo próprio Mercado Pago: pergunta uma vez por dia, por 120 dias.</summary>
        private async Task ContestacoesAsync(NpgsqlConnection cx, CompraRowZippy c, DateTimeOffset agora, CancellationToken ct)
        {
            if (c.ContestadaEm != null || agora - (c.PagamentoConferidoEm ?? DateTimeOffset.MinValue) < TimeSpan.FromHours(24)) return;
            var pagos = (await cx.QueryAsync<long>(Cmd(@"
SELECT mp_payment_id FROM comercial_cobranca WHERE id_assinatura = @A AND status = 'paga' AND pago_via = 'mp_recorrente' AND mp_payment_id IS NOT NULL AND pago_em > @D",
                new { A = c.IdAssinatura, D = agora.AddDays(-120) }, ct: ct))).ToList();
            if (pagos.Count == 0) return;
            try
            {
                var cred = await credenciais.RecebedorZippyAsync(null, ct);
                foreach (var p in pagos)
                    if ((await mp.ObterPagamentoAsync(cred, p, ct)).Status is "charged_back" or "in_mediation"
                        && c.PausaDispensada != PausaMotivo.Contestacao)
                    {
                        await NaTransacaoAsync(cx, c.Compra, (tx, x) => CompraGanchos.AoContestarAsync(cx, tx, x.IdAssinatura, ct), ct);
                        cache.Remove(SituacaoComercialService.CacheKey(c.EstabelecimentoId));
                        break;
                    }
                await cx.ExecuteAsync(Cmd("UPDATE compra_zippy SET pagamento_conferido_em = @N WHERE compra = @C", new { N = agora, C = c.Compra }, ct: ct));
            }
            catch (Exception ex) when (ex is MercadoPagoApiException or PagamentoException) { log.LogWarning("[compras.conferencia] ev=contestacao_sem_resposta compra={Compra}", c.Compra); }
        }

        /// <summary>Duas assinaturas no cartão para a mesma compra: a que sobrou é cancelada. Dinheiro a mais: o dono decide.</summary>
        private async Task CobrancasAMaisAsync(NpgsqlConnection cx, CompraRowZippy c, DateTimeOffset agora, CancellationToken ct)
        {
            if (await cx.ExecuteScalarAsync<bool>(Cmd(@"
SELECT EXISTS (SELECT 1 FROM comercial_cobranca k JOIN assinatura a ON a.id = k.id_assinatura WHERE a.id_estabelecimento = @L AND k.valor_excedente > 0)", new { L = c.EstabelecimentoId }, ct: ct)))
                await CompraSql.AlertarAsync(cx, null, c, "cobranca_a_mais", "Entrou um pagamento a mais desta compra. Confira e devolva em Cobranças.", ct);
            if (c.IdAssinatura is not { } ida || c.Tentativa == TentativaCartao.Incerta) return;
            var a = await AssinaturaSql.PorIdAsync(cx, null, ida, false, ct);
            var mexeu = new[] { c.TentativaEm, a?.RenovacaoAutorizadaEm, c.CanceladaEm }.Max();
            if (a == null || mexeu == null || agora - mexeu > TimeSpan.FromHours(24) || agora - mexeu < TimeSpan.FromMinutes(2)) return;
            foreach (var p in (await assinaturas.CartoesNoMercadoPagoAsync(a.Id, null, ct)).Where(p => p.Id != a.MpPreapprovalId && p.Status is "authorized" or "pending"))
            {
                if (p.Id == a.MpPreapprovalId) continue;
                await assinaturas.CancelarCartaoNoMercadoPagoAsync(p.Id, ct);
                await CompraSql.AlertarAsync(cx, null, c, "cartao_repetido", "Havia uma segunda cobrança automática para esta compra. Ela foi cancelada; confira se algo foi cobrado.", ct);
            }
        }

        private static Task SemCompraAsync(NpgsqlConnection cx, CancellationToken ct) => cx.ExecuteAsync(Cmd(@"
INSERT INTO compra_zippy_alerta (compra, estabelecimento_id, tipo, texto)
SELECT o.id, k.estabelecimento_id, 'loja_sem_compra', 'Esta loja diz que veio do site, mas não há compra ligada a ela.'
  FROM crm_oportunidade o JOIN crm_contrato k ON k.id_oportunidade = o.id
 WHERE o.origem = @Origem AND NOT EXISTS (SELECT 1 FROM compra_zippy c WHERE c.oportunidade_id = o.id)
ON CONFLICT (compra, tipo) WHERE resolvido_em IS NULL DO NOTHING", new { Origem = CriacaoDeLoja.OrigemDaFicha }, ct: ct));

        private static async Task NaTransacaoAsync(NpgsqlConnection cx, Guid compra, Func<NpgsqlTransaction, CompraRowZippy, Task> acao, CancellationToken ct)
        {
            await using var tx = await cx.BeginTransactionAsync(ct);
            if (await CompraSql.TravarAsync(cx, tx, compra, ct) is { } c) await acao(tx, c);
            await tx.CommitAsync(ct);
        }
    }

    public sealed class ConferenciaWorker(IServiceScopeFactory scopes, NpgsqlDataSource db, ILogger<ConferenciaWorker> log) : BackgroundService
    {
        private const long Trava = 75442360;

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(70), ct); } catch (OperationCanceledException) { return; }
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var cx = await db.OpenConnectionAsync(ct);
                    if (await cx.ExecuteScalarAsync<bool>("SELECT pg_try_advisory_lock(@T)", new { T = Trava }))
                        try
                        {
                            using var escopo = scopes.CreateScope();
                            await escopo.ServiceProvider.GetRequiredService<CompraConferencia>().RodarAsync(DateTimeOffset.UtcNow, ct);
                        }
                        finally { await cx.ExecuteAsync("SELECT pg_advisory_unlock(@T)", new { T = Trava }); }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex) { log.LogWarning("[compras.conferencia] ev=volta_falhou erro={Erro} msg={Msg}", ex.GetType().Name, ex.Message); }
                try { await Task.Delay(TimeSpan.FromMinutes(5), ct); } catch (OperationCanceledException) { break; }
            }
        }
    }
}
