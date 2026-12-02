using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Automation.Services;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace APIBack.Atendimento.Chat;

public sealed class MidiaRepositorio(NpgsqlDataSource source)
{
    public const string Selecionar = @"SELECT m.id_mensagem AS IdMensagem, m.id_estabelecimento AS IdEstabelecimento, m.tipo AS Tipo, m.mime AS Mime, m.nome AS Nome,
       m.bytes AS Bytes, m.duracao_segundos AS DuracaoSegundos, m.legenda AS Legenda, m.provedor_midia_id AS ProvedorMidiaId, m.phone_number_id AS PhoneNumberId,
       m.dados::text AS Dados, m.id_arquivo AS IdArquivo, COALESCE(m.chave, a.chave) AS Chave, m.situacao AS Situacao, m.tentativas AS Tentativas
  FROM mensagem_midia m LEFT JOIN chat_arquivo a ON a.id = m.id_arquivo";

    public const int Limite = 16 * 1024 * 1024;
    public const int MaximoDeTentativas = 6;

    /// <summary>Até 5 mídias pendentes, travadas para este trabalhador (outra instância pega as seguintes).</summary>
    public async Task<IReadOnlyList<MidiaGuardada>> ReivindicarAsync(CancellationToken ct)
    {
        await using var cx = await source.OpenConnectionAsync(ct);
        if (!await ChatSchema.ProntoAsync(cx)) return Array.Empty<MidiaGuardada>();
        return (await cx.QueryAsync<MidiaGuardada>(new CommandDefinition($@"
WITH alvo AS (
    SELECT id_mensagem FROM mensagem_midia WHERE situacao = 'pendente' AND proxima_em <= NOW()
     ORDER BY proxima_em LIMIT 5 FOR UPDATE SKIP LOCKED
)
UPDATE mensagem_midia mm SET tentativas = mm.tentativas + 1, proxima_em = NOW() + INTERVAL '5 minutes'
  FROM alvo WHERE mm.id_mensagem = alvo.id_mensagem
RETURNING mm.id_mensagem AS IdMensagem, mm.id_estabelecimento AS IdEstabelecimento, mm.tipo AS Tipo, mm.mime AS Mime, mm.provedor_midia_id AS ProvedorMidiaId,
          mm.phone_number_id AS PhoneNumberId, mm.situacao AS Situacao, mm.tentativas AS Tentativas,
          (SELECT id_conversa FROM mensagens WHERE id = mm.id_mensagem)::text AS Dados;", cancellationToken: ct))).ToList();
    }

    public async Task<MidiaGuardada?> ObterAsync(Guid loja, Guid mensagem)
    {
        await using var cx = await source.OpenConnectionAsync();
        if (!await ChatSchema.ProntoAsync(cx)) return null;
        return await cx.QuerySingleOrDefaultAsync<MidiaGuardada>($"{Selecionar} WHERE m.id_estabelecimento = @Loja AND m.id_mensagem = @Mensagem;", new { Loja = loja, Mensagem = mensagem });
    }

    public async Task GuardadaAsync(Guid mensagem, string chave, long bytes, string? mime)
    {
        await using var cx = await source.OpenConnectionAsync();
        await cx.ExecuteAsync(@"UPDATE mensagem_midia SET situacao = 'guardada', chave = @Chave, bytes = @Bytes, mime = COALESCE(mime, @Mime), erro = NULL
 WHERE id_mensagem = @Mensagem;", new { Mensagem = mensagem, Chave = chave, Bytes = bytes, Mime = mime });
    }

    public async Task MarcarAsync(Guid mensagem, string situacao, string? erro, TimeSpan? tentarDeNovoEm = null)
    {
        await using var cx = await source.OpenConnectionAsync();
        await cx.ExecuteAsync(@"UPDATE mensagem_midia SET situacao = @Situacao, erro = @Erro, proxima_em = NOW() + @Espera WHERE id_mensagem = @Mensagem;",
            new { Mensagem = mensagem, Situacao = situacao, Erro = erro is { Length: > 300 } ? erro[..300] : erro, Espera = tentarDeNovoEm ?? TimeSpan.Zero });
    }

    /// <summary>Chaves de envio velhas não servem mais para nada (um cliente não repete uma chave depois de dias).</summary>
    public async Task LimparEnviosAsync(CancellationToken ct)
    {
        await using var cx = await source.OpenConnectionAsync(ct);
        if (!await ChatSchema.ProntoAsync(cx)) return;
        await cx.ExecuteAsync(new CommandDefinition("DELETE FROM mensagem_envio WHERE iniciado_em < NOW() - INTERVAL '7 days';", cancellationToken: ct));
    }
}

/// <summary>
/// O link da Meta vence: assim que a mídia chega, este trabalhador a copia para o R2 do atendimento (até 16 MB), sem travar o recebimento.
/// Falha passageira tenta de novo com espera crescente (1, 2, 4, 8, 16 min); a Meta sem a mídia vira "perdida" (disponivel: false).
/// Sem R2 configurado, a mídia fica "remota" e é servida da Meta enquanto ela existir.
/// </summary>
public sealed class MidiaWorker(IServiceScopeFactory escopos, IArmazenamentoDoAtendimento armazenamento, ILogger<MidiaWorker> logger) : BackgroundService
{
    private DateTime _ultimaLimpeza = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var trabalhou = false;
            try { trabalhou = await RodarAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "[chat.midia] ev=erro motivo=falha_ao_ler_fila"); }
            try { await Task.Delay(trabalhou ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromSeconds(3), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    internal async Task<bool> RodarAsync(CancellationToken ct)
    {
        using var escopo = escopos.CreateScope();
        var repo = escopo.ServiceProvider.GetRequiredService<MidiaRepositorio>();
        if (DateTime.UtcNow - _ultimaLimpeza > TimeSpan.FromHours(6))
        {
            _ultimaLimpeza = DateTime.UtcNow;
            await repo.LimparEnviosAsync(ct);
        }
        var lote = await repo.ReivindicarAsync(ct);
        if (lote.Count == 0) return false;
        var sender = escopo.ServiceProvider.GetRequiredService<WhatsAppSender>();
        foreach (var midia in lote) await CopiarAsync(repo, sender, midia, ct);
        return true;
    }

    private async Task CopiarAsync(MidiaRepositorio repo, WhatsAppSender sender, MidiaGuardada midia, CancellationToken ct)
    {
        if (!armazenamento.Configurado) { await repo.MarcarAsync(midia.IdMensagem, SituacoesDeMidia.Remota, null); return; }
        if (string.IsNullOrEmpty(midia.ProvedorMidiaId) || string.IsNullOrEmpty(midia.PhoneNumberId))
        { await repo.MarcarAsync(midia.IdMensagem, SituacoesDeMidia.Perdida, "sem id da Meta"); return; }
        try
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(60));
            var (bytes, mimeDaMeta) = await sender.BaixarMidiaAsync(midia.IdEstabelecimento, midia.PhoneNumberId, midia.ProvedorMidiaId, MidiaRepositorio.Limite, limite.Token);
            var mime = midia.Mime ?? mimeDaMeta ?? "application/octet-stream";
            var conversa = Guid.TryParse(midia.Dados, out var c) ? c : Guid.Empty;
            var chave = armazenamento.Chave(midia.IdEstabelecimento, conversa, midia.IdMensagem, ArquivoAssinatura.Extensao(mime));
            await armazenamento.GuardarAsync(chave, bytes, mime, limite.Token);
            await repo.GuardadaAsync(midia.IdMensagem, chave, bytes.LongLength, mime);
            logger.LogInformation("[chat.midia] ev=guardada mensagem={Mensagem} bytes={Bytes}", midia.IdMensagem, bytes.LongLength);
        }
        catch (WhatsAppSender.MidiaGrandeException)
        { await repo.MarcarAsync(midia.IdMensagem, SituacoesDeMidia.Grande, "acima de 16 MB"); }
        catch (WhatsAppSender.MidiaVencidaException ex)
        { await repo.MarcarAsync(midia.IdMensagem, SituacoesDeMidia.Perdida, ex.Message); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Passageiro (rede, Meta fora, loja sem token, R2 fora): espera crescente; depois de 6 tentativas desiste.
            var desiste = midia.Tentativas >= MidiaRepositorio.MaximoDeTentativas;
            await repo.MarcarAsync(midia.IdMensagem, desiste ? SituacoesDeMidia.Perdida : SituacoesDeMidia.Pendente, ex.GetType().Name + ": " + ex.Message,
                TimeSpan.FromMinutes(Math.Pow(2, Math.Max(0, midia.Tentativas - 1))));
            logger.LogWarning("[chat.midia] ev=tentativa_falhou mensagem={Mensagem} tentativa={Tentativa} desistiu={Desistiu} motivo={Motivo}",
                midia.IdMensagem, midia.Tentativas, desiste, ex.GetType().Name);
        }
    }
}
