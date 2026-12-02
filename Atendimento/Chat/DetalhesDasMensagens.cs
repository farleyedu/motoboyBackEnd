using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.Automation.Dtos;
using APIBack.DTOs.Delivery;
using APIBack.Repository;
using Dapper;
using Npgsql;

namespace APIBack.Atendimento.Chat;

/// <summary>Completa uma página de mensagens (mídia, citação, reações) e monta os marcos dela. Sempre em consultas por página, nunca por mensagem.</summary>
public static class DetalhesDasMensagens
{
    /// <summary>Colunas extras do SELECT de mensagens (<c>m</c>). Sem a migração, vêm nulas.</summary>
    public static string Colunas(bool pronto) => @", m.id_conversa AS IdConversa, m.direcao::text AS Direcao, m.id_provedor AS IdProvedor,
 m.data_entrega AS EntregueEm, m.data_leitura AS LidaEm, m.codigo_erro AS CodigoErro, m.mensagem_erro AS Erro" +
        (pronto
            ? ", m.autor_tipo AS AutorTipo, m.resposta_a AS RespostaA, m.resposta_provedor AS RespostaProvedor"
            : ", NULL::text AS AutorTipo, NULL::uuid AS RespostaA, NULL::text AS RespostaProvedor");

    public static string UrlDaMidia(Guid conversa, Guid mensagem) => $"/conversas/{conversa}/mensagens/{mensagem}/midia";

    private sealed class CitadaRow
    {
        public Guid Id { get; set; }
        public string? IdProvedor { get; set; }
        public string? Direcao { get; set; }
        public string? CriadaPor { get; set; }
        public string? AutorTipo { get; set; }
        public string? Conteudo { get; set; }
        public string? MidiaTipo { get; set; }
        public string? Legenda { get; set; }
    }

    private sealed class ReacaoRow
    {
        public Guid IdMensagem { get; set; }
        public string AutorChave { get; set; } = string.Empty;
        public string? AutorNome { get; set; }
        public string Emoji { get; set; } = string.Empty;
    }

