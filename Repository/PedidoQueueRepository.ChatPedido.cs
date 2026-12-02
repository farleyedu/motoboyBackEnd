using System.Globalization;
using System.Text.Json;
using APIBack.Atendimento.Chat;
using APIBack.DTOs.Delivery;
using APIBack.Model.Enum;
using APIBack.Service;
using Dapper;
using Npgsql;

namespace APIBack.Repository;

/// <summary>Pronto e troca de endereço pedidos pelo chat novo (CONTRATO §4.3). Nada aqui avisa o cliente.</summary>
public interface IPedidoNoChat
{
    Task<ProntoDoPedidoDto> MarcarProntoAsync(Guid estabelecimentoId, int actorUserId, int pedidoId);
    Task<ProntoDoPedidoDto> DesmarcarProntoAsync(Guid estabelecimentoId, int actorUserId, int pedidoId);
    Task<TrocaDeEnderecoDto> TrocarEnderecoAsync(Guid estabelecimentoId, int actorUserId, int pedidoId, TrocaDeEnderecoRequest request,
        RestaurantSettingsDto loja, IReadOnlyList<DeliveryZonaDto> zonas);
}

public sealed class ProntoDoPedidoDto
{
    public int PedidoId { get; init; }
    public string Status { get; init; } = "";
    public DateTimeOffset? ProntoEm { get; init; }
    public int? ProntoPor { get; init; }
    public int? Etapa { get; init; }
    /// <summary>Já estava assim: nada foi gravado nem emitido.</summary>
    public bool SemMudanca { get; init; }
}

public sealed class TrocaDeEnderecoDto
{
    public int PedidoId { get; init; }
    public string Versao { get; init; } = "";
    public string EnderecoEntrega { get; init; } = "";
    public decimal? TaxaEntrega { get; init; }
    public decimal? Total { get; init; }
    public double? DistanciaKm { get; init; }
    public bool ForaDaArea { get; init; }
    public bool TaxaAlterada { get; init; }
    public bool MotoboyAvisado { get; init; }
    public List<string> Avisos { get; init; } = new();
}

public sealed partial class PedidoQueueRepository : IPedidoNoChat
{
    /// <summary>O que a troca de endereço lê do pedido, tudo como texto (as colunas legadas variam de tipo).</summary>
    internal sealed class EstadoDoPedido
    {
        public int StatusPedido { get; set; }
        public int? MotoboyId { get; set; }
        public string? EnderecoEntrega { get; set; }
        public string? Rua { get; set; }
        public string? Numero { get; set; }
        public string? Bairro { get; set; }
        public string? Cidade { get; set; }
        public string? Estado { get; set; }
        public string? Cep { get; set; }
        public string? Latitude { get; set; }
        public string? Longitude { get; set; }
        public string? Taxa { get; set; }
        public string? Valor { get; set; }
        public string? Subtotal { get; set; }
        public string? StatusPagamento { get; set; }
        public string? Modalidade { get; set; }
        public DateTimeOffset? ProntoEm { get; set; }
        public int? ProntoPor { get; set; }

        public string StatusKey => StatusPedidoExtensions.ToApiKey(StatusPedido);
        public string Versao => VersaoDoPedido.Calcular(StatusPedido.ToString(CultureInfo.InvariantCulture), MotoboyId?.ToString(CultureInfo.InvariantCulture),
            EnderecoEntrega, Rua, Numero, Bairro, Cidade, Estado, Cep, Latitude, Longitude, Taxa, Valor);
    }

