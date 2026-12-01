using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using APIBack.Mesas.Nucleo;
using APIBack.Service;
using Dapper;
using Lib.Net.Http.WebPush;
using Npgsql;

namespace APIBack.Mesas.Garcom;

public sealed record GarcomAvisoPush(Guid Loja, string Tipo, Guid Id, Guid? MesaId, Guid? GarcomId);

/// <summary>
/// Fila em memória entre <c>mesas.aviso</c> (depois do commit) e o envio. Sem tabela: se o servidor reinicia, o app relê tudo ao abrir.
/// Cheia, descarta o mais antigo (aviso velho não serve).
/// </summary>
public sealed class GarcomPushFila
{
    private readonly Channel<GarcomAvisoPush> _canal = Channel.CreateBounded<GarcomAvisoPush>(
        new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Pedir(GarcomAvisoPush aviso)
    {
        if (GarcomPushRegras.Tipos.Contains(aviso.Tipo)) _canal.Writer.TryWrite(aviso);
    }

    public IAsyncEnumerable<GarcomAvisoPush> Ler(CancellationToken ct) => _canal.Reader.ReadAllAsync(ct);
}

public sealed class GarcomPushService(NpgsqlDataSource source)
{
    public async Task RegistrarAsync(MesasContexto ctx, GarcomPushRequest req, CancellationToken ct)
    {
        var token = GarcomPushRegras.Token(req) ?? throw MesasException.Validacao("Esse aparelho não pode receber avisos.");
        var expo = token == req.Token;
        await using var c = await source.OpenConnectionAsync(ct);
        var linhas = await c.ExecuteAsync(new CommandDefinition("""
            INSERT INTO mesa_push_aparelho (token, estabelecimento_id, pessoa_id, usuario_id, endpoint, p256dh, auth, sem_vibrar)
            SELECT @token, @loja, g.id, @u, @endpoint, @p256dh, @auth, @sem
              FROM gestao_pessoas g
             WHERE g.estabelecimento_id = @loja AND g.usuario_id = @u AND g.ativo ORDER BY g.atualizado_em DESC LIMIT 1
            ON CONFLICT (token) DO UPDATE SET estabelecimento_id = EXCLUDED.estabelecimento_id, pessoa_id = EXCLUDED.pessoa_id,
                usuario_id = EXCLUDED.usuario_id, endpoint = EXCLUDED.endpoint, p256dh = EXCLUDED.p256dh, auth = EXCLUDED.auth,
                sem_vibrar = EXCLUDED.sem_vibrar, atualizado_em = NOW()
            """, new
        {
            token, loja = ctx.Loja, u = ctx.Usuario,
            endpoint = expo ? null : req.Endpoint, p256dh = expo ? null : req.Keys!.P256dh, auth = expo ? null : req.Keys!.Auth,
            sem = (req.SemVibrar ?? Array.Empty<string>()).Where(t => GarcomPushRegras.ComVibracao.Contains(t)).Distinct().ToArray()
        }, cancellationToken: ct));
        if (linhas == 0) throw MesasException.SemPermissao("Sua conta não está na equipe desta loja.");
    }

    /// <summary>Sair ou trocar de modo: o aparelho deixa de receber avisos. Só mexe na linha da própria conta.</summary>
    public async Task SairAsync(MesasContexto ctx, GarcomPushSairRequest req, CancellationToken ct)
    {
        var token = !string.IsNullOrWhiteSpace(req.Token) ? req.Token : string.IsNullOrWhiteSpace(req.Endpoint) ? null : GarcomPushRegras.TokenWeb(req.Endpoint);
        if (token is null) return;
        await using var c = await source.OpenConnectionAsync(ct);
        await c.ExecuteAsync(new CommandDefinition("DELETE FROM mesa_push_aparelho WHERE token = @token AND usuario_id = @u",
            new { token, u = ctx.Usuario }, cancellationToken: ct));
    }