    public static async Task CompletarAsync(NpgsqlConnection cx, Guid loja, Guid conversaDaTela, IReadOnlyList<ConversationMessageItemDto> mensagens, bool pronto)
    {
        foreach (var m in mensagens)
        {
            m.Conteudo = MidiaRecebida.TextoLegivel(m.Conteudo);
            m.Autor = m.AutorTipo ?? AutorDaMensagem.Inferir(m.Direcao == "entrada", m.CriadaPor);
            m.Status = StatusParaTela(m.Status, m.CodigoErro);
            // Data gravada ao criar a mensagem nao prova entrega: so entregue e lida valem nas que a loja mandou.
            if (m.Direcao == "entrada") { m.EntregueEm = null; m.LidaEm = null; m.Erro = null; }
        }
        if (mensagens.Count == 0) return;
        var ids = mensagens.Select(m => m.Id).ToArray();
        var midias = pronto ? await MidiasAsync(cx, loja, ids) : new Dictionary<Guid, MidiaGuardada>();
        await MidiasAntigasAsync(cx, loja, mensagens.Where(m => m.Direcao == "entrada" && !midias.ContainsKey(m.Id)).ToList(), midias);
        foreach (var m in mensagens)
            if (midias.TryGetValue(m.Id, out var midia)) Aplicar(m, midia, conversaDaTela);
        if (!pronto) return;

        var reacoes = (await cx.QueryAsync<ReacaoRow>(@"
SELECT id_mensagem AS IdMensagem, autor_chave AS AutorChave, autor_nome AS AutorNome, emoji AS Emoji
  FROM mensagem_reacao WHERE id_estabelecimento = @Loja AND id_mensagem = ANY(@Ids) ORDER BY em;", new { Loja = loja, Ids = ids }))
            .ToLookup(r => r.IdMensagem);
        foreach (var m in mensagens)
            m.Reacoes = reacoes[m.Id].Select(r => new ReacaoDto(r.Emoji, r.AutorChave == AutorDaMensagem.Cliente ? AutorDaMensagem.Cliente : r.AutorNome ?? "Equipe")).ToList();

        await CitadasAsync(cx, loja, mensagens);
    }

    /// <summary>"falhou" com envio sem confirmação da Meta vira um status próprio: não se sabe se chegou.</summary>
    public static string StatusParaTela(string status, string? codigoErro) =>
        status == "falhou" && codigoErro == CodigosDeEnvio.Incerto ? "incerto" : status;

    public static async Task<Dictionary<Guid, MidiaGuardada>> MidiasAsync(NpgsqlConnection cx, Guid loja, Guid[] ids) =>
        (await cx.QueryAsync<MidiaGuardada>($"{MidiaRepositorio.Selecionar} WHERE m.id_estabelecimento = @Loja AND m.id_mensagem = ANY(@Ids);", new { Loja = loja, Ids = ids }))
            .ToDictionary(m => m.IdMensagem);

    /// <summary>Mídia que chegou antes da migração: o webhook guardado ainda diz o que era.</summary>
    private static async Task MidiasAntigasAsync(NpgsqlConnection cx, Guid loja, IReadOnlyList<ConversationMessageItemDto> semMidia, Dictionary<Guid, MidiaGuardada> midias)
    {
        var candidatas = semMidia.Where(m => m.Tipo is "imagem" or "audio" or "arquivo" && !string.IsNullOrEmpty(m.IdProvedor)).ToList();
        if (candidatas.Count == 0 || !await cx.ExecuteScalarAsync<bool>("SELECT to_regclass('wa_evento') IS NOT NULL")) return;
        var eventos = (await cx.QueryAsync<(string Chave, string? Mensagem, string? Telefone)>(@"
SELECT chave, (payload->'message')::text, phone_number_id FROM wa_evento WHERE tipo = 'mensagem' AND chave = ANY(@Chaves);",
            new { Chaves = candidatas.Select(m => m.IdProvedor).ToArray() })).GroupBy(e => e.Chave).ToDictionary(g => g.Key, g => g.First());
        foreach (var m in candidatas)
        {
            if (!eventos.TryGetValue(m.IdProvedor!, out var evento) || evento.Mensagem == null) continue;
            MidiaRecebida? extraida;
            try { using var doc = JsonDocument.Parse(evento.Mensagem); extraida = MidiaRecebida.Extrair(doc.RootElement); }
            catch (JsonException) { continue; }
            if (extraida == null) continue;
            midias[m.Id] = new MidiaGuardada
            {
                IdMensagem = m.Id, IdEstabelecimento = loja, Tipo = extraida.Tipo, Mime = extraida.Mime, Nome = extraida.Nome, DuracaoSegundos = extraida.DuracaoSegundos,
                Legenda = extraida.Legenda, ProvedorMidiaId = extraida.ProvedorMidiaId, PhoneNumberId = evento.Telefone, Dados = extraida.DadosJson,
                Situacao = !TiposDeMidia.TemArquivo(extraida.Tipo) || extraida.ProvedorMidiaId != null ? SituacoesDeMidia.Remota : SituacoesDeMidia.Perdida,
            };
        }
    }

    public static void Aplicar(ConversationMessageItemDto m, MidiaGuardada midia, Guid conversaDaTela)
    {
        m.Legenda = midia.Legenda;
        if (midia.Tipo == TiposDeMidia.Local) m.Local = MidiaRecebida.Local(midia.Dados);
        else if (midia.Tipo == TiposDeMidia.Contato) m.Contato = MidiaRecebida.Contato(midia.Dados);
        else
            m.Midia = new MidiaDto
            {
                Tipo = midia.Tipo, Url = UrlDaMidia(conversaDaTela, m.Id), Mime = midia.Mime, Nome = midia.Nome, Bytes = midia.Bytes,
                DuracaoSegundos = midia.DuracaoSegundos, Disponivel = SituacoesDeMidia.Disponivel(midia.Situacao),
            };
    }

    private static async Task CitadasAsync(NpgsqlConnection cx, Guid loja, IReadOnlyList<ConversationMessageItemDto> mensagens)
    {
        var comCitacao = mensagens.Where(m => m.RespostaA.HasValue || m.RespostaProvedor != null).ToList();
        if (comCitacao.Count == 0) return;
        var linhas = (await cx.QueryAsync<CitadaRow>(@"
SELECT m.id AS Id, m.id_provedor AS IdProvedor, m.direcao::text AS Direcao, m.criada_por AS CriadaPor, m.autor_tipo AS AutorTipo, m.conteudo AS Conteudo,
       mm.tipo AS MidiaTipo, mm.legenda AS Legenda
  FROM mensagens m JOIN conversas c ON c.id = m.id_conversa LEFT JOIN mensagem_midia mm ON mm.id_mensagem = m.id
 WHERE c.id_estabelecimento = @Loja AND (m.id = ANY(@Ids) OR m.id_provedor = ANY(@Provedores));",
            new
            {
                Loja = loja,
                Ids = comCitacao.Where(m => m.RespostaA.HasValue).Select(m => m.RespostaA!.Value).ToArray(),
                Provedores = comCitacao.Where(m => m.RespostaProvedor != null).Select(m => m.RespostaProvedor!).ToArray(),
            })).ToList();
        foreach (var m in comCitacao)
        {
            var achada = linhas.FirstOrDefault(l => l.Id == m.RespostaA) ?? linhas.FirstOrDefault(l => l.IdProvedor != null && l.IdProvedor == m.RespostaProvedor);
            m.Citada = achada == null
                ? new CitadaDto(null, null, "Mensagem que não está aqui")
                : new CitadaDto(achada.Id, achada.AutorTipo ?? AutorDaMensagem.Inferir(achada.Direcao == "entrada", achada.CriadaPor),
                    Cortar(achada.MidiaTipo != null ? achada.Legenda ?? TiposDeMidia.Reserva(achada.MidiaTipo) : MidiaRecebida.TextoLegivel(achada.Conteudo), 200));
        }
    }

    public static string Cortar(string? texto, int max) => string.IsNullOrEmpty(texto) ? string.Empty : texto.Length <= max ? texto : texto[..max] + "…";
}

/// <summary>Código gravado em mensagens.codigo_erro quando a Meta não respondeu: pode ter chegado, então nada reenvia sozinho.</summary>
public static class CodigosDeEnvio
{
    public const string Incerto = "envio_incerto";
}

/// <summary>Monta os marcos (conversa e pedido) de uma janela de tempo. Puro: recebe os fatos já lidos.</summary>
public static class MarcosRegras
{
    /// <summary>Janela da página: [De, Ate). A página mais antiga começa no início de tudo; a mais nova não tem fim. Páginas vizinhas nunca se repetem.</summary>
    public static (DateTime De, DateTime Ate) Janela(DateTime? before, DateTime? maisAntigaDaPagina, bool temMais) =>
        (temMais && maisAntigaDaPagina is { } de ? Utc(de) : DateTime.MinValue, before is { } ate ? Utc(ate) : DateTime.MaxValue);

    public static bool Dentro(DateTime em, (DateTime De, DateTime Ate) janela) => Utc(em) >= janela.De && Utc(em) < janela.Ate;

    public static MarcoDto? DaConversa(ConversationEventDto e)
    {
        string? Dado(string nome) => e.Data != null && e.Data.TryGetValue(nome, out var v) ? v?.ToString() : null;
        var quem = string.IsNullOrWhiteSpace(e.ActorName) ? "A equipe" : e.ActorName!.Trim();
        (string Tipo, string Texto)? marco = e.Type switch
        {
            "assigned" when Dado("passedToName") is { Length: > 0 } para => ("passada", $"{quem} passou para {para}"),
            "assigned" when Dado("takenFromName") is { Length: > 0 } de => ("assumida", $"{quem} assumiu no lugar de {de}"),
            "assigned" => ("assumida", $"{quem} assumiu a conversa"),
            "returned_to_bot" => ("devolvida", $"{quem} devolveu para o robô"),
            "status_changed" when e.ToStatus == "com_bot" => ("devolvida", $"{quem} devolveu para o robô"),
            "status_changed" when e.ToStatus == "aguardando_interno" && e.FromStatus is null or "com_bot" => ("transferida", e.Source == "bot" ? "O robô chamou a equipe" : $"{quem} chamou a equipe"),
            "status_changed" when e.ToStatus == "em_andamento" && e.FromStatus == "com_bot" => ("assumida", $"{quem} assumiu a conversa"),
            "closed" => ("encerrada", e.CloseType == "inatividade" ? "Encerrada: 24 horas sem mensagem do cliente" : e.ActorName is null ? "Conversa encerrada" : $"{quem} encerrou a conversa"),
            "reopened" => ("reaberta", $"{quem} reabriu a conversa"),
            _ => null,
        };
        return marco == null ? null : new MarcoDto { Id = "c:" + e.Id.ToString("N"), Tipo = marco.Value.Tipo, Em = Utc(e.At), Texto = marco.Value.Texto, Ator = e.Source == "bot" ? "robo" : e.ActorName };
    }

    public static IEnumerable<MarcoDto> DoPedido(PedidoHistoricoDto historico)
    {
        foreach (var e in historico.Eventos)
        {
            var n = historico.PedidoId;
            (string Tipo, string Texto)? marco = e.Tipo switch
            {
                "criado" => ("pedido_criado", $"Pedido #{n} criado"),
                "pronto" => ("pedido_pronto", $"Pedido #{n} pronto"),
                "pronto_desfeito" => ("pedido_pronto_desfeito", $"Pedido #{n} voltou para o preparo"),
                "entrega_iniciada" => ("pedido_saiu", e.MotoboyNome is { Length: > 0 } ? $"Pedido #{n} saiu com {e.MotoboyNome}" : $"Pedido #{n} saiu para entrega"),
                "entregue" => ("pedido_entregue", $"Pedido #{n} entregue"),
                "cancelado" => ("pedido_cancelado", $"Pedido #{n} cancelado"),
                "endereco_trocado" => ("pedido_endereco", $"Endereço do pedido #{n} trocado"),
                _ => null,
            };
            if (marco == null) continue;
            var em = e.OcorridoEmUtc.UtcDateTime;
            yield return new MarcoDto { Id = $"p:{n}:{marco.Value.Tipo}:{em.Ticks}", Tipo = marco.Value.Tipo, Em = em, Texto = marco.Value.Texto, Ator = e.Ator, PedidoId = n };
        }
    }

    public static IReadOnlyList<MarcoDto> Juntar(IEnumerable<ConversationEventDto> eventos, IEnumerable<PedidoHistoricoDto> pedidos, (DateTime De, DateTime Ate) janela) =>
        eventos.Where(e => e.Source != "derived").Select(DaConversa).OfType<MarcoDto>()
            .Concat(pedidos.SelectMany(DoPedido))
            .Where(m => Dentro(m.Em, janela))
            .GroupBy(m => m.Id).Select(g => g.First())
            .OrderBy(m => m.Em).ThenBy(m => m.Id, StringComparer.Ordinal).ToList();

    private static DateTime Utc(DateTime valor) => valor == DateTime.MinValue || valor == DateTime.MaxValue ? valor
        : valor.Kind == DateTimeKind.Local ? valor.ToUniversalTime() : DateTime.SpecifyKind(valor, DateTimeKind.Utc);
}

/// <summary>Pedidos de um cliente na loja, para os marcos e o resumo.</summary>
public static class PedidosDoCliente
{
    public const int Limite = 300;

    /// <summary>Só do cliente da conversa: ligados a ele ou à conversa; pelo telefone, apenas os antigos sem cliente gravado.</summary>
    public static async Task<int[]> IdsAsync(NpgsqlConnection cx, Guid loja, Guid cliente)
    {
        if (!await PedidoColumnTypes.HasCoreSchemaAsync(cx, null)) return Array.Empty<int>();
        return (await cx.QueryAsync<int>($@"
SELECT p.id FROM pedido p
 WHERE p.id_estabelecimento = @Loja AND COALESCE(p.status_pedido, 1) <> 6 AND {DoCliente}
 ORDER BY p.id DESC LIMIT {Limite};", new { Loja = loja, Cliente = cliente })).ToArray();
    }

    /// <summary>Condição sobre <c>pedido p</c> (núcleo de pedidos aplicado); parâmetros @Loja e @Cliente.</summary>
    public const string DoCliente = @"(
        p.cliente_id = @Cliente
     OR (p.cliente_id IS NULL AND p.conversa_id IN (SELECT cx.id FROM conversas cx WHERE cx.id_cliente = @Cliente AND cx.id_estabelecimento = @Loja))
     OR (p.cliente_id IS NULL AND p.conversa_id IS NULL AND EXISTS (
            SELECT 1 FROM clientes cl WHERE cl.id = @Cliente AND cl.id_estabelecimento = @Loja AND length(regexp_replace(cl.telefone_e164, '[^0-9]', '', 'g')) >= 8
               AND RIGHT(regexp_replace(p.telefone_cliente::text, '[^0-9]', '', 'g'), 11) = RIGHT(regexp_replace(cl.telefone_e164, '[^0-9]', '', 'g'), 11))))";

    public static async Task<IReadOnlyList<PedidoHistoricoDto>> HistoricosAsync(NpgsqlConnection cx, Guid loja, Guid cliente)
    {
        var ids = await IdsAsync(cx, loja, cliente);
        return ids.Length == 0 ? Array.Empty<PedidoHistoricoDto>() : await PedidoHistoricoRepository.LerVariosAsync(cx, loja, ids);
    }
}
