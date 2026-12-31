using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.ComprasZippy
{
    /// <summary>
    /// Banco da compra. Ordem das travas, sempre a mesma: assinatura, loja, compra. Tudo o que é chamado de fora desta pasta começa por
    /// <see cref="ExisteAsync"/>: sem a tabela (ou sem compra na loja), nada muda para as outras lojas.
    /// </summary>
    public static class CompraSql
    {
        public const string Colunas = @"compra, origem, fase, forma, nome, whatsapp, email, oportunidade_id, empresa_id, estabelecimento_id, id_usuario, usuario_existente,
 confirmada_em, id_assinatura, escondida, plano, valor, promocao_ate, gratis, comprada_em, teste_ate, autorizada_em, tentativa, tentativa_em, motivo, aceita_em,
 liberada_em, acesso_enviado_em, falha_em, falha_cobranca, pausada_em, pausa_motivo, pausa_dispensada, cancelada_em, devolucao_pedida_em, devolvida_em,
 contestada_em, pagamento_conferido_em, demonstracao_codigo, demonstracao_ate, demonstracao_compra, veio_da_demonstracao, retrato, versao, criada_em, atualizada_em";

        private static CommandDefinition Cmd(string sql, object? p, NpgsqlTransaction? tx, CancellationToken ct) => new(sql, p, tx, cancellationToken: ct);

        public static Task<bool> ExisteAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, CancellationToken ct) =>
            cx.ExecuteScalarAsync<bool>(Cmd("SELECT to_regclass('compra_zippy') IS NOT NULL", null, tx, ct));

        public static Task<CompraRowZippy?> LerAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid compra, CancellationToken ct) =>
            cx.QueryFirstOrDefaultAsync<CompraRowZippy?>(Cmd($"SELECT {Colunas} FROM compra_zippy WHERE compra = @C", new { C = compra }, tx, ct));

        /// <summary>A compra que manda na loja: a de verdade; sem ela, a demonstração.</summary>
        public static async Task<CompraRowZippy?> DaLojaAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid loja, CancellationToken ct) =>
            !await ExisteAsync(cx, tx, ct) ? null : await cx.QueryFirstOrDefaultAsync<CompraRowZippy?>(Cmd(
                $"SELECT {Colunas} FROM compra_zippy WHERE estabelecimento_id = @L ORDER BY (origem = 'compra' AND fase <> 'desistida') DESC, criada_em DESC LIMIT 1", new { L = loja }, tx, ct));

        /// <summary>Trava assinatura, loja e compra, nessa ordem, e devolve a compra já atualizada.</summary>
        public static async Task<CompraRowZippy?> TravarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid compra, CancellationToken ct)
        {
            for (var i = 0; i < 3; i++)
            {
                var antes = await LerAsync(cx, tx, compra, ct);
                if (antes == null) return null;
                if (antes.IdAssinatura is { } a) await cx.ExecuteAsync(Cmd("SELECT 1 FROM assinatura WHERE id = @A FOR UPDATE", new { A = a }, tx, ct));
                await cx.ExecuteAsync(Cmd("SELECT 1 FROM estabelecimentos WHERE id = @L FOR UPDATE", new { L = antes.EstabelecimentoId }, tx, ct));
                var c = await cx.QueryFirstAsync<CompraRowZippy>(Cmd($"SELECT {Colunas} FROM compra_zippy WHERE compra = @C FOR UPDATE", new { C = compra }, tx, ct));
                if (c.IdAssinatura == antes.IdAssinatura) return c;
            }
            throw PagamentoException.Estado("A compra está sendo alterada. Tente de novo.");
        }

        public static Task MudarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid compra, string set, object p, CancellationToken ct)
        {
            var args = new DynamicParameters(p);
            args.Add("Compra", compra);
            return cx.ExecuteAsync(Cmd($"UPDATE compra_zippy SET {set}, atualizada_em = clock_timestamp() WHERE compra = @Compra", args, tx, ct));
        }

        // ---------- situação ----------

        public static Task<FatosRow?> FatosAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, CompraRowZippy c, CancellationToken ct) =>
            cx.QueryFirstOrDefaultAsync<FatosRow?>(Cmd(@"
SELECT e.nome_fantasia AS loja_nome, e.situacao_comercial AS situacao_loja, COALESCE(u.senha_pendente, FALSE) AS senha_pendente,
       a.status AS assinatura_status, a.periodo_fim, a.cancelamento_solicitado_em AS cancelamento_em, a.cartao_final,
       k.id AS cobranca_aberta, k.vencimento AS cobranca_vence, k.meio AS cobranca_meio,
       p.pix_copia_cola AS pix_copia_e_cola, p.pix_qr_code_base64 AS pix_qr, p.expira_em AS pix_expira_em
  FROM estabelecimentos e
  LEFT JOIN usuario u ON u.id = @U
  LEFT JOIN assinatura a ON a.id = @A
  LEFT JOIN LATERAL (SELECT id, vencimento, meio, id_intent_atual FROM comercial_cobranca
                      WHERE id_assinatura = a.id AND tipo = 'ciclo' AND status IN ('aberta', 'processando') ORDER BY vencimento LIMIT 1) k ON TRUE
  LEFT JOIN LATERAL (SELECT g.pix_copia_cola, g.pix_qr_code_base64, i.expira_em FROM pagamento_intent i JOIN pagamento g ON g.id_intent = i.id
                      WHERE i.id = k.id_intent_atual AND i.status IN ('criado', 'aguardando_pagamento') AND g.status = 'pendente' AND g.pix_copia_cola IS NOT NULL
                      ORDER BY g.created_at DESC LIMIT 1) p ON TRUE
 WHERE e.id = @L", new { U = c.IdUsuario, A = c.IdAssinatura, L = c.EstabelecimentoId }, tx, ct));

        public sealed class FatosRow
        {
            public string? LojaNome { get; set; }
            public string? SituacaoLoja { get; set; }
            public bool SenhaPendente { get; set; }
            public string? AssinaturaStatus { get; set; }
            public DateTimeOffset? PeriodoFim { get; set; }
            public DateTimeOffset? CancelamentoEm { get; set; }
            public string? CartaoFinal { get; set; }
            public Guid? CobrancaAberta { get; set; }
            public DateTimeOffset? CobrancaVence { get; set; }
            public string? CobrancaMeio { get; set; }
            public string? PixCopiaECola { get; set; }
            public string? PixQr { get; set; }
            public DateTimeOffset? PixExpiraEm { get; set; }

            public FatosDaCompra Com(CompraRowZippy c) => new()
            {
                C = c, LojaNome = LojaNome, SituacaoLoja = SituacaoLoja, SenhaPendente = SenhaPendente, AssinaturaStatus = AssinaturaStatus, PeriodoFim = PeriodoFim,
                CancelamentoEm = CancelamentoEm, CartaoFinal = CartaoFinal, CobrancaAberta = CobrancaAberta, CobrancaVence = CobrancaVence, CobrancaMeio = CobrancaMeio,
                PixCopiaECola = PixCopiaECola, PixQr = PixQr, PixExpiraEm = PixExpiraEm
            };
        }

        /// <summary>Calcula a situação com a linha travada. A versão só cresce, e só quando algo que a tela mostra mudou.</summary>
        public static async Task<SituacaoCompraDto?> SituacaoAsync(NpgsqlConnection cx, Guid compra, DateTimeOffset agora, CancellationToken ct)
        {
            await using var tx = await cx.BeginTransactionAsync(ct);
            var c = await cx.QueryFirstOrDefaultAsync<CompraRowZippy?>(Cmd($"SELECT {Colunas} FROM compra_zippy WHERE compra = @C AND origem = 'compra' FOR UPDATE",
                new { C = compra }, tx, ct));
            if (c == null) return null;
            var fatos = (await FatosAsync(cx, tx, c, ct) ?? new FatosRow()).Com(c);
            var dto = CompraRegras.Situacao(fatos, agora) with { Versao = 0 };
            var retrato = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(dto))));
            if (retrato != c.Retrato)
            {
                if (c.Retrato != null) c.Versao++;
                await MudarAsync(cx, tx, compra, "retrato = @R, versao = @V", new { R = retrato, V = c.Versao }, ct);
            }
            await tx.CommitAsync(ct);
            return dto with { Versao = c.Versao };
        }

        // ---------- datas ----------

        /// <summary>
        /// Leva a reserva para o dia da tentativa: teste, primeira cobrança e ciclo sempre contam do mesmo dia. Só antes de liberar e de pagar.
        /// </summary>
        public static async Task AcertarDatasAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, DateTimeOffset dia, int diasDeTeste, CancellationToken ct)
        {
            DateTimeOffset? teste = c.Gratis ? CompraRegras.FimDoTeste(dia, diasDeTeste) : null;
            var inicio = FusoComercial.Data(teste ?? dia);
            await MoverPrimeiroCicloAsync(cx, tx, c.IdAssinatura!.Value, inicio, ct);
            await MudarAsync(cx, tx, c.Compra, "comprada_em = @Dia, teste_ate = @T", new { Dia = dia, T = teste }, ct);
            (c.CompradaEm, c.TesteAte) = (dia, teste);
        }

        public static async Task MoverPrimeiroCicloAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid assinatura, DateOnly inicio, CancellationToken ct)
        {
            var a = await AssinaturaSql.PorIdAsync(cx, tx, assinatura, true, ct);
            if (a?.IdCicloAtual == null) return;
            var ciclo = await AssinaturaSql.CicloAsync(cx, tx, a.IdCicloAtual.Value, ct);
            if (ciclo == null || FusoComercial.Data(ciclo.Inicio) == inicio) return;
            var (ini, fim) = CicloDatas.Ciclo(inicio, 1, ciclo.Periodicidade);
            var nome = (await AssinaturaSql.PlanoAsync(cx, tx, ciclo.PlanoChave, ct))?.Nome ?? ciclo.PlanoChave;
            await cx.ExecuteAsync(Cmd(@"
UPDATE assinatura_ciclo SET inicio = @Ini, fim = @Fim, updated_at = NOW() WHERE id = @C;
UPDATE assinatura SET ancora = @Ancora, ancora_ciclo = @N, periodo_inicio = @Ini, periodo_fim = @Fim, versao = versao + 1, updated_at = NOW() WHERE id = @A;
UPDATE comercial_cobranca SET descricao = @D, vencimento = CASE WHEN status IN ('aberta', 'processando') THEN @Ini ELSE vencimento END,
       versao = versao + 1, updated_at = NOW() WHERE id_ciclo = @C AND tipo = 'ciclo' AND status <> 'cancelada';", new
            {
                Ini = FusoComercial.InicioDoDia(ini), Fim = FusoComercial.InicioDoDia(fim), Ancora = inicio, N = ciclo.Numero, C = ciclo.Id, A = a.Id,
                D = AssinaturaSql.DescricaoCiclo(nome, ciclo.Periodicidade, ini, fim)
            }, tx, ct));
        }

        // ---------- liberar ----------

        /// <summary>O pagamento está certo (cartão aceito ou Pix pago): a loja aparece e o dono ganha acesso. Repetir não faz nada.</summary>
        public static async Task LiberarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, CancellationToken ct)
        {
            if (c.Fase == FaseCompra.Liberada) return;
            var plano = await AssinaturaSql.PlanoAsync(cx, tx, c.Plano, ct) ?? throw new InvalidOperationException("O plano da compra não existe no catálogo.");
            await cx.ExecuteAsync(Cmd(@"
UPDATE estabelecimentos SET plano_comercial = @Plano, motoboys_base = @Base, modulos_ativos = CAST(@Mods AS text[])::modulo_enum[] WHERE id = @L;
UPDATE crm_oportunidade SET deleted_at = NULL WHERE id = @O;
UPDATE crm_contrato SET mensalidade_saas = @V WHERE estabelecimento_id = @L AND id_oportunidade = @O;",
                new { Plano = c.Plano, Base = plano.MotoboysBase, Mods = plano.ModulosAtivos, L = c.EstabelecimentoId, O = c.OportunidadeId, V = c.Valor }, tx, ct));
            if (!c.UsuarioExistente) await DarAcessoAsync(cx, tx, c, ct);
            if (c.OportunidadeId != null)
                await cx.ExecuteAsync(Cmd("INSERT INTO acompanhamento (oportunidade_id, estabelecimento_id, fase) VALUES (@O, @L, 'implantacao') ON CONFLICT DO NOTHING",
                    new { O = c.OportunidadeId, L = c.EstabelecimentoId }, tx, ct));
            await MudarAsync(cx, tx, c.Compra, @"fase = 'liberada', escondida = FALSE, tentativa = CASE WHEN forma = 'cartao' THEN 'aceita' END, motivo = NULL,
 aceita_em = COALESCE(aceita_em, NOW()), liberada_em = COALESCE(liberada_em, NOW())", new { }, ct);
            // A demonstração que virou loja: o fim da demonstração deixa de valer.
            if (c.VeioDaDemonstracao is { } demo)
            {
                await MudarAsync(cx, tx, demo, "demonstracao_compra = @N, demonstracao_ate = NULL", new { N = c.Compra }, ct);
                var d = await LerAsync(cx, tx, demo, ct);
                if (d?.PausadaEm != null) await VoltarAsync(cx, tx, d, ct);
                // Já operando na demonstração: o teste passa a terminar na data da compra; sem teste, termina agora e o plano pago entra.
                await cx.ExecuteAsync(Cmd("UPDATE estabelecimentos SET teste_termina_em = COALESCE(@T, NOW()) WHERE id = @L AND situacao_comercial = 'teste'",
                    new { T = c.TesteAte, L = c.EstabelecimentoId }, tx, ct));
            }
            await ResolverAlertaAsync(cx, tx, c.Compra, "paga_sem_loja", ct);
            await PagamentoAuditoria.RegistrarAsync(cx, tx, c.EstabelecimentoId, "compra_zippy", c.Compra.ToString(), "loja_liberada", "sistema", null,
                new { c.Forma, c.TesteAte, c.Valor }, ct);
            c.Fase = FaseCompra.Liberada;
            c.Escondida = false;
        }

        public static async Task DarAcessoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, CancellationToken ct) =>
            await cx.ExecuteAsync(Cmd(@"
INSERT INTO usuario_empresas (id, id_usuario, id_empresa, tipo_acesso, status, data_convite, data_aprovacao, ativo, created_at, updated_at)
VALUES (@I1, @U, @E, 'gerente_empresa', 'ativo', NOW(), NOW(), TRUE, NOW(), NOW())
ON CONFLICT (id_usuario, id_empresa) DO UPDATE SET tipo_acesso = EXCLUDED.tipo_acesso, status = 'ativo', ativo = TRUE, updated_at = NOW();
INSERT INTO usuario_estabelecimentos (id, id_usuario, id_estabelecimento, tipo_acesso, status, data_convite, data_aprovacao, permissoes_customizadas, ativo, created_at, updated_at)
VALUES (@I2, @U, @L, 'gerente_estabelecimento', 'ativo', NOW(), NOW(), NULL, TRUE, NOW(), NOW())
ON CONFLICT (id_usuario, id_estabelecimento) DO UPDATE SET tipo_acesso = EXCLUDED.tipo_acesso, status = 'ativo', ativo = TRUE, updated_at = NOW();",
                new { I1 = Guid.NewGuid(), I2 = Guid.NewGuid(), U = c.IdUsuario, E = c.EmpresaId, L = c.EstabelecimentoId }, tx, ct));

        // ---------- pausar e voltar ----------

        public static string ChaveDaPausa(CompraRowZippy c, string motivo, Guid? cobranca) => motivo switch
        {
            PausaMotivo.SemPagamento => $"{motivo}:{cobranca:N}",
            PausaMotivo.FimDaAssinatura => $"{motivo}:{c.IdAssinatura:N}",
            _ => motivo
        };

        /// <summary>
        /// Pausa só loja que nasceu da compra. Loja que a Gestão já bloqueou continua da Gestão, e a mesma causa que ela desfez não pausa de novo.
        /// </summary>
        public static async Task<bool> PausarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, string motivo, Guid? cobranca, CancellationToken ct)
        {
            if (c.PausadaEm != null || c.PausaDispensada == ChaveDaPausa(c, motivo, cobranca)) return false;
            var situacao = await cx.ExecuteScalarAsync<string?>(Cmd("SELECT situacao_comercial FROM estabelecimentos WHERE id = @L FOR UPDATE",
                new { L = c.EstabelecimentoId }, tx, ct));
            if (situacao == null || situacao == SituacoesComerciais.Bloqueado) return false;
            await SituacaoComercialService.AplicarNaTransacaoAsync(cx, tx, c.EstabelecimentoId,
                new AcaoSituacaoRequest("bloquear", CompraRegras.TextoDaPausa(motivo), null, null), null, "compra", SituacaoComercialService.AcoesInternas.Nenhuma, ct);
            await MudarAsync(cx, tx, c.Compra, "pausada_em = NOW(), pausa_motivo = @M, pausa_dispensada = NULL, falha_cobranca = COALESCE(@K, falha_cobranca)",
                new { M = motivo, K = cobranca }, ct);
            (c.PausadaEm, c.PausaMotivo) = (DateTimeOffset.UtcNow, motivo);
            if (motivo is PausaMotivo.SemPagamento)
                await FilaAsync(cx, tx, c.Compra, TiposMensagemZippy.LojaPausada, $"loja_pausada:{c.Compra:N}:{cobranca:N}", new[] { c.Nome }, DateTimeOffset.UtcNow.AddDays(2), ct);
            return true;
        }

        /// <summary>Volta a mesma loja, exatamente para onde estava.</summary>
        public static async Task<bool> VoltarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, CancellationToken ct)
        {
            if (c.PausadaEm == null) return false;
            var situacao = await cx.ExecuteScalarAsync<string?>(Cmd("SELECT situacao_comercial FROM estabelecimentos WHERE id = @L FOR UPDATE",
                new { L = c.EstabelecimentoId }, tx, ct));
            if (situacao == SituacoesComerciais.Bloqueado)
                await SituacaoComercialService.AplicarNaTransacaoAsync(cx, tx, c.EstabelecimentoId, new AcaoSituacaoRequest("desbloquear", null, null, null), null,
                    "compra", SituacaoComercialService.AcoesInternas.Nenhuma, ct);
            await MudarAsync(cx, tx, c.Compra, "pausada_em = NULL, pausa_motivo = NULL", new { }, ct);
            (c.PausadaEm, c.PausaMotivo) = (null, null);
            return true;
        }

        /// <summary>A loja está pausada pela compra (e não bloqueada pela Gestão)?</summary>
        public static async Task<bool> PausadaPelaCompraAsync(NpgsqlConnection cx, Guid loja, CancellationToken ct) =>
            await ExisteAsync(cx, null, ct) && await cx.ExecuteScalarAsync<bool>(Cmd(
                "SELECT EXISTS (SELECT 1 FROM compra_zippy WHERE estabelecimento_id = @L AND pausada_em IS NOT NULL)", new { L = loja }, null, ct));

        /// <summary>Trecho para as listas da Gestão (loja = e): a reserva sem cartão aceito não aparece.</summary>
        public static async Task<string> SemReservasAsync(NpgsqlConnection cx, CancellationToken ct = default) =>
            await ExisteAsync(cx, null, ct) ? "\n   AND NOT EXISTS (SELECT 1 FROM compra_zippy cz WHERE cz.estabelecimento_id = e.id AND cz.escondida)" : string.Empty;

        // ---------- alertas ----------

        public static Task AlertarAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, CompraRowZippy c, string tipo, string texto, CancellationToken ct) =>
            cx.ExecuteAsync(Cmd(@"
INSERT INTO compra_zippy_alerta (compra, estabelecimento_id, tipo, texto) VALUES (@C, @L, @T, @X)
ON CONFLICT (compra, tipo) WHERE resolvido_em IS NULL DO NOTHING", new { C = c.Compra, L = c.EstabelecimentoId, T = tipo, X = texto }, tx, ct));

        public static Task ResolverAlertaAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid compra, string tipo, CancellationToken ct) =>
            cx.ExecuteAsync(Cmd("UPDATE compra_zippy_alerta SET resolvido_em = NOW() WHERE compra = @C AND tipo = @T AND resolvido_em IS NULL",
                new { C = compra, T = tipo }, tx, ct));

        // ---------- fila de mensagens ----------

        public static Task FilaAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid compra, string tipo, string referencia, IReadOnlyList<string> parametros,
            DateTimeOffset validaAte, CancellationToken ct) =>
            cx.ExecuteAsync(Cmd(@"
INSERT INTO compra_zippy_mensagem (compra, referencia, tipo, parametros, valida_ate) VALUES (@C, @R, @T, @P, @V) ON CONFLICT (referencia) DO NOTHING",
                new { C = compra, R = referencia, T = tipo, P = parametros.ToArray(), V = validaAte }, tx, ct));
    }
}