    public sealed class Destino
    {
        public string Token { get; set; } = "";
        public Guid PessoaId { get; set; }
        public string? Endpoint { get; set; }
        public string? P256dh { get; set; }
        public string? Auth { get; set; }
        public string[] SemVibrar { get; set; } = Array.Empty<string>();
        public bool Pausa { get; set; }
    }

    public sealed record Envio(string Titulo, string Texto, IReadOnlyList<Destino> Destinos);

    private sealed class SituacaoRow
    {
        public string Estado { get; set; } = "";
        public string? Detalhe { get; set; }
    }

    /// <summary>
    /// Quem recebe e o que diz. Confere na hora do envio se ainda vale (prato não levado, chamado aberto) e só manda para quem está com ponto.
    /// Aviso sem garçom: autorização vai para os gerentes com ponto; o resto não tem dono e não vira push.
    /// </summary>
    public async Task<Envio?> MontarAsync(GarcomAvisoPush a, CancellationToken ct)
    {
        if (a.GarcomId is null && a.Tipo != "autorizacao") return null;
        await using var c = await source.OpenConnectionAsync(ct);
        CommandDefinition Sql(string sql) => new(sql, new { loja = a.Loja, id = a.Id, mesa = a.MesaId, garcom = a.GarcomId }, cancellationToken: ct);

        string? detalhe = null;
        var (consulta, vale) = a.Tipo switch
        {
            "pronto" => ("SELECT estado, lower(nome) AS detalhe FROM mesa_item WHERE id = @id AND estabelecimento_id = @loja AND pegou_em IS NULL", "pronto"),
            "chamado" => ("SELECT estado, motivo AS detalhe FROM mesa_chamado WHERE id = @id AND estabelecimento_id = @loja", "aberto"),
            "autorizacao" => ("SELECT estado, detalhe FROM mesa_solicitacao WHERE id = @id AND estabelecimento_id = @loja", "pendente"),
            _ => ("", "")
        };
        if (consulta.Length > 0)
        {
            var s = await c.QueryFirstOrDefaultAsync<SituacaoRow>(Sql(consulta));
            if (s?.Estado != vale) return null;
            detalhe = s.Detalhe;
        }

        var destinos = (await c.QueryAsync<Destino>(Sql($"""
            SELECT ap.token AS "Token", ap.pessoa_id AS "PessoaId", ap.endpoint AS "Endpoint", ap.p256dh AS "P256dh", ap.auth AS "Auth", ap.sem_vibrar AS "SemVibrar",
                   EXISTS (SELECT 1 FROM gestao_ponto_pausa pa WHERE pa.ponto_id = po.id AND pa.fim IS NULL) AS "Pausa"
              FROM mesa_push_aparelho ap
              JOIN gestao_pessoas g ON g.id = ap.pessoa_id AND g.ativo AND g.usuario_id = ap.usuario_id
              JOIN gestao_ponto po ON po.estabelecimento_id = ap.estabelecimento_id AND po.pessoa_id = ap.pessoa_id AND po.saida IS NULL
              JOIN estabelecimentos e ON e.id = ap.estabelecimento_id AND e.situacao_comercial <> 'bloqueado'
             WHERE ap.estabelecimento_id = @loja
               AND {(a.GarcomId is null ? "g.funcao_codigo = 'gerente_salao'" : "ap.pessoa_id = @garcom")}
            """))).Where(d => !d.Pausa || GarcomPushRegras.ChegaEmPausa(a.Tipo)).ToList();
        if (destinos.Count == 0) return null;

        var numero = a.MesaId is null ? null : await c.ExecuteScalarAsync<string?>(Sql("SELECT numero FROM mesa WHERE id = @mesa AND estabelecimento_id = @loja"));
        var (titulo, texto) = GarcomPushRegras.Mensagem(a.Tipo, numero, detalhe);
        return new Envio(titulo, texto, destinos);
    }

