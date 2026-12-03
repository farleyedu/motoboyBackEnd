using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Extensions;
using APIBack.Payments.Controllers;
using APIBack.Acompanhamento.Implantacao;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using APIBack.Service.Interface;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Payments.Assinaturas
{
    public sealed class CriarLiberacaoRequest
    {
        public string? Tipo { get; set; }
        public string? Chave { get; set; }
        public string? Lista { get; set; }
        public string? Condicao { get; set; }
        public decimal? Valor { get; set; }
        /// <summary>AAAA-MM-DD (vale até o fim do dia) ou data e hora.</summary>
        public string? ValidoAte { get; set; }
        public int? Mensalidades { get; set; }
        public bool? Recorrente { get; set; }
        public string? Libera { get; set; }
        public string? Motivo { get; set; }
    }

    public sealed class RemoverLiberacaoRequest
    {
        /// <summary>manter | reduzir</summary>
        public string? PrecoPlano { get; set; }
        public string? Motivo { get; set; }
    }

    public class LiberacaoDto
    {
        public Guid Id { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string Chave { get; set; } = string.Empty;
        public string Nome { get; set; } = string.Empty;
        public string Lista { get; set; } = "plano";
        public decimal PrecoNormal { get; set; }
        public decimal PrecoCobrado { get; set; }
        public string Condicao { get; set; } = "normal";
        public DateTimeOffset? ValidoAte { get; set; }
        public int? Mensalidades { get; set; }
        public bool Recorrente { get; set; }
        public string Libera { get; set; } = "agora";
        public Guid? CobrancaId { get; set; }
        public string Situacao { get; set; } = SituacoesLiberacao.Ativa;
        public DateTimeOffset CriadaEm { get; set; }
    }

    public sealed record HistoricoLiberacaoDto(DateTimeOffset Em, string? Autor, string Texto);

    public sealed class LiberacaoGestaoDto : LiberacaoDto
    {
        public string? Autor { get; set; }
        public string? Motivo { get; set; }
        public IReadOnlyList<HistoricoLiberacaoDto> Historico { get; set; } = Array.Empty<HistoricoLiberacaoDto>();
    }

    public interface ILiberacoesService
    {
        Task<IReadOnlyList<LiberacaoGestaoDto>> ListarAsync(Guid loja, CancellationToken ct = default);
        Task<LiberacaoGestaoDto> CriarAsync(Guid loja, CriarLiberacaoRequest r, int? usuarioId, CancellationToken ct = default);
        Task<LiberacaoGestaoDto> RemoverAsync(Guid loja, Guid id, RemoverLiberacaoRequest r, int? usuarioId, CancellationToken ct = default);
    }

    /// <summary>Liberações dadas pela Gestão. O extra continua sendo uma compra_extra e a dívida uma comercial_cobranca.</summary>
    public sealed class LiberacoesService : ILiberacoesService
    {
        private readonly NpgsqlDataSource _db;
        private readonly IPixChargeService _pix;
        private readonly IMemoryCache _cache;
        private readonly ILogger<LiberacoesService> _logger;
        private readonly IAuthDecisionCache? _acesso;

        public LiberacoesService(NpgsqlDataSource db, IPixChargeService pix, IMemoryCache cache, ILogger<LiberacoesService> logger,
            IAuthDecisionCache? acesso = null)
        {
            _db = db;
            _pix = pix;
            _cache = cache;
            _logger = logger;
            _acesso = acesso;
        }

        // ---------- leitura ----------

        private sealed class Linha
        {
            public Guid Id { get; set; }
            public string Tipo { get; set; } = string.Empty;
            public string Chave { get; set; } = string.Empty;
            public string Nome { get; set; } = string.Empty;
            public string Lista { get; set; } = "plano";
            public decimal PrecoNormal { get; set; }
            public decimal PrecoCobrado { get; set; }
            public string Condicao { get; set; } = "normal";
            public DateTimeOffset? ValidoAte { get; set; }
            public int? Mensalidades { get; set; }
            public bool Recorrente { get; set; }
            public string Libera { get; set; } = "agora";
            public Guid? CobrancaId { get; set; }
            public string Situacao { get; set; } = string.Empty;
            public DateTimeOffset CriadaEm { get; set; }
            public string? Autor { get; set; }
            public string? Motivo { get; set; }
            public string Historico { get; set; } = "[]";
        }

        private const string SituacaoDaCompra = @"CASE WHEN ce.status = 'cancelada' THEN 'removida'
 WHEN ce.status = 'expirada' OR (ce.status = 'ativa' AND ce.vigencia_fim <= NOW()) THEN 'vencida'
 WHEN ce.status = 'ativa' THEN 'ativa' ELSE 'aguardando_pagamento' END";

        // Extra comprado pela loja ou lançado pelo outro caminho da Gestão também aparece, com o id da compra.
        private static readonly string Consulta = $@"
SELECT * FROM (
SELECT l.id, l.tipo, l.chave, l.nome, l.lista, l.preco_normal, l.preco_cobrado, l.condicao, l.valido_ate, l.mensalidades, l.recorrente, l.libera,
       l.id_cobranca AS cobranca_id,
       CASE WHEN ce.id IS NOT NULL AND ce.status <> 'aguardando_pagamento' AND l.situacao IN ('ativa', 'aguardando_pagamento')
            THEN {SituacaoDaCompra} ELSE l.situacao END AS situacao,
       l.criada_em, u.nome AS autor, l.motivo, l.historico::text AS historico
  FROM comercial_liberacao l
  LEFT JOIN compra_extra ce ON ce.id = l.id_compra
  LEFT JOIN usuario u ON u.id = l.autor_id
 WHERE l.id_estabelecimento = @Loja
UNION ALL
SELECT ce.id, 'extra', ce.produto_avulso_id::text, ce.nome, 'plano',
       CASE WHEN ce.cortesia THEN p.preco * ce.quantidade ELSE ce.valor_total END, ce.valor_total,
       CASE WHEN ce.cortesia THEN 'cortesia' ELSE 'normal' END, ce.vigencia_fim, NULL::int, FALSE,
       CASE WHEN ce.cortesia THEN 'agora' ELSE 'apos_pagamento' END,
       (SELECT c.id FROM comercial_cobranca c WHERE c.id_compra = ce.id AND c.tipo = 'compra_extra'),
       {SituacaoDaCompra}, ce.created_at, u.nome, NULL::text, '[]'
  FROM compra_extra ce
  JOIN produtos_avulsos p ON p.id = ce.produto_avulso_id
  LEFT JOIN usuario u ON u.id = ce.criado_por
 WHERE ce.id_estabelecimento = @Loja AND NOT (ce.status = 'cancelada' AND ce.ativada_em IS NULL)
   AND NOT EXISTS (SELECT 1 FROM comercial_liberacao l WHERE l.id_compra = ce.id)
) x
 WHERE (@Id::uuid IS NULL OR x.id = @Id)
 ORDER BY x.criada_em DESC, x.id LIMIT 300";

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private static async Task<List<LiberacaoGestaoDto>> LerAsync(NpgsqlConnection cx, Guid loja, Guid? id, CancellationToken ct) =>
            (await cx.QueryAsync<Linha>(new CommandDefinition(Consulta, new { Loja = loja, Id = id }, cancellationToken: ct))).Select(x => new LiberacaoGestaoDto
            {
                Id = x.Id, Tipo = x.Tipo, Chave = x.Chave, Nome = x.Nome, Lista = x.Lista, PrecoNormal = x.PrecoNormal, PrecoCobrado = x.PrecoCobrado,
                Condicao = x.Condicao, ValidoAte = x.ValidoAte >= LiberacoesSql.SemFim ? null : x.ValidoAte, Mensalidades = x.Mensalidades,
                Recorrente = x.Recorrente, Libera = x.Libera, CobrancaId = x.CobrancaId, Situacao = x.Situacao, CriadaEm = x.CriadaEm,
                Autor = x.Autor, Motivo = x.Motivo,
                Historico = JsonSerializer.Deserialize<List<HistoricoLiberacaoDto>>(x.Historico, Json) ?? new List<HistoricoLiberacaoDto>()
            }).ToList();

        public async Task<IReadOnlyList<LiberacaoGestaoDto>> ListarAsync(Guid loja, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await LerAsync(cx, loja, null, ct);
        }

        // ---------- criar ----------

        private sealed class ProdutoRow
        {
            public long Id { get; set; }
            public string Nome { get; set; } = string.Empty;
            public decimal Preco { get; set; }
            public int Motoboys { get; set; }
            public string[] Modulos { get; set; } = Array.Empty<string>();
        }

        private static PagamentoException Invalida(string mensagem, string campo) => PagamentoException.Invalida(mensagem, campo);

        private static string Opcao(string? valor, string? padrao, string campo, params string[] aceitos)
        {
            var v = string.IsNullOrWhiteSpace(valor) ? padrao : valor.Trim().ToLowerInvariant();
            return v != null && aceitos.Contains(v) ? v : throw Invalida($"Use {string.Join(", ", aceitos)}.", campo);
        }

        private static DateTimeOffset? Validade(string? texto, DateTimeOffset agora)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            DateTimeOffset ate;
            if (DateOnly.TryParseExact(texto.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
                ate = FusoComercial.InicioDoDia(dia.AddDays(1)).AddSeconds(-1);
            else if (!DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out ate))
                throw Invalida("Informe a data como AAAA-MM-DD.", "validoAte");
            ate = ate.ToUniversalTime();
            return ate > agora && ate < LiberacoesSql.SemFim ? ate : throw Invalida("A data precisa ser futura.", "validoAte");
        }

        public async Task<LiberacaoGestaoDto> CriarAsync(Guid loja, CriarLiberacaoRequest r, int? usuarioId, CancellationToken ct = default)
        {
            var agora = DateTimeOffset.UtcNow;
            var tipo = Opcao(r.Tipo, null, "tipo", TiposLiberacao.Plano, TiposLiberacao.Modulo, TiposLiberacao.Funcao, TiposLiberacao.Extra);
            var lista = Opcao(r.Lista, "plano", "lista", ModulosDaLojaService.ListaTeste, ModulosDaLojaService.ListaPlano);
            var condicao = Opcao(r.Condicao, "normal", "condicao", "normal", "desconto", "cortesia");
            var libera = Opcao(r.Libera, "agora", "libera", "agora", "apos_pagamento");
            if (lista == ModulosDaLojaService.ListaTeste && tipo is TiposLiberacao.Plano or TiposLiberacao.Extra)
                throw Invalida("Plano e extra valem na lista do plano.", "lista");
            var validoAte = Validade(r.ValidoAte, agora);
            if (r.Mensalidades is < 1 or > 120) throw Invalida("Informe de 1 a 120 mensalidades.", "mensalidades");
            if (validoAte != null && r.Mensalidades != null) throw Invalida("Escolha data ou mensalidades, não os dois.", "mensalidades");
            if (r.Valor is { } v && (v < 0 || v > MudancaDeValor.Maximo || decimal.Round(v, 2) != v))
                throw Invalida("Informe um valor com até 2 casas decimais.", "valor");

            await using var cx = await _db.OpenConnectionAsync(ct);
            var id = Guid.NewGuid();
            await using (var tx = await cx.BeginTransactionAsync(ct))
            {
                await GestaoAssinaturaService.TravarLojaAsync(cx, tx, loja, ct);
                var viva = await AssinaturaSql.VivaAsync(cx, tx, loja, true, ct);
                var per = viva?.Periodicidade ?? Periodicidades.Mensal;

                var chave = (r.Chave ?? string.Empty).Trim();
                string nome;
                decimal? catalogo = null;
                ProdutoRow? produto = null;
                if (tipo == TiposLiberacao.Modulo)
                    chave = nome = ModulosDaLojaService.NomeDoModulo(chave) ?? throw Invalida("Módulo desconhecido.", "chave");
                else if (tipo == TiposLiberacao.Funcao)
                {
                    chave = FuncoesDaLoja.Chave(chave) ?? throw Invalida("Função desconhecida.", "chave");
                    nome = FuncoesDaLoja.Catalogo.First(f => f.Chave == chave).Nome;
                }
                else if (tipo == TiposLiberacao.Extra)
                {
                    produto = !long.TryParse(chave, out var produtoId) ? null : await cx.QueryFirstOrDefaultAsync<ProdutoRow>(new CommandDefinition(
                        "SELECT id, nome, preco, motoboys, modulos_ativos::text[] AS modulos FROM produtos_avulsos WHERE id = @Id", new { Id = produtoId }, tx,
                        cancellationToken: ct));
                    if (produto == null) throw PagamentoException.Regra(AssinaturaCodigos.ProdutoInvalido, "Extra não encontrado.");
                    nome = produto.Nome;
                    catalogo = produto.Preco > 0 ? produto.Preco : null;
                }
                else
                {
                    chave = chave.ToLowerInvariant();
                    var plano = await AssinaturaSql.PlanoAsync(cx, tx, chave, ct)
                        ?? throw PagamentoException.Regra(AssinaturaCodigos.PlanoInvalido, "Escolha um plano do catálogo.");
                    nome = plano.Nome;
                    catalogo = plano.PrecoDe(per) is > 0 ? plano.PrecoDe(per) : null;
                }

                decimal cobrado;
                if (condicao == "cortesia") cobrado = 0;
                else if (condicao == "desconto")
                    cobrado = r.Valor is > 0 ? r.Valor.Value : throw Invalida("Informe o valor com desconto.", "valor");
                else
                    cobrado = r.Valor ?? catalogo ?? throw Invalida("Este item não tem preço no catálogo: informe o valor.", "valor");
                if (condicao == "normal" && cobrado <= 0) throw Invalida("Para liberar sem cobrar, use cortesia.", "valor");
                var normal = catalogo ?? cobrado;
                if (cobrado == 0) libera = "agora";
                var recorrente = tipo == TiposLiberacao.Plano || r.Recorrente == true;
                if (viva == null && tipo != TiposLiberacao.Plano && (r.Mensalidades != null || (recorrente && cobrado > 0)))
                    throw PagamentoException.Regra(AssinaturaCodigos.SemAssinatura, "A loja precisa de uma assinatura para cobrar ou contar por mensalidade.");

                // A condição nova substitui a anterior do mesmo item (extra pode acumular).
                if (tipo != TiposLiberacao.Extra)
                    await SubstituirAsync(cx, tx, loja, tipo, chave, lista, usuarioId, ct);

                var ativa = libera == "agora";
                var l = new LiberacaoRow
                {
                    Id = id, IdEstabelecimento = loja, Tipo = tipo, Chave = chave, Nome = nome, Lista = lista, PrecoNormal = normal, PrecoCobrado = cobrado,
                    ValidoAte = validoAte, Mensalidades = r.Mensalidades, Recorrente = recorrente,
                    Situacao = ativa ? SituacoesLiberacao.Ativa : SituacoesLiberacao.Aguardando
                };
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO comercial_liberacao (id, id_estabelecimento, tipo, chave, nome, lista, preco_normal, preco_cobrado, condicao, valido_ate, mensalidades, recorrente,
       libera, situacao, motivo, autor_id, ativada_em)
VALUES (@Id, @Loja, @Tipo, @Chave, @Nome, @Lista, @Normal, @Cobrado, @Condicao, @Ate, @Mensalidades, @Recorrente, @Libera, @Situacao, @Motivo, @U,
       CASE WHEN @Situacao = 'ativa' THEN NOW() END)", new
                {
                    Id = id, Loja = loja, Tipo = tipo, Chave = chave, Nome = nome, Lista = lista, Normal = normal, Cobrado = cobrado, Condicao = condicao,
                    Ate = validoAte, r.Mensalidades, Recorrente = recorrente, Libera = libera, l.Situacao,
                    Motivo = string.IsNullOrWhiteSpace(r.Motivo) ? null : r.Motivo.Trim(), U = usuarioId
                }, tx, cancellationToken: ct));

                var cobranca = tipo switch
                {
                    TiposLiberacao.Plano => await PlanoAsync(cx, tx, l, viva, per, ativa, usuarioId, ct),
                    TiposLiberacao.Extra => await ExtraAsync(cx, tx, l, produto!, ativa, usuarioId, ct),
                    _ => await ItemAsync(cx, tx, l, ativa, ct)
                };
                if (cobranca.HasValue)
                {
                    await cx.ExecuteAsync(new CommandDefinition("UPDATE comercial_liberacao SET id_cobranca = @C WHERE id = @Id",
                        new { C = cobranca, Id = id }, tx, cancellationToken: ct));
                    if (tipo != TiposLiberacao.Plano)
                        await AssinaturaSql.AvisarAsync(cx, tx, loja, cobranca, $"{cobranca:N}:gerada", "fatura_gerada",
                            $"Cobrança de {Proporcional.Brl(cobrado)} gerada: {nome}.", ct);
                }
                var resumo = $"{nome} · {condicao} {Proporcional.Brl(cobrado)}{(recorrente ? " por mês" : "")}{(ativa ? "" : ", libera após pagar")}";
                await LiberacoesSql.HistoricoAsync(cx, tx, id, usuarioId, "Liberação criada: " + resumo + ".", ct);
                await GestaoAssinaturaService.RegistrarAsync(cx, tx, loja, usuarioId, "liberacao_criada", r.Motivo, resumo, ct);
                // Historico da ficha: "Liberado como extra: Financeiro · R$ 49/mês" ou "· sem cobrança".
                var preco = cobrado == 0 ? "sem cobrança" : $"{JornadaCobranca.Reais(cobrado)}{(recorrente ? "/mês" : "")}";
                var (tituloJornada, detalheJornada) = tipo == TiposLiberacao.Plano ? ($"Condição especial no plano {nome}", preco)
                    : lista == ModulosDaLojaService.ListaTeste ? ($"Liberado no teste: {nome}", (string?)null)
                    : ($"Liberado como extra: {nome}", preco);
                await JornadaDaLoja.RegistrarAsync(cx, tx, loja, usuarioId, tituloJornada, detalheJornada, ct);
                await tx.CommitAsync(ct);
            }
            await LimparAsync(loja, ct);
            return (await LerAsync(cx, loja, id, ct)).Single();
        }

        private static async Task SubstituirAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string tipo, string chave, string lista, int? usuarioId,
            CancellationToken ct)
        {
            var antigas = (await cx.QueryAsync<(Guid Id, Guid? Cobranca)>(new CommandDefinition(@"
UPDATE comercial_liberacao SET situacao = 'removida', encerrada_em = NOW()
 WHERE id_estabelecimento = @Loja AND tipo = @Tipo AND (@Tipo = 'plano' OR (chave = @Chave AND lista = @Lista))
   AND situacao IN ('ativa', 'aguardando_pagamento')
RETURNING id, id_cobranca", new { Loja = loja, Tipo = tipo, Chave = chave, Lista = lista }, tx, cancellationToken: ct))).ToList();
            foreach (var (id, cobranca) in antigas)
            {
                await LiberacoesSql.HistoricoAsync(cx, tx, id, usuarioId, "Substituída por uma nova condição.", ct);
                if (cobranca is { } c && await AssinaturaSql.CobrancaAsync(cx, tx, c, true, ct) is { Tipo: not TiposCobranca.Ciclo } aberta
                    && StatusCobrancaComercial.EmAberto(aberta.Status))
                    await AssinaturaOperacoes.CancelarCobrancaAsync(cx, tx, aberta, MotivosCancelamentoCobranca.Substituida, usuarioId, ct);
            }
        }

        private static async Task<Guid> CobrancaAvulsaAsync(NpgsqlConnection cx, NpgsqlTransaction tx, LiberacaoRow l, string tipo, Guid? compra, Guid? assinatura,
            string descricao, object? detalhe, CancellationToken ct)
        {
            var id = Guid.NewGuid();
            await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO comercial_cobranca (id, id_estabelecimento, tipo, id_assinatura, id_compra, descricao, valor, vencimento, idempotency_key, detalhe)
VALUES (@Id, @Loja, @Tipo, @A, @C, @D, @V, NOW(), @K, CAST(@Detalhe AS jsonb))", new
            {
                Id = id, Loja = l.IdEstabelecimento, Tipo = tipo, A = assinatura, C = compra, D = AssinaturaSql.Cortar(descricao), V = l.PrecoCobrado,
                K = $"liberacao:{l.Id:N}", Detalhe = detalhe == null ? null : JsonSerializer.Serialize(detalhe)
            }, tx, cancellationToken: ct));
            return id;
        }

        private static async Task<Guid?> ItemAsync(NpgsqlConnection cx, NpgsqlTransaction tx, LiberacaoRow l, bool ativa, CancellationToken ct)
        {
            if (ativa) await LiberacoesSql.LigarAcessoAsync(cx, tx, l, ct);
            return l.PrecoCobrado > 0 ? await CobrancaAvulsaAsync(cx, tx, l, "liberacao", null, null, l.Nome, null, ct) : null;
        }

        private static async Task<Guid?> ExtraAsync(NpgsqlConnection cx, NpgsqlTransaction tx, LiberacaoRow l, ProdutoRow produto, bool ativa, int? usuarioId,
            CancellationToken ct)
        {
            var compraId = Guid.NewGuid();
            await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO compra_extra (id, id_estabelecimento, produto_avulso_id, nome, preco_unitario, quantidade, valor_total, motoboys, modulos_ativos, criado_por, idempotency_key, cortesia)
VALUES (@Id, @Loja, @P, @Nome, @Preco, 1, @Preco, @Motoboys, @Modulos, @U, @K, @Cortesia);
UPDATE comercial_liberacao SET id_compra = @Id WHERE id = @Liberacao;", new
            {
                Id = compraId, Loja = l.IdEstabelecimento, P = produto.Id, produto.Nome, Preco = l.PrecoCobrado, produto.Motoboys, produto.Modulos, U = usuarioId,
                K = $"liberacao:{l.Id:N}", Cortesia = l.PrecoCobrado == 0, Liberacao = l.Id
            }, tx, cancellationToken: ct));
            Guid? cobranca = l.PrecoCobrado > 0
                ? await CobrancaAvulsaAsync(cx, tx, l, TiposCobranca.CompraExtra, compraId, null, produto.Nome, null, ct)
                : null;
            if (ativa)
            {
                var compra = await cx.QueryFirstAsync<CompraRow>(new CommandDefinition(
                    $"SELECT {AssinaturaSql.ColunasCompra} FROM compra_extra WHERE id = @Id FOR UPDATE", new { Id = compraId }, tx, cancellationToken: ct));
                await AssinaturaSql.AtivarCompraAsync(cx, tx, compra, "usuario", usuarioId, ct);
            }
            return cobranca;
        }

        /// <summary>
        /// Agora: a assinatura passa a ter o plano e o preço. Após pagar: fica a cobrança, e o plano entra pelo caminho normal do
        /// pagamento (primeiro ciclo ou diferença de troca).
        /// </summary>
        private static async Task<Guid?> PlanoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, LiberacaoRow l, AssinaturaRow? viva, string per, bool ativa,
            int? usuarioId, CancellationToken ct)
        {
            var loja = l.IdEstabelecimento;
            var hoje = FusoComercial.Data(DateTimeOffset.UtcNow);
            Guid? upgrade = null;
            if (ativa)
            {
                if (viva == null)
                    await AssinaturaOperacoes.CriarPelaGestaoAsync(cx, tx, loja, l.Chave, l.Nome, per, l.PrecoCobrado, hoje, usuarioId, ct);
                else if (viva.Status == StatusAssinatura.Pendente)
                    await AssinaturaOperacoes.AtivarPendenteAsync(cx, tx, viva, l.Chave, l.Nome, per, l.PrecoCobrado, hoje, usuarioId, ct);
                else
                {
                    if (viva.CancelamentoSolicitadoEm != null)
                        await AssinaturaOperacoes.RetomarAsync(cx, tx, viva, usuarioId, DateTimeOffset.UtcNow, ct);
                    var a = (await AssinaturaSql.PorIdAsync(cx, tx, viva.Id, true, ct))!;
                    if (a.PlanoChave != l.Chave || a.Preco != l.PrecoCobrado)
                        await AssinaturaOperacoes.MudarAgoraPelaGestaoAsync(cx, tx, a, l.Chave, per, l.PrecoCobrado, usuarioId, ct);
                }
                await AssinaturaSql.AplicarPlanoAsync(cx, tx, loja, l.Chave, "usuario", usuarioId, ct);
            }
            else if (viva == null)
            {
                var id = Guid.NewGuid();
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO assinatura (id, id_estabelecimento, plano_chave, periodicidade, preco, status, contratada_por)
VALUES (@Id, @Loja, @Plano, @Per, @Preco, 'pendente', @U)", new { Id = id, Loja = loja, Plano = l.Chave, Per = per, Preco = l.PrecoCobrado, U = usuarioId },
                    tx, cancellationToken: ct));
                var a = (await AssinaturaSql.PorIdAsync(cx, tx, id, true, ct))!;
                await AssinaturaOperacoes.IniciarCicloAsync(cx, tx, a, l.Nome, 1, hoje, ct, aplicado: false);
            }
            else if (viva.Status == StatusAssinatura.Pendente)
            {
                if (viva.IdCicloAtual != null)
                    await AssinaturaOperacoes.TrocarPendenteAsync(cx, tx, viva, l.Chave, per, l.PrecoCobrado, usuarioId, ct);
                else
                {
                    await cx.ExecuteAsync(new CommandDefinition("UPDATE assinatura SET plano_chave = @Plano, preco = @Preco, versao = versao + 1, updated_at = NOW() WHERE id = @Id",
                        new { viva.Id, Plano = l.Chave, Preco = l.PrecoCobrado }, tx, cancellationToken: ct));
                    viva.PlanoChave = l.Chave;
                    viva.Preco = l.PrecoCobrado;
                    var numero = await cx.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COALESCE(MAX(numero), 0) + 1 FROM assinatura_ciclo WHERE id_assinatura = @Id",
                        new { viva.Id }, tx, cancellationToken: ct));
                    await AssinaturaOperacoes.IniciarCicloAsync(cx, tx, viva, l.Nome, numero, hoje, ct, aplicado: false);
                }
            }
            else
            {
                await AssinaturaOperacoes.CancelarTentativasDeUpgradeAsync(cx, tx, viva.Id, MotivosCancelamentoCobranca.Substituida, usuarioId, ct);
                upgrade = await CobrancaAvulsaAsync(cx, tx, l, TiposCobranca.Upgrade, null, viva.Id, $"Plano {l.Nome}",
                    new { Tipo = TiposMudanca.Upgrade, PlanoNovo = l.Chave, PeriodicidadeNova = per, PrecoNovo = l.PrecoCobrado }, ct);
                return upgrade;
            }
            // Liberado "após pagar" com a loja no teste: o período começa no fim dele.
            await AssinaturaOperacoes.AlinharPrimeiroCicloAoTesteAsync(cx, tx, loja, ct);
            var atual = (await AssinaturaSql.VivaAsync(cx, tx, loja, true, ct))!;
            // A mensalidade que já saiu com este preço conta como a primeira.
            await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO comercial_liberacao_ciclo (id_liberacao, id_ciclo, valor)
