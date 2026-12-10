using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using APIBack.Automation.Infra;
using Microsoft.Extensions.Options;

namespace APIBack.ConsoleSql;

/// <summary>
/// Chamado pelos webhooks do WhatsApp antes de gravar o lote. Só vale mensagem assinada com o App Secret que está em variável de
/// ambiente (nunca o de um canal guardado no banco, que o dono daquele canal conhece) e recebida no número central da Zippy.
/// Nunca derruba o webhook.
/// </summary>
public sealed class ConsoleSqlConfirmacao(IServiceProvider servicos, IConfiguration configuration, IOptions<ConsoleSqlOptions> opcoes,
    ILogger<ConsoleSqlConfirmacao> logger)
{
    private readonly HashSet<string> _consumidas = new(StringComparer.Ordinal);

    public static string? AppSecret(IConfiguration configuration)
    {
        var s = configuration["ConsoleSql:AppSecret"] ?? configuration["Automation:Meta:AppSecret"];
        return WebhookSignatureValidator.SegredoConfigurado(s) ? s : null;
    }

    /// <summary>A mensagem foi uma confirmação desta tela: não vira conversa nem resposta automática.</summary>
    public bool Consumida(string wamid) => _consumidas.Contains(wamid);

    public async Task ProcessarAsync(JsonElement raiz, string? assinatura, string corpo, CancellationToken ct)
    {
        if (!opcoes.Value.Habilitado || !opcoes.Value.ChaveOk) return;
        try
        {
            var segredo = AppSecret(configuration);
            if (segredo == null || string.IsNullOrWhiteSpace(assinatura)) return;
            var esperada = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), Encoding.UTF8.GetBytes(corpo))).ToLowerInvariant();
            if (!ConsoleSqlRegras.Igual(esperada, assinatura.Trim().ToLowerInvariant())) return;

            var whatsapp = servicos.GetRequiredService<IConsoleSqlWhatsapp>();
            NumeroCentral? central = null;
            foreach (var entrada in Itens(raiz, "entry"))
            foreach (var mudanca in Itens(entrada, "changes"))
            {
                if (!mudanca.TryGetProperty("value", out var valor) || valor.ValueKind != JsonValueKind.Object) continue;
                foreach (var m in Itens(valor, "messages"))
                {
                    var de = Texto(m, "from");
                    var id = Texto(m, "id");
                    if (de == null || id == null || Texto(m, "type") != "text" || !m.TryGetProperty("text", out var t)) continue;
                    central ??= await whatsapp.CentralAsync();
                    if (central == null || !valor.TryGetProperty("metadata", out var meta) || Texto(meta, "phone_number_id") != central.PhoneNumberId) continue;
                    if (await servicos.GetRequiredService<ConsoleSqlSeguranca>().ReceberAsync(central, de, Texto(t, "body"), ct))
                        _consumidas.Add(id);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[console-sql] falha ao ler a confirmação no webhook");
        }
    }

    private static IEnumerable<JsonElement> Itens(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray() : Enumerable.Empty<JsonElement>();

    private static string? Texto(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
