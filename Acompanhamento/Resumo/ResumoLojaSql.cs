using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Dias;
using APIBack.Acompanhamento.Saude;
using APIBack.GestaoLogica.Vendas;
using APIBack.Integrations.Ifood.Orders;
using APIBack.Payments.Assinaturas;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Acompanhamento.Resumo
{
    /// <summary>Le o que a ficha da loja operando mostra. Os dias, pedidos e vendas vem da mesma regra de <see cref="DiasOperacaoSql"/>.</summary>
    public static class ResumoLojaSql
    {
        private const string PedidoValido = "COALESCE(p.origem, '') <> 'simulador' AND COALESCE(p.status_pedido, 1) NOT IN (4, 6)";

        public static async Task<ResumoLojaDto> MontarAsync(NpgsqlDataSource db, Guid lojaId, int dias, DateTimeOffset agora, CancellationToken ct)
        {
            if (dias is not (7 or 30 or 90)) throw new SaudeException(422, "PERIODO_INVALIDO", "Escolha 7, 30 ou 90 dias.");
            await using var cx = await db.OpenConnectionAsync(ct);
            var entrada = (await SaudeSql.EntradasDasLojasAsync(cx, agora, lojaId, ct)).FirstOrDefault()
                ?? throw new SaudeException(404, "LOJA_NAO_ENCONTRADA", "Loja não encontrada.");

            var hojeComercial = FusoComercial.Data(agora);
            // As 4 semanas das regras; o fuso da loja corta o "hoje" la dentro.
            var mes = await DiasOperacaoSql.MontarAsync(cx, lojaId, hojeComercial.AddDays(-27), hojeComercial, agora, ct);
            var hoje = mes.Ate;
            var periodo = await DiasOperacaoSql.MontarAsync(cx, lojaId, hoje.AddDays(-(dias - 1)), hoje, agora, ct);
            var anterior = await DiasOperacaoSql.MontarAsync(cx, lojaId, periodo.De.AddDays(-dias), periodo.De.AddDays(-1), agora, ct);

            var pedidos = periodo.Dias.Sum(d => d.Pedidos);
            var vendas = periodo.Dias.Sum(d => d.Vendas);
            var (semana, variacaoSemana) = ResumoLojaRegras.SemanaContraMedia(mes.Dias, hoje);
            var totais = new TotaisResumoDto(pedidos, vendas, ResumoLojaRegras.Ticket(vendas, pedidos), semana, variacaoSemana,
                ResumoLojaRegras.Variacao(pedidos, anterior.Dias.Sum(d => d.Pedidos)));

            var mapa = await MapaAsync(cx, lojaId, hoje, ct);
            // Folga: o dia da semana que nao teve expediente em nenhuma das 4 semanas.
            var folgas = mes.Dias.GroupBy(d => (int)d.Data.DayOfWeek).Where(g => g.All(d => d.Estado == EstadosDia.Folga)).Select(g => g.Key).OrderBy(d => d).ToList();

            var (mais, parados, paradosTotal) = await ProdutosAsync(db, cx, lojaId, hoje, ct);

            var sinais = new List<SinalVitalDto>();
            var cardapio = await CardapioAsync(cx, lojaId, ct);
            sinais.Add(cardapio is { } c ? ResumoLojaRegras.Cardapio(c.Itens, c.SemFoto, c.Mexido, agora) : new("cardapio", "Cardápio", null, "Sem dado do cardápio."));
            sinais.Add(await WhatsappAsync(cx, lojaId, ct));
            sinais.Add(ResumoLojaRegras.Horario(mes.Dias, hoje));
            sinais.Add(ResumoLojaRegras.Mensalidade(entrada.PlanoContratado, entrada.ValorAtrasado, entrada.AtrasadoDesde, entrada.ProximoVencimento));

            return new ResumoLojaDto(lojaId, dias, periodo.De, periodo.Ate,
                periodo.Dias.Select(d => new DiaVendaDto(d.Data, d.Estado, d.Pedidos, d.Vendas, ResumoLojaRegras.Problema(d))).ToList(),
                totais, null, mapa, folgas, mais, parados, paradosTotal, sinais, ResumoLojaRegras.Alerta(mes.Dias, hoje), await ContatoAsync(cx, lojaId, ct));
        }

        private static Task<bool> ExisteAsync(NpgsqlConnection cx, string tabela, CancellationToken ct) => SaudeSql.ExisteAsync(cx, tabela, ct);

        /// <summary>
        /// Pedidos por dia da semana e hora (local) nas ultimas 4 semanas. A tabela pedido nao tem created_at: a hora do pedido e
        /// data_pedido, texto ja no horario da loja (a mesma leitura de <see cref="DiasOperacaoSql"/>). Texto fora do formato fica de fora.
        /// </summary>
        private static async Task<IReadOnlyList<CelulaMapaDto>> MapaAsync(NpgsqlConnection cx, Guid lojaId, DateOnly hoje, CancellationToken ct)
        {
            var linhas = await cx.QueryAsync<(int Dia, int Hora, int N)>(new CommandDefinition($@"
SELECT EXTRACT(DOW FROM LEFT(p.data_pedido::text, 16)::timestamp)::int, EXTRACT(HOUR FROM LEFT(p.data_pedido::text, 16)::timestamp)::int, COUNT(*)::int
  FROM pedido p
 WHERE p.id_estabelecimento = @Loja AND p.data_pedido::text ~ '^\d{{4}}-\d{{2}}-\d{{2}}[ T]\d{{2}}:\d{{2}}'
   AND LEFT(p.data_pedido::text, 10) >= @De AND {PedidoValido}
 GROUP BY 1, 2;", new { Loja = lojaId, De = hoje.AddDays(-27).ToString("yyyy-MM-dd") }, cancellationToken: ct));
            return linhas.Select(l => new CelulaMapaDto(l.Dia, l.Hora, l.N)).OrderBy(x => x.DiaSemana).ThenBy(x => x.Hora).ToList();
        }

        private sealed class ProdutoRow
        {
            public Guid Id { get; set; }
            public string Nome { get; set; } = "";
            public string? Foto { get; set; }
            public string? Emoji { get; set; }
            public bool AVenda { get; set; }
            public bool Antigo { get; set; }
        }

        /// <summary>
        /// Os 3 mais vendidos dos ultimos 30 dias (todos os canais, pelo leitor de itens vendidos) e os itens a venda, com mais de 30 dias
        /// de cadastro, sem venda no periodo. Sem as tabelas, nulos.
        /// </summary>
        private static async Task<(IReadOnlyList<ProdutoVendidoDto>?, IReadOnlyList<ProdutoParadoDto>?, int?)> ProdutosAsync(NpgsqlDataSource db, NpgsqlConnection cx,
            Guid lojaId, DateOnly hoje, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, "pedido_item", ct) || !await ExisteAsync(cx, "cardapio_produto", ct)) return (null, null, null);
            var ids = (await cx.QueryAsync<int>(new CommandDefinition($@"
SELECT p.id FROM pedido p
 WHERE p.id_estabelecimento = @Loja AND LEFT(p.data_pedido::text, 10) >= @De AND {PedidoValido};",
                new { Loja = lojaId, De = hoje.AddDays(-29).ToString("yyyy-MM-dd") }, cancellationToken: ct))).ToList();
            var vendidos = await new ItensVendidosLeitor(db).Ler(lojaId, ids, ct);
            var produtos = (await cx.QueryAsync<ProdutoRow>(new CommandDefinition(@"
SELECT id AS Id, nome AS Nome, imagem_url AS Foto, emoji AS Emoji, (deleted_at IS NULL AND ativo AND disponivel) AS AVenda,
       (created_at < NOW() - INTERVAL '30 days') AS Antigo
  FROM cardapio_produto WHERE id_estabelecimento = @Loja;", new { Loja = lojaId }, cancellationToken: ct))).ToList();
            var porId = produtos.ToDictionary(p => p.Id);

            var mais = vendidos.GroupBy(v => v.ProdutoId?.ToString() ?? IfoodItemLinkRules.NormalizeName(v.Nome))
                .Select(g =>
                {
                    var primeiro = g.First();
                    var p = primeiro.ProdutoId is { } id ? porId.GetValueOrDefault(id) : null;
                    return new ProdutoVendidoDto(p?.Id, p?.Nome ?? primeiro.Nome, p?.Foto, p?.Emoji, g.Sum(v => v.Quantidade));
                })
                .OrderByDescending(p => p.Quantidade).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).Take(3).ToList();

            var comVenda = vendidos.Where(v => v.ProdutoId.HasValue).Select(v => v.ProdutoId!.Value).ToHashSet();
            // Linha sem produto com o mesmo nome tambem conta: melhor deixar de sugerir do que sugerir tirar o que vende.
            var nomesVendidos = vendidos.Select(v => IfoodItemLinkRules.NormalizeName(v.Nome)).ToHashSet();
            var semVenda = produtos.Where(p => p.AVenda && p.Antigo && !comVenda.Contains(p.Id) && !nomesVendidos.Contains(IfoodItemLinkRules.NormalizeName(p.Nome))).ToList();
            var idsParados = semVenda.Select(p => p.Id).ToArray();
            var ultimas = idsParados.Length == 0 ? new Dictionary<Guid, string>() : (await cx.QueryAsync<(Guid Id, string Dia)>(new CommandDefinition($@"
SELECT pi.produto_id, MAX(LEFT(p.data_pedido::text, 10))
  FROM pedido_item pi JOIN pedido p ON p.id = pi.pedido_id
 WHERE p.id_estabelecimento = @Loja AND pi.produto_id = ANY(@Ids) AND {PedidoValido}
 GROUP BY pi.produto_id;", new { Loja = lojaId, Ids = idsParados }, cancellationToken: ct))).ToDictionary(x => x.Id, x => x.Dia);
            var parados = semVenda
                .Select(p => new ProdutoParadoDto(p.Id, p.Nome, p.Foto, p.Emoji, ultimas.TryGetValue(p.Id, out var d) && DateOnly.TryParse(d, out var data) ? data : null))
                .OrderBy(p => p.UltimaVenda ?? DateOnly.MinValue).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
            return (mais, parados.Take(3).ToList(), parados.Count);
        }

        private static async Task<(int Itens, int SemFoto, DateTimeOffset? Mexido)?> CardapioAsync(NpgsqlConnection cx, Guid lojaId, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, "cardapio_produto", ct)) return null;
            var r = await cx.QuerySingleAsync<(int Itens, int SemFoto, DateTime? Mexido)>(new CommandDefinition(@"
SELECT COUNT(*) FILTER (WHERE deleted_at IS NULL AND ativo AND disponivel)::int,
       COUNT(*) FILTER (WHERE deleted_at IS NULL AND ativo AND disponivel AND COALESCE(btrim(imagem_url), '') = '')::int,
       MAX(updated_at) AT TIME ZONE 'UTC'
  FROM cardapio_produto WHERE id_estabelecimento = @Loja;", new { Loja = lojaId }, cancellationToken: ct));
            return (r.Itens, r.SemFoto, r.Mexido is { } m ? new DateTimeOffset(DateTime.SpecifyKind(m, DateTimeKind.Utc)) : null);
        }

        private static async Task<SinalVitalDto> WhatsappAsync(NpgsqlConnection cx, Guid lojaId, CancellationToken ct)
        {
            if (!await ExisteAsync(cx, "canal_whatsapp", ct)) return new("whatsapp", "WhatsApp", null, "Sem dado do WhatsApp.");
            var c = await cx.QueryFirstOrDefaultAsync<(string Status, string Numero)?>(new CommandDefinition(@"
SELECT status, numero_e164 FROM canal_whatsapp WHERE id_estabelecimento = @Loja
 ORDER BY (status = 'ativo') DESC, updated_at_utc DESC LIMIT 1;", new { Loja = lojaId }, cancellationToken: ct));
            if (c is not { } x) return new("whatsapp", "Sem WhatsApp", false, "Nenhum número conectado.");
            return x.Status == "ativo"
                ? new("whatsapp", "WhatsApp", true, $"Conectado no número {x.Numero}.")
                : new("whatsapp", "WhatsApp parado", false, $"O número {x.Numero} está com situação \"{x.Status}\".");
        }

        /// <summary>O dono (primeiro usuario da loja) e o telefone do cadastro.</summary>
        private static async Task<ContatoLojaDto?> ContatoAsync(NpgsqlConnection cx, Guid lojaId, CancellationToken ct)
        {
            var telefone = await cx.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT COALESCE(whatsapp_e164, telefone)::text FROM estabelecimentos WHERE id = @Loja;", new { Loja = lojaId }, cancellationToken: ct));
            var nome = !await ExisteAsync(cx, "usuario_estabelecimentos", ct) ? null : await cx.ExecuteScalarAsync<string?>(new CommandDefinition(@"
SELECT u.nome::text FROM usuario_estabelecimentos ue JOIN usuario u ON u.id = ue.id_usuario AND u.deleted_at IS NULL
 WHERE ue.id_estabelecimento = @Loja ORDER BY ue.created_at LIMIT 1;", new { Loja = lojaId }, cancellationToken: ct));
            return nome == null && string.IsNullOrWhiteSpace(telefone) ? null : new ContatoLojaDto(nome, telefone);
        }
    }
}
