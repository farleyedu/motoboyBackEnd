namespace APIBack.Mesas.Garcom;

// Leitura única do app do garçom (P12): o que as outras leituras não trazem (chamados, horas, colegas com ponto, feito hoje).

public sealed record GarcomMesaDto(Guid MesaId, DateTime? ContaPedidaEm, DateTime? UltimoPedidoEm, DateTime? LimparDesde, Guid? LimparGarcomId);
public sealed record GarcomChamadoDto(Guid Id, Guid MesaId, string Tipo, string? Motivo, string? PessoaNome, string Estado, Guid? GarcomId,
    string? ACaminhoPor, bool ACaminhoMeu, DateTime CriadoEm);
public sealed record GarcomColegaDto(Guid PessoaId, string Nome, bool Pausa, int Mesas);
public sealed record GarcomFeitoDto(DateTime Quando, string Texto);
public sealed record GarcomFeitosDto(int Total, int? MediaLevarSeg, int MesasAtendidas, IReadOnlyList<GarcomFeitoDto> Ultimos);
public sealed record GarcomSolicitacaoDto(Guid Id, string Tipo, string? Detalhe, string Estado, string? RespondidaPor, DateTime CriadoEm);

public sealed record GarcomResumoDto(Guid? PessoaId, string Nome, string Papel, DateTime Agora, IReadOnlyList<GarcomMesaDto> Mesas,
    IReadOnlyList<GarcomChamadoDto> Chamados, IReadOnlyList<GarcomColegaDto> Colegas, GarcomFeitosDto Feitos,
    IReadOnlyList<GarcomSolicitacaoDto> Solicitacoes);

/// <summary>Aparelho que recebe avisos: <c>token</c> do Expo (celular) ou a inscrição do navegador (<c>endpoint</c> e chaves).</summary>
public sealed record GarcomPushRequest(string? Token, string? Endpoint, GarcomPushChaves? Keys, IReadOnlyList<string>? SemVibrar);
public sealed record GarcomPushChaves(string? P256dh, string? Auth);
public sealed record GarcomPushSairRequest(string? Token, string? Endpoint);
public sealed record GarcomPushConfigDto(bool Configurado, string? ChavePublica);
