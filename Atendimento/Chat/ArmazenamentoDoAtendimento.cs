using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Options;
using APIBack.Social.Arquivos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace APIBack.Atendimento.Chat;

/// <summary>
/// R2 do atendimento (seção <c>Chat:R2</c>, variáveis <c>Chat__R2__*</c>): bucket e chaves próprios, separados do Social.
/// Chaves sempre em <c>{Prefixo}/{loja}/{conversa}/...</c>.
/// </summary>
public sealed class ChatR2Options
{
    public const string Secao = "Chat:R2";
    public string? Endpoint { get; set; }
    public string? Bucket { get; set; }
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
    public string Prefixo { get; set; } = "atendimento";
    /// <summary>Vida do link que a Meta usa para buscar o arquivo enviado.</summary>
    public int MinutosDoLinkParaMeta { get; set; } = 10;

    public bool Completo => !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(Bucket)
        && !string.IsNullOrWhiteSpace(AccessKey) && !string.IsNullOrWhiteSpace(SecretKey);
}

public interface IArmazenamentoDoAtendimento
{
    bool Configurado { get; }
    string Chave(Guid loja, Guid conversa, Guid arquivo, string extensao);
    /// <summary>A chave é desta loja? Nunca abre arquivo de outra loja, mesmo com a chave certa.</summary>
    bool DaLoja(Guid loja, string chave);
    Task GuardarAsync(string chave, byte[] bytes, string mime, CancellationToken ct);
    Task<byte[]?> LerAsync(string chave, CancellationToken ct);
    /// <summary>Link de vida curta só para a Meta buscar o arquivo enviado. Nunca vai para a tela.</summary>
    string LinkParaMeta(string chave);
}

public sealed class ArmazenamentoDoAtendimento : IArmazenamentoDoAtendimento, IDisposable
{
    private readonly ChatR2Options _opcoes;
    private readonly R2Armazenamento? _r2;

    public ArmazenamentoDoAtendimento(IOptions<ChatR2Options> opcoes, ILogger<ArmazenamentoDoAtendimento> logger)
    {
        _opcoes = opcoes.Value;
        if (_opcoes.Completo)
            _r2 = new R2Armazenamento(Microsoft.Extensions.Options.Options.Create(new SocialR2Options
            {
                Endpoint = _opcoes.Endpoint, Bucket = _opcoes.Bucket, AccessKey = _opcoes.AccessKey, SecretKey = _opcoes.SecretKey,
            }));
        else
            // Uma vez, no boot: sem as variáveis, os anexos continuam no disco (somem no deploy) e a mídia recebida fica só na Meta.
            logger.LogWarning("[chat.arquivos] ev=sem_r2 dica=\"defina Chat__R2__Endpoint, Chat__R2__Bucket, Chat__R2__AccessKey e Chat__R2__SecretKey\"");
    }

    public bool Configurado => _r2 is { Configurado: true };

    private string Prefixo => string.IsNullOrWhiteSpace(_opcoes.Prefixo) ? "atendimento" : _opcoes.Prefixo.Trim('/');

    public string Chave(Guid loja, Guid conversa, Guid arquivo, string extensao) => $"{Prefixo}/{loja:D}/{conversa:N}/{arquivo:N}{extensao}";

    public bool DaLoja(Guid loja, string chave) => chave.StartsWith($"{Prefixo}/{loja:D}/", StringComparison.Ordinal) && !chave.Contains("..", StringComparison.Ordinal);

    public Task GuardarAsync(string chave, byte[] bytes, string mime, CancellationToken ct) =>
        (_r2 ?? throw new InvalidOperationException("R2 do atendimento não configurado.")).EnviarAsync(chave, bytes, mime, ct);

    public async Task<byte[]?> LerAsync(string chave, CancellationToken ct)
    {
        if (_r2 == null) return null;
        return await _r2.LerAsync(chave, ct);
    }

    public string LinkParaMeta(string chave) =>
        (_r2 ?? throw new InvalidOperationException("R2 do atendimento não configurado.")).UrlParaLer(chave, TimeSpan.FromMinutes(Math.Clamp(_opcoes.MinutosDoLinkParaMeta, 2, 60)));

    public void Dispose() => _r2?.Dispose();
}
