using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Automation.Helpers;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.ComprasZippy
{
    public interface ICompraZippyService
    {
        Task<CompraZippyConfigDto> ConfigAsync(CancellationToken ct = default);
        Task<SituacaoCompraDto> IniciarAsync(CriarCompraZippyRequest r, CancellationToken ct = default);
        Task<SituacaoCompraDto> SituacaoAsync(Guid compra, CancellationToken ct = default);
        Task<IReadOnlyList<SituacaoCompraDto>> MudancasAsync(DateTimeOffset desde, CancellationToken ct = default);
        Task<SituacaoCompraDto> ContatoAsync(Guid compra, ContatoCompraRequest r, CancellationToken ct = default);
        /// <summary>Loja de quem comprou antes de o site criar loja: troca o e-mail de entrada enquanto ninguém entrou nela.</summary>
        Task EmailDaCompraAntigaAsync(Guid compra, string email, CancellationToken ct = default);
        Task<EntrarCompraDto> EntrarAsync(Guid compra, CancellationToken ct = default);
        Task<SituacaoCompraDto> CartaoAsync(Guid compra, CartaoCompraRequest r, CancellationToken ct = default);
        Task<SituacaoCompraDto> CancelarAsync(Guid compra, CancellationToken ct = default);
        Task<SituacaoCompraDto> VoltarAsync(Guid compra, CartaoCompraRequest? r, CancellationToken ct = default);
        Task<SituacaoCompraDto> DevolverAsync(Guid compra, CancellationToken ct = default);
        Task<IReadOnlyList<LojaAConfirmarDto>> LojasAConfirmarAsync(int usuarioId, CancellationToken ct = default);
        Task<LojaConfirmadaDto> ConfirmarAsync(Guid compra, int usuarioId, CancellationToken ct = default);
        Task<IReadOnlyList<AlertaCompraDto>> AlertasAsync(CancellationToken ct = default);
    }

    public sealed class CompraZippyService(NpgsqlDataSource db, CriacaoDeLoja criacao, IAssinaturaService assinaturas, IMercadoPagoCredencialResolver credenciais,
        IMercadoPagoClient mp, IPagamentoEstornoService estornos, CompraAcesso acesso, IMemoryCache cache, IOptions<ComprasZippyOptions> opcoes,
        IChaveDasVendas chave, ILogger<CompraZippyService> log) : ICompraZippyService
    {
        private ComprasZippyOptions Op => opcoes.Value;
        private static CommandDefinition Cmd(string sql, object? p = null, NpgsqlTransaction? tx = null, CancellationToken ct = default) => new(sql, p, tx, cancellationToken: ct);
        private static PagamentoException NaoAchou() => PagamentoException.NaoEncontrado("Compra não encontrada.");

        public async Task<CompraZippyConfigDto> ConfigAsync(CancellationToken ct = default)
        {
            CredencialRecebedora? cred = null;
            try { cred = await credenciais.RecebedorZippyAsync(null, ct); } catch (PagamentoException) { }
            var pronta = await chave.LigadaAsync(ct) && !string.IsNullOrWhiteSpace(cred?.PublicKey);
            return new(pronta, cred?.PublicKey, cred?.Ambiente ?? Ambientes.Sandbox, Op.Preco, Op.DiasDeTeste, Op.MesesDePromocao, pronta, pronta);
        }

        // ---------- comprar ----------

        public Task<SituacaoCompraDto> IniciarAsync(CriarCompraZippyRequest r, CancellationToken ct = default)
        {
            var forma = (r.Forma ?? string.Empty).Trim().ToLowerInvariant();
            if (forma is not (FormasCompra.Cartao or FormasCompra.Pix)) throw PagamentoException.Invalida("Escolha cartão ou Pix.", "forma");
            if (forma == FormasCompra.Cartao) ExigirCartao(r.Cartao, r.AutorizoRenovacao);
            return SozinhoAsync(r.Compra, async () =>
            {
                // Daqui em diante, quem chamou pode desistir de esperar: a compra segue até o fim.
                var c = await criacao.CriarDaCompraAsync(new DadosDaCompra(r.Compra, forma, r.Nome ?? "", r.Whatsapp ?? "", r.Email ?? "", r.Gratis, r.Demonstracao));
                if (c.Origem != "compra") throw NaoAchou();
                if (c.Fase is FaseCompra.Liberada or FaseCompra.Aceita or FaseCompra.Devolvida || Analisando(c)) return;
                await PrepararTentativaAsync(c.Compra, forma, r.Gratis);
                if (forma == FormasCompra.Pix) await PixAsync(c.Compra);
                else await TentarCartaoAsync(c.Compra, r.Cartao!, r.AutorizoRenovacao);
            }, ct);
        }

        private static void ExigirCartao(CartaoCheckoutRequest? k, bool autorizo)
        {
            if (!autorizo) throw PagamentoException.Regra(AssinaturaCodigos.RenovacaoSemAutorizacao, "Confirme que autoriza a cobrança automática todo mês.");
            if (string.IsNullOrWhiteSpace(k?.Token)) throw PagamentoException.Invalida("Dados do cartão obrigatórios.", "cartao.token");
            if (k.Pagador?.Email?.Contains('@') != true) throw PagamentoException.Invalida("E-mail do titular obrigatório.", "cartao.pagador.email");
        }

        private static bool Analisando(CompraRowZippy c)
        {
            var ha = DateTimeOffset.UtcNow - (c.TentativaEm ?? DateTimeOffset.MinValue);
            return c.Fase == FaseCompra.Reservada && c.Forma == FormasCompra.Cartao
                && (c.Tentativa == TentativaCartao.EmAnalise && ha < CompraRegras.PrazoDaAnalise || c.Tentativa == TentativaCartao.Incerta && ha < CompraRegras.EsperaSemResposta);
        }

        /// <summary>Nova tentativa na mesma loja: as datas contam de hoje e, se a reserva tinha vencido, ela reabre.</summary>
        private async Task PrepararTentativaAsync(Guid compra, string forma, bool gratis)
        {
            var ligada = await chave.LigadaAsync();
            await using var cx = await db.OpenConnectionAsync();
            await using var tx = await cx.BeginTransactionAsync();
            // Duas compras diferentes do mesmo contato, ao mesmo tempo: a segunda espera e vê a tentativa da primeira.
            if (await CompraSql.LerAsync(cx, tx, compra, default) is { } antes) await CriacaoDeLoja.TravarContatosAsync(cx, tx, compra, antes.Whatsapp, antes.Email.ToLowerInvariant(), default);
            var c = await CompraSql.TravarAsync(cx, tx, compra, default) ?? throw NaoAchou();
            if (c.Fase is not (FaseCompra.Reservada or FaseCompra.Desistida)) throw PagamentoException.Estado("Esta compra já foi concluída.");
            if (!ligada) throw new PagamentoException(CompraCodigos.Desligado, 503, "As vendas estão desligadas no momento.");
            gratis = gratis && forma == FormasCompra.Cartao;
            await CriacaoDeLoja.ExigirPodeComprarAsync(cx, tx, compra, c.Whatsapp, c.Email.ToLowerInvariant(), gratis, default);
            var agora = DateTimeOffset.UtcNow;
            c.Gratis = gratis;
            if (c.Fase == FaseCompra.Desistida)
            {
                var inicio = FusoComercial.Data(gratis ? CompraRegras.FimDoTeste(agora, Op.DiasDeTeste) : agora);
                c.IdAssinatura = await criacao.CriarAssinaturaAsync(cx, tx, c.EstabelecimentoId, inicio, default);
            }
            await CompraSql.MudarAsync(cx, tx, compra, @"fase = 'reservada', forma = @F, gratis = @G, id_assinatura = @A, valor = @V, motivo = NULL,
 tentativa = CASE WHEN @F = 'cartao' THEN 'incerta' END, tentativa_em = NOW(),
 escondida = (veio_da_demonstracao IS NULL)", new { F = forma, G = gratis, A = c.IdAssinatura, V = Op.Preco }, default);
            await cx.ExecuteAsync(Cmd("UPDATE assinatura SET preco = @V WHERE id = @A AND preco <> @V", new { V = Op.Preco, A = c.IdAssinatura }, tx));
            await CompraSql.AcertarDatasAsync(cx, tx, c, agora, Op.DiasDeTeste, default);
            await tx.CommitAsync();
        }

        private async Task PixAsync(Guid compra)
        {
            await using var cx = await db.OpenConnectionAsync();
            var c = (await CompraSql.LerAsync(cx, null, compra, default))!;
            var a = (await AssinaturaSql.PorIdAsync(cx, null, c.IdAssinatura!.Value, false, default))!;
            // O cartão recusado antes não pode cobrar depois de a pessoa escolher Pix.
            if (a.MpPreapprovalId != null && a.MpPreapprovalStatus is "authorized" or "pending") await assinaturas.CancelarCartaoNoMercadoPagoAsync(a.MpPreapprovalId!);
            await cx.ExecuteAsync(Cmd("UPDATE comercial_cobranca SET status = 'aberta', meio = NULL WHERE id_assinatura = @A AND status = 'processando' AND meio = 'cartao_recorrente'", new { A = a.Id }));
            var cobranca = await cx.ExecuteScalarAsync<Guid>(Cmd("SELECT id FROM comercial_cobranca WHERE id_assinatura = @A AND tipo = 'ciclo' AND status IN ('aberta', 'processando') ORDER BY vencimento LIMIT 1", new { A = a.Id }));
            await assinaturas.PagarAsync(c.EstabelecimentoId, cobranca, new PagarCobrancaRequest { Metodo = MetodosPagamento.Pix }, null);
        }

        private async Task TentarCartaoAsync(Guid compra, CartaoCheckoutRequest k, bool autorizo)
        {
            Guid assinatura;
            await using (var cx = await db.OpenConnectionAsync())
            {
                // Gravado antes de falar com o Mercado Pago: se o servidor cair no meio, sabemos que falta conferir.
                await using var tx = await cx.BeginTransactionAsync();
                var c = await CompraSql.TravarAsync(cx, tx, compra, default) ?? throw NaoAchou();
                await CompraSql.MudarAsync(cx, tx, compra, "tentativa = 'incerta', tentativa_em = NOW(), autorizada_em = NOW(), motivo = NULL", new { }, default);
                await tx.CommitAsync();
                assinatura = c.IdAssinatura!.Value;
            }
            string? status;
            try { status = await assinaturas.LigarCartaoDaCompraAsync(assinatura, k, autorizo); }
            catch (PagamentoException ex) when (ex.Codigo == PagamentoCodigos.CartaoRecusado) { status = "recusado"; }
            catch (PagamentoException ex) when (ex.Codigo == PagamentoCodigos.MercadoPagoIndisponivel)
            {
                log.LogWarning("[compras] ev=cartao_sem_resposta compra={Compra}", compra);
                return;
            }
            await using (var cx = await db.OpenConnectionAsync())
            {
                await using var tx = await cx.BeginTransactionAsync();
                var c = (await CompraSql.TravarAsync(cx, tx, compra, default))!;
                await CompraGanchos.AoResponderCartaoAsync(cx, tx, c, status, default);
                await tx.CommitAsync();
                Limpar(c);
            }
        }

        public Task<SituacaoCompraDto> CartaoAsync(Guid compra, CartaoCompraRequest r, CancellationToken ct = default)
        {
            ExigirCartao(r.Cartao, r.AutorizoRenovacao);
            return SozinhoAsync(compra, async () =>
            {
                var c = await LerAsync(compra);
                if (c.Fase is FaseCompra.Reservada or FaseCompra.Desistida)
                {
                    if (Analisando(c)) throw PagamentoException.Estado("O pagamento ainda está em análise. Aguarde a resposta.", EstadoCompra.EmAnalise);
                    await PrepararTentativaAsync(compra, FormasCompra.Cartao, c.Gratis);
                    await TentarCartaoAsync(compra, r.Cartao!, r.AutorizoRenovacao);
                    return;
                }
                await using var cx = await db.OpenConnectionAsync();
                var a = c.IdAssinatura is { } id ? await AssinaturaSql.PorIdAsync(cx, null, id, false, default) : null;
                if (c.Fase != FaseCompra.Liberada || c.DevolucaoPedidaEm != null || c.ContestadaEm != null) throw PagamentoException.Estado("Não dá para trocar o cartão desta compra.");
                if (a is not { Viva: true, CancelamentoSolicitadoEm: null }) throw PagamentoException.Estado("A assinatura foi cancelada. Escolha voltar para continuar.");
                await assinaturas.LigarCartaoDaCompraAsync(a.Id, r.Cartao, r.AutorizoRenovacao);
                await cx.ExecuteAsync(Cmd("UPDATE compra_zippy SET forma = 'cartao', falha_cobranca = NULL, falha_em = NULL, atualizada_em = clock_timestamp() WHERE compra = @C", new { C = compra }));
            }, ct);
        }

        // ---------- cancelar, voltar, devolver ----------

        public Task<SituacaoCompraDto> CancelarAsync(Guid compra, CancellationToken ct = default) => SozinhoAsync(compra, async () =>
        {
            var c = await LerAsync(compra);
            if (c.Fase is FaseCompra.Desistida or FaseCompra.Devolvida || c.CanceladaEm != null || c.DevolucaoPedidaEm != null) return;
            if (c.Fase == FaseCompra.Reservada) { await DesistirAsync(compra, "A compra foi cancelada."); return; }
            await using var cx = await db.OpenConnectionAsync();
            var a = await AssinaturaSql.VivaAsync(cx, null, c.EstabelecimentoId, false, default);
            // No teste, encerra a cobrança já e a loja segue até o último dia; paga, vale até o fim do período.
            if (a is { CancelamentoSolicitadoEm: null }) await assinaturas.CancelarAsync(c.EstabelecimentoId, new CancelarRequest { Motivo = "Cancelada pelo cliente na página da compra" }, null);
            await using var tx = await cx.BeginTransactionAsync();
            await CompraSql.MudarAsync(cx, tx, compra, "cancelada_em = COALESCE(cancelada_em, NOW())", new { }, default);
            await cx.ExecuteAsync(Cmd("UPDATE compra_zippy_mensagem SET estado = 'vencida' WHERE compra = @C AND tipo = 'teste_acabando' AND estado = 'pendente'", new { C = compra }, tx));
            await tx.CommitAsync();
        }, ct);

        /// <summary>A reserva termina: nada é cobrado e ninguém ganha acesso. A mesma compra pode tentar de novo.</summary>
        public async Task DesistirAsync(Guid compra, string motivo)
        {
            await using var cx = await db.OpenConnectionAsync();
            string? preapproval = null;
            await using (var tx = await cx.BeginTransactionAsync())
            {
                var c = await CompraSql.TravarAsync(cx, tx, compra, default);
                if (c == null || c.Fase != FaseCompra.Reservada) return;
                var a = await AssinaturaSql.PorIdAsync(cx, tx, c.IdAssinatura!.Value, true, default);
                if (a is { Viva: true })
                {
                    preapproval = a.MpPreapprovalStatus is "authorized" or "pending" or "paused" ? a.MpPreapprovalId : null;
                    await AssinaturaOperacoes.EncerrarAgoraAsync(cx, tx, a, Encerramentos.AntesDoPagamento, motivo, null, DateTimeOffset.UtcNow, default);
                    // A fatura de uma reserva nunca vira dívida, nem a que passou do dia.
                    foreach (var k in (await cx.QueryAsync<Guid>(Cmd("SELECT id FROM comercial_cobranca WHERE id_assinatura = @A AND status IN ('aberta', 'processando')", new { A = a.Id }, tx))).ToList())
                        await AssinaturaOperacoes.CancelarCobrancaAsync(cx, tx, (await AssinaturaSql.CobrancaAsync(cx, tx, k, true, default))!, MotivosCancelamentoCobranca.AssinaturaCancelada, null, default);
                }
                await CompraSql.MudarAsync(cx, tx, compra, "fase = 'desistida', motivo = @M, tentativa = NULL", new { M = motivo }, default);
                await tx.CommitAsync();
            }
            if (preapproval != null) await assinaturas.CancelarCartaoNoMercadoPagoAsync(preapproval);
        }

        public Task<SituacaoCompraDto> VoltarAsync(Guid compra, CartaoCompraRequest? r, CancellationToken ct = default)
        {
            var comCartao = !string.IsNullOrWhiteSpace(r?.Cartao?.Token);
            if (comCartao) ExigirCartao(r!.Cartao, r.AutorizoRenovacao);
            return SozinhoAsync(compra, async () =>
            {
                if (!await chave.LigadaAsync()) throw new PagamentoException(CompraCodigos.Desligado, 503, "As vendas estão desligadas no momento.");
                Guid assinatura;
                await using (var cx = await db.OpenConnectionAsync())
                {
                    await using var tx = await cx.BeginTransactionAsync();
                    var c = await CompraSql.TravarAsync(cx, tx, compra, default) ?? throw NaoAchou();
                    if (c.Fase != FaseCompra.Liberada || c.DevolucaoPedidaEm != null || c.ContestadaEm != null) throw PagamentoException.Estado("Esta compra não pode voltar. Faça uma compra nova.");
                    var a = await AssinaturaSql.PorIdAsync(cx, tx, c.IdAssinatura!.Value, true, default);
                    var agora = DateTimeOffset.UtcNow;
                    if (a is { Viva: true, CancelamentoSolicitadoEm: null }) return; // já voltou
                    if (a is { Viva: true } && a.PeriodoFim > agora) await AssinaturaOperacoes.RetomarAsync(cx, tx, a, null, agora, default);
                    else
                    {
                        if (a is { Viva: true }) await AssinaturaOperacoes.EncerrarAgoraAsync(cx, tx, a, Encerramentos.AntesDoPagamento, null, null, agora, default);
                        // Antes do fim do teste, a data continua a mesma. Depois, o mês novo começa hoje.
                        var inicio = c.TesteAte > agora ? c.TesteAte.Value : agora;
                        c.IdAssinatura = await criacao.CriarAssinaturaAsync(cx, tx, c.EstabelecimentoId, FusoComercial.Data(inicio), default);
                    }
                    await CompraSql.MudarAsync(cx, tx, compra, @"cancelada_em = NULL, id_assinatura = @A, falha_em = NULL, falha_cobranca = NULL,
 pausa_motivo = CASE WHEN pausa_motivo = 'fim_da_assinatura' THEN 'sem_pagamento' ELSE pausa_motivo END", new { A = c.IdAssinatura }, default);
                    await tx.CommitAsync();
                    assinatura = c.IdAssinatura!.Value;
                    Limpar(c);
                }
                // Sem cartão, a fatura fica aberta para pagar com Pix ou cartão no painel.
                if (comCartao) await assinaturas.LigarCartaoDaCompraAsync(assinatura, r!.Cartao, r.AutorizoRenovacao);
            }, ct);
        }

        public Task<SituacaoCompraDto> DevolverAsync(Guid compra, CancellationToken ct = default) => SozinhoAsync(compra, async () =>
        {
            string? preapproval = null;
            await using (var cx = await db.OpenConnectionAsync())
            {
                await using var tx = await cx.BeginTransactionAsync();
                var c = await CompraSql.TravarAsync(cx, tx, compra, default) ?? throw NaoAchou();
                if (c.Fase == FaseCompra.Devolvida || c.DevolucaoPedidaEm != null) return;
                if (c.Fase != FaseCompra.Liberada) throw PagamentoException.Estado("Não há pagamento para devolver.");
                if (c.ContestadaEm != null) throw PagamentoException.Estado("O pagamento foi contestado no banco. A devolução é por lá.");
                var primeiro = await cx.ExecuteScalarAsync<DateTimeOffset?>(Cmd(@"
SELECT MIN(k.pago_em) FROM comercial_cobranca k WHERE k.id_estabelecimento = @L AND k.tipo = 'ciclo' AND k.status = 'paga' AND k.valor_pago > 0", new { L = c.EstabelecimentoId }, tx))
                    ?? throw new PagamentoException(CompraCodigos.NadaPago, 409, "Nada foi cobrado ainda. Você pode cancelar sem pagar.");
                if (FusoComercial.Data(DateTimeOffset.UtcNow) > FusoComercial.Data(primeiro).AddDays(CompraRegras.DiasParaDevolver))
                    throw new PagamentoException(CompraCodigos.ForaDoPrazo, 409, "O prazo de 7 dias para devolver já passou. Você pode cancelar a renovação.");
                var a = await AssinaturaSql.PorIdAsync(cx, tx, c.IdAssinatura!.Value, true, default);
                if (a is { Viva: true })
                {
                    preapproval = a.MpPreapprovalStatus is "authorized" or "pending" or "paused" ? a.MpPreapprovalId : null;
                    await AssinaturaOperacoes.EncerrarAgoraAsync(cx, tx, a, Encerramentos.AntesDoPagamento, "Devolução pedida pelo cliente", null, DateTimeOffset.UtcNow, default);
                }
                await CompraSql.MudarAsync(cx, tx, compra, "devolucao_pedida_em = NOW(), cancelada_em = COALESCE(cancelada_em, NOW())", new { }, default);
                c.DevolucaoPedidaEm = DateTimeOffset.UtcNow;
                if (!await CompraSql.PausarAsync(cx, tx, c, PausaMotivo.Devolucao, null, default) && c.PausadaEm != null)
                    await CompraSql.MudarAsync(cx, tx, compra, "pausa_motivo = 'devolucao'", new { }, default);
                await PagamentoAuditoria.RegistrarAsync(cx, tx, c.EstabelecimentoId, "compra_zippy", compra.ToString(), "devolucao_pedida", "sistema", null, new { por = "cliente" }, default);
                await tx.CommitAsync();
                Limpar(c);
            }
            if (preapproval != null) await assinaturas.CancelarCartaoNoMercadoPagoAsync(preapproval);
            await ConcluirDevolucaoAsync(compra);
        }, ct);

        /// <summary>Devolve o que foi pago. Sem resposta, a conferência repete com a mesma chave: nunca devolve duas vezes.</summary>
        public async Task ConcluirDevolucaoAsync(Guid compra)
        {
            await using var cx = await db.OpenConnectionAsync();
            var c = await CompraSql.LerAsync(cx, null, compra, default);
            if (c is not { DevolucaoPedidaEm: not null, DevolvidaEm: null }) return;
            var pagas = (await cx.QueryAsync<CobrancaRow>(Cmd($@"
SELECT {AssinaturaSql.ColunasCobranca} FROM comercial_cobranca WHERE id_estabelecimento = @L AND tipo = 'ciclo' AND status = 'paga' AND valor_pago > 0", new { L = c.EstabelecimentoId }))).ToList();
            try
            {
                foreach (var k in pagas)
                {
                    var chave = $"devolver:{compra:N}:{k.Id:N}";
                    if (k.PagoVia == "mp_recorrente" && k.MpPaymentId is { } pagamento)
                    {
                        var cred = await credenciais.RecebedorZippyAsync(null);
                        // Já devolvido (a resposta anterior se perdeu): não pede de novo.
                        if ((await mp.ObterPagamentoAsync(cred, pagamento)).Status != "refunded") await mp.EstornarAsync(cred, pagamento, null, chave);
                    }
                    else if (k.IdIntentAtual is { } intent && k.PagoVia is "mercadopago")
                    {
                        if (await cx.ExecuteScalarAsync<string?>(Cmd("SELECT status FROM pagamento_intent WHERE id = @I", new { I = intent })) != StatusIntent.Estornado)
                            await estornos.EstornarAsync(new EstornoRequest { IntentId = intent, IdEstabelecimento = c.EstabelecimentoId, Motivo = "Devolução em 7 dias", IdempotencyKey = chave });
                    }
                    else
                    {
                        await CompraSql.AlertarAsync(cx, null, c, "devolucao_manual", "O cliente pediu devolução, mas o pagamento foi registrado à mão. Devolva por fora.", default);
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is MercadoPagoApiException or PagamentoException)
            {
                log.LogWarning("[compras] ev=devolucao_pendente compra={Compra} erro={Erro}", compra, ex.GetType().Name);
                await CompraSql.AlertarAsync(cx, null, c, "devolucao_pendente", "A devolução ainda não foi concluída. O sistema tenta de novo sozinho.", default);
                return;
            }
            await using var tx = await cx.BeginTransactionAsync();
            c = (await CompraSql.TravarAsync(cx, tx, compra, default))!;
            await CompraSql.MudarAsync(cx, tx, compra, "fase = 'devolvida', devolvida_em = NOW()", new { }, default);
            await CompraSql.ResolverAlertaAsync(cx, tx, compra, "devolucao_pendente", default);
            await PagamentoAuditoria.RegistrarAsync(cx, tx, c.EstabelecimentoId, "compra_zippy", compra.ToString(), "devolvida", "sistema", null, new { valor = pagas.Sum(k => k.ValorPago) }, default);
            await tx.CommitAsync();
        }

        // ---------- acesso ----------

        public async Task<EntrarCompraDto> EntrarAsync(Guid compra, CancellationToken ct = default)
        {
            var c = await LerAsync(compra);
            if (c.Fase != FaseCompra.Liberada) throw PagamentoException.Estado("O acesso ainda não está pronto.", c.Fase);
            var url = await acesso.UrlAsync(c, ct);
            await using var cx = await db.OpenConnectionAsync(ct);
            await cx.ExecuteAsync(Cmd("UPDATE compra_zippy SET acesso_enviado_em = NOW(), atualizada_em = clock_timestamp() WHERE compra = @C AND acesso_enviado_em IS NULL", new { C = compra }, ct: ct));
            return url;
        }

        public Task<SituacaoCompraDto> ContatoAsync(Guid compra, ContatoCompraRequest r, CancellationToken ct = default) => SozinhoAsync(compra, () => MudarContatoAsync(compra, r), ct);

        public Task EmailDaCompraAntigaAsync(Guid compra, string email, CancellationToken ct = default) => MudarContatoAsync(compra, new() { Email = email });

        // A linha da compra fica travada até o fim: dois pedidos ao mesmo tempo entram em fila.
        private async Task MudarContatoAsync(Guid compra, ContatoCompraRequest r)
        {
            await using var cx = await db.OpenConnectionAsync();
            await using var tx = await cx.BeginTransactionAsync();
            var c = await CompraSql.TravarAsync(cx, tx, compra, default) ?? throw NaoAchou();
            var zap = string.IsNullOrWhiteSpace(r.Whatsapp) ? c.Whatsapp : CompraRegras.Whatsapp(r.Whatsapp);
            var email = string.IsNullOrWhiteSpace(r.Email) ? c.Email : CompraRegras.Email(r.Email);
            if (zap == c.Whatsapp && email == c.Email) return;
            var pendente = await cx.ExecuteScalarAsync<bool>(Cmd("SELECT COALESCE((SELECT senha_pendente FROM usuario WHERE id = @U FOR UPDATE), FALSE)", new { U = c.IdUsuario }, tx));
            if (c.UsuarioExistente ? c.ConfirmadaEm != null : !pendente)
                throw new PagamentoException(CompraCodigos.JaEntrou, 409, "O acesso já foi criado. Mude os dados dentro do painel.");
            var tel = TelefoneHelper.ToE164(zap);
            var dono = c.IdUsuario;
            var existente = c.UsuarioExistente;
            if (email != c.Email)
            {
                var outro = await cx.ExecuteScalarAsync<int?>(Cmd("SELECT id FROM usuario WHERE lower(email) = @E AND deleted_at IS NULL AND id <> @U ORDER BY id LIMIT 1", new { E = email, U = c.IdUsuario }, tx));
                if (outro != null || existente)
                {
                    // O e-mail certo é de outra pessoa cadastrada (ou o errado era): a loja troca de dono, sem mexer na conta de ninguém.
                    if (!existente)
                        await cx.ExecuteAsync(Cmd(@"
UPDATE usuario_estabelecimentos SET ativo = FALSE, status = 'removido', updated_at = NOW() WHERE id_usuario = @U AND id_estabelecimento = @L;
UPDATE usuario_empresas SET ativo = FALSE, status = 'removido', updated_at = NOW() WHERE id_usuario = @U AND id_empresa = @E;", new { U = c.IdUsuario, L = c.EstabelecimentoId, E = c.EmpresaId }, tx));
                    existente = outro != null;
                    dono = outro ?? await cx.ExecuteScalarAsync<int>(Cmd(@"
INSERT INTO usuario (nome, email, telefone_e164, senha, senha_pendente, is_super_admin, provider, created_at, updated_at)
VALUES (@N, @E, CASE WHEN EXISTS (SELECT 1 FROM usuario WHERE telefone_e164 = @T) THEN NULL ELSE @T END, @S, TRUE, FALSE, 'local', NOW(), NOW()) RETURNING id",
                        new { N = c.Nome, E = email, T = tel, S = APIBack.Security.PasswordSecurity.Hash(AcessoService.NovoToken()) }, tx));
                }
            }
            if (!existente && dono == c.IdUsuario)
                await cx.ExecuteAsync(Cmd(@"
UPDATE usuario SET email = @E, telefone_e164 = CASE WHEN EXISTS (SELECT 1 FROM usuario o WHERE o.telefone_e164 = @T AND o.id <> @U) THEN telefone_e164 ELSE @T END, updated_at = NOW() WHERE id = @U",
                    new { E = email, T = tel, U = dono }, tx));
            // O link que foi para o contato errado deixa de abrir.
            if (!c.UsuarioExistente)
                await cx.ExecuteAsync(Cmd("UPDATE usuario_convites SET usado_em = NOW() WHERE id_usuario = @U AND tipo = 'convite' AND usado_em IS NULL", new { U = c.IdUsuario }, tx));
            await CompraSql.MudarAsync(cx, tx, compra, "whatsapp = @W, email = @E, id_usuario = @U, usuario_existente = @X, acesso_enviado_em = NULL", new { W = zap, E = email, U = dono, X = existente }, default);
            await cx.ExecuteAsync(Cmd("UPDATE crm_oportunidade SET telefone = @T, whatsapp_e164 = @T, email = @E WHERE id = @O", new { T = tel, E = email, O = c.OportunidadeId }, tx));
            c.IdUsuario = dono;
            if (c.Fase == FaseCompra.Liberada && !existente) await CompraSql.DarAcessoAsync(cx, tx, c, default);
            await PagamentoAuditoria.RegistrarAsync(cx, tx, c.EstabelecimentoId, "compra_zippy", compra.ToString(), "contato_corrigido", "sistema", null, new { por = "cliente" }, default);
            await tx.CommitAsync();
        }

        public async Task<IReadOnlyList<LojaAConfirmarDto>> LojasAConfirmarAsync(int usuarioId, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<(Guid Compra, Guid Loja, string Nome, DateTimeOffset Em)>(Cmd(@"
SELECT c.compra, c.estabelecimento_id, e.nome_fantasia, c.comprada_em FROM compra_zippy c JOIN estabelecimentos e ON e.id = c.estabelecimento_id
 WHERE c.id_usuario = @U AND c.usuario_existente AND c.confirmada_em IS NULL AND c.fase = 'liberada' AND c.demonstracao_compra IS NULL ORDER BY c.comprada_em", new { U = usuarioId }, ct: ct)))
                .Select(x => new LojaAConfirmarDto(x.Compra, x.Loja, x.Nome, x.Em)).ToList();
        }

        /// <summary>Só a pessoa dona do e-mail, já dentro da conta dela, aceita a loja nova.</summary>
        public async Task<LojaConfirmadaDto> ConfirmarAsync(Guid compra, int usuarioId, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            var c = await CompraSql.TravarAsync(cx, tx, compra, ct);
            if (c == null || !c.UsuarioExistente || c.IdUsuario != usuarioId || c.Fase != FaseCompra.Liberada) throw NaoAchou();
            if (c.ConfirmadaEm == null)
            {
                await CompraSql.DarAcessoAsync(cx, tx, c, ct);
                await CompraSql.MudarAsync(cx, tx, compra, "confirmada_em = NOW()", new { }, ct);
                if (c.VeioDaDemonstracao is { } d) await CompraSql.MudarAsync(cx, tx, d, "confirmada_em = COALESCE(confirmada_em, NOW())", new { }, ct);
                await PagamentoAuditoria.RegistrarAsync(cx, tx, c.EstabelecimentoId, "compra_zippy", compra.ToString(), "loja_confirmada", "usuario", usuarioId, null, ct);
            }
            var nome = await cx.ExecuteScalarAsync<string?>(Cmd("SELECT nome_fantasia FROM estabelecimentos WHERE id = @L", new { L = c.EstabelecimentoId }, tx, ct));
            await tx.CommitAsync(ct);
            return new(c.EstabelecimentoId, nome ?? "Loja");
        }

        // ---------- consultar ----------

        public async Task<SituacaoCompraDto> SituacaoAsync(Guid compra, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return await CompraSql.SituacaoAsync(cx, compra, DateTimeOffset.UtcNow, ct) ?? throw NaoAchou();
        }

        public async Task<IReadOnlyList<SituacaoCompraDto>> MudancasAsync(DateTimeOffset desde, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            var ids = (await cx.QueryAsync<Guid>(Cmd("SELECT compra FROM compra_zippy WHERE origem = 'compra' AND atualizada_em >= @D ORDER BY atualizada_em, compra LIMIT 500", new { D = desde.ToUniversalTime() }, ct: ct))).ToList();
            var saida = new List<SituacaoCompraDto>(ids.Count);
            foreach (var id in ids)
                if (await CompraSql.SituacaoAsync(cx, id, DateTimeOffset.UtcNow, ct) is { } s) saida.Add(s);
            return saida;
        }

        public async Task<IReadOnlyList<AlertaCompraDto>> AlertasAsync(CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<(Guid Compra, Guid? Loja, string Tipo, DateTimeOffset Desde, string Texto)>(Cmd(
                "SELECT compra, estabelecimento_id, tipo, desde, texto FROM compra_zippy_alerta WHERE resolvido_em IS NULL ORDER BY desde LIMIT 500", ct: ct)))
                .Select(x => new AlertaCompraDto(x.Compra, x.Loja, x.Tipo, x.Desde, x.Texto)).ToList();
        }

        // ---------- apoio ----------

        private async Task<CompraRowZippy> LerAsync(Guid compra)
        {
            await using var cx = await db.OpenConnectionAsync();
            return await CompraSql.LerAsync(cx, null, compra, default) is { Origem: "compra" } c ? c : throw NaoAchou();
        }

        private void Limpar(CompraRowZippy c) => cache.Remove(SituacaoComercialService.CacheKey(c.EstabelecimentoId));

        /// <summary>Uma operação por compra de cada vez, inclusive a conversa com o Mercado Pago. Dois avisos juntos: o segundo espera e vê o resultado do primeiro.</summary>
        private async Task<SituacaoCompraDto> SozinhoAsync(Guid compra, Func<Task> acao, CancellationToken ct)
        {
            if (compra == Guid.Empty) throw PagamentoException.Invalida("Compra inválida.", "compra");
            await using (await TravaDaCompra.PegarAsync(db, compra, ct)) await acao();
            return await SituacaoAsync(compra, CancellationToken.None);
        }
    }

    public sealed class TravaDaCompra : IAsyncDisposable
    {
        private readonly NpgsqlConnection _cx;
        private readonly string _chave;
        private TravaDaCompra(NpgsqlConnection cx, string chave) => (_cx, _chave) = (cx, chave);

        public static async Task<TravaDaCompra> PegarAsync(NpgsqlDataSource db, Guid compra, CancellationToken ct)
        {
            // Tenta e espera sem prender conexão: muitos avisos repetidos não esgotam o banco.
            var chave = "compra_zippy:" + compra.ToString("N");
            for (var i = 0; i < 240; i++)
            {
                var cx = await db.OpenConnectionAsync(ct);
                try
                {
                    if (await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT pg_try_advisory_lock(hashtextextended(@K, 0))", new { K = chave }, cancellationToken: ct)))
                        return new TravaDaCompra(cx, chave);
                }
                catch { await cx.DisposeAsync(); throw; }
                await cx.DisposeAsync();
                await Task.Delay(250, ct);
            }
            throw PagamentoException.Estado("A compra ainda está sendo processada. Consulte de novo em instantes.");
        }

        public async ValueTask DisposeAsync()
        {
            try { await _cx.ExecuteAsync("SELECT pg_advisory_unlock(hashtextextended(@K, 0))", new { K = _chave }); }
            finally { await _cx.DisposeAsync(); }
        }
    }
}
