using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.DTOs.Delivery;
using APIBack.Model.Enum;
using APIBack.Repository.Interface;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Repository
{
    public sealed class PedidoConsultaRepository : IPedidoConsultaRepository
    {
        // Colunas legadas de pedido podem ser text/numeric/time/timestamp: tudo e lido como texto e
        // convertido com seguranca em C#. Valor mal formatado vira null naquele campo, nunca 500.
        private const string Numeric = @"'^-?[0-9]+(\.[0-9]+)?$'";
        private readonly NpgsqlDataSource _dataSource;
        private static volatile bool _externalSchemaKnown;

        public PedidoConsultaRepository(NpgsqlDataSource dataSource)
        {
            _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
        }

        public async Task<PedidoListaDto> ListAsync(Guid estabelecimentoId, PedidoFiltro filtro)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            var core = await PedidoColumnTypes.HasCoreSchemaAsync(connection, null);

            var origemExpr = core ? "p.origem" : "CASE WHEN p.id_ifood IS NOT NULL THEN 'ifood' ELSE 'atendente' END";
            var coverJoin = core ? @"
  LEFT JOIN LATERAL (
      SELECT i.nome AS ItemNome, cp.imagem_url AS ImagemUrl
        FROM pedido_item i
        LEFT JOIN cardapio_produto cp
          ON cp.id = i.produto_id AND cp.id_estabelecimento = p.id_estabelecimento
       WHERE i.pedido_id = p.id
       ORDER BY i.preco_unitario DESC, i.ordem, i.id
       LIMIT 1
  ) capa ON TRUE" : string.Empty;
            var coverNameExpr = core ? "capa.ItemNome" : "NULL::text";
            var coverImageExpr = core ? "capa.ImagemUrl" : "NULL::text";
            // O schema nao muda em runtime: depois do primeiro true a sonda sai do caminho de cada request.
            var externalSchema = _externalSchemaKnown || await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('ifood_order_links') IS NOT NULL AND to_regclass('ifood_order_snapshots') IS NOT NULL");
            if (externalSchema) _externalSchemaKnown = true;
            var nativeDate = await PedidoColumnTypes.IsNativeDateAsync(connection, null, "data_pedido");
            var (where, parameters) = BuildWhere(estabelecimentoId, filtro, origemExpr, externalSchema, nativeDate,
                filtro.DiaOperacional != null && await PedidoDiaOperacional.ExisteColunaAsync(connection));
            if (filtro.ConversaId.HasValue)
            {
                // Pedidos da conversa: os ligados a ela (coluna do nucleo) e os feitos pelo telefone do cliente dela.
                var phone = await connection.ExecuteScalarAsync<string?>(@"
SELECT cl.telefone_e164 FROM conversas c JOIN clientes cl ON cl.id = c.id_cliente
 WHERE c.id = @ConversaId AND c.id_estabelecimento = @EstabelecimentoId;",
                    new { ConversaId = filtro.ConversaId.Value, EstabelecimentoId = estabelecimentoId });
                var key = PhoneKey.From(phone);
                parameters.Add("ConversaId", filtro.ConversaId.Value);
                parameters.Add("PhoneKey", key);
                where += " AND (" + (core ? "p.conversa_id = @ConversaId OR " : "") +
                    "(@PhoneKey::text IS NOT NULL AND RIGHT(regexp_replace(p.telefone_cliente::text, '[^0-9]', '', 'g'), 11) = @PhoneKey::text))";
            }
            if (filtro.ClienteId.HasValue)
            {
                // Historico real do cliente (Fase 3c): ligados a ele pelo nucleo e, de reserva, os
                // antigos/do cardapio web sem cliente_id gravado, pelo telefone do cadastro.
                var phone = await connection.ExecuteScalarAsync<string?>(
                    "SELECT telefone_e164 FROM clientes WHERE id = @ClienteId AND id_estabelecimento = @EstabelecimentoId;",
                    new { ClienteId = filtro.ClienteId.Value, EstabelecimentoId = estabelecimentoId });
                var clientePhoneKey = PhoneKey.From(phone);
                parameters.Add("ClienteId", filtro.ClienteId.Value);
                parameters.Add("ClientePhoneKey", clientePhoneKey);
                where += " AND (" + (core ? "p.cliente_id = @ClienteId OR " : "") +
                    "(@ClientePhoneKey::text IS NOT NULL AND RIGHT(regexp_replace(p.telefone_cliente::text, '[^0-9]', '', 'g'), 11) = @ClientePhoneKey::text))";
            }

            var total = await connection.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM pedido p WHERE {where};", parameters);

            parameters.Add("Limit", filtro.PageSize);
            parameters.Add("Offset", filtro.Offset);
            var rows = (await connection.QueryAsync<ResumoRow>($@"
SELECT p.id AS Id,
       COALESCE(p.status_pedido, 1) AS StatusPedido,
       {origemExpr}::text AS Origem,
       to_jsonb(p)->>'modalidade' AS Modalidade,
       p.nome_cliente::text AS NomeCliente,
       p.telefone_cliente::text AS TelefoneCliente,
       COALESCE(p.entrega_bairro, p.region)::text AS Bairro,
       p.endereco_entrega::text AS EnderecoEntrega,
       CASE WHEN p.value::text ~ {Numeric} THEN p.value::text::NUMERIC END AS Total,
       {(core ? "p.subtotal" : "NULL::NUMERIC")} AS Subtotal,
       {(core ? "p.taxa_entrega" : "NULL::NUMERIC")} AS TaxaEntrega,
       p.tipo_pagamento::text AS FormaPagamento,
       p.data_pedido::text AS DataPedidoRaw,
       p.motoboy_responsavel AS MotoboyId,
       m.nome::text AS MotoboyNome,
       p.items::text AS Items,
       {(core ? "p.conversa_id" : "NULL::UUID")} AS ConversaId,
       {coverNameExpr} AS CapaItemNome,
       {coverImageExpr} AS CapaImagemUrl
  FROM pedido p
  LEFT JOIN motoboy m ON m.id = p.motoboy_responsavel
 {coverJoin}
 WHERE {where}
 ORDER BY p.id DESC
 LIMIT @Limit OFFSET @Offset;", parameters)).ToList();

            var summaries = rows.Select(ToResumo).ToList();
            if (summaries.Any(p => p.Origem == "ifood"))
            {
                var identities = await APIBack.Integrations.Ifood.Orders.IfoodOrderReadModel.IdentitiesAsync(connection, estabelecimentoId,
                    summaries.Where(p => p.Origem == "ifood").Select(p => p.Id).ToArray());
                foreach (var summary in summaries)
                    if (identities.TryGetValue(summary.Id, out var identity))
                    {
                        summary.IdentidadeExterna = identity; summary.Total = identity.OrderAmount;
                        summary.Subtotal = identity.Subtotal; summary.TaxaEntrega = identity.DeliveryFee;
                        summary.QuantidadeItens = identity.DataIsCurrent ? identity.ItemCount : 0;
                        if (!identity.DataIsCurrent) { summary.EnderecoEntrega = null; summary.Bairro = null; summary.FormaPagamento = null; }
                    }
            }
            return new PedidoListaDto
            {
                Itens = summaries,
                Total = total,
                Page = filtro.Page,
                PageSize = filtro.PageSize
            };
        }

        private static volatile bool _versionSchemaKnown;

        public async Task<long?> GetListVersionAsync(Guid estabelecimentoId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            if (!_versionSchemaKnown)
            {
                if (!await connection.ExecuteScalarAsync<bool>("SELECT to_regclass('pedido_lista_versao') IS NOT NULL")) return null;
                _versionSchemaKnown = true;
            }
            return await connection.ExecuteScalarAsync<long?>(
                "SELECT COALESCE((SELECT versao FROM pedido_lista_versao WHERE estabelecimento_id = @EstabelecimentoId), 0)",
                new { EstabelecimentoId = estabelecimentoId });
        }

        public async Task<PedidoDetalheDto?> GetAsync(Guid estabelecimentoId, int pedidoId)
        {
            await using var connection = await _dataSource.OpenConnectionAsync();
            var core = await PedidoColumnTypes.HasCoreSchemaAsync(connection, null);
            var origemExpr = core ? "p.origem" : "CASE WHEN p.id_ifood IS NOT NULL THEN 'ifood' ELSE 'atendente' END";
            var coverJoin = core ? @"
  LEFT JOIN LATERAL (
      SELECT i.nome AS ItemNome, cp.imagem_url AS ImagemUrl
        FROM pedido_item i
        LEFT JOIN cardapio_produto cp
          ON cp.id = i.produto_id AND cp.id_estabelecimento = p.id_estabelecimento
       WHERE i.pedido_id = p.id
       ORDER BY i.preco_unitario DESC, i.ordem, i.id
       LIMIT 1
  ) capa ON TRUE" : string.Empty;
            var coverNameExpr = core ? "capa.ItemNome" : "NULL::text";
            var coverImageExpr = core ? "capa.ImagemUrl" : "NULL::text";

            // Bloco 7: nome do cadastro do cliente (por cliente_id; sem ele, pelo telefone) para avisar quando o pedido veio com outro nome.
            const string porTelefone = @"(SELECT cl.nome FROM clientes cl
                 WHERE cl.id_estabelecimento = p.id_estabelecimento AND cl.ativo = TRUE
                   AND length(regexp_replace(COALESCE(p.telefone_cliente::text, ''), '\D', '', 'g')) >= 10
                   AND regexp_replace(cl.telefone_e164, '\D', '', 'g') IN (regexp_replace(p.telefone_cliente::text, '\D', '', 'g'), '55' || regexp_replace(p.telefone_cliente::text, '\D', '', 'g'))
                 ORDER BY cl.data_criacao LIMIT 1)";
            var nomeNoCadastroExpr = core
                ? $"COALESCE((SELECT cl.nome FROM clientes cl WHERE cl.id = p.cliente_id), {porTelefone})::text"
                : $"{porTelefone}::text";

            var row = await connection.QueryFirstOrDefaultAsync<DetalheRow>($@"
SELECT p.id AS Id,
       COALESCE(p.status_pedido, 1) AS StatusPedido,
       {origemExpr}::text AS Origem,
       p.nome_cliente::text AS NomeCliente,
       p.telefone_cliente::text AS TelefoneCliente,
       COALESCE(p.entrega_bairro, p.region)::text AS Bairro,
       p.endereco_entrega::text AS EnderecoEntrega,
       CASE WHEN p.value::text ~ {Numeric} THEN p.value::text::NUMERIC END AS Total,
       {(core ? "p.subtotal" : "NULL::NUMERIC")} AS Subtotal,
       {(core ? "p.taxa_entrega" : "NULL::NUMERIC")} AS TaxaEntrega,
       p.tipo_pagamento::text AS FormaPagamento,
       p.data_pedido::text AS DataPedidoRaw,
       p.motoboy_responsavel AS MotoboyId,
       m.nome::text AS MotoboyNome,
       p.items::text AS Items,
       {(core ? "p.conversa_id" : "NULL::UUID")} AS ConversaId,
       p.entrega_rua::text AS Rua,
       p.entrega_numero::text AS Numero,
       p.entrega_cidade::text AS Cidade,
       p.entrega_estado::text AS Estado,
       p.entrega_cep::text AS Cep,
       CASE WHEN p.latitude::text ~ {Numeric} THEN p.latitude::text::DOUBLE PRECISION END AS Latitude,
       CASE WHEN p.longitude::text ~ {Numeric} THEN p.longitude::text::DOUBLE PRECISION END AS Longitude,
       p.observacoes::text AS Observacoes,
       CASE WHEN p.troco::text ~ {Numeric} THEN p.troco::text::NUMERIC END AS Troco,
       p.status_pagamento::text AS StatusPagamento,
       p.previsao_entrega::text AS PrevisaoEntregaRaw,
       p.codigo_entrega::text AS CodigoEntrega,
       {nomeNoCadastroExpr} AS NomeNoCadastro,
       {coverNameExpr} AS CapaItemNome,
       {coverImageExpr} AS CapaImagemUrl
  FROM pedido p
  LEFT JOIN motoboy m ON m.id = p.motoboy_responsavel
 {coverJoin}
 WHERE p.id = @PedidoId AND p.id_estabelecimento = @EstabelecimentoId;",
                new { PedidoId = pedidoId, EstabelecimentoId = estabelecimentoId });
            if (row == null) return null;

            var itens = new List<PedidoItemDto>();
            if (core)
            {
                var structured = await connection.QueryAsync<ItemRow>(@"
SELECT i.id::text AS ItemId, i.produto_id AS ProdutoId, i.nome AS Nome, i.quantidade AS Quantidade,
       i.preco_unitario AS PrecoUnitario, i.observacao AS Observacao,
       i.adicionais::text AS Adicionais, cp.imagem_url AS ImagemUrl
  FROM pedido_item i
  LEFT JOIN cardapio_produto cp ON cp.id = i.produto_id AND cp.id_estabelecimento = @EstabelecimentoId
 WHERE i.pedido_id = @PedidoId ORDER BY i.ordem, i.id;",
                    new { PedidoId = pedidoId, EstabelecimentoId = estabelecimentoId });
                itens = structured.Select(ToItem).ToList();
            }
            if (itens.Count == 0) itens = LegacyItemsParser.Parse(row.Items);
            await CardapioMotoboyAttentionRepository.ApplyAsync(connection, null, estabelecimentoId, itens);

            var anchor = DeliveryRules.ParseStoredDateTime(row.DataPedidoRaw);
            var detail = new PedidoDetalheDto
            {
                Rua = row.Rua,
                Numero = row.Numero,
                Cidade = row.Cidade,
                Estado = row.Estado,
                Cep = row.Cep,
                Latitude = row.Latitude,
                Longitude = row.Longitude,
                Observacoes = row.Observacoes,
                Troco = row.Troco,
                StatusPagamento = row.StatusPagamento,
                PrevisaoEntrega = DeliveryRules.ParseStoredDateTime(row.PrevisaoEntregaRaw, anchor),
                CodigoEntrega = row.CodigoEntrega,
                NomeNoCadastro = string.IsNullOrWhiteSpace(row.NomeNoCadastro) ? null : row.NomeNoCadastro.Trim(),
                Itens = itens
            };
            Fill(detail, row);
            // Chat novo: pronto e versão para a troca de endereço (mesma leitura do PATCH, então a versão sempre bate).
            if (await PedidoQueueRepository.LerEstadoDoPedidoAsync(connection, null, estabelecimentoId, pedidoId) is { } estadoChat)
            {
                detail.ProntoEm = estadoChat.ProntoEm;
                detail.Versao = estadoChat.Versao;
            }
            if (detail.Origem == "ifood")
            {
                var identities = await APIBack.Integrations.Ifood.Orders.IfoodOrderReadModel.IdentitiesAsync(connection, estabelecimentoId, new[] { pedidoId });
                if (identities.TryGetValue(pedidoId, out var identity))
                {
                    detail.IdentidadeExterna = identity; detail.Total = identity.OrderAmount;
                    detail.Subtotal = identity.Subtotal; detail.TaxaEntrega = identity.DeliveryFee;
                    detail.QuantidadeItens = identity.DataIsCurrent ? identity.ItemCount : 0;
                    detail.PedidoIfood = await APIBack.Integrations.Ifood.Orders.IfoodOrderReadModel.DetailsAsync(connection, estabelecimentoId, pedidoId, identity.ActiveCommand == null);
                    detail.DisputasIfood = await APIBack.Integrations.Ifood.Orders.IfoodOrderReadModel.DisputesAsync(connection, estabelecimentoId, pedidoId);
                    // DTO legado usa quantidades inteiras e total calculado. O snapshot externo é o contrato fiel.
                    detail.Itens.Clear();
                    if (!identity.DataIsCurrent)
                    {
                        detail.Subtotal = detail.TaxaEntrega = detail.Troco = null;
                        detail.StatusPagamento = "requer_revisao";
                        detail.FormaPagamento = null;
                        detail.EnderecoEntrega = detail.Bairro = detail.Rua = detail.Numero = detail.Cidade = detail.Estado = detail.Cep = null;
                        detail.Latitude = detail.Longitude = null;
                    }
                }
            }
            return detail;
        }

        internal static (string Where, DynamicParameters Parameters) BuildWhere(Guid estabelecimentoId, PedidoFiltro filtro, string origemExpr, bool externalSchema, bool nativeDate = false, bool diaOperacionalColuna = false)
        {
            var clauses = new List<string> { "p.id_estabelecimento = @EstabelecimentoId" };
            var parameters = new DynamicParameters();
            parameters.Add("EstabelecimentoId", estabelecimentoId);

            if (filtro.Modalidade.Length > 0 || filtro.Preparo.Length > 0)
            {
                clauses.Add(externalSchema ? """
EXISTS(SELECT 1 FROM ifood_order_links il JOIN ifood_order_snapshots iss USING(merchant_id,external_order_id,estabelecimento_id)
WHERE il.pedido_id=p.id AND il.estabelecimento_id=p.id_estabelecimento
AND (cardinality(@Modalidade::text[])=0 OR iss.order_type=ANY(@Modalidade)
OR ('UNKNOWN'=ANY(@Modalidade) AND iss.order_type NOT IN('DELIVERY','TAKEOUT','DINE_IN')))
AND (cardinality(@Preparo::text[])=0 OR iss.preparation_state=ANY(@Preparo)))
""" : "FALSE");
                parameters.Add("Modalidade", filtro.Modalidade);
                parameters.Add("Preparo", filtro.Preparo);
            }

            if (filtro.Status.Length > 0)
            {
                clauses.Add("COALESCE(p.status_pedido, 1) = ANY(@Status)");
                parameters.Add("Status", filtro.Status);
            }
            if (filtro.Origem.Length > 0)
            {
                clauses.Add($"{origemExpr} = ANY(@Origem)");
                parameters.Add("Origem", filtro.Origem);
            }
            // Coluna date/timestamp: comparacao direta em faixa [De, Ate+1), que usa o indice (id_estabelecimento, data_pedido)
            // e mantem a mesma semantica do texto AAAA-MM-DD no fuso da sessao. Coluna de texto (legado): comparacao textual
            // em AAAA-MM-DD; datas legadas dd/MM/AAAA nao casam com o periodo (ficam de fora quando ele e informado).
            if (filtro.DiaOperacional != null)
            {
                // Dia operacional (expediente): o pedido feito depois da meia-noite de um expediente que virou a noite pertence ao dia dele,
                // nao a data do calendario. Vale o vinculo gravado na criacao; pedido antigo (sem vinculo) cai na data do pedido, nunca e reescrito.
                // A faixa em data_pedido ([D, D+2)) so existe para usar o indice; o vinculo e quem decide.
                if (diaOperacionalColuna)
                {
                    clauses.Add("COALESCE(p.dia_operacional::text, LEFT(p.data_pedido::text, 10)) = @DiaOperacional");
                    if (nativeDate) clauses.Add("p.data_pedido >= CAST(@DiaOperacional AS date) AND p.data_pedido < CAST(@DiaOperacional AS date) + 2");
                }
                else
                    clauses.Add(nativeDate
                        ? "p.data_pedido >= CAST(@DiaOperacional AS date) AND p.data_pedido < CAST(@DiaOperacional AS date) + 1"
                        : "LEFT(p.data_pedido::text, 10) = @DiaOperacional");
                parameters.Add("DiaOperacional", filtro.DiaOperacional);
            }
            else
            {
                if (filtro.De != null)
                {
                    clauses.Add(nativeDate ? "p.data_pedido >= CAST(@De AS date)" : "LEFT(p.data_pedido::text, 10) >= @De");
                    parameters.Add("De", filtro.De);
                }
                if (filtro.Ate != null)
                {
                    clauses.Add(nativeDate ? "p.data_pedido < CAST(@Ate AS date) + 1" : "LEFT(p.data_pedido::text, 10) <= @Ate");
                    parameters.Add("Ate", filtro.Ate);
                }
            }
            if (filtro.BuscaLike != null)
            {
                var text = "(p.nome_cliente::text ILIKE @Like OR p.endereco_entrega::text ILIKE @Like OR p.region::text ILIKE @Like OR p.telefone_cliente::text ILIKE @Like)";
                var externalSearch = externalSchema ? """
 OR EXISTS(SELECT 1 FROM ifood_order_links il WHERE il.pedido_id=p.id AND il.estabelecimento_id=p.id_estabelecimento
AND (il.display_number ILIKE @Like OR il.external_order_id::text ILIKE @Like OR il.display_number=@ExternalNumber))
""" : string.Empty;
                parameters.Add("ExternalNumber", filtro.BuscaDigitos);
                if (filtro.BuscaDigitos != null)
                {
                    var byNumber = new List<string> { "p.telefone_cliente::text LIKE '%' || @Digitos || '%'" };
                    if (filtro.BuscaId.HasValue)
                    {
                        byNumber.Add("p.id = @BuscaId");
                        parameters.Add("BuscaId", filtro.BuscaId.Value);
                    }
                    parameters.Add("Digitos", filtro.BuscaDigitos);
                    clauses.Add("(" + string.Join(" OR ", byNumber) + externalSearch + ")");
                }
                else
                {
                    clauses.Add("(" + text + externalSearch + ")");
                }
                parameters.Add("Like", filtro.BuscaLike);
            }

            return (string.Join(" AND ", clauses), parameters);
        }

        private static PedidoResumoDto ToResumo(ResumoRow row)
        {
            var dto = new PedidoResumoDto();
            Fill(dto, row);
            return dto;
        }

        private static void Fill(PedidoResumoDto dto, ResumoRow row)
        {
            dto.Id = row.Id;
            dto.Status = StatusPedidoExtensions.ToApiKey(row.StatusPedido);
            dto.Origem = row.Origem ?? "atendente";
            dto.NomeCliente = row.NomeCliente;
            dto.Modalidade = row.Modalidade;
            dto.TelefoneCliente = row.TelefoneCliente;
            dto.Bairro = row.Bairro;
            dto.EnderecoEntrega = row.EnderecoEntrega;
            dto.Total = row.Total;
            dto.Subtotal = row.Subtotal;
            dto.TaxaEntrega = row.TaxaEntrega;
            dto.FormaPagamento = row.FormaPagamento;
            dto.CriadoEm = DeliveryRules.ParseStoredDateTime(row.DataPedidoRaw);
            dto.MotoboyId = row.MotoboyId;
            dto.MotoboyNome = row.MotoboyNome;
            var itensDaColuna = LegacyItemsParser.Parse(row.Items);
            dto.QuantidadeItens = itensDaColuna.Sum(item => Math.Max(1, item.Quantidade));
            dto.ItensDiferentes = dto.Origem == "ifood" || itensDaColuna.Count == 0
                ? null
                : itensDaColuna.Select(item => item.Nome).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            dto.ConversaId = row.ConversaId;
            dto.CapaItemNome = row.CapaItemNome;
            dto.CapaImagemUrl = row.CapaImagemUrl;
        }

        internal static PedidoItemDto ToItem(ItemRow row)
        {
            var addons = new List<PedidoAdicionalDto>();
            if (!string.IsNullOrWhiteSpace(row.Adicionais))
            {
                try
                {
                    using var doc = JsonDocument.Parse(row.Adicionais);
                    foreach (var element in doc.RootElement.EnumerateArray())
                    {
                        var id = element.TryGetProperty("id", out var idElement) && Guid.TryParse(idElement.GetString(), out var parsedId)
                            ? parsedId
                            : (Guid?)null;
                        var nome = element.TryGetProperty("nome", out var n) ? n.GetString() : null;
                        var preco = element.TryGetProperty("preco", out var p) && p.TryGetDecimal(out var d) ? d : 0m;
                        var quantidade = element.TryGetProperty("quantidade", out var q) && q.TryGetInt32(out var count) && count is > 0 and <= 1000 ? count : 1;
                        if (!string.IsNullOrWhiteSpace(nome)) addons.Add(new PedidoAdicionalDto { Id = id, Nome = nome!, Preco = preco, Quantidade = quantidade });
                    }
                }
                catch (JsonException)
                {
                    // adicionais ilegiveis: o item aparece sem eles em vez de derrubar o detalhe
                }
            }
            return new PedidoItemDto
            {
                ItemId = row.ItemId,
                ProdutoId = row.ProdutoId,
                Nome = row.Nome,
                Quantidade = row.Quantidade,
                PrecoUnitario = row.PrecoUnitario,
                Observacao = row.Observacao,
                Adicionais = addons,
                Total = decimal.Round(row.Quantidade * (row.PrecoUnitario + addons.Sum(a => a.Preco)), 2),
                ImagemUrl = row.ImagemUrl
            };
        }

        private class ResumoRow
        {
            public int Id { get; set; }
            public int StatusPedido { get; set; }
            public string? Origem { get; set; }
            public string? NomeCliente { get; set; }
            public string? Modalidade { get; set; }
            public string? TelefoneCliente { get; set; }
            public string? Bairro { get; set; }
            public string? EnderecoEntrega { get; set; }
            public decimal? Total { get; set; }
            public decimal? Subtotal { get; set; }
            public decimal? TaxaEntrega { get; set; }
            public string? FormaPagamento { get; set; }
            public string? DataPedidoRaw { get; set; }
            public int? MotoboyId { get; set; }
            public string? MotoboyNome { get; set; }
            public string? Items { get; set; }
            public Guid? ConversaId { get; set; }
            public string? CapaItemNome { get; set; }
            public string? CapaImagemUrl { get; set; }
        }

        private sealed class DetalheRow : ResumoRow
        {
            public string? Rua { get; set; }
            public string? Numero { get; set; }
            public string? Cidade { get; set; }
            public string? Estado { get; set; }
            public string? Cep { get; set; }
            public double? Latitude { get; set; }
            public double? Longitude { get; set; }
            public string? Observacoes { get; set; }
            public decimal? Troco { get; set; }
            public string? StatusPagamento { get; set; }
            public string? PrevisaoEntregaRaw { get; set; }
            public string? CodigoEntrega { get; set; }
            public string? NomeNoCadastro { get; set; }
        }

        internal sealed class ItemRow
        {
            public string? ItemId { get; set; }
            public Guid? ProdutoId { get; set; }
            public string Nome { get; set; } = string.Empty;
            public int Quantidade { get; set; }
            public decimal PrecoUnitario { get; set; }
            public string? Observacao { get; set; }
            public string? Adicionais { get; set; }
            public string? ImagemUrl { get; set; }
        }
    }
}
