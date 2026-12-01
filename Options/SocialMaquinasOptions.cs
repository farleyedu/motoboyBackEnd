namespace APIBack.Options;

/// <summary>Máquinas do Zippy Social (R14), seção <c>Social:Maquinas</c>.</summary>
public sealed class SocialMaquinasOptions
{
    public const string Secao = "Social:Maquinas";

    /// <summary>Máquinas por loja enquanto o plano (<c>pacotes.social_max_maquinas</c>) não existir.</summary>
    public int LimitePorLoja { get; set; } = 3;

    /// <summary>Versão e instalador publicados do Zippy Worker. Sem URL, o painel não mostra o download.</summary>
    public string WorkerVersao { get; set; } = "0.1.0";
    public string? WorkerUrl { get; set; }
    public string? WorkerSha256 { get; set; }
    public string PainelOrigem { get; set; } = "https://app.zippygo.com.br";
}