    public async Task EsquecerAsync(string token, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        await c.ExecuteAsync(new CommandDefinition("DELETE FROM mesa_push_aparelho WHERE token = @token", new { token }, cancellationToken: ct));
    }
}

/// <summary>Envia os avisos do garçom (Expo no celular, Web Push no navegador). Sem repetição: aviso em dobro é pior que aviso perdido.</summary>
public sealed class GarcomPushWorker(GarcomPushFila fila, GarcomPushService push, NpgsqlDataSource source, IHttpClientFactory http, IConfiguration config,
    ILogger<GarcomPushWorker> log) : BackgroundService
{
    private readonly WebOfferPushService _web = new(source, config);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var aviso in fila.Ler(ct))
            {
                try
                {
                    if (await push.MontarAsync(aviso, ct) is not { } envio) continue;
                    await Task.WhenAll(envio.Destinos.Select(d => Enviar(aviso, envio, d, ct)));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn) { /* antes da migração */ }
                catch (Exception ex) { log.LogWarning("Aviso do garçom {Tipo} não enviado: {Erro}", aviso.Tipo, ex.GetType().Name); }
            }
        }
        catch (OperationCanceledException) { /* encerrando */ }
    }

    private async Task Enviar(GarcomAvisoPush a, GarcomPushService.Envio envio, GarcomPushService.Destino d, CancellationToken ct)
    {
        var vibra = !d.SemVibrar.Contains(a.Tipo);
        var dados = new { modo = "garcom", tipo = a.Tipo, id = a.Id, mesaId = a.MesaId, pessoaId = d.PessoaId };
        try
        {
            if (d.Endpoint is null) await Expo(envio, d, GarcomPushRegras.Canal(a.Tipo, vibra), dados, ct);
            else await Web(envio, d, a.Tipo, vibra, dados, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { log.LogWarning("Aviso do garçom {Tipo} sem confirmação: {Erro}", a.Tipo, ex.GetType().Name); }
    }

    private async Task Expo(GarcomPushService.Envio envio, GarcomPushService.Destino d, string canal, object dados, CancellationToken ct)
    {
        using var cliente = http.CreateClient("web-offer-push");
        var acesso = config["Communication:ExpoAccessToken"];
        if (!string.IsNullOrWhiteSpace(acesso)) cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acesso);
        using var resposta = await cliente.PostAsJsonAsync("https://exp.host/--/api/v2/push/send",
            new { to = d.Token, title = envio.Titulo, body = envio.Texto, sound = "default", channelId = canal, priority = "high", ttl = 300, data = dados }, ct);
        resposta.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(ct));
        if (json.RootElement.TryGetProperty("data", out var t) && t.TryGetProperty("details", out var det)
            && det.TryGetProperty("error", out var erro) && erro.GetString() == "DeviceNotRegistered")
            await push.EsquecerAsync(d.Token, ct);
    }

    private async Task Web(GarcomPushService.Envio envio, GarcomPushService.Destino d, string tipo, bool vibra, object dados, CancellationToken ct)
    {
        if (!_web.Configured) return;
        using var cliente = http.CreateClient("web-offer-push");
        using var credenciais = _web.Credentials;
        var corpo = JsonSerializer.Serialize(new { modo = "garcom", title = envio.Titulo, body = envio.Texto,
            vibrate = vibra ? GarcomPushRegras.Vibracao(tipo) : Array.Empty<int>(), data = dados });
        try
        {
            await new PushServiceClient(cliente) { AutoRetryAfter = false }.RequestPushMessageDeliveryAsync(
                new PushSubscription { Endpoint = d.Endpoint, Keys = new Dictionary<string, string> { ["p256dh"] = d.P256dh!, ["auth"] = d.Auth! } },
                new PushMessage(corpo) { TimeToLive = 300, Urgency = PushMessageUrgency.High }, credenciais, ct);
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            await push.EsquecerAsync(d.Token, ct);
        }
    }
}
