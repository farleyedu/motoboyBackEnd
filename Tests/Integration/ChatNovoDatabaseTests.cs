using System.Collections.Concurrent;
using APIBack.Atendimento.Chat;
using APIBack.Automation.Services;
using APIBack.Service;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Integration;

/// <summary>Chat novo (20261221_01) num PostgreSQL local descartável. Meta e R2 são falsos: nada sai da máquina.</summary>
public sealed class ChatNovoDatabaseTests
{
    private static readonly Guid LojaA = Guid.NewGuid(), LojaB = Guid.NewGuid();

    private const string Base = @"
CREATE TABLE delivery_tracking_schema_versions (version text PRIMARY KEY);
CREATE TABLE clientes (id uuid PRIMARY KEY, id_estabelecimento uuid, telefone_e164 text, data_atualizacao timestamptz DEFAULT NOW());
CREATE TABLE conversas (id uuid PRIMARY KEY, id_estabelecimento uuid NOT NULL, id_cliente uuid, id_conversa_grupo uuid, id_canal uuid,
  status_atendimento text, estado text DEFAULT 'aberto', id_agente_atribuido int, data_atualizacao timestamptz DEFAULT NOW(), data_ultima_mensagem timestamptz);
CREATE TABLE mensagens (id uuid PRIMARY KEY, id_conversa uuid, direcao text, conteudo text, status text, criada_por text, tipo text, id_provedor text,
  data_criacao timestamptz, data_envio timestamptz);
CREATE TABLE conversa_eventos (id uuid DEFAULT gen_random_uuid(), id_conversa uuid, tipo text, status_anterior text, status_novo text, data_criacao timestamptz DEFAULT NOW());
CREATE TABLE pedido (id serial PRIMARY KEY, id_estabelecimento uuid, cliente_id uuid);";

    private static string Pasta => Path.Combine(AppContext.BaseDirectory, "Migrations", "Delivery");
    private static Task<string> Subir() => File.ReadAllTextAsync(Path.Combine(Pasta, "20261221_01_chat_novo.sql"));

