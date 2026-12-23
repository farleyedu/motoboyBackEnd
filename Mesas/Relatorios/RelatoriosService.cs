using APIBack.Acontecimentos;
using APIBack.Mesas.Ganhos;
using APIBack.Mesas.Nucleo;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Relatorios;

/// <summary>
/// "Como foi o dia" (P15, CONTRATO-API §4.1): números do dia e o comparativo real do mesmo dia da semana passada (não simulado).
/// Receita vem dos pagamentos de consumo (sem gorjeta, que agora é tabela à parte); gorjetas e avaliações, das tabelas do P15.
/// </summary>
public sealed class RelatoriosService(NpgsqlDataSource source, IAcontecimentosService livro)
{
    public async Task<PanoramaDiaDto> DiaAsync(MesasContexto ctx, DateOnly? data, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        var tz = await livro.Fuso(ctx.Loja, ct);
        var dia = data ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).DateTime);
        var (de, ate) = Janela(dia, tz);
        var (de0, ate0) = Janela(dia.AddDays(-7), tz);

        var hoje = await Numeros(c, ctx.Loja, de, ate, ct);
        var anterior = await Numeros(c, ctx.Loja, de0, ate0, ct);
        var garcons = await Garcons(c, ctx.Loja, de, ate, ct);
        return new PanoramaDiaDto(dia, hoje, anterior, garcons);
    }

    private static async Task<PanoramaNumeros> Numeros(NpgsqlConnection c, Guid loja, DateTime de, DateTime ate, CancellationToken ct)
    {
        var r = await c.QueryFirstOrDefaultAsync<(int Sessoes, decimal Receita, decimal Gorjetas, int Avaliacoes, decimal Media)>(
            new CommandDefinition("""
            SELECT
              (SELECT COUNT(*)::int FROM mesa_sessao s WHERE s.estabelecimento_id = @loja AND s.aberta_em >= @de AND s.aberta_em < @ate) AS Sessoes,
              COALESCE((SELECT SUM(p.valor) FILTER (WHERE p.estorna_id IS NULL) - COALESCE(SUM(p.valor) FILTER (WHERE p.estorna_id IS NOT NULL), 0)
                          FROM mesa_pagamento p WHERE p.estabelecimento_id = @loja AND p.quando >= @de AND p.quando < @ate), 0) AS Receita,
              COALESCE((SELECT SUM(g.valor) FROM mesa_gorjeta g WHERE g.estabelecimento_id = @loja AND NOT g.estornada AND g.quando >= @de AND g.quando < @ate), 0) AS Gorjetas,
              (SELECT COUNT(*)::int FROM mesa_avaliacao a WHERE a.estabelecimento_id = @loja AND a.criado_em >= @de AND a.criado_em < @ate) AS Avaliacoes,
              COALESCE((SELECT AVG(a.estrelas) FROM mesa_avaliacao a WHERE a.estabelecimento_id = @loja AND a.criado_em >= @de AND a.criado_em < @ate), 0) AS Media
            """, new { loja, de, ate }, cancellationToken: ct));
        return new PanoramaNumeros(r.Sessoes, GanhosRegras.R2(r.Receita), GanhosRegras.R2(r.Gorjetas), r.Avaliacoes, Math.Round(r.Media, 1));
    }

    private static async Task<IReadOnlyList<PanoramaGarcomDto>> Garcons(NpgsqlConnection c, Guid loja, DateTime de, DateTime ate, CancellationToken ct)
    {
        var rows = await c.QueryAsync<(Guid GarcomId, string Nome, int Mesas, decimal Vendas, decimal Gorjetas, int Avaliacoes, decimal Media)>(
            new CommandDefinition("""
            SELECT p.id AS GarcomId, p.nome::text AS Nome,
              COALESCE((SELECT COUNT(DISTINCT sm.mesa_id)::int FROM mesa_sessao s JOIN mesa_sessao_mesa sm ON sm.sessao_id = s.id AND sm.ate IS NULL
                         WHERE s.estabelecimento_id = p.estabelecimento_id AND s.garcom_id = p.id AND s.aberta_em >= @de AND s.aberta_em < @ate), 0) AS Mesas,
              COALESCE((SELECT SUM(i.preco * i.qtd) FROM mesa_item i JOIN mesa_sessao s ON s.id = i.sessao_id
                         WHERE s.estabelecimento_id = p.estabelecimento_id AND s.garcom_id = p.id AND i.estado NOT IN ('cancelado', 'rascunho')
                           AND s.aberta_em >= @de AND s.aberta_em < @ate), 0) AS Vendas,
              COALESCE((SELECT SUM(r.valor) FROM mesa_repasse r JOIN mesa_gorjeta g ON g.id = r.gorjeta_id
                         WHERE r.estabelecimento_id = p.estabelecimento_id AND r.pessoa_id = p.id AND NOT g.estornada AND g.quando >= @de AND g.quando < @ate), 0) AS Gorjetas,
              COALESCE((SELECT COUNT(*)::int FROM mesa_avaliacao a WHERE a.estabelecimento_id = p.estabelecimento_id AND a.garcom_id = p.id AND a.criado_em >= @de AND a.criado_em < @ate), 0) AS Avaliacoes,
              COALESCE((SELECT AVG(a.estrelas) FROM mesa_avaliacao a WHERE a.estabelecimento_id = p.estabelecimento_id AND a.garcom_id = p.id AND a.criado_em >= @de AND a.criado_em < @ate), 0) AS Media
              FROM gestao_pessoas p
             WHERE p.estabelecimento_id = @loja AND p.ativo AND p.funcao_codigo IN ('garcom', 'gerente_salao')
             ORDER BY p.nome
            """, new { loja, de, ate }, cancellationToken: ct));
        return rows.Select(r => new PanoramaGarcomDto(r.GarcomId, r.Nome, r.Mesas, GanhosRegras.R2(r.Vendas), GanhosRegras.R2(r.Gorjetas), r.Avaliacoes, Math.Round(r.Media, 1))).ToList();
    }

    private static (DateTime De, DateTime Ate) Janela(DateOnly dia, TimeZoneInfo tz)
    {
        var inicio = dia.ToDateTime(TimeOnly.MinValue);
        var de = new DateTimeOffset(inicio, tz.GetUtcOffset(inicio)).UtcDateTime;
        return (de, de.AddDays(1));
    }
}
