namespace APIBack.Mesas.Ganhos;

// ----------------------------------------------------------------- comandos (§3.7)

/// <summary>Cliente ou garçom deixa gorjeta. <c>dinheiroMao</c> ('ficou'|'devolveu') só do garçom e só com <c>forma:'dinheiro_mao'</c>.</summary>
public sealed record DeixarGorjetaRequest(Guid? Chave, Guid? MesaId, Guid? PessoaId, Guid? GarcomId, decimal? Valor, string? Forma,
    bool? Anonimo, string? DinheiroMao);

/// <summary>Cliente avalia o atendimento de uma comanda (1–5 estrelas, elogios, texto) e pode deixar gorjeta junto. Anônima: só total.</summary>
public sealed record AvaliarRequest(Guid? Chave, Guid? ComandaId, Guid? GarcomId, int? Estrelas, IReadOnlyList<string>? Elogios,
    string? Texto, decimal? Gorjeta, string? FormaGorjeta, bool? Anonimo);

public sealed record GorjetaFeitaDto(Guid EventoId, Dictionary<Guid, int> Versoes, Guid GorjetaId, decimal Valor, decimal Direto, decimal Fundo);
public sealed record AvaliacaoFeitaDto(Guid EventoId, Dictionary<Guid, int> Versoes, Guid AvaliacaoId, Guid? GorjetaId, decimal Gorjeta);

// ----------------------------------------------------------------- leituras (§4.1)

/// <summary>"Quanto ganhei hoje", ao vivo: a soma por "Como o garçom ganha" (diária, atendimento, comissão, serviço, gorjeta, metas).</summary>
public sealed record GanhosDto(Guid GarcomId, DateOnly Dia, decimal Total, IReadOnlyList<LinhaGanhoDto> Linhas, int Mesas, int Pessoas,
    decimal Vendas, GorjetasResumoDto Gorjetas, IReadOnlyList<MetaDto> Metas);
public sealed record LinhaGanhoDto(string Id, string Rotulo, decimal Valor, string Detalhe);
public sealed record GorjetasResumoDto(int Qtd, decimal Total, decimal Direto, decimal Fundo);
public sealed record MetaDto(string Id, string Rotulo, decimal Feito, decimal Alvo, decimal Premio, bool Ok);

public sealed record AvaliacoesDto(Guid GarcomId, int Total, decimal Media, IReadOnlyDictionary<string, int> Elogios,
    IReadOnlyList<AvaliacaoPublicaDto> Publicas, AvaliacoesAnonimasDto Anonimas, GorjetasResumoDto Gorjetas);
public sealed record AvaliacaoPublicaDto(Guid Id, int Estrelas, IReadOnlyList<string> Elogios, string? Texto, string? Nome, Guid? MesaId, DateTime Quando);
public sealed record AvaliacoesAnonimasDto(int Total, decimal Media, IReadOnlyDictionary<string, int> Elogios, IReadOnlyList<AvaliacaoAnonimaDto> Itens);
public sealed record AvaliacaoAnonimaDto(int Estrelas, IReadOnlyList<string> Elogios, string? Texto, DateTime Quando);

/// <summary>"Como foi o dia": números do dia com o comparativo real do mesmo dia da semana passada.</summary>
public sealed record PanoramaDiaDto(DateOnly Data, PanoramaNumeros Hoje, PanoramaNumeros Anterior, IReadOnlyList<PanoramaGarcomDto> Garcons);
public sealed record PanoramaNumeros(int Sessoes, decimal Receita, decimal Gorjetas, int Avaliacoes, decimal MediaEstrelas);
public sealed record PanoramaGarcomDto(Guid GarcomId, string Nome, int MesasAtendidas, decimal Vendas, decimal Gorjetas, int Avaliacoes, decimal MediaEstrelas);
