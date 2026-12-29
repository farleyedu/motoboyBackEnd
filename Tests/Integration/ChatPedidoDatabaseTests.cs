using System.Reflection;
using System.Text.Json;
using APIBack.Assistente;
using APIBack.Atendimento.Chat;
using APIBack.Attributes;
using APIBack.Controllers;
using APIBack.DTOs.Delivery;
using APIBack.Repository;
using APIBack.Service;
using Dapper;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>
/// Pronto, troca de endereço, resumo do cliente e conversas do assistente (chat novo, CONTRATO §4.3) num PostgreSQL local descartável,
/// com a migração 20261221_01 aplicada. Nada sai da máquina.
/// </summary>
public sealed class ChatPedidoDatabaseTests
{
    private static readonly Guid LojaA = Guid.NewGuid(), LojaB = Guid.NewGuid();
    private const int Atendente = 11, Motoboy = 70;

    private const string Base = @"
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
CREATE TABLE clientes (id uuid PRIMARY KEY, id_estabelecimento uuid, telefone_e164 text, data_atualizacao timestamptz DEFAULT NOW());
CREATE TABLE conversas (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, id_cliente uuid, id_conversa_grupo uuid, id_canal uuid,
  status_atendimento text, estado text DEFAULT 'aberto', id_agente_atribuido int, data_atualizacao timestamptz DEFAULT NOW(), data_ultima_mensagem timestamptz);
CREATE TABLE mensagens (id uuid PRIMARY KEY, id_conversa uuid, direcao text, conteudo text, status text, criada_por text, tipo text, id_provedor text,
  data_criacao timestamptz, data_envio timestamptz);
CREATE TABLE conversa_eventos (id uuid DEFAULT gen_random_uuid(), id_conversa uuid, tipo text, status_anterior text, status_novo text, data_criacao timestamptz DEFAULT NOW());
CREATE TABLE pedido (id serial PRIMARY KEY, id_estabelecimento uuid, cliente_id uuid, conversa_id uuid, status_pedido int DEFAULT 1, motoboy_responsavel int,
  nome_cliente text, telefone_cliente text, endereco_entrega text, entrega_rua text, entrega_numero text, entrega_bairro text, region text,
  entrega_cidade text, entrega_estado text, entrega_cep text, latitude double precision, longitude double precision,
  value numeric(12,2), subtotal numeric(12,2), taxa_entrega numeric(12,2), desconto numeric(12,2), status_pagamento text, modalidade text,
  origem text DEFAULT 'atendente', origem_ref text, data_pedido text, horario_saida text);
CREATE TABLE pedido_item (id serial PRIMARY KEY, pedido_id int, produto_id uuid, nome text, quantidade int, preco_unitario numeric, ordem int DEFAULT 0);
CREATE TABLE cardapio_produto (id uuid PRIMARY KEY, id_estabelecimento uuid, imagem_url text, ativo bool DEFAULT TRUE, disponivel bool DEFAULT TRUE, deleted_at timestamptz);
CREATE TABLE ifood_order_links (pedido_id int, estabelecimento_id uuid);
CREATE TABLE cobranca_chat (id uuid PRIMARY KEY, id_estabelecimento uuid, pedido_id int, status text);
CREATE TABLE delivery_motoboy_route (motoboy_id int, estabelecimento_id uuid, version bigint, updated_at_utc timestamptz, PRIMARY KEY (motoboy_id, estabelecimento_id));
CREATE TABLE delivery_route_stops (id bigserial PRIMARY KEY, pedido_id int, motoboy_id int, estabelecimento_id uuid, position int, stop_status text, picked_up_at_utc timestamptz);
CREATE TABLE delivery_realtime_outbox (event_id uuid PRIMARY KEY, event_name text, target_group text, estabelecimento_id uuid, motoboy_id int,
  session_id uuid, session_epoch bigint, aggregate_version bigint, payload jsonb, occurred_at_utc timestamptz);
CREATE TABLE motoboy (id int PRIMARY KEY, canonical_motoboy_id int);
CREATE TABLE motoboy_estabelecimento (motoboy_id int, estabelecimento_id uuid, ativo bool);
CREATE TABLE motoboy_active_sessions (session_id uuid PRIMARY KEY, motoboy_id int, id_estabelecimento uuid, ended_at_utc timestamptz,
  expires_at_utc timestamptz, revoked_at timestamptz, paused_at_utc timestamptz);
CREATE TABLE assistente_conversas (id uuid PRIMARY KEY, estabelecimento_id uuid NOT NULL, usuario_id int NOT NULL, criada_em timestamptz NOT NULL DEFAULT NOW(),
  atualizada_em timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE assistente_mensagens (id uuid PRIMARY KEY, conversa_id uuid NOT NULL REFERENCES assistente_conversas (id) ON DELETE CASCADE,
  estabelecimento_id uuid NOT NULL, usuario_id int NOT NULL, papel text NOT NULL, texto text NOT NULL, criada_em timestamptz NOT NULL DEFAULT NOW());
CREATE TABLE assistente_acoes (id uuid PRIMARY KEY, estabelecimento_id uuid NOT NULL, usuario_id int NOT NULL, conversa_id uuid, situacao text NOT NULL,
  expira_em timestamptz NOT NULL);";

    // Loja em (-21.2400, -45.0000); 0.01 de latitude ~ 1,1 km.
    private static RestaurantSettingsDto Loja() => new() { Latitude = -21.24, Longitude = -45.0, RaioEntregaKm = 5m, TaxaEntregaFixa = 6m };
    private static IReadOnlyList<DeliveryZonaDto> Zonas() => new[]
    {
        new DeliveryZonaDto { RaioAteKm = 2m, Taxa = 5m, Ativo = true },
        new DeliveryZonaDto { RaioAteKm = 4m, Taxa = 8m, Ativo = true },
    };

    private static TrocaDeEnderecoRequest Endereco(string versao, double lat, bool aceitarTaxa = false, bool aceitarFora = false) => new()
    {
        Versao = versao, Rua = "Rua Nova", Numero = "42", Bairro = "Jardim", Cidade = "Lavras", Estado = "MG", Cep = "37200-000",
        Latitude = lat, Longitude = -45.0, AceitarTaxa = aceitarTaxa, AceitarForaDaArea = aceitarFora
    };

    private static Task<int> NovoPedido(NpgsqlConnection cx, Guid loja, int status = 1, int? motoboy = null, string? modalidade = null,
        decimal taxa = 5m, string? pagamento = null, Guid? cliente = null, decimal valor = 45m) =>
        cx.ExecuteScalarAsync<int>(@"
INSERT INTO pedido (id_estabelecimento, status_pedido, motoboy_responsavel, modalidade, endereco_entrega, entrega_rua, entrega_numero, entrega_bairro,
  entrega_cidade, latitude, longitude, value, subtotal, taxa_entrega, status_pagamento, cliente_id, data_pedido)
VALUES (@loja, @status, @motoboy, @modalidade, 'Rua Velha, 1 – Centro', 'Rua Velha', '1', 'Centro', 'Lavras', -21.2536, -45.0,
  @valor, @valor - @taxa, @taxa, @pagamento, @cliente, to_char(NOW(), 'YYYY-MM-DD HH24:MI:SS')) RETURNING id;",
            new { loja, status, motoboy, modalidade, taxa, pagamento, cliente, valor });

    private static async Task<string> Versao(NpgsqlConnection cx, Guid loja, int pedido) =>
        (await PedidoQueueRepository.LerEstadoDoPedidoAsync(cx, null, loja, pedido))!.Versao;

    private static async Task<T> Falha<T>(Func<Task<T>> acao, string codigo)
    {
        var ex = await Assert.ThrowsAsync<DeliveryDomainException>(acao);
        Assert.Equal(codigo, ex.Code);
        return default!;
    }

    private static async Task<DeliveryDomainException> Erro(Func<Task> acao)
        => await Assert.ThrowsAsync<DeliveryDomainException>(acao);

    [DeliveryDatabaseFact]
    public Task ProntoMarcaDesmarcaEIdempotente() => Com(async (cx, fonte) =>
    {
        var repo = new PedidoQueueRepository(fonte);
        var pedido = await NovoPedido(cx, LojaA);

        var marcado = await repo.MarcarProntoAsync(LojaA, Atendente, pedido);
        Assert.NotNull(marcado.ProntoEm);
        Assert.Equal((EtapaDoPedido.Pronto, Atendente, false), (marcado.Etapa!.Value, marcado.ProntoPor!.Value, marcado.SemMudanca));
        var deNovo = await repo.MarcarProntoAsync(LojaA, Atendente + 1, pedido);
        Assert.True(deNovo.SemMudanca);
        Assert.Equal((marcado.ProntoEm, Atendente), (deNovo.ProntoEm, deNovo.ProntoPor!.Value)); // não regrava nem troca quem marcou

        var desfeito = await repo.DesmarcarProntoAsync(LojaA, Atendente, pedido);
        Assert.Null(desfeito.ProntoEm);
        Assert.Equal(EtapaDoPedido.Preparo, desfeito.Etapa);
        Assert.True((await repo.DesmarcarProntoAsync(LojaA, Atendente, pedido)).SemMudanca);

        Assert.Equal(new[] { "pronto", "pronto_desfeito" }, (await cx.QueryAsync<string>("SELECT tipo FROM pedido_evento WHERE pedido_id = @pedido ORDER BY em", new { pedido })).ToArray());
        var acoes = (await cx.QueryAsync<string>("SELECT payload->>'action' FROM delivery_realtime_outbox WHERE event_name = 'delivery.order.updated' ORDER BY occurred_at_utc, aggregate_version")).ToList();
        Assert.Equal(2, acoes.Count);
        Assert.Contains("ready", acoes);
        Assert.Contains("unready", acoes);
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT status_pedido FROM pedido WHERE id = @pedido", new { pedido })); // status não muda
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM mensagens")); // nunca avisa o cliente
    });

    [DeliveryDatabaseFact]
    public Task ProntoRespeitaStatusColetaEIfood() => Com(async (cx, fonte) =>
    {
        var repo = new PedidoQueueRepository(fonte);
        var rascunho = await NovoPedido(cx, LojaA, status: 6);
        var emRota = await NovoPedido(cx, LojaA, status: 2, motoboy: Motoboy);
        await Falha(() => repo.MarcarProntoAsync(LojaA, Atendente, rascunho), "PRONTO_INDISPONIVEL");
        await Falha(() => repo.MarcarProntoAsync(LojaA, Atendente, emRota), "PRONTO_INDISPONIVEL");
        Assert.NotNull((await repo.MarcarProntoAsync(LojaA, Atendente, await NovoPedido(cx, LojaA, status: 8, motoboy: Motoboy))).ProntoEm);

        // Atribuído e já coletado: marca (estava pronto), mas não desmarca mais.
        var coletado = await NovoPedido(cx, LojaA, status: 5, motoboy: Motoboy);
        await repo.MarcarProntoAsync(LojaA, Atendente, coletado);
        await cx.ExecuteAsync("INSERT INTO delivery_route_stops (pedido_id, motoboy_id, estabelecimento_id, position, stop_status, picked_up_at_utc) VALUES (@coletado, @Motoboy, @LojaA, 1, 'assigned', NOW())",
            new { coletado, Motoboy, LojaA });
        await Falha(() => repo.DesmarcarProntoAsync(LojaA, Atendente, coletado), "PEDIDO_JA_SAIU");

        var ifood = await NovoPedido(cx, LojaA);
        await cx.ExecuteAsync("INSERT INTO ifood_order_links VALUES (@ifood, @LojaA)", new { ifood, LojaA });
        await Falha(() => repo.MarcarProntoAsync(LojaA, Atendente, ifood), "IFOOD_ORDER_MANAGED_EXTERNALLY");
        Assert.Null(await cx.ExecuteScalarAsync<DateTime?>("SELECT pronto_em FROM pedido WHERE id = @ifood", new { ifood }));
    });

    [DeliveryDatabaseFact]
    public Task EnderecoSemMotoboyTaxaVersaoEArea() => Com(async (cx, fonte) =>
    {
        var repo = new PedidoQueueRepository(fonte);
        var pedido = await NovoPedido(cx, LojaA, taxa: 5m, valor: 45m);
        var versao = await Versao(cx, LojaA, pedido);

        await Falha(() => repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, Endereco("velha", -21.2715), Loja(), Zonas()), "PEDIDO_MUDOU");
        // ~3,5 km: zona de 8. Sem aceitar, nada é gravado.
        var taxa = await Erro(() => repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, Endereco(versao, -21.2715), Loja(), Zonas()));
        Assert.Equal("TAXA_MUDA", taxa.Code);
        var dados = JsonSerializer.SerializeToElement(taxa.Details);
        Assert.Equal((5m, 8m, false, 48m), (dados.GetProperty("taxaAntiga").GetDecimal(), dados.GetProperty("taxaNova").GetDecimal(),
            dados.GetProperty("pagoOuPix").GetBoolean(), dados.GetProperty("totalNovo").GetDecimal()));
        Assert.Equal("Rua Velha", await cx.ExecuteScalarAsync<string>("SELECT entrega_rua FROM pedido WHERE id = @pedido", new { pedido }));

        var feito = await repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, Endereco(versao, -21.2715, aceitarTaxa: true), Loja(), Zonas());
        Assert.Equal((8m, 48m, true, false), (feito.TaxaEntrega!.Value, feito.Total!.Value, feito.TaxaAlterada, feito.MotoboyAvisado));
        Assert.NotEqual(versao, feito.Versao);
        Assert.Equal(feito.Versao, await Versao(cx, LojaA, pedido));
        var gravado = await cx.QuerySingleAsync<(string Rua, string Bairro, string Region, double Lat, decimal Taxa, decimal Valor)>(
            "SELECT entrega_rua, entrega_bairro, region, latitude, taxa_entrega, value FROM pedido WHERE id = @pedido", new { pedido });
        Assert.Equal(("Rua Nova", "Jardim", "Jardim", -21.2715, 8m, 48m), gravado);
        var evento = await cx.QuerySingleAsync<(string Tipo, int Ator, string Detalhe)>("SELECT tipo, ator_usuario_id, detalhe FROM pedido_evento WHERE pedido_id = @pedido", new { pedido });
        Assert.Equal(("endereco_trocado", Atendente), (evento.Tipo, evento.Ator));
        Assert.Contains("Rua Velha", evento.Detalhe);
        Assert.Equal("address_changed", await cx.ExecuteScalarAsync<string>("SELECT payload->>'action' FROM delivery_realtime_outbox"));
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM delivery_realtime_outbox WHERE event_name = 'delivery.queue.updated'"));

