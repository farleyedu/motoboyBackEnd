using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Automation.Services;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Atendimento.Chat;

/// <summary>Arquivo pronto para a rota autenticada. <see cref="NoNavegador"/> falso = sempre download.</summary>
public sealed record ArquivoParaTela(byte[] Conteudo, string Mime, string? Nome, bool NoNavegador);

/// <summary>Mídia que não existe mais (o link da Meta venceu antes da cópia, ou o arquivo passa do limite): a tela mostra "indisponível".</summary>
public sealed class MidiaIndisponivelException(string mensagem) : Exception(mensagem);

public sealed class ChatConversaService(
    NpgsqlDataSource source, MidiaRepositorio midias, ArquivosDoChatRepositorio arquivos, IArmazenamentoDoAtendimento armazenamento,
    ConversaAnexoService anexos, WhatsAppSender whatsapp, ILogger<ChatConversaService> logger, CommunicationAudioConverter? audio = null)
{
    public const int PorPagina = 30;

    /// <summary>
    /// Busca nas mensagens que a tela desta conversa mostra (as do mesmo cliente na loja), sem acento e sem caixa, 30 por página,
    /// da mais nova para a mais antiga. <paramref name="before"/> é o cursor da página anterior.
    /// </summary>
    public async Task<BuscaDeMensagensDto> BuscarAsync(Guid loja, Guid conversa, string? q, string? before)
    {
        var termo = (q ?? string.Empty).Trim();
        if (termo.Length > 100) termo = termo[..100];
        if (termo.Count(char.IsLetterOrDigit) < 2)
            throw new DeliveryDomainException(422, "BUSCA_CURTA", "Digite pelo menos 2 letras para buscar.");
        var (antes, antesId) = ClientCommunicationService.Cursor(before);

        await using var cx = await source.OpenConnectionAsync();
        if (!await ChatSchema.ProntoAsync(cx)) throw new DeliveryDomainException(503, "MIGRATION_PENDING", "A busca na conversa ainda não está disponível.");
        if (!await cx.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM conversas WHERE id = @Conversa AND id_estabelecimento = @Loja);", new { Conversa = conversa, Loja = loja }))
            throw new DeliveryDomainException(404, "CONVERSA_NAO_ENCONTRADA", "Conversa não encontrada.");
        var linhas = (await cx.QueryAsync<MensagemEncontradaDto>(@"
SELECT m.id AS Id, m.id_conversa AS ConversaId, chat_autor(m.autor_tipo, m.direcao::text, m.criada_por) AS Autor, COALESCE(m.criada_por, '') AS CriadaPor,
       COALESCE(m.tipo::text, 'texto') AS Tipo, COALESCE(mm.legenda, m.conteudo, '') AS Conteudo, COALESCE(m.data_criacao, m.data_envio) AS DataCriacao
  FROM mensagens m
  JOIN conversas c ON c.id = m.id_conversa
  JOIN conversas sel ON sel.id = @Conversa AND sel.id_estabelecimento = @Loja
  LEFT JOIN mensagem_midia mm ON mm.id_mensagem = m.id
 WHERE c.id_estabelecimento = @Loja
   AND (c.id = sel.id OR c.id_cliente = sel.id_cliente OR COALESCE(c.id_conversa_grupo, c.id) = COALESCE(sel.id_conversa_grupo, sel.id))
   AND strpos(chat_normalizar(concat_ws(' ', m.conteudo, mm.legenda, mm.nome)), chat_normalizar(@Termo)) > 0
   AND (CAST(@Antes AS timestamptz) IS NULL OR (COALESCE(m.data_criacao, m.data_envio), m.id) < (CAST(@Antes AS timestamptz), CAST(@AntesId AS uuid)))
 ORDER BY COALESCE(m.data_criacao, m.data_envio) DESC, m.id DESC
 LIMIT @Limite;", new { Loja = loja, Conversa = conversa, Termo = termo, Antes = antes, AntesId = antesId, Limite = PorPagina + 1 })).ToList();
        var temMais = linhas.Count > PorPagina;
        var pagina = linhas.Take(PorPagina).ToList();
        foreach (var l in pagina)
        {
            l.Conteudo = MidiaRecebida.TextoLegivel(l.Conteudo);
            l.DataCriacao = DateTime.SpecifyKind(l.DataCriacao, DateTimeKind.Utc);
        }
        var ultima = pagina.LastOrDefault();
        return new BuscaDeMensagensDto { Itens = pagina, HasMore = temMais, Cursor = temMais && ultima != null ? $"{ultima.DataCriacao:O}|{ultima.Id}" : null };
    }

    /// <summary>A mídia de uma mensagem desta conversa e desta loja: do armazenamento quando já foi copiada, senão direto da Meta.</summary>
    public async Task<ArquivoParaTela> MidiaAsync(Guid loja, Guid conversa, Guid mensagem, CancellationToken ct)
    {
        if (!await arquivos.MensagemDaConversaAsync(loja, conversa, mensagem))
            throw new DeliveryDomainException(404, "MIDIA_NAO_ENCONTRADA", "Mídia não encontrada nesta conversa.");
        var midia = await midias.ObterAsync(loja, mensagem) ?? await MidiaAntigaAsync(loja, mensagem)
            ?? throw new DeliveryDomainException(404, "MIDIA_NAO_ENCONTRADA", "Esta mensagem não tem mídia.");
        if (!TiposDeMidia.TemArquivo(midia.Tipo)) throw new DeliveryDomainException(404, "MIDIA_NAO_ENCONTRADA", "Esta mensagem não tem arquivo.");
        if (!SituacoesDeMidia.Disponivel(midia.Situacao)) throw new MidiaIndisponivelException("A mídia não está mais disponível.");

        byte[]? bytes = null;
        var mime = midia.Mime;
        if (midia.IdArquivo is Guid idArquivo && await arquivos.ObterAsync(loja, conversa, idArquivo) is { } arquivo)
        {
            bytes = await anexos.LerAsync(arquivo, ct);
            mime ??= arquivo.Mime;
        }
        else if (midia.Chave != null && armazenamento.DaLoja(loja, midia.Chave))
        {
            bytes = await armazenamento.LerAsync(midia.Chave, ct);
        }

        if (bytes == null)
        {
            if (string.IsNullOrEmpty(midia.ProvedorMidiaId) || string.IsNullOrEmpty(midia.PhoneNumberId))
                throw new MidiaIndisponivelException("A mídia não está mais disponível.");
            try
            {
                var (baixado, mimeDaMeta) = await whatsapp.BaixarMidiaAsync(loja, midia.PhoneNumberId, midia.ProvedorMidiaId, MidiaRepositorio.Limite, ct);
                bytes = baixado;
                mime ??= mimeDaMeta;
            }
            catch (WhatsAppSender.MidiaVencidaException)
            {
                await MarcarAsync(midia, SituacoesDeMidia.Perdida);
                throw new MidiaIndisponivelException("O WhatsApp não guarda mais esta mídia.");
            }
            catch (WhatsAppSender.MidiaGrandeException)
            {
                await MarcarAsync(midia, SituacoesDeMidia.Grande);
                throw new MidiaIndisponivelException("A mídia passa de 16 MB.");
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "[chat.midia] ev=meta_falhou mensagem={Mensagem}", mensagem);
                throw new DeliveryDomainException(502, "CLIENT_MEDIA_UNAVAILABLE", "Não foi possível abrir a mídia no WhatsApp. Tente de novo.");
            }
        }

        mime = (mime ?? ArquivoAssinatura.Detectar(bytes, null) ?? "application/octet-stream").ToLowerInvariant();
        // Áudio de voz do WhatsApp é ogg/opus, que o Safari não toca: vira m4a. Sem ffmpeg, vai como veio.
        if (midia.Tipo == TiposDeMidia.Audio && CommunicationAudioConverter.NeedsConversion(mime) && audio != null)
        {
            try { bytes = await audio.ConvertAsync(bytes, ct); mime = "audio/mp4"; }
            catch (DeliveryDomainException ex) { logger.LogInformation("[chat.midia] ev=sem_conversao mensagem={Mensagem} motivo={Motivo}", mensagem, ex.Code); }
        }
        return new ArquivoParaTela(bytes, mime, midia.Nome, ArquivoAssinatura.AbreNoNavegador(mime));
    }

    public async Task<ArquivoParaTela> AnexoAsync(Guid loja, Guid conversa, Guid arquivoId, CancellationToken ct)
    {
        var arquivo = await arquivos.ObterAsync(loja, conversa, arquivoId)
            ?? throw new DeliveryDomainException(404, "ANEXO_NAO_ENCONTRADO", "Anexo não encontrado nesta conversa.");
        var bytes = await anexos.LerAsync(arquivo, ct) ?? throw new MidiaIndisponivelException("O arquivo não existe mais.");
        return new ArquivoParaTela(bytes, arquivo.Mime, arquivo.Nome, ArquivoAssinatura.AbreNoNavegador(arquivo.Mime));
    }

    private async Task<MidiaGuardada?> MidiaAntigaAsync(Guid loja, Guid mensagem)
    {
        var (json, telefone) = await arquivos.WebhookDaMensagemAsync(loja, mensagem);
        if (json == null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var extraida = MidiaRecebida.Extrair(doc.RootElement);
            return extraida == null ? null : new MidiaGuardada
            {
                IdMensagem = mensagem, IdEstabelecimento = loja, Tipo = extraida.Tipo, Mime = extraida.Mime, Nome = extraida.Nome, Legenda = extraida.Legenda,
                ProvedorMidiaId = extraida.ProvedorMidiaId, PhoneNumberId = telefone, Situacao = SituacoesDeMidia.Remota,
            };
        }
        catch (JsonException) { return null; }
    }

    private async Task MarcarAsync(MidiaGuardada midia, string situacao)
    {
        try { await midias.MarcarAsync(midia.IdMensagem, situacao, "aberta pela tela"); }
        catch (PostgresException) { /* mídia antiga, sem linha em mensagem_midia */ }
    }
}