    /// <summary>Lê o estado (e a versão) do pedido; nulo se não é da loja. Sem a migração do chat novo, pronto vem nulo.</summary>
    internal static async Task<EstadoDoPedido?> LerEstadoDoPedidoAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid loja, int pedidoId)
    {
        var core = await PedidoColumnTypes.HasCoreSchemaAsync(cx, tx);
        var modalidade = await PedidoColumnTypes.HasModalidadeAsync(cx, tx) ? "p.modalidade::text" : "NULL::text";
        var pronto = await ChatSchema.ProntoAsync(cx, tx);
        return await cx.QuerySingleOrDefaultAsync<EstadoDoPedido>($@"
SELECT COALESCE(p.status_pedido, 1) AS StatusPedido, p.motoboy_responsavel AS MotoboyId,
       p.endereco_entrega::text AS EnderecoEntrega, p.entrega_rua::text AS Rua, p.entrega_numero::text AS Numero,
       COALESCE(p.entrega_bairro, p.region)::text AS Bairro, p.entrega_cidade::text AS Cidade, p.entrega_estado::text AS Estado,
       p.entrega_cep::text AS Cep, p.latitude::text AS Latitude, p.longitude::text AS Longitude,
       {(core ? "p.taxa_entrega::text" : "NULL::text")} AS Taxa, p.value::text AS Valor, {(core ? "p.subtotal::text" : "NULL::text")} AS Subtotal,
       p.status_pagamento::text AS StatusPagamento, {modalidade} AS Modalidade,
       {(pronto ? "p.pronto_em" : "NULL::timestamptz")} AS ProntoEm, {(pronto ? "p.pronto_por" : "NULL::int")} AS ProntoPor
  FROM pedido p
 WHERE p.id = @PedidoId AND p.id_estabelecimento = @Loja;", new { PedidoId = pedidoId, Loja = loja }, tx);
    }

    public async Task<ProntoDoPedidoDto> MarcarProntoAsync(Guid estabelecimentoId, int actorUserId, int pedidoId)
    {
        await using var cx = await _dataSource.OpenConnectionAsync();
        await using var tx = await cx.BeginTransactionAsync();
        var estado = await TravarParaProntoAsync(cx, tx, estabelecimentoId, pedidoId);
        if (estado.ProntoEm.HasValue)
        {
            await tx.CommitAsync();
            return Pronto(pedidoId, estado, semMudanca: true);
        }
        if (!ProntoRegras.PodeMarcar(estado.StatusKey))
            throw new DeliveryDomainException(409, "PRONTO_INDISPONIVEL", estado.StatusKey == "rascunho"
                ? "Confirme o pedido antes de marcar pronto."
                : "Este pedido já saiu ou foi encerrado: não dá para marcar pronto.", new { status = estado.StatusKey });

        estado.ProntoEm = new DateTimeOffset(DateTime.SpecifyKind(await cx.ExecuteScalarAsync<DateTime>(
            "UPDATE pedido SET pronto_em = NOW(), pronto_por = @Ator WHERE id = @PedidoId AND id_estabelecimento = @Loja RETURNING pronto_em;",
            new { Ator = Ator(actorUserId), PedidoId = pedidoId, Loja = estabelecimentoId }, tx), DateTimeKind.Utc));
        estado.ProntoPor = Ator(actorUserId);
        await RegistrarEventoAsync(cx, tx, estabelecimentoId, pedidoId, "pronto", actorUserId, null);
        await PublishOrderEventAsync(cx, tx, estabelecimentoId, actorUserId, pedidoId, "ready", "atendente");
        await tx.CommitAsync();
        return Pronto(pedidoId, estado, semMudanca: false);
    }

    public async Task<ProntoDoPedidoDto> DesmarcarProntoAsync(Guid estabelecimentoId, int actorUserId, int pedidoId)
    {
        await using var cx = await _dataSource.OpenConnectionAsync();
        await using var tx = await cx.BeginTransactionAsync();
        var estado = await TravarParaProntoAsync(cx, tx, estabelecimentoId, pedidoId);
        if (!estado.ProntoEm.HasValue)
        {
            await tx.CommitAsync();
            return Pronto(pedidoId, estado, semMudanca: true);
        }
        if (!ProntoRegras.PodeDesmarcar(estado.StatusKey, await ColetadoAsync(cx, tx, estabelecimentoId, pedidoId)))
            throw new DeliveryDomainException(409, "PEDIDO_JA_SAIU", "O pedido já saiu com o motoboy: não dá para desmarcar pronto.", new { status = estado.StatusKey });

        await cx.ExecuteAsync("UPDATE pedido SET pronto_em = NULL, pronto_por = NULL WHERE id = @PedidoId AND id_estabelecimento = @Loja;",
            new { PedidoId = pedidoId, Loja = estabelecimentoId }, tx);
        estado.ProntoEm = null;
        estado.ProntoPor = null;
        await RegistrarEventoAsync(cx, tx, estabelecimentoId, pedidoId, "pronto_desfeito", actorUserId, null);
        await PublishOrderEventAsync(cx, tx, estabelecimentoId, actorUserId, pedidoId, "unready", "atendente");
        await tx.CommitAsync();
        return Pronto(pedidoId, estado, semMudanca: false);
    }

    public async Task<TrocaDeEnderecoDto> TrocarEnderecoAsync(Guid estabelecimentoId, int actorUserId, int pedidoId, TrocaDeEnderecoRequest request,
        RestaurantSettingsDto loja, IReadOnlyList<DeliveryZonaDto> zonas)
    {
        var novo = TrocaDeEnderecoRegras.Validar(request);
        var versaoPedida = request.Versao?.Trim();
        if (string.IsNullOrEmpty(versaoPedida))
            throw new DeliveryDomainException(422, "VERSAO_OBRIGATORIA", "Envie a versão do pedido lida no detalhe.");

        await using var cx = await _dataSource.OpenConnectionAsync();
        await using var tx = await cx.BeginTransactionAsync();
        await ExigirSchemaAsync(cx, tx);
        if (!await PedidoColumnTypes.HasCoreSchemaAsync(cx, tx))
            throw new DeliveryDomainException(503, "MIGRATION_PENDING", "Trocar endereço exige as migrações 20260925_* do delivery.");

        // Com motoboy, a fila dele trava antes do pedido (mesma ordem das transferências), para a rota não andar no meio.
        var antes = await LerEstadoDoPedidoAsync(cx, tx, estabelecimentoId, pedidoId)
            ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido não encontrado.");
        if (antes.MotoboyId is int motoboyAntes && motoboyAntes > 0) await LockQueuesAsync(cx, tx, estabelecimentoId, motoboyAntes);
        _ = await GetPedidoAsync(cx, tx, estabelecimentoId, pedidoId, forUpdate: true) // pedido iFood: recusa aqui
            ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido não encontrado.");
        var atual = (await LerEstadoDoPedidoAsync(cx, tx, estabelecimentoId, pedidoId))!;
        if (atual.Versao != versaoPedida || atual.MotoboyId != antes.MotoboyId)
            throw new DeliveryDomainException(409, "PEDIDO_MUDOU", "O pedido mudou enquanto você editava. Confira e tente de novo.", new { versaoAtual = atual.Versao });

        var retirada = string.Equals(atual.Modalidade, "retirada", StringComparison.OrdinalIgnoreCase);
        switch (TrocaDeEnderecoRegras.MotivoParaRecusar(atual.StatusKey, await ColetadoAsync(cx, tx, estabelecimentoId, pedidoId), retirada))
        {
            case "RETIRADA_SEM_ENDERECO": throw new DeliveryDomainException(409, "RETIRADA_SEM_ENDERECO", "Pedido de retirada não tem endereço de entrega.");
            case "PEDIDO_JA_SAIU": throw new DeliveryDomainException(409, "PEDIDO_JA_SAIU", "O pedido já saiu para entrega: o endereço não muda mais por aqui.");
            case "PEDIDO_ENCERRADO": throw new DeliveryDomainException(409, "PEDIDO_ENCERRADO", "Pedido encerrado não muda de endereço.");
        }

        PedidoCoreService.ExigirRaioECoordenada(loja, zonas.Count(z => z.Ativo));
        var taxaAntiga = Dinheiro(atual.Taxa) ?? 0m;
        var totalAntigo = Dinheiro(atual.Valor);
        var subtotal = Dinheiro(atual.Subtotal) ?? Math.Max(0m, (totalAntigo ?? 0m) - taxaAntiga);
        var avaliacao = TrocaDeEnderecoRegras.Avaliar(loja, zonas, subtotal, novo.Latitude, novo.Longitude);
        var distancia = avaliacao.DistanciaKm is { } d ? Math.Round(d, 2) : (double?)null;
        if (avaliacao.ForaDaArea && !request.AceitarForaDaArea)
            throw new DeliveryDomainException(409, "FORA_DA_AREA", "O endereço novo fica fora da área de entrega.",
                new { distanciaKm = distancia, raioKm = avaliacao.RaioKm });

        var pagoOuPix = await PagoOuPixAbertoAsync(cx, tx, estabelecimentoId, pedidoId, atual.StatusPagamento);
        var decisao = TrocaDeEnderecoRegras.Decidir(taxaAntiga, avaliacao.TaxaNova, pagoOuPix, request.AceitarTaxa);
        if (decisao.PedirConfirmacao)
            throw new DeliveryDomainException(409, "TAXA_MUDA", "A taxa de entrega muda com o endereço novo.",
                new { taxaAntiga, taxaNova = avaliacao.TaxaNova, pagoOuPix, totalAntigo,
                      totalNovo = pagoOuPix || totalAntigo is null ? totalAntigo : totalAntigo - taxaAntiga + avaliacao.TaxaNova, distanciaKm = distancia });

        var totalNovo = decisao.TrocaTaxa && totalAntigo is { } t ? decimal.Round(t - taxaAntiga + avaliacao.TaxaNova, 2) : totalAntigo;
        await cx.ExecuteAsync($@"
UPDATE pedido
   SET endereco_entrega = @EnderecoEntrega, entrega_rua = @Rua, entrega_numero = @Numero, entrega_bairro = @Bairro, region = @Bairro,
       entrega_cidade = @Cidade, entrega_estado = @Estado, entrega_cep = @Cep, latitude = @Latitude, longitude = @Longitude
       {(decisao.TrocaTaxa ? ", taxa_entrega = @Taxa, value = @Total" : "")}
 WHERE id = @PedidoId AND id_estabelecimento = @Loja;",
            new { novo.EnderecoEntrega, novo.Rua, novo.Numero, novo.Bairro, novo.Cidade, novo.Estado, novo.Cep, novo.Latitude, novo.Longitude,
                  Taxa = avaliacao.TaxaNova, Total = totalNovo, PedidoId = pedidoId, Loja = estabelecimentoId }, tx);

        var avisos = new List<string>();
        if (decisao.Aviso != null) avisos.Add(decisao.Aviso);
        var detalhe = JsonSerializer.Serialize(new
        {
            de = atual.EnderecoEntrega, para = novo.EnderecoEntrega, taxaAntiga, taxaNova = avaliacao.TaxaNova, taxaAlterada = decisao.TrocaTaxa,
            distanciaKm = distancia, foraDaArea = avaliacao.ForaDaArea
        });
        await RegistrarEventoAsync(cx, tx, estabelecimentoId, pedidoId, "endereco_trocado", actorUserId, detalhe);
        await PublishOrderEventAsync(cx, tx, estabelecimentoId, actorUserId, pedidoId, "address_changed", "atendente");

        var motoboyAvisado = false;
        if (atual.MotoboyId is int motoboy && motoboy > 0)
        {
            // O app do motoboy relê a fila (endereço vem do pedido) pelo evento de sempre.
            var versaoFila = await BumpRouteVersionAsync(cx, tx, estabelecimentoId, motoboy);
            await EmitQueueEventAsync(cx, tx, estabelecimentoId, motoboy, pedidoId, "address_changed", versaoFila,
                await GetSessionIdAsync(cx, tx, motoboy, estabelecimentoId));
            motoboyAvisado = true;
            avisos.Add(TrocaDeEnderecoRegras.AvisoGanhoDoMotoboy);
        }

        var depois = (await LerEstadoDoPedidoAsync(cx, tx, estabelecimentoId, pedidoId))!;
        await tx.CommitAsync();
        return new TrocaDeEnderecoDto
        {
            PedidoId = pedidoId, Versao = depois.Versao, EnderecoEntrega = novo.EnderecoEntrega,
            TaxaEntrega = Dinheiro(depois.Taxa), Total = Dinheiro(depois.Valor), DistanciaKm = distancia, ForaDaArea = avaliacao.ForaDaArea,
            TaxaAlterada = decisao.TrocaTaxa, MotoboyAvisado = motoboyAvisado, Avisos = avisos
        };
    }

    private static async Task<EstadoDoPedido> TravarParaProntoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, int pedidoId)
    {
        await ExigirSchemaAsync(cx, tx);
        _ = await GetPedidoAsync(cx, tx, loja, pedidoId, forUpdate: true) // pedido iFood segue pelos comandos do iFood
            ?? throw new DeliveryDomainException(404, "PEDIDO_NOT_FOUND", "Pedido não encontrado.");
        return (await LerEstadoDoPedidoAsync(cx, tx, loja, pedidoId))!;
    }

    private static async Task ExigirSchemaAsync(NpgsqlConnection cx, NpgsqlTransaction tx)
    {
        if (!await ChatSchema.ProntoAsync(cx, tx))
            throw new DeliveryDomainException(503, "MIGRATION_PENDING", "Aplique a migração 20261221_01_chat_novo antes de usar esta rota.");
    }

    /// <summary>O motoboy já pegou o pedido na loja (a entrega em rota também conta como saída, pelo status).</summary>
    private static Task<bool> ColetadoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, int pedidoId) =>
        cx.ExecuteScalarAsync<bool>($@"
SELECT EXISTS (SELECT 1 FROM delivery_route_stops s
                WHERE s.pedido_id = @PedidoId AND s.estabelecimento_id = @Loja AND s.stop_status IN {ActiveStatusesSql}
                  AND s.picked_up_at_utc IS NOT NULL);", new { PedidoId = pedidoId, Loja = loja }, tx);

    /// <summary>Pago (no pedido ou por cobrança) ou com Pix/cobrança ainda aberta: a diferença de taxa não é cobrada sozinha.</summary>
    private static async Task<bool> PagoOuPixAbertoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, int pedidoId, string? statusPagamento)
    {
        if (statusPagamento?.Trim().ToLowerInvariant() is "pago" or "parcial") return true;
        var tabelas = await cx.QuerySingleAsync<(bool Cobranca, bool Intent)>(
            "SELECT to_regclass('cobranca_chat') IS NOT NULL, to_regclass('pagamento_intent') IS NOT NULL", transaction: tx);
        if (tabelas.Cobranca && await cx.ExecuteScalarAsync<bool>(@"
SELECT EXISTS (SELECT 1 FROM cobranca_chat WHERE id_estabelecimento = @Loja AND pedido_id = @PedidoId
                  AND status IN ('criando', 'aguardando', 'enviado', 'pago'));", new { Loja = loja, PedidoId = pedidoId }, tx)) return true;
        return tabelas.Intent && await cx.ExecuteScalarAsync<bool>(@"
SELECT EXISTS (SELECT 1 FROM pagamento_intent WHERE id_estabelecimento = @Loja AND pedido_id = @PedidoId
                  AND status IN ('criado', 'aguardando_pagamento', 'processando', 'pago'));", new { Loja = loja, PedidoId = pedidoId }, tx);
    }

    private static Task RegistrarEventoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, int pedidoId, string tipo, int ator, string? detalhe) =>
        cx.ExecuteAsync(@"
INSERT INTO pedido_evento (id, id_estabelecimento, pedido_id, tipo, ator_usuario_id, detalhe)
VALUES (@Id, @Loja, @PedidoId, @Tipo, @Ator, @Detalhe);",
            new { Id = Guid.NewGuid(), Loja = loja, PedidoId = pedidoId, Tipo = tipo, Ator = Ator(ator), Detalhe = detalhe }, tx);

    private static ProntoDoPedidoDto Pronto(int pedidoId, EstadoDoPedido e, bool semMudanca) => new()
    {
        PedidoId = pedidoId, Status = e.StatusKey, ProntoEm = e.ProntoEm, ProntoPor = e.ProntoPor,
        Etapa = EtapaDoPedido.Calcular(e.StatusKey, e.ProntoEm), SemMudanca = semMudanca
    };

    private static int? Ator(int usuario) => usuario > 0 ? usuario : null;

    private static decimal? Dinheiro(string? texto) =>
        decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? decimal.Round(v, 2) : null;
}
