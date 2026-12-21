using System.Diagnostics;
using System.Text.Json;
using APIBack.DTOs.Gestao;
using APIBack.Options;
using APIBack.Repository;
using Microsoft.Extensions.Options;

namespace APIBack.Service;

public interface IAppMotoboyService
{
    /// <summary>A tela inteira. Cache de 10 minutos; <paramref name="atualizar"/> força uma leitura nova.</summary>
    Task<AppMotoboyResposta> ObterAsync(bool atualizar, CancellationToken ct = default);

    /// <summary>Grava o que o dono anotou. Devolve o erro do campo (para um 400) ou nulo se gravou.</summary>
    Task<ErroDeCampoDto?> SalvarManualAsync(JsonElement corpo, int usuarioId, CancellationToken ct = default);
}

/// <summary>
/// Lê as fontes, guarda a última leitura boa de cada uma e entrega tudo às regras. Uma fonte que falha não derruba as outras:
/// o bloco dela sai com "erro" e a última leitura boa. Não grava nada fora das duas tabelas app_motoboy_*.
/// </summary>
public sealed class AppMotoboyService(
    IAppMotoboyRepository repositorio,
    IConfiguration config,
    IOptions<DeliveryTrackingOptions> tracking,
    TimeProvider relogio,
    ILogger<AppMotoboyService> log) : IAppMotoboyService
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(10);

    private static readonly DateTimeOffset NoArDesde = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    private readonly SemaphoreSlim _trava = new(1, 1);
    private (AppMotoboyResposta Resposta, DateTimeOffset Em)? _pronta;
    private Leitura<IReadOnlyDictionary<string, Anotacao>>? _manual;
    private Leitura<IReadOnlyList<EventoApp>>? _historico;
    private Leitura<IReadOnlyList<LinhaDeMotoboy>>? _motoboys;
    private Leitura<NumerosDaSaude>? _saude;

    public async Task<AppMotoboyResposta> ObterAsync(bool atualizar, CancellationToken ct = default)
    {
        await _trava.WaitAsync(ct);
        try
        {
            var agora = relogio.GetUtcNow();
            if (!atualizar && _pronta is { } p && agora - p.Em < Validade) return p.Resposta;

            _manual = await Ler(_manual, "anotações", agora, repositorio.LerManualAsync, ct);
            _historico = await Ler(_historico, "histórico", agora, repositorio.LerHistoricoAsync, ct);
            _motoboys = await Ler(_motoboys, "motoboys", agora, repositorio.LerMotoboysAsync, ct);
            _saude = await Ler(_saude, "saúde", agora, repositorio.LerSaudeAsync, ct);

            var t = tracking.Value;
            var resposta = AppMotoboyRegras.Montar(new AppMotoboyLeituras
            {
                Agora = agora,
                Manual = _manual,
                Historico = _historico,
                Motoboys = _motoboys,
                Saude = _saude,
                Servidor = Servidor(),
                PresencaSegundos = t.PresenceTtlSeconds,
                PosicaoRecenteSegundos = t.LocationFreshnessSeconds,
            });
            _pronta = (resposta, agora);
            return resposta;
        }
        finally { _trava.Release(); }
    }

    public async Task<ErroDeCampoDto?> SalvarManualAsync(JsonElement corpo, int usuarioId, CancellationToken ct = default)
    {
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), HorarioRegras.ResolverFuso(null)).DateTime);
        var (mudancas, erro) = AppMotoboyRegras.LerManual(corpo, hoje);
        if (erro != null) return erro;

        await _trava.WaitAsync(ct);
        try
        {
            await repositorio.GravarAsync(mudancas, usuarioId, ct);
            _pronta = null; // a próxima leitura já mostra o que foi anotado
        }
        finally { _trava.Release(); }
        return null;
    }

    private async Task<Leitura<T>> Ler<T>(Leitura<T>? anterior, string fonte, DateTimeOffset agora, Func<CancellationToken, Task<T>> ler, CancellationToken ct)
        where T : class
    {
        try
        {
            return new Leitura<T>(await ler(ct), agora, false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            // Mantém a última leitura boa e o horário dela; a próxima chamada tenta de novo.
            log.LogWarning(ex, "App do motoboy: não consegui ler {Fonte}.", fonte);
            return new Leitura<T>(anterior?.Dados, anterior?.LidoEm, true);
        }
    }

    // Das chaves e dos tokens, só se existem. O valor nunca sai daqui.
    private ServidorInfo Servidor()
    {
        bool Tem(string chave) => !string.IsNullOrWhiteSpace(config[chave.Replace("__", ":")]);
        var maps = config["Google:MapsApiKey"];
        var avisos = Uri.TryCreate(config["Delivery:WebPush:Subject"], UriKind.Absolute, out var assunto) && assunto.Scheme is "mailto" or "https";
        return new ServidorInfo(
            NoArDesde,
            Environment.GetEnvironmentVariable("RENDER_GIT_COMMIT") is { Length: > 0 } c ? c[..Math.Min(7, c.Length)] : null,
            !string.IsNullOrWhiteSpace(maps) && maps != "__SET_IN_ENV__",
            Tem("Delivery__WebPush__PublicKey") && Tem("Delivery__WebPush__PrivateKey") && avisos,
            Tem(AppMotoboyChaves.Expo), Tem(AppMotoboyChaves.Github), Tem(AppMotoboyChaves.Vercel), Tem(AppMotoboyChaves.Google));
    }
}