        // Fora da área (~10 km): recusa; com aceite passa (e ainda pede a taxa que muda).
        var v2 = feito.Versao;
        await Falha(() => repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, Endereco(v2, -21.33, aceitarTaxa: true), Loja(), Zonas()), "FORA_DA_AREA");
        var fora = await repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, Endereco(v2, -21.33, aceitarTaxa: true, aceitarFora: true), Loja(), Zonas());
        Assert.True(fora.ForaDaArea);

        // Sem coordenada, retirada, já saiu: recusa.
        var semCoordenada = Endereco(fora.Versao, -21.2715);
        semCoordenada.Latitude = null;
        await Falha(() => repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, semCoordenada, Loja(), Zonas()), "COORDENADA_OBRIGATORIA");
        var retirada = await NovoPedido(cx, LojaA, modalidade: "retirada");
        await Falha(async () => await repo.TrocarEnderecoAsync(LojaA, Atendente, retirada, Endereco(await Versao(cx, LojaA, retirada), -21.25), Loja(), Zonas()), "RETIRADA_SEM_ENDERECO");
        var naRua = await NovoPedido(cx, LojaA, status: 2, motoboy: Motoboy);
        await Falha(async () => await repo.TrocarEnderecoAsync(LojaA, Atendente, naRua, Endereco(await Versao(cx, LojaA, naRua), -21.25), Loja(), Zonas()), "PEDIDO_JA_SAIU");
    });

    [DeliveryDatabaseFact]
    public Task EnderecoPagoOuComPixGravaSemMexerNaTaxa() => Com(async (cx, fonte) =>
    {
        var repo = new PedidoQueueRepository(fonte);
        var pago = await NovoPedido(cx, LojaA, taxa: 5m, valor: 45m, pagamento: "pago");
        var r = await repo.TrocarEnderecoAsync(LojaA, Atendente, pago, Endereco(await Versao(cx, LojaA, pago), -21.2715, aceitarTaxa: true), Loja(), Zonas());
        Assert.Equal((5m, 45m, false), (r.TaxaEntrega!.Value, r.Total!.Value, r.TaxaAlterada));
        Assert.Contains(TrocaDeEnderecoRegras.AvisoTaxaMantida, r.Avisos);
        Assert.Equal("Rua Nova", await cx.ExecuteScalarAsync<string>("SELECT entrega_rua FROM pedido WHERE id = @pago", new { pago }));

        var comPix = await NovoPedido(cx, LojaA, taxa: 5m, valor: 45m);
        await cx.ExecuteAsync("INSERT INTO cobranca_chat VALUES (gen_random_uuid(), @LojaA, @comPix, 'enviado')", new { LojaA, comPix });
        var pix = await Erro(async () => await repo.TrocarEnderecoAsync(LojaA, Atendente, comPix, Endereco(await Versao(cx, LojaA, comPix), -21.2715), Loja(), Zonas()));
        Assert.True(JsonSerializer.SerializeToElement(pix.Details).GetProperty("pagoOuPix").GetBoolean());
        var semCobrar = await repo.TrocarEnderecoAsync(LojaA, Atendente, comPix, Endereco(await Versao(cx, LojaA, comPix), -21.2715, aceitarTaxa: true), Loja(), Zonas());
        Assert.Equal((5m, 45m), (semCobrar.TaxaEntrega!.Value, semCobrar.Total!.Value));
    });

    [DeliveryDatabaseFact]
    public Task EnderecoComMotoboyTravaAFilaSobeVersaoEAvisa() => Com(async (cx, fonte) =>
    {
        var repo = new PedidoQueueRepository(fonte);
        var sessao = Guid.NewGuid();
        await cx.ExecuteAsync(@"INSERT INTO motoboy VALUES (@Motoboy, @Motoboy);
INSERT INTO motoboy_estabelecimento VALUES (@Motoboy, @LojaA, TRUE);
INSERT INTO motoboy_active_sessions (session_id, motoboy_id, id_estabelecimento, expires_at_utc) VALUES (@sessao, @Motoboy, @LojaA, NOW() + interval '1 hour');
INSERT INTO delivery_motoboy_route VALUES (@Motoboy, @LojaA, 7, NOW());", new { Motoboy, LojaA, sessao });
        var pedido = await NovoPedido(cx, LojaA, status: 5, motoboy: Motoboy, taxa: 5m);
        await cx.ExecuteAsync("INSERT INTO delivery_route_stops (pedido_id, motoboy_id, estabelecimento_id, position, stop_status) VALUES (@pedido, @Motoboy, @LojaA, 1, 'assigned')",
            new { pedido, Motoboy, LojaA });

        var r = await repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, Endereco(await Versao(cx, LojaA, pedido), -21.2545), Loja(), Zonas()); // mesma zona: taxa igual
        Assert.True(r.MotoboyAvisado);
        Assert.False(r.TaxaAlterada);
        Assert.Contains(TrocaDeEnderecoRegras.AvisoGanhoDoMotoboy, r.Avisos);
        Assert.Equal(8, await cx.ExecuteScalarAsync<long>("SELECT version FROM delivery_motoboy_route WHERE motoboy_id = @Motoboy", new { Motoboy }));
        var fila = (await cx.QueryAsync<(string Grupo, string Acao, long Versao)>(
            "SELECT target_group, payload->>'action', (payload->>'version')::bigint FROM delivery_realtime_outbox WHERE event_name = 'delivery.queue.updated'")).ToList();
        Assert.Equal(2, fila.Count); // loja e a sessão do motoboy
        Assert.All(fila, f => Assert.Equal(("address_changed", 8L), (f.Acao, f.Versao)));
        Assert.Contains(fila, f => f.Grupo == $"delivery-session:{sessao:N}");

        // Motoboy coletou: não troca mais.
        await cx.ExecuteAsync("UPDATE delivery_route_stops SET picked_up_at_utc = NOW() WHERE pedido_id = @pedido", new { pedido });
        await Falha(async () => await repo.TrocarEnderecoAsync(LojaA, Atendente, pedido, Endereco(await Versao(cx, LojaA, pedido), -21.2545), Loja(), Zonas()), "PEDIDO_JA_SAIU");
    });

    [DeliveryDatabaseFact]
    public Task DuasPessoasTrocandoAoMesmoTempoSoUmaGanha() => Com(async (cx, fonte) =>
    {
        var pedido = await NovoPedido(cx, LojaA, taxa: 5m);
        var versao = await Versao(cx, LojaA, pedido);
        var tentativas = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => Task.Run(async () =>
        {
            try
            {
                await new PedidoQueueRepository(fonte).TrocarEnderecoAsync(LojaA, Atendente + i, pedido, Endereco(versao, -21.2540 - i * 0.0005), Loja(), Zonas());
                return "ok";
            }
            catch (DeliveryDomainException ex) { return ex.Code; }
        })));
        Assert.Equal(new[] { "PEDIDO_MUDOU", "ok" }, tentativas.OrderBy(t => t, StringComparer.Ordinal).ToArray());
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM pedido_evento WHERE tipo = 'endereco_trocado'"));
    });

    [DeliveryDatabaseFact]
    public Task ResumoDoCliente() => Com(async (cx, fonte) =>
    {
        var cliente = Guid.NewGuid();
        await cx.ExecuteAsync("INSERT INTO clientes (id, id_estabelecimento, telefone_e164) VALUES (@cliente, @LojaA, '+5535999990001')", new { cliente, LojaA });
        var pizza = Guid.NewGuid();
        var suco = Guid.NewGuid();
        await cx.ExecuteAsync("INSERT INTO cardapio_produto (id, id_estabelecimento, imagem_url, disponivel) VALUES (@pizza, @LojaA, 'https://img/pizza.jpg', FALSE), (@suco, @LojaA, NULL, TRUE)",
            new { pizza, suco, LojaA });
        var p1 = await NovoPedido(cx, LojaA, status: 3, cliente: cliente, valor: 40m);
        var p2 = await NovoPedido(cx, LojaA, status: 3, cliente: cliente, valor: 60m);
        var p3 = await NovoPedido(cx, LojaA, status: 4, cliente: cliente, valor: 99m); // cancelado: conta no total, não no gasto
        await NovoPedido(cx, LojaA, status: 6, cliente: cliente, valor: 500m); // rascunho: não conta
        var p5 = await NovoPedido(cx, LojaA, status: 1, cliente: cliente, valor: 30m);
        await cx.ExecuteAsync(@"INSERT INTO pedido_item (pedido_id, produto_id, nome, quantidade, preco_unitario) VALUES
 (@p1, @pizza, 'Pizza', 2, 40), (@p2, @pizza, 'Pizza', 1, 40), (@p2, @suco, 'Suco', 1, 8), (@p3, @suco, 'Suco', 9, 8), (@p5, @suco, 'Suco', 1, 8);",
            new { p1, p2, p3, p5, pizza, suco });
        await new PedidoQueueRepository(fonte).MarcarProntoAsync(LojaA, Atendente, p5);

        var repo = new ResumoDoClienteRepositorio(fonte);
        var r = (await repo.LerAsync(LojaA, cliente))!;
        Assert.Equal((4, 2, 100m, 50m), (r.TotalPedidos, r.Concluidos, r.Gasto, r.Media!.Value));
        Assert.NotNull(r.Desde);
        Assert.Equal((pizza, "Pizza", 3m, "https://img/pizza.jpg", false), (r.Favorito!.ProdutoId!.Value, r.Favorito.Nome, r.Favorito.Vezes, r.Favorito.FotoUrl, r.Favorito.AVenda));
        Assert.Equal((p5, "pendente", EtapaDoPedido.Pronto, 30m), (r.Ultimo!.Id, r.Ultimo.Status, r.Ultimo.Etapa!.Value, r.Ultimo.Total!.Value));

        var semPedido = Guid.NewGuid();
        await cx.ExecuteAsync("INSERT INTO clientes (id, id_estabelecimento) VALUES (@semPedido, @LojaA)", new { semPedido, LojaA });
        var vazio = (await repo.LerAsync(LojaA, semPedido))!;
        Assert.Equal((0, (decimal?)null, (UltimoPedidoDoClienteDto?)null), (vazio.TotalPedidos, vazio.Media, vazio.Ultimo));
    });

    [DeliveryDatabaseFact]
    public Task ConversasDoAssistenteSoDaPessoaNaGuardaComCursor() => Com(async (cx, fonte) =>
    {
        var agora = DateTimeOffset.UtcNow;
        async Task<Guid> Conversa(Guid loja, int usuario, TimeSpan idade, string pergunta)
        {
            var id = Guid.NewGuid();
            await cx.ExecuteAsync(@"INSERT INTO assistente_conversas VALUES (@id, @loja, @usuario, @em, @em);
INSERT INTO assistente_mensagens VALUES (gen_random_uuid(), @id, @loja, @usuario, 'assistente', 'Olá', @em - interval '1 second');
INSERT INTO assistente_mensagens VALUES (gen_random_uuid(), @id, @loja, @usuario, 'usuario', @pergunta, @em);
INSERT INTO assistente_mensagens VALUES (gen_random_uuid(), @id, @loja, @usuario, 'usuario', 'segunda', @em + interval '1 second');",
                new { id, loja, usuario, em = agora - idade, pergunta });
            return id;
        }
        var minhas = new List<Guid>();
        for (var i = 0; i < 5; i++) minhas.Add(await Conversa(LojaA, Atendente, TimeSpan.FromHours(i), $"Pergunta {i}"));
        await Conversa(LojaA, Atendente, TimeSpan.FromDays(31), "Velha demais");
        await Conversa(LojaA, Atendente + 1, TimeSpan.Zero, "De outra pessoa");
        await Conversa(LojaB, Atendente, TimeSpan.Zero, "Da mesma pessoa em outra loja");
        await cx.ExecuteAsync(@"INSERT INTO assistente_acoes VALUES (gen_random_uuid(), @LojaA, @Atendente, @c0, 'pendente', NOW() + interval '5 minutes'),
 (gen_random_uuid(), @LojaA, @Atendente, @c1, 'pendente', NOW() - interval '1 minute'), (gen_random_uuid(), @LojaA, @Atendente, @c2, 'executada', NOW() + interval '5 minutes');",
            new { LojaA, Atendente, c0 = minhas[0], c1 = minhas[1], c2 = minhas[2] });

        var lista = new ConversasDoAssistente(fonte);
        var p1 = await lista.ListarAsync(LojaA, Atendente, 3, null, default);
        Assert.Equal(minhas.Take(3), p1.Itens.Select(i => i.Id));
        Assert.Equal(new[] { "Pergunta 0", "Pergunta 1", "Pergunta 2" }, p1.Itens.Select(i => i.Titulo));
        Assert.Equal(new[] { true, false, false }, p1.Itens.Select(i => i.AcaoPendente)); // vencida e decidida não contam
        var p2 = await lista.ListarAsync(LojaA, Atendente, 3, p1.ProximoCursor, default);
        Assert.Equal(minhas.Skip(3), p2.Itens.Select(i => i.Id));
        Assert.Null(p2.ProximoCursor);
        Assert.Single((await lista.ListarAsync(LojaB, Atendente, 30, null, default)).Itens);
        Assert.Empty((await lista.ListarAsync(LojaB, Atendente + 1, 30, null, default)).Itens);
    });

    [DeliveryDatabaseFact]
    public Task OutraLojaNaoVeNemMexe() => Com(async (cx, fonte) =>
    {
        var repo = new PedidoQueueRepository(fonte);
        var pedido = await NovoPedido(cx, LojaA);
        var versao = await Versao(cx, LojaA, pedido);
        await Falha(() => repo.MarcarProntoAsync(LojaB, Atendente, pedido), "PEDIDO_NOT_FOUND");
        await repo.MarcarProntoAsync(LojaA, Atendente, pedido);
        await Falha(() => repo.DesmarcarProntoAsync(LojaB, Atendente, pedido), "PEDIDO_NOT_FOUND");
        await Falha(() => repo.TrocarEnderecoAsync(LojaB, Atendente, pedido, Endereco(versao, -21.2545), Loja(), Zonas()), "PEDIDO_NOT_FOUND");
        Assert.Null(await PedidoQueueRepository.LerEstadoDoPedidoAsync(cx, null, LojaB, pedido));
        Assert.NotNull(await cx.ExecuteScalarAsync<DateTime?>("SELECT pronto_em FROM pedido WHERE id = @pedido", new { pedido }));
        Assert.Equal("Rua Velha", await cx.ExecuteScalarAsync<string>("SELECT entrega_rua FROM pedido WHERE id = @pedido", new { pedido }));

        var cliente = Guid.NewGuid();
        await cx.ExecuteAsync("INSERT INTO clientes (id, id_estabelecimento) VALUES (@cliente, @LojaA)", new { cliente, LojaA });
        await NovoPedido(cx, LojaA, status: 3, cliente: cliente);
        Assert.Null(await new ResumoDoClienteRepositorio(fonte).LerAsync(LojaB, cliente));
        // Pedido da loja B com o mesmo cliente_id não entra no resumo da A.
        await NovoPedido(cx, LojaB, status: 3, cliente: cliente, valor: 1000m);
        Assert.Equal(1, (await new ResumoDoClienteRepositorio(fonte).LerAsync(LojaA, cliente))!.TotalPedidos);
    });

    [DeliveryDatabaseFact]
    public Task EditarGravaAModalidadeInformadaEMantemADoPedidoQuandoNaoVem() => Com(async (cx, fonte) =>
    {
        await cx.ExecuteAsync(@"ALTER TABLE pedido ADD previsao_entrega timestamptz, ADD items text, ADD tipo_pagamento text, ADD troco numeric,
  ADD observacoes text, ADD codigo_entrega text;");
        var repo = new PedidoQueueRepository(fonte);
        var pedido = await NovoPedido(cx, LojaA, modalidade: "delivery");
        async Task<(string, decimal)> Editar(string? modalidade, decimal taxa)
        {
            await repo.UpdatePedidoAsync(LojaA, Atendente, pedido, new ManualOrder
            {
                NomeCliente = "Ana", EnderecoEntrega = "Balcão", Latitude = -21.24, Longitude = -45.0, Value = 40m + taxa,
                Subtotal = 40m, TaxaEntrega = taxa, PrevisaoMinutos = 40, Modalidade = modalidade
            });
            return await cx.QuerySingleAsync<(string, decimal)>("SELECT modalidade, taxa_entrega FROM pedido WHERE id = @pedido", new { pedido });
        }

        Assert.Equal(("retirada", 0m), await Editar("retirada", 0m));
        Assert.Equal(("retirada", 0m), await Editar(null, 0m));
        Assert.Equal(("delivery", 5m), await Editar("delivery", 5m));
    });

    [Fact]
    public void PermissoesDasRotasNovas()
    {
        static (string Modulo, string Acao) Permissao(Type t, string metodo)
        {
            var a = Assert.Single(t.GetMethod(metodo)!.GetCustomAttributes<RequirePermissionAttribute>());
            return (a.Modulo, a.Acao);
        }
        var c = typeof(ChatPedidoV2Controller);
        Assert.Equal(("Delivery", "editar_pedido"), Permissao(c, nameof(ChatPedidoV2Controller.MarcarPronto)));
        Assert.Equal(("Delivery", "editar_pedido"), Permissao(c, nameof(ChatPedidoV2Controller.DesmarcarPronto)));
        Assert.Equal(("Delivery", "editar_pedido"), Permissao(c, nameof(ChatPedidoV2Controller.TrocarEndereco)));
        Assert.Equal(("Delivery", "visualizar"), Permissao(c, nameof(ChatPedidoV2Controller.ResumoDoCliente)));
        Assert.Equal("api/v2/delivery/pedidos/{pedidoId:int}/endereco", c.GetMethod(nameof(ChatPedidoV2Controller.TrocarEndereco))!.GetCustomAttribute<Microsoft.AspNetCore.Mvc.HttpPatchAttribute>()!.Template);
        // Assistente: qualquer pessoa logada vê as próprias conversas (sem permissão de módulo), como o resto do assistente.
        Assert.Empty(typeof(AssistenteController).GetMethod(nameof(AssistenteController.Conversas))!.GetCustomAttributes<RequirePermissionAttribute>());
    }

    private static async Task Com(Func<NpgsqlConnection, NpgsqlDataSource, Task> teste)
    {
        var baseOptions = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")!);
        if (baseOptions.Host != "127.0.0.1" && baseOptions.Host != "localhost") throw new InvalidOperationException("Use apenas PostgreSQL local para estes testes.");
        var schema = "chatpedido_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(baseOptions.ConnectionString);
        await admin.OpenAsync();
        await admin.ExecuteAsync($"CREATE SCHEMA {schema}");
        var conexao = new NpgsqlConnectionStringBuilder(baseOptions.ConnectionString) { SearchPath = schema }.ConnectionString;
        try
        {
            await using var fonte = NpgsqlDataSource.Create(conexao);
            await using var cx = await fonte.OpenConnectionAsync();
            await cx.ExecuteAsync(Base);
            await cx.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery", "20261221_01_chat_novo.sql")));
            await teste(cx, fonte);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await admin.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }
}