    [DeliveryDatabaseFact]
    public Task MigracaoDuasVezesVerificacaoERollback() => Com(migrar: false, async (cx, _) =>
    {
        // Conversa que já estava com gente antes da migração: humano_desde vem do último evento de passagem.
        var antiga = Guid.NewGuid();
        var passou = new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);
        await cx.ExecuteAsync(@"INSERT INTO conversas (id, id_estabelecimento, status_atendimento) VALUES (@antiga, @LojaA, 'aguardando_interno');
INSERT INTO conversa_eventos (id_conversa, tipo, status_anterior, status_novo, data_criacao) VALUES (@antiga, 'status_changed', 'com_bot', 'aguardando_interno', @passou);",
            new { antiga, LojaA, passou });

        var sql = await Subir();
        await cx.ExecuteAsync(sql);
        await cx.ExecuteAsync(sql);
        var verificacao = (await cx.QueryAsync<(string Item, bool Ok)>(await File.ReadAllTextAsync(Path.Combine(Pasta, "20261221_02_chat_novo_verify.sql")))).ToList();
        Assert.Equal(8, verificacao.Count);
        Assert.All(verificacao, v => Assert.True(v.Ok, v.Item));
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM delivery_tracking_schema_versions WHERE version = '20261221_01_chat_novo'"));
        var (desde, origem) = await cx.QuerySingleAsync<(DateTime, string)>("SELECT humano_desde, humano_origem FROM conversas WHERE id = @antiga", new { antiga });
        Assert.Equal((passou, "transferida"), (desde, origem));

        // O gatilho marca a passagem para gente e limpa ao voltar para o robô.
        await cx.ExecuteAsync("UPDATE conversas SET status_atendimento = 'com_bot' WHERE id = @antiga", new { antiga });
        Assert.Null(await cx.ExecuteScalarAsync<DateTime?>("SELECT humano_desde FROM conversas WHERE id = @antiga", new { antiga }));
        await cx.ExecuteAsync("UPDATE conversas SET status_atendimento = 'em_andamento', id_agente_atribuido = 3 WHERE id = @antiga", new { antiga });
        Assert.Equal("assumida", await cx.ExecuteScalarAsync<string>("SELECT humano_origem FROM conversas WHERE id = @antiga", new { antiga }));

        await cx.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(Pasta, "rollback", "20261221_01_chat_novo.down.sql")));
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>(@"SELECT COUNT(*)::int FROM information_schema.columns WHERE table_schema = current_schema()
  AND column_name IN ('autor_tipo', 'resposta_a', 'resposta_provedor', 'humano_desde', 'humano_origem', 'pronto_em', 'pronto_por')"));
        Assert.Null(await cx.ExecuteScalarAsync<string?>("SELECT to_regclass('mensagem_midia')::text"));
        Assert.Null(await cx.ExecuteScalarAsync<string?>("SELECT to_regclass('pedido_evento')::text"));
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM delivery_tracking_schema_versions"));
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM conversas")); // os dados ficam

        await cx.ExecuteAsync(sql); // volta depois do rollback
        Assert.All(await cx.QueryAsync<(string Item, bool Ok)>(await File.ReadAllTextAsync(Path.Combine(Pasta, "20261221_02_chat_novo_verify.sql"))), v => Assert.True(v.Ok, v.Item));

        await cx.ExecuteAsync("DROP TABLE pedido");
        await Assert.ThrowsAsync<PostgresException>(() => cx.ExecuteAsync(sql)); // falta tabela base: para com mensagem clara
    });

    [DeliveryDatabaseFact]
    public Task EsperaEmSqlBateComARegraEmDadosAleatorios() => Com(migrar: true, async (cx, _) =>
    {
        var semente = Environment.TickCount;
        var sorte = new Random(semente);
        var t0 = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        string[] status = { "em_andamento", "aguardando_cliente", "aguardando_interno", "com_bot", "fechado" };
        (string? AutorTipo, string CriadaPor)[] saidas =
        {
            ("humano", "Iara"), (null, "Iara"), ("robo", "bot"), (null, "bot"), (null, "ia:vendas"), ("sistema", "sistema"), (null, "sistema"),
            ("motoboy", "Léo"), (null, "Motoboy Léo"),
        };
        var esperado = new Dictionary<Guid, DateTime?>();
        var conversas = new List<object>();
        var mensagens = new List<object>();
        var donos = new List<object>();
        for (var i = 0; i < 300; i++)
        {
            var id = Guid.NewGuid();
            var st = status[sorte.Next(status.Length)];
            conversas.Add(new { Id = id, Loja = LojaA, Status = st });
            DateTime? humanoDesde = null;
            var transferida = false;
            if (EsperaRegras.StatusHumanos.Contains(st) && sorte.Next(5) > 0)
            {
                humanoDesde = t0.AddMilliseconds(sorte.Next(0, 600_000));
                transferida = sorte.Next(2) == 0;
                donos.Add(new { Id = id, Desde = humanoDesde, Origem = transferida ? "transferida" : "assumida" });
            }
            var fatos = new List<FatoDaConversa>();
            for (var k = sorte.Next(0, 14); k > 0; k--)
            {
                var entrada = sorte.Next(2) == 0;
                var segundo = sorte.Next(0, 600);
                // Entrada em segundos cheios (como a Meta manda); saída com milissegundos.
                var em = entrada ? t0.AddSeconds(segundo) : t0.AddSeconds(segundo).AddMilliseconds(sorte.Next(1, 1000));
                var (autorTipo, criadaPor) = entrada ? ((string?)null, "cliente") : saidas[sorte.Next(saidas.Length)];
                var falhou = !entrada && sorte.Next(5) == 0;
                mensagens.Add(new { Id = Guid.NewGuid(), Conversa = id, Direcao = entrada ? "entrada" : "saida", Status = falhou ? "falhou" : "enviada", CriadaPor = criadaPor, AutorTipo = autorTipo, Em = em });
                fatos.Add(new FatoDaConversa(em, autorTipo ?? AutorDaMensagem.Inferir(entrada, criadaPor), falhou));
            }
            esperado[id] = EsperaRegras.AguardandoDesde(st, humanoDesde, transferida, fatos);
        }
        await cx.ExecuteAsync("INSERT INTO conversas (id, id_estabelecimento, status_atendimento) VALUES (@Id, @Loja, @Status)", conversas);
        await cx.ExecuteAsync("UPDATE conversas SET humano_desde = NULL, humano_origem = NULL"); // o gatilho marcou "agora"; o teste decide
        await cx.ExecuteAsync("UPDATE conversas SET humano_desde = @Desde, humano_origem = @Origem WHERE id = @Id", donos);
        await cx.ExecuteAsync(@"INSERT INTO mensagens (id, id_conversa, direcao, status, criada_por, autor_tipo, data_criacao, conteudo)
VALUES (@Id, @Conversa, @Direcao, @Status, @CriadaPor, @AutorTipo, @Em, 'x')", mensagens);

        var doSql = (await cx.QueryAsync<(Guid Id, DateTime? Desde)>("SELECT c.id, esp.AguardandoDesde FROM conversas c" + FilaDoChat.JuntarEspera))
            .ToDictionary(l => l.Id, l => l.Desde);
        Assert.Equal(esperado.Count, doSql.Count);
        foreach (var (id, desde) in esperado)
            Assert.True(desde == doSql[id], $"semente {semente}, conversa {id}: regra {desde:O}, sql {doSql[id]:O}");
        Assert.Contains(esperado.Values, v => v.HasValue);
        Assert.Contains(esperado.Values, v => !v.HasValue);
    });

    [DeliveryDatabaseFact]
    public Task MesmaChaveDevolveAMesmaMensagemFalhaReusaEIncertaNaoReenvia() => Com(migrar: true, async (cx, fonte) =>
    {
        var conversa = Guid.NewGuid();
        await cx.ExecuteAsync("INSERT INTO conversas (id, id_estabelecimento, status_atendimento) VALUES (@conversa, @LojaA, 'em_andamento')", new { conversa, LojaA });
        var envios = new EnvioRepositorio(fonte);
        Assert.True(await envios.DisponivelAsync());

        var primeira = Guid.NewGuid();
        Assert.Equal(new ReservaDeEnvio("enviar", primeira, "enviando"), await envios.ReservarAsync(conversa, LojaA, "k1", "imp", primeira));
        Assert.Equal(new ReservaDeEnvio("devolver", primeira, "enviando"), await envios.ReservarAsync(conversa, LojaA, "k1", "imp", Guid.NewGuid()));
        await envios.ConcluirAsync(conversa, "k1", "enviada");
        Assert.Equal(new ReservaDeEnvio("devolver", primeira, "enviada"), await envios.ReservarAsync(conversa, LojaA, "k1", "imp", Guid.NewGuid()));

        // Falhou com certeza: a mesma chave tenta de novo reusando a mesma mensagem.
        var segunda = Guid.NewGuid();
        await envios.ReservarAsync(conversa, LojaA, "k2", "imp", segunda);
        await envios.ConcluirAsync(conversa, "k2", "falhou");
        Assert.Equal(new ReservaDeEnvio("reenviar", segunda, "enviando"), await envios.ReservarAsync(conversa, LojaA, "k2", "imp", Guid.NewGuid()));

        // Incerta (a Meta não respondeu): nunca reenvia sozinho.
        await envios.ConcluirAsync(conversa, "k2", "incerta");
        Assert.Equal(new ReservaDeEnvio("devolver", segunda, "incerta"), await envios.ReservarAsync(conversa, LojaA, "k2", "imp", Guid.NewGuid()));

        // Processo caiu no meio do envio: depois do prazo vira incerta.
        var terceira = Guid.NewGuid();
        await envios.ReservarAsync(conversa, LojaA, "k3", "imp", terceira);
        await cx.ExecuteAsync("UPDATE mensagem_envio SET iniciado_em = NOW() - INTERVAL '3 minutes' WHERE chave = 'k3'");
        Assert.Equal(new ReservaDeEnvio("devolver", terceira, "incerta"), await envios.ReservarAsync(conversa, LojaA, "k3", "imp", Guid.NewGuid()));
        Assert.Equal("incerta", await cx.ExecuteScalarAsync<string>("SELECT situacao FROM mensagem_envio WHERE chave = 'k3'"));

        // Mesma chave com outro conteúdo, ou de outra loja: conflito, nada é enviado.
        await Assert.ThrowsAsync<ConflitoDeChaveException>(() => envios.ReservarAsync(conversa, LojaA, "k1", "outro texto", Guid.NewGuid()));
        await Assert.ThrowsAsync<ConflitoDeChaveException>(() => envios.ReservarAsync(conversa, LojaB, "k1", "imp", Guid.NewGuid()));

        // Dez cliques ao mesmo tempo: um só envia, todos recebem a mesma mensagem.
        var corrida = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => envios.ReservarAsync(conversa, LojaA, "k4", "imp", Guid.NewGuid())));
        Assert.Single(corrida, r => r.Acao == "enviar");
        Assert.Single(corrida.Select(r => r.IdMensagem).Distinct());
    });

    [DeliveryDatabaseFact]
    public Task DuasLojasNaoSeMisturamEmMidiaBuscaReacaoEAnexo() => Com(migrar: true, async (cx, fonte) =>
    {
        var clienteA = Guid.NewGuid(); var clienteB = Guid.NewGuid();
        var convA = Guid.NewGuid(); var convB = Guid.NewGuid(); var convB2 = Guid.NewGuid();
        var texto = Guid.NewGuid(); var fotoA = Guid.NewGuid(); var semWamid = Guid.NewGuid(); var perdida = Guid.NewGuid();
        var textoB = Guid.NewGuid(); var fotoB = Guid.NewGuid(); var segredo = Guid.NewGuid(); var roubada = Guid.NewGuid();
        var arqA = Guid.NewGuid(); var arqB = Guid.NewGuid();
        var armazenamento = new ArmazenamentoFalso();
        var chaveFotoA = armazenamento.Chave(LojaA, convA, fotoA, ".png");
        var chaveFotoB = armazenamento.Chave(LojaB, convB, fotoB, ".png");
        var chaveArqA = armazenamento.Chave(LojaA, convA, arqA, ".pdf");
        var chaveArqB = armazenamento.Chave(LojaB, convB, arqB, ".pdf");
        foreach (var chave in new[] { chaveFotoA, chaveFotoB, chaveArqA, chaveArqB }) armazenamento.Guardar(chave);

        await cx.ExecuteAsync(@"
INSERT INTO clientes (id, id_estabelecimento, telefone_e164) VALUES (@clienteA, @LojaA, '+5534999990001'), (@clienteB, @LojaB, '+5534999990001');
INSERT INTO conversas (id, id_estabelecimento, id_cliente, status_atendimento) VALUES
  (@convA, @LojaA, @clienteA, 'em_andamento'), (@convB, @LojaB, @clienteB, 'em_andamento'),
  (@convB2, @LojaB, @clienteA, 'em_andamento'); -- conversa da loja B apontando para o cliente da A: nunca pode vazar
INSERT INTO mensagens (id, id_conversa, direcao, conteudo, criada_por, id_provedor, data_criacao) VALUES
  (@texto, @convA, 'entrada', 'Quero pizza de Calabrésa', 'cliente', 'wamid.A1', NOW() - INTERVAL '5 min'),
  (@fotoA, @convA, 'entrada', 'Foto', 'cliente', 'wamid.A2', NOW() - INTERVAL '4 min'),
  (@semWamid, @convA, 'saida', 'pizza saindo', 'Iara', 'manual-1', NOW() - INTERVAL '3 min'),
  (@perdida, @convA, 'entrada', 'Áudio', 'cliente', 'wamid.A3', NOW() - INTERVAL '2 min'),
  (@textoB, @convB, 'entrada', 'pizza também', 'cliente', 'wamid.B1', NOW() - INTERVAL '5 min'),
  (@fotoB, @convB, 'entrada', 'Foto', 'cliente', 'wamid.B2', NOW() - INTERVAL '4 min'),
  (@segredo, @convB2, 'entrada', 'pizza secreta da loja B', 'cliente', 'wamid.B3', NOW() - INTERVAL '3 min'),
  (@roubada, @convB, 'entrada', 'Foto', 'cliente', 'wamid.B4', NOW() - INTERVAL '2 min');
INSERT INTO chat_arquivo (id, id_estabelecimento, id_conversa, armazenamento, chave, nome, mime, bytes) VALUES
  (@arqA, @LojaA, @convA, 'r2', @chaveArqA, 'cardapio.pdf', 'application/pdf', 3), (@arqB, @LojaB, @convB, 'r2', @chaveArqB, 'nota.pdf', 'application/pdf', 3);
INSERT INTO mensagem_midia (id_mensagem, id_estabelecimento, tipo, mime, chave, situacao) VALUES
  (@fotoA, @LojaA, 'imagem', 'image/png', @chaveFotoA, 'guardada'), (@fotoB, @LojaB, 'imagem', 'image/png', @chaveFotoB, 'guardada'),
  (@perdida, @LojaA, 'audio', 'audio/ogg', NULL, 'perdida'),
  (@roubada, @LojaB, 'imagem', 'image/png', @chaveFotoA, 'guardada'); -- chave da loja A gravada na loja B",
            new { clienteA, clienteB, convA, convB, convB2, texto, fotoA, semWamid, perdida, textoB, fotoB, segredo, roubada, arqA, arqB,
                  chaveFotoA, chaveFotoB, chaveArqA, chaveArqB, LojaA, LojaB });

        var arquivos = new ArquivosDoChatRepositorio(fonte);
        var ambiente = new Mock<IWebHostEnvironment>();
        var anexos = new ConversaAnexoService(ambiente.Object, new ConfigurationBuilder().Build(), armazenamento, arquivos);
        // WhatsAppSender nulo: se o código tentasse a Meta, o teste quebraria (nenhuma mensagem real).
        var chat = new ChatConversaService(fonte, new MidiaRepositorio(fonte), arquivos, armazenamento, anexos, null!, NullLogger<ChatConversaService>.Instance);

        // Busca: sem acento e sem caixa, só a conversa pedida e só a loja do token.
        var achadas = await chat.BuscarAsync(LojaA, convA, "PIZZA", null);
        Assert.Equal(new[] { semWamid, texto }, achadas.Itens.Select(i => i.Id));
        Assert.Equal(texto, Assert.Single((await chat.BuscarAsync(LojaA, convA, "calabresa", null)).Itens).Id);
        Assert.Equal(textoB, Assert.Single((await chat.BuscarAsync(LojaB, convB, "pizza", null)).Itens).Id);
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.BuscarAsync(LojaB, convA, "pizza", null))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.BuscarAsync(LojaA, convB, "pizza", null))).StatusCode);
        Assert.Equal(422, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.BuscarAsync(LojaA, convA, "p", null))).StatusCode);

        // Mídia.
        var aberta = await chat.MidiaAsync(LojaA, convA, fotoA, default);
        Assert.Equal((armazenamento.Conteudo(chaveFotoA), "image/png", true), (aberta.Conteudo, aberta.Mime, aberta.NoNavegador));
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.MidiaAsync(LojaB, convA, fotoA, default))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.MidiaAsync(LojaB, convB, fotoA, default))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.MidiaAsync(LojaA, convA, fotoB, default))).StatusCode);
        await Assert.ThrowsAsync<MidiaIndisponivelException>(() => chat.MidiaAsync(LojaB, convB, roubada, default)); // chave de outra loja não abre
        await Assert.ThrowsAsync<MidiaIndisponivelException>(() => chat.MidiaAsync(LojaA, convA, perdida, default));
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.MidiaAsync(LojaA, convA, texto, default))).StatusCode);
        Assert.DoesNotContain(chaveFotoA, armazenamento.LidasPorOutraLoja);

        // Anexo enviado pela loja.
        var anexo = await chat.AnexoAsync(LojaA, convA, arqA, default);
        Assert.Equal(("application/pdf", "cardapio.pdf", true), (anexo.Mime, anexo.Nome, anexo.NoNavegador));
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.AnexoAsync(LojaB, convA, arqA, default))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.AnexoAsync(LojaB, convB, arqA, default))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<DeliveryDomainException>(() => chat.AnexoAsync(LojaA, convA, arqB, default))).StatusCode);

        // Reação do cliente: o mesmo telefone nas duas lojas, mas a reação só cai na mensagem da loja que recebeu o webhook.
        var reacoes = new ReacoesDoChat(fonte);
        Assert.False(await reacoes.DoClienteAsync(LojaB, "5534999990001", new ReacaoRecebida("wamid.A1", "👍")));
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM mensagem_reacao"));
        Assert.True(await reacoes.DoClienteAsync(LojaA, "+55 (34) 99999-0001", new ReacaoRecebida("wamid.A1", "👍")));
        Assert.True(await reacoes.DoClienteAsync(LojaA, "5534999990001", new ReacaoRecebida("wamid.A1", "❤️")));
        Assert.Equal(("cliente", "❤️", LojaA), await cx.QuerySingleAsync<(string, string, Guid)>("SELECT autor_chave, emoji, id_estabelecimento FROM mensagem_reacao"));
        Assert.True(await reacoes.DoClienteAsync(LojaA, "5534999990001", new ReacaoRecebida("wamid.A1", "")));
        Assert.Equal(0, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM mensagem_reacao"));

        // Reação da loja: a mensagem precisa ser desta conversa e desta loja, e ter id do WhatsApp.
        var envios = new EnvioRepositorio(fonte);
        Assert.Equal((true, "wamid.A1"), await envios.CitavelAsync(LojaA, convA, texto));
        Assert.Equal((true, (string?)null), await envios.CitavelAsync(LojaA, convA, semWamid));
        Assert.Equal((false, (string?)null), await envios.CitavelAsync(LojaB, convB, texto));
        Assert.Equal((false, (string?)null), await envios.CitavelAsync(LojaB, convA, texto));
        Assert.Equal((false, (string?)null), await envios.CitavelAsync(LojaA, convA, segredo));
        await reacoes.DaLojaAsync(LojaA, texto, 5, "Iara", "🔥");
        await reacoes.DaLojaAsync(LojaA, texto, 6, "Beto", "👍"); // uma reação da loja por mensagem: a de outra pessoa sai
        await reacoes.DaLojaAsync(LojaB, texto, 7, "Intruso", ""); // outra loja não apaga a reação desta
        Assert.Equal(("u:6", "👍"), await cx.QuerySingleAsync<(string, string)>("SELECT autor_chave, emoji FROM mensagem_reacao"));
    });

    private sealed class ArmazenamentoFalso : IArmazenamentoDoAtendimento
    {
        private readonly ConcurrentDictionary<string, byte[]> _arquivos = new();
        public List<string> LidasPorOutraLoja { get; } = new();
        public bool Configurado => true;
        public string Chave(Guid loja, Guid conversa, Guid arquivo, string extensao) => $"atendimento/{loja:D}/{conversa:N}/{arquivo:N}{extensao}";
        public bool DaLoja(Guid loja, string chave) => chave.StartsWith($"atendimento/{loja:D}/", StringComparison.Ordinal) && !chave.Contains("..");
        public void Guardar(string chave) => _arquivos[chave] = System.Text.Encoding.UTF8.GetBytes(chave);
        public byte[] Conteudo(string chave) => _arquivos[chave];
        public Task GuardarAsync(string chave, byte[] bytes, string mime, CancellationToken ct) { _arquivos[chave] = bytes; return Task.CompletedTask; }
        public Task<byte[]?> LerAsync(string chave, CancellationToken ct) => Task.FromResult(_arquivos.TryGetValue(chave, out var b) ? b : null);
        public string LinkParaMeta(string chave) => "https://r2.invalid/" + chave;
    }

    [DeliveryDatabaseFact]
    public Task MigracaoEscondeOCodigoDoLinkJaGravado() => Com(migrar: false, async (cx, _) =>
    {
        // #109: mensagens antigas guardaram o link inteiro com o código do cliente; a migração esconde o código.
        var conversa = Guid.NewGuid();
        var codigo = ClienteLinkCardapioRules.GerarCodigo();
        var comCodigo = Guid.NewGuid();
        var curto = Guid.NewGuid();
        await cx.ExecuteAsync(@"INSERT INTO mensagens (id, id_conversa, direcao, conteudo, status, tipo, data_criacao) VALUES
            (@comCodigo, @conversa, 'saida', @texto, 'enviada', 'texto', NOW()),
            (@curto, @conversa, 'saida', 'veja x?c=ab aqui', 'enviada', 'texto', NOW())",
            new { comCodigo, curto, conversa, texto = $"Toque aqui: https://app.zippygo.com.br/cardapio/{conversa}?c={codigo}" });

        await cx.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(Pasta, "20270104_01_mascarar_codigo_link_cliente.sql")));

        var gravado = await cx.ExecuteScalarAsync<string>("SELECT conteudo FROM mensagens WHERE id = @comCodigo", new { comCodigo });
        Assert.DoesNotContain(codigo, gravado);
        Assert.Contains("?c=oculto", gravado);
        // c= curto não é código do cliente: fica intacto.
        Assert.Equal("veja x?c=ab aqui", await cx.ExecuteScalarAsync<string>("SELECT conteudo FROM mensagens WHERE id = @curto", new { curto }));
        Assert.Equal(1, await cx.ExecuteScalarAsync<int>("SELECT COUNT(*)::int FROM delivery_tracking_schema_versions WHERE version = '20270104_01_mascarar_codigo_link_cliente'"));
    });

    private static async Task Com(bool migrar, Func<NpgsqlConnection, NpgsqlDataSource, Task> teste)
    {
        var baseOptions = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DELIVERY_DATABASE")!);
        if (baseOptions.Host != "127.0.0.1" && baseOptions.Host != "localhost") throw new InvalidOperationException("Use apenas PostgreSQL local para estes testes.");
        var schema = "chat_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(baseOptions.ConnectionString);
        await admin.OpenAsync();
        await admin.ExecuteAsync($"CREATE SCHEMA {schema}");
        var conexao = new NpgsqlConnectionStringBuilder(baseOptions.ConnectionString) { SearchPath = schema }.ConnectionString;
        try
        {
            await using var fonte = NpgsqlDataSource.Create(conexao);
            await using var cx = await fonte.OpenConnectionAsync();
            await cx.ExecuteAsync(Base);
            if (migrar) await cx.ExecuteAsync(await Subir());
            await teste(cx, fonte);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await admin.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }
}