SELECT @L, id, 0 FROM assinatura_ciclo WHERE id = @C AND plano_chave = @Plano AND preco = @Preco
ON CONFLICT DO NOTHING", new { L = l.Id, C = atual.IdCicloAtual, Plano = l.Chave, Preco = l.PrecoCobrado }, tx, cancellationToken: ct));
            return l.PrecoCobrado > 0 && atual.IdCicloAtual is { } ciclo
                && await AssinaturaOperacoes.CobrancaDoCicloAsync(cx, tx, ciclo, ct) is { } c && StatusCobrancaComercial.EmAberto(c.Status) ? c.Id : null;
        }

        // ---------- remover ----------

        private sealed class MensalidadeFutura
        {
            public Guid Ciclo { get; set; }
            public decimal PrecoDoCiclo { get; set; }
            public decimal? Item { get; set; }
            public Guid? Cobranca { get; set; }
        }

        private static async Task<List<MensalidadeFutura>> FuturasAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, LiberacaoRow l, CancellationToken ct) =>
            (await cx.QueryAsync<MensalidadeFutura>(new CommandDefinition(@"
SELECT ci.id AS ciclo, ci.preco AS preco_do_ciclo, lc.valor AS item, c.id AS cobranca
  FROM assinatura_ciclo ci
  JOIN assinatura a ON a.id = ci.id_assinatura AND a.status IN ('pendente', 'ativa')
  LEFT JOIN comercial_liberacao_ciclo lc ON lc.id_ciclo = ci.id AND lc.id_liberacao = @Id
  LEFT JOIN comercial_cobranca c ON c.id_ciclo = ci.id AND c.tipo = 'ciclo' AND c.status IN ('aberta', 'processando')
 WHERE ci.id_estabelecimento = @IdEstabelecimento AND ci.status <> 'cancelado' AND ci.inicio > NOW()", l, tx, cancellationToken: ct))).ToList();

        public async Task<LiberacaoGestaoDto> RemoverAsync(Guid loja, Guid id, RemoverLiberacaoRequest r, int? usuarioId, CancellationToken ct = default)
        {
            var reduzir = Opcao(r.PrecoPlano, null, "precoPlano", "manter", "reduzir") == "reduzir";
            await using var cx = await _db.OpenConnectionAsync(ct);
            var antes = (await LerAsync(cx, loja, id, ct)).SingleOrDefault() ?? throw PagamentoException.NaoEncontrado("Liberação não encontrada.");
            if (antes.Situacao == SituacoesLiberacao.Removida)
                throw new PagamentoException(AssinaturaCodigos.SemMudanca, 409, "Esta liberação já foi removida.");

            // Extra que veio de outro caminho ganha o registro agora.
            await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO comercial_liberacao (id, id_estabelecimento, tipo, chave, nome, preco_normal, preco_cobrado, condicao, valido_ate, libera, id_compra, id_cobranca, situacao, autor_id, ativada_em, criada_em)
SELECT ce.id, ce.id_estabelecimento, 'extra', ce.produto_avulso_id::text, ce.nome, @Normal, ce.valor_total, @Condicao, ce.vigencia_fim, @Libera, ce.id, @Cobranca,
       @Situacao, ce.criado_por, ce.ativada_em, ce.created_at
  FROM compra_extra ce
 WHERE ce.id = @Id AND ce.id_estabelecimento = @Loja AND NOT EXISTS (SELECT 1 FROM comercial_liberacao l WHERE l.id_compra = ce.id)
ON CONFLICT DO NOTHING", new
            {
                Id = id, Loja = loja, Normal = antes.PrecoNormal, antes.Condicao, antes.Libera, Cobranca = antes.CobrancaId, antes.Situacao
            }, cancellationToken: ct));

            var antiga = await cx.QueryFirstAsync<LiberacaoRow>(new CommandDefinition(
                $"SELECT {LiberacoesSql.Colunas} FROM comercial_liberacao WHERE id = @Id", new { Id = id }, cancellationToken: ct));
            // O Pix da mensalidade que vai mudar de valor deixa de valer antes (chama o provedor, fora da transação).
            if (reduzir && antes.Situacao == SituacoesLiberacao.Ativa)
                foreach (var f in (await FuturasAsync(cx, null, antiga, ct)).Where(f => f.Cobranca != null && (f.Item > 0 || antiga.Tipo == TiposLiberacao.Plano)))
                    if (!await AssinaturaOperacoes.CancelarPagamentosDaCobrancaAsync(cx, _pix, _logger, f.Cobranca!.Value, loja, ct))
                        throw PagamentoException.Estado("Não deu para cancelar o pagamento aberto da próxima fatura. Nada mudou; tente de novo.", antes.Situacao);

            await using (var tx = await cx.BeginTransactionAsync(ct))
            {
                await GestaoAssinaturaService.TravarLojaAsync(cx, tx, loja, ct);
                var l = await cx.QueryFirstAsync<LiberacaoRow>(new CommandDefinition(
                    $"SELECT {LiberacoesSql.Colunas} FROM comercial_liberacao WHERE id = @Id FOR UPDATE", new { Id = id }, tx, cancellationToken: ct));
                await cx.ExecuteAsync(new CommandDefinition("UPDATE comercial_liberacao SET situacao = 'removida', encerrada_em = NOW() WHERE id = @Id",
                    new { Id = id }, tx, cancellationToken: ct));
                var esperando = antes.Situacao == SituacoesLiberacao.Aguardando;
                if (l.IdCobranca is { } cob && (esperando || reduzir)
                    && await AssinaturaSql.CobrancaAsync(cx, tx, cob, true, ct) is { Tipo: not TiposCobranca.Ciclo } avulsa && StatusCobrancaComercial.EmAberto(avulsa.Status))
                    await AssinaturaOperacoes.CancelarCobrancaAsync(cx, tx, avulsa, MotivosCancelamentoCobranca.Gestao, usuarioId, ct);

                var viva = await AssinaturaSql.VivaAsync(cx, tx, loja, true, ct);
                if (esperando)
                {
                    // Primeira fatura que esperava o pagamento: volta ao preço normal.
                    if (l.Tipo == TiposLiberacao.Plano && viva is { Status: StatusAssinatura.Pendente, IdCicloAtual: not null }
                        && viva.PlanoChave == l.Chave && viva.Preco == l.PrecoCobrado && l.PrecoNormal != l.PrecoCobrado)
                        await AssinaturaOperacoes.TrocarPendenteAsync(cx, tx, viva, l.Chave, viva.Periodicidade, l.PrecoNormal, usuarioId, ct);
                }
                else if (antes.Situacao == SituacoesLiberacao.Ativa)
                {
                    if (viva != null) await AjustarPrecoAsync(cx, tx, l, viva, reduzir, ct);
                    await LiberacoesSql.DesligarAcessoAsync(cx, tx, l, false, ct);
                }
                var resumo = $"{l.Nome} · preço {(reduzir ? "reduzido" : "mantido")}";
                await LiberacoesSql.HistoricoAsync(cx, tx, id, usuarioId, $"Removida ({(reduzir ? "reduzir" : "manter")} o preço).", ct);
                await GestaoAssinaturaService.RegistrarAsync(cx, tx, loja, usuarioId, "liberacao_removida", r.Motivo, resumo, ct);
                await JornadaDaLoja.RegistrarAsync(cx, tx, loja, usuarioId, $"Liberação removida: {l.Nome}", r.Motivo, ct);
                await tx.CommitAsync(ct);
            }
            await LimparAsync(loja, ct);
            return (await LerAsync(cx, loja, id, ct)).Single();
        }

        /// <summary>
        /// Item mensal: "reduzir" tira da próxima fatura; "manter" passa o valor para o preço do plano. Plano com condição especial:
        /// "reduzir" encerra a condição (a próxima fatura vai ao preço normal); "manter" deixa o preço atual.
        /// </summary>
        private static async Task AjustarPrecoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, LiberacaoRow l, AssinaturaRow a, bool reduzir, CancellationToken ct)
        {
            var futuras = await FuturasAsync(cx, tx, l, ct);
            if (l.Tipo == TiposLiberacao.Plano)
            {
                if (!reduzir || a.PlanoChave != l.Chave || a.Preco != l.PrecoCobrado) return;
                await cx.ExecuteAsync(new CommandDefinition("UPDATE assinatura SET preco = @P, versao = versao + 1, updated_at = NOW() WHERE id = @Id",
                    new { a.Id, P = l.PrecoNormal }, tx, cancellationToken: ct));
                foreach (var f in futuras.Where(f => f.PrecoDoCiclo == l.PrecoCobrado))
                {
                    await cx.ExecuteAsync(new CommandDefinition("UPDATE assinatura_ciclo SET preco = @P, updated_at = NOW() WHERE id = @C",
                        new { C = f.Ciclo, P = l.PrecoNormal }, tx, cancellationToken: ct));
                    if (f.Cobranca != null) await SomarNaCobrancaAsync(cx, tx, f, l.PrecoNormal - l.PrecoCobrado, 0, ct);
                }
                return;
            }
            if (!l.Recorrente || l.PrecoCobrado <= 0) return;
            if (!reduzir)
            {
                var mensal = l.PrecoCobrado * LiberacoesSql.Meses(a.Periodicidade);
                await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE assinatura SET preco = preco + @V, mudanca_preco = mudanca_preco + @V, versao = versao + 1, updated_at = NOW() WHERE id = @Id",
                    new { a.Id, V = mensal }, tx, cancellationToken: ct));
                foreach (var f in futuras)
                {
                    await cx.ExecuteAsync(new CommandDefinition("UPDATE assinatura_ciclo SET preco = preco + @V, updated_at = NOW() WHERE id = @C",
                        new { C = f.Ciclo, V = mensal }, tx, cancellationToken: ct));
                    // O valor da fatura não muda: a parte do item passa a ser plano.
                    if (f.Item > 0 && f.Cobranca != null)
                        await cx.ExecuteAsync(new CommandDefinition("UPDATE comercial_cobranca SET itens_valor = GREATEST(itens_valor - @V, 0), updated_at = NOW() WHERE id = @Id",
                            new { Id = f.Cobranca, V = f.Item }, tx, cancellationToken: ct));
                }
            }
            else
                foreach (var f in futuras.Where(f => f.Item > 0 && f.Cobranca != null))
                    await SomarNaCobrancaAsync(cx, tx, f, -f.Item!.Value, -f.Item.Value, ct);
            await cx.ExecuteAsync(new CommandDefinition("DELETE FROM comercial_liberacao_ciclo WHERE id_liberacao = @L AND id_ciclo = ANY(@C)",
                new { L = l.Id, C = futuras.Select(f => f.Ciclo).ToArray() }, tx, cancellationToken: ct));
        }

        /// <summary>Muda o valor de uma mensalidade futura; o próximo Pix nasce com chave nova. Sem valor, não há o que cobrar.</summary>
        private static async Task SomarNaCobrancaAsync(NpgsqlConnection cx, NpgsqlTransaction tx, MensalidadeFutura f, decimal diferenca, decimal itens,
            CancellationToken ct)
        {
            var c = await AssinaturaSql.CobrancaAsync(cx, tx, f.Cobranca!.Value, true, ct);
            if (c == null || !StatusCobrancaComercial.EmAberto(c.Status)) return;
            if (c.Valor + diferenca <= 0)
            {
                await AssinaturaOperacoes.CancelarCobrancaAsync(cx, tx, c, MotivosCancelamentoCobranca.Gestao, null, ct);
                await cx.ExecuteAsync(new CommandDefinition("UPDATE assinatura_ciclo SET status = 'pago', updated_at = NOW() WHERE id = @C",
                    new { C = f.Ciclo }, tx, cancellationToken: ct));
                return;
            }
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE comercial_cobranca SET valor = valor + @D, itens_valor = GREATEST(itens_valor + @I, 0), id_intent_atual = NULL, emissao = emissao + 1,
       versao = versao + 1, updated_at = NOW() WHERE id = @Id", new { c.Id, D = diferenca, I = itens }, tx, cancellationToken: ct));
        }

        private async Task LimparAsync(Guid loja, CancellationToken ct)
        {
            await AssinaturaOperacoes.CancelarPagamentosDeCanceladasAsync(_db, _pix, _logger, loja, ct);
            _cache.Remove(SituacaoComercialService.CacheKey(loja));
            _acesso?.InvalidateEstablishment(loja);
        }
    }

    /// <summary>A Gestão cria e remove; a loja só lê, sem autor, motivo e histórico.</summary>
    [ApiController]
    public sealed class LiberacoesController : PagamentoControllerBase
    {
        private readonly ILiberacoesService _service;
        private readonly ILogger<LiberacoesController> _logger;

        public LiberacoesController(ILiberacoesService service, ILogger<LiberacoesController> logger)
        {
            _service = service;
            _logger = logger;
        }

        private Task<IActionResult> Gestao<T>(Func<Task<T>> acao, int sucesso = 200) => Executar(() =>
        {
            if (!HttpContext.GetUserId().HasValue) throw new PagamentoException(PagamentoCodigos.NaoAutenticado, 401, "Entre de novo.");
            if (!HttpContext.IsSuperAdmin()) throw PagamentoException.SemPermissao("Só a Gestão da Zippy.");
            Response.Headers.CacheControl = "no-store";
            return acao();
        }, _logger, sucesso);

        [HttpGet("api/gestao/estabelecimentos/{id:guid}/liberacoes")]
        public Task<IActionResult> Listar(Guid id) => Gestao(() => _service.ListarAsync(id, HttpContext.RequestAborted));

        [HttpPost("api/gestao/estabelecimentos/{id:guid}/liberacoes")]
        public Task<IActionResult> Criar(Guid id, [FromBody] CriarLiberacaoRequest body) =>
            Gestao(() => _service.CriarAsync(id, body ?? new CriarLiberacaoRequest(), HttpContext.GetUserId(), HttpContext.RequestAborted), 201);

        [HttpPost("api/gestao/estabelecimentos/{id:guid}/liberacoes/{liberacao:guid}/remover")]
        public Task<IActionResult> Remover(Guid id, Guid liberacao, [FromBody] RemoverLiberacaoRequest body) =>
            Gestao(() => _service.RemoverAsync(id, liberacao, body ?? new RemoverLiberacaoRequest(), HttpContext.GetUserId(), HttpContext.RequestAborted));

        [HttpGet("api/v2/comercial/liberacoes")]
        public Task<IActionResult> DaLoja() => Executar<List<LiberacaoDto>>(async () =>
        {
            var loja = HttpContext.GetEstabelecimentoId() ?? throw PagamentoException.SemPermissao("Selecione uma loja.");
            Response.Headers.CacheControl = "no-store";
            return (await _service.ListarAsync(loja, HttpContext.RequestAborted)).Select(g => new LiberacaoDto
            {
                Id = g.Id, Tipo = g.Tipo, Chave = g.Chave, Nome = g.Nome, Lista = g.Lista, PrecoNormal = g.PrecoNormal, PrecoCobrado = g.PrecoCobrado,
                Condicao = g.Condicao, ValidoAte = g.ValidoAte, Mensalidades = g.Mensalidades, Recorrente = g.Recorrente, Libera = g.Libera,
                CobrancaId = g.CobrancaId, Situacao = g.Situacao, CriadaEm = g.CriadaEm
            }).ToList();
        }, _logger);
    }
}
