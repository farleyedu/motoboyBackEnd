using System.Text.Json.Serialization;
using APIBack.Acompanhamento.Saude;
using APIBack.DTOs.Configuracoes;
using APIBack.Model.Enum;
using APIBack.Repository;
using APIBack.Payments.Assinaturas;
using Dapper;
using Npgsql;

namespace APIBack.Service
{
    /// <summary>Uma loja na carteira da Gestao: situacao, contrato, cobranca e uso, numa linha so.</summary>
    public sealed class CarteiraLojaDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public Guid? EmpresaId { get; set; }
        public string? Empresa { get; set; }
        public string? Logo { get; set; }
        public string Situacao { get; set; } = "ativo";
        public string? Plano { get; set; }
        public string? StatusCadastro { get; set; }
        public DateTimeOffset? CriadaEm { get; set; }
        public DateTimeOffset? OperacaoIniciadaEm { get; set; }
        public DateTimeOffset? TesteTerminaEm { get; set; }
        public string? BloqueadoMotivo { get; set; }
        public string[] Modulos { get; set; } = Array.Empty<string>();
        public int MotoboysContratados { get; set; }
        public int Pedidos7d { get; set; }
        public int Pedidos28d { get; set; }
        public DateTimeOffset? UltimoPedidoEm { get; set; }
        /// <summary>Contratos antigos do CRM (sem uso: a cobranca vem so da assinatura).</summary>
        public int Contratos { get; set; }
        public string? ContratoStatus { get; set; }
        /// <summary>Mensalidade da assinatura em andamento (anual dividido por 12). Nulo = sem assinatura.</summary>
        public decimal? Mensalidade { get; set; }
        public decimal? MensalidadeSaas { get; set; }
        public int? DiaVencimento { get; set; }
        public string? EstadoAssinatura { get; set; }
        /// <summary>pago | em_aberto | atrasado | sem_cobranca</summary>
        public string? MesVigente { get; set; }
        public DividaResumoDto? Divida { get; set; }
        public decimal ValorAtrasado { get; set; }
        public DateTime? AtrasadoDesde { get; set; }
        public DateTime? ProximoVencimento { get; set; }
        public DateTimeOffset? UltimoPagamentoEm { get; set; }
        public int NotasAbertas { get; set; }
        /// <summary>Decisao unica de saude (mesmo calculo do Quadro). Nulo = o calculo nao rodou (migracao pendente); a tela cai no calculo local.</summary>
        public SaudeAvaliacao? Saude { get; set; }
        /// <summary>Aberta ou fechada agora. Nulo = nao deu para ler o horario.</summary>
        public FuncionamentoDto? Funcionamento { get; set; }
    }

    /// <summary>Um pedido recente na ficha da loja. O cliente aparece para a Gestao por decisao do dono (09/12/2026).</summary>
    public sealed class PedidoDaLojaDto
    {
        public int Id { get; set; }
        /// <summary>Mesmas chaves do painel (StatusPedidoExtensions.ToApiKey).</summary>
        public string Status { get; set; } = "pendente";
        public int StatusCodigo { get; set; }
        public decimal? Valor { get; set; }
        public string? Cliente { get; set; }
        public string? Telefone { get; set; }
        public DateTime? FeitoEm { get; set; }
        [JsonIgnore]
        public string? FeitoEmBruto { get; set; }
    }

    public sealed class DinheiroTipoDto
    {
        public string Tipo { get; set; } = string.Empty;
        public decimal Valor { get; set; }
    }

    public sealed class DinheiroMesDto
    {
        public string Mes { get; set; } = string.Empty;
        public decimal Entrou { get; set; }
        public decimal AReceber { get; set; }
        public decimal Atrasado { get; set; }
        public decimal Saiu { get; set; }
        public decimal APagar { get; set; }
        /// <summary>Soma por mes das assinaturas ativas (anual dividido por 12).</summary>
        public decimal ReceitaRecorrente { get; set; }
        public decimal Novas { get; set; }
        public decimal Perdidas { get; set; }
        public List<DinheiroTipoDto> EntrouPorTipo { get; set; } = new();
        public List<DinheiroTipoDto> SaiuPorCategoria { get; set; } = new();
    }

    public sealed class ZippyContaDto
    {
        public long Id { get; set; }
        public string Descricao { get; set; } = string.Empty;
        public string Categoria { get; set; } = "outros";
        public decimal Valor { get; set; }
        public bool Estimado { get; set; }
        public DateTime Vencimento { get; set; }
        public string Recorrencia { get; set; } = "unica";
        public int? ResponsavelId { get; set; }
        public string? Responsavel { get; set; }
        public string Status { get; set; } = "a_pagar";
        public decimal? ValorPago { get; set; }
        public DateTimeOffset? PagoEm { get; set; }
        public string? PagoPor { get; set; }
        public string? Observacao { get; set; }
    }

    public sealed record SalvarContaRequest(string? Descricao, string? Categoria, decimal Valor, bool Estimado, DateTime Vencimento,
        string? Recorrencia, int? ResponsavelId, string? Observacao);
    public sealed record PagarContaRequest(decimal? ValorPago);

    public sealed class PendenciaEstadoDto
    {
        public string Chave { get; set; } = string.Empty;
        public DateTimeOffset? AdiadoAte { get; set; }
        public string? DispensadoMotivo { get; set; }
    }

    public sealed record AdiarPendenciaRequest(DateTimeOffset Ate);
    public sealed record DispensarPendenciaRequest(string? Motivo);

    public sealed class GestaoNotaDto
    {
        public long Id { get; set; }
        public string Texto { get; set; } = string.Empty;
        public DateTime? LembrarEm { get; set; }
        public DateTimeOffset? ConcluidaEm { get; set; }
        public string? Autor { get; set; }
        public DateTimeOffset CriadoEm { get; set; }
    }

    public sealed record SalvarNotaRequest(string? Texto, DateTime? LembrarEm);

    public sealed class LinhaDoTempoItemDto
    {
        public DateTimeOffset Em { get; set; }
        /// <summary>situacao | cobranca | nota | gestao</summary>
        public string Tipo { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string? Detalhe { get; set; }
        public string? Autor { get; set; }
    }

    public sealed class ResponsavelDto
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
    }

    public sealed class UltimoAcessoDto
    {
        public int UsuarioId { get; set; }
        public DateTimeOffset? UltimoAcesso { get; set; }
    }

    public sealed class LembreteDto
    {
        public long Id { get; set; }
        public Guid EstabelecimentoId { get; set; }
        public string Loja { get; set; } = string.Empty;
        public string Texto { get; set; } = string.Empty;
        public DateTime LembrarEm { get; set; }
        public string? Autor { get; set; }
    }

    public sealed class MotoboyDaLojaDto
    {
        public int MotoboyId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? Telefone { get; set; }
        public bool Ativo { get; set; }
        public DateTimeOffset VinculadoEm { get; set; }
        public DateTimeOffset? EncerradoEm { get; set; }
        public string? MotivoEncerramento { get; set; }
        public int Entregas7d { get; set; }
        public DateTimeOffset? UltimaEntregaEm { get; set; }
        /// <summary>Motoboy do Simulador: aparece à parte, nunca conta como vinculado nem ocupa vaga.</summary>
        public bool Simulado { get; set; }
    }

    public sealed class GestaoCentralException(int status, string message) : Exception(message)
    {
        public int Status { get; } = status;
    }

    public interface IGestaoCentralService
    {
        Task<IReadOnlyList<CarteiraLojaDto>> CarteiraAsync(CancellationToken ct = default);
        Task<DinheiroMesDto> DinheiroAsync(DateOnly mes, CancellationToken ct = default);
        Task<IReadOnlyList<ZippyContaDto>> ContasAsync(DateOnly mes, CancellationToken ct = default);
        Task<ZippyContaDto> CriarContaAsync(SalvarContaRequest request, int usuarioId, CancellationToken ct = default);
        Task<ZippyContaDto> AtualizarContaAsync(long id, SalvarContaRequest request, int usuarioId, CancellationToken ct = default);
        Task<ZippyContaDto> PagarContaAsync(long id, PagarContaRequest request, int usuarioId, CancellationToken ct = default);
        Task CancelarContaAsync(long id, int usuarioId, CancellationToken ct = default);
        Task<IReadOnlyList<ResponsavelDto>> ResponsaveisAsync(CancellationToken ct = default);
        Task<IReadOnlyList<PendenciaEstadoDto>> PendenciasEstadoAsync(CancellationToken ct = default);
        Task AdiarAsync(string chave, DateTimeOffset ate, int usuarioId, CancellationToken ct = default);
        Task DispensarAsync(string chave, string motivo, int usuarioId, CancellationToken ct = default);
        Task ReabrirAsync(string chave, CancellationToken ct = default);
        Task<IReadOnlyList<GestaoNotaDto>> NotasAsync(Guid estabelecimentoId, CancellationToken ct = default);
        Task<GestaoNotaDto> CriarNotaAsync(Guid estabelecimentoId, SalvarNotaRequest request, int usuarioId, CancellationToken ct = default);
        Task ConcluirNotaAsync(Guid estabelecimentoId, long notaId, int usuarioId, CancellationToken ct = default);
        Task<IReadOnlyList<LinhaDoTempoItemDto>> LinhaDoTempoAsync(Guid estabelecimentoId, CancellationToken ct = default);
        Task<IReadOnlyList<UltimoAcessoDto>> UltimosAcessosAsync(CancellationToken ct = default);
        Task<IReadOnlyList<LembreteDto>> LembretesAsync(CancellationToken ct = default);
        Task<IReadOnlyList<MotoboyDaLojaDto>> MotoboysDaLojaAsync(Guid estabelecimentoId, CancellationToken ct = default);
        Task RegistrarEntradaAsync(Guid estabelecimentoId, int usuarioId, CancellationToken ct = default);
        Task<IReadOnlyList<PedidoDaLojaDto>> PedidosDaLojaAsync(Guid estabelecimentoId, CancellationToken ct = default);
    }

    /// <summary>
    /// Leitura e escrita da Gestao central (so super admin). A carteira junta, em uma consulta, a situacao comercial,
    /// os pedidos dos ultimos 28 dias (sem simulador nem cancelados), a assinatura e as cobrancas dela e as notas abertas.
    /// </summary>
    public sealed class GestaoCentralService(NpgsqlDataSource dataSource, TimeProvider? clock = null) : IGestaoCentralService
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;
        private static readonly string[] Recorrencias = ["unica", "mensal", "anual"];

        private DateOnly Hoje => DateOnly.FromDateTime(_clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-3)).DateTime);

        public async Task<IReadOnlyList<CarteiraLojaDto>> CarteiraAsync(CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            var sql = @"
SELECT e.id, e.nome_fantasia AS Nome, e.id_empresa AS EmpresaId, emp.nome_fantasia AS Empresa, e.url_logo AS Logo,
       COALESCE(e.situacao_comercial, 'ativo') AS Situacao, e.plano_comercial AS Plano, e.status AS StatusCadastro,
       e.data_criacao AS CriadaEm, e.operacao_iniciada_em AS OperacaoIniciadaEm, e.teste_termina_em AS TesteTerminaEm,
       e.bloqueado_motivo AS BloqueadoMotivo, COALESCE(e.modulos_ativos::text[], ARRAY[]::text[]) AS Modulos,
       " + MotoboyLimites.SqlContratados + @" AS MotoboysContratados,
       COALESCE(ped.p7, 0)::int AS Pedidos7d, COALESCE(ped.p28, 0)::int AS Pedidos28d, ped.ultimo AS UltimoPedidoEm,
       COALESCE(ct.contratos, 0)::int AS Contratos, ct.status AS ContratoStatus,
       fin.ultimo_pago AS UltimoPagamentoEm,
       COALESCE(nt.abertas, 0)::int AS NotasAbertas
  FROM estabelecimentos e
  LEFT JOIN empresas emp ON emp.id = e.id_empresa
  LEFT JOIN LATERAL (
       SELECT COUNT(*) FILTER (WHERE LEFT(p.data_pedido::text, 10) >= (CURRENT_DATE - 7)::text) AS p7,
              COUNT(*) AS p28, MAX(p.data_pedido) AS ultimo
         FROM pedido p
        WHERE p.id_estabelecimento = e.id AND LEFT(p.data_pedido::text, 10) >= (CURRENT_DATE - 28)::text
          AND COALESCE(p.origem, '') <> 'simulador' AND COALESCE(p.status_pedido, 1) NOT IN (4, 6)) ped ON TRUE
  LEFT JOIN LATERAL (
       SELECT COUNT(*) AS contratos, MIN(c.status::text) AS status
         FROM crm_contrato c
        WHERE c.estabelecimento_id = e.id AND c.status <> 'cancelado') ct ON TRUE
  LEFT JOIN LATERAL (
       SELECT MAX(cb.pago_em) AS ultimo_pago FROM comercial_cobranca cb WHERE cb.id_estabelecimento = e.id AND cb.status = 'paga') fin ON TRUE
  LEFT JOIN LATERAL (
       SELECT COUNT(*) AS abertas FROM gestao_nota n WHERE n.estabelecimento_id = e.id AND n.concluida_em IS NULL) nt ON TRUE
 ORDER BY e.nome_fantasia;";
            var rows = await connection.QueryAsync<CarteiraLojaDto>(new CommandDefinition(sql, cancellationToken: ct));
            // Mesmos nomes de modulo que pacotes e estabelecimentos devolvem (Pedidos, iFood...), nao os do enum (PEDIDOS, IFOOD):
            // a aba Plano e modulos compara as duas listas.
            var lista = rows.Select(r => { r.Modulos = APIBack.Model.Gestao.EstabelecimentoModuleMapper.ToUiModules(string.Empty, r.Modulos).ToArray(); return r; }).ToList();
            await AnexarAssinaturaAsync(connection, lista, ct);
            await AnexarSaudeAsync(connection, lista, ct);
            await AnexarFuncionamentoAsync(connection, lista, ct);
            return lista;
        }

        private async Task AnexarFuncionamentoAsync(NpgsqlConnection connection, List<CarteiraLojaDto> lista, CancellationToken ct)
        {
            try
            {
                var porLoja = await HorarioOperacaoRepository.FuncionamentoDasLojasAsync(connection, lista.Select(l => l.Id).ToArray(), _clock.GetUtcNow(), ct);
                foreach (var loja in lista) loja.Funcionamento = porLoja.GetValueOrDefault(loja.Id);
            }
            catch (PostgresException)
            {
                // Migracao de horario pendente: a carteira sai sem aberta/fechada.
            }
        }

        public async Task<IReadOnlyList<PedidoDaLojaDto>> PedidosDaLojaAsync(Guid estabelecimentoId, CancellationToken ct = default)
        {
            // Mesmo recorte das contagens (sem simulador nem rascunho), mas o cancelado aparece com a situacao dele.
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            var pedidos = (await connection.QueryAsync<PedidoDaLojaDto>(new CommandDefinition(@"
SELECT p.id AS Id, COALESCE(p.status_pedido, 1) AS StatusCodigo,
       CASE WHEN p.value::text ~ '^-?[0-9]+(\.[0-9]+)?$' THEN p.value::text::numeric END AS Valor,
       p.nome_cliente::text AS Cliente, p.telefone_cliente::text AS Telefone, p.data_pedido::text AS FeitoEmBruto
  FROM pedido p
 WHERE p.id_estabelecimento = @Loja AND COALESCE(p.origem, '') <> 'simulador' AND COALESCE(p.status_pedido, 1) <> 6
 ORDER BY p.id DESC
 LIMIT 10;", new { Loja = estabelecimentoId }, cancellationToken: ct))).ToList();
            foreach (var pedido in pedidos)
            {
                pedido.Status = StatusPedidoExtensions.ToApiKey(pedido.StatusCodigo);
                pedido.FeitoEm = DeliveryRules.ParseStoredDateTime(pedido.FeitoEmBruto);
            }
            return pedidos;
        }

        /// <summary>Plano, valor, mes vigente e divida: so da assinatura, com a mesma regra do painel da loja.</summary>
        private async Task AnexarAssinaturaAsync(NpgsqlConnection connection, List<CarteiraLojaDto> lista, CancellationToken ct)
        {
            var assinaturas = await AssinaturaConsulta.CarregarAsync(connection, null, _clock.GetUtcNow(), ct);
            foreach (var loja in lista)
            {
                if (!assinaturas.TryGetValue(loja.Id, out var dados)) continue;
                loja.EstadoAssinatura = dados.Situacao.Estado;
                loja.MesVigente = dados.Situacao.MesVigente;
                if (dados.Divida is { } divida)
                {
                    loja.Divida = new DividaResumoDto(divida.Valor, divida.Desde);
                    loja.ValorAtrasado = divida.Valor;
                    loja.AtrasadoDesde = FusoComercial.Data(divida.Desde).ToDateTime(TimeOnly.MinValue);
                }
                if (dados.ProximoVencimento is { } proximo) loja.ProximoVencimento = FusoComercial.Data(proximo).ToDateTime(TimeOnly.MinValue);
                if (dados.Assinatura is not { Viva: true } a) continue;
                loja.Mensalidade = loja.MensalidadeSaas = Periodicidades.PorMes(a.Preco, a.Periodicidade);
                loja.DiaVencimento = a.Ancora?.Day;
            }
        }

        /// <summary>Mesma decisao do Quadro (SaudeCalculador + limites do banco). Falha de saude nunca derruba a carteira.</summary>
        private async Task AnexarSaudeAsync(NpgsqlConnection connection, List<CarteiraLojaDto> lista, CancellationToken ct)
        {
            try
            {
                var agora = _clock.GetUtcNow();
                var limites = await SaudeSql.LimitesAsync(connection, ct);
                var porLoja = (await SaudeSql.EntradasDasLojasAsync(connection, agora, null, ct)).Where(e => e.LojaId.HasValue).ToDictionary(e => e.LojaId!.Value);
                foreach (var loja in lista)
                    if (porLoja.TryGetValue(loja.Id, out var entrada)) loja.Saude = SaudeCalculador.Avaliar(entrada, limites, agora);
            }
            catch (PostgresException)
            {
                // Migracao do acompanhamento pendente: a carteira sai sem saude do servidor.
            }
        }

        public async Task<DinheiroMesDto> DinheiroAsync(DateOnly mes, CancellationToken ct = default)
        {
            var inicio = new DateOnly(mes.Year, mes.Month, 1);
            var fim = inicio.AddMonths(1);
            var args = new { Inicio = inicio.ToDateTime(TimeOnly.MinValue), Fim = fim.ToDateTime(TimeOnly.MinValue) };
            // Meia-noite de Brasilia para as datas das cobrancas.
            var cobrancas = new
            {
                Inicio = FusoComercial.InicioDoDia(inicio), Fim = FusoComercial.InicioDoDia(fim), InicioHoje = FusoComercial.InicioDoDia(Hoje),
                DataInicio = args.Inicio, DataFim = args.Fim
            };
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            // A receber e atrasado contam so mensalidades: upgrade e extra nao pagos nunca sao divida.
            var dto = await connection.QuerySingleAsync<DinheiroMesDto>(new CommandDefinition($@"
SELECT
  COALESCE((SELECT SUM(COALESCE(cb.valor_pago, cb.valor)) FROM comercial_cobranca cb WHERE cb.status = 'paga'
             AND cb.pago_em >= @Inicio AND cb.pago_em < @Fim), 0) AS Entrou,
  COALESCE((SELECT SUM(cb.valor) FROM comercial_cobranca cb WHERE cb.tipo = 'ciclo' AND cb.status IN ('aberta', 'processando')
             AND cb.vencimento >= GREATEST(@Inicio, @InicioHoje) AND cb.vencimento < @Fim), 0) AS AReceber,
  COALESCE((SELECT SUM({AssinaturaSql.SqlValorDivida("cb")}) FROM comercial_cobranca cb WHERE {AssinaturaSql.SqlEmDivida("cb")}
             AND {AssinaturaSql.SqlDividaDesde("cb")} < @Fim), 0) AS Atrasado,
  COALESCE((SELECT SUM(COALESCE(z.valor_pago, z.valor)) FROM zippy_conta z WHERE z.status = 'paga'
             AND z.pago_em >= @DataInicio AND z.pago_em < @DataFim), 0) AS Saiu,
  COALESCE((SELECT SUM(z.valor) FROM zippy_conta z WHERE z.status = 'a_pagar' AND z.vencimento < @DataFim), 0) AS APagar,
  COALESCE((SELECT SUM({PorMes}) FROM assinatura a WHERE a.status = 'ativa'), 0) AS ReceitaRecorrente,
  COALESCE((SELECT SUM({PorMes}) FROM assinatura a WHERE a.ativada_em >= @Inicio AND a.ativada_em < @Fim), 0) AS Novas,
  COALESCE((SELECT SUM({PorMes}) FROM assinatura a WHERE a.status = 'encerrada' AND a.ativada_em IS NOT NULL
             AND a.encerrada_em >= @Inicio AND a.encerrada_em < @Fim), 0) AS Perdidas;",
                cobrancas, cancellationToken: ct));
            dto.Mes = inicio.ToString("yyyy-MM");
            dto.EntrouPorTipo = (await connection.QueryAsync<DinheiroTipoDto>(new CommandDefinition(@"
SELECT cb.tipo AS Tipo, SUM(COALESCE(cb.valor_pago, cb.valor)) AS Valor FROM comercial_cobranca cb
 WHERE cb.status = 'paga' AND cb.pago_em >= @Inicio AND cb.pago_em < @Fim
 GROUP BY cb.tipo ORDER BY 2 DESC;", cobrancas, cancellationToken: ct))).ToList();
            dto.SaiuPorCategoria = (await connection.QueryAsync<DinheiroTipoDto>(new CommandDefinition(@"
SELECT z.categoria AS Tipo, SUM(COALESCE(z.valor_pago, z.valor)) AS Valor FROM zippy_conta z
 WHERE z.status = 'paga' AND z.pago_em >= @Inicio AND z.pago_em < @Fim
 GROUP BY z.categoria ORDER BY 2 DESC;", args, cancellationToken: ct))).ToList();
            return dto;
        }

        /// <summary>Preco por mes de uma assinatura (alias "a").</summary>
        private const string PorMes = "CASE WHEN a.periodicidade = 'anual' THEN ROUND(a.preco / 12, 2) ELSE a.preco END";

        private const string ContaSelect = @"
SELECT z.id, z.descricao, z.categoria, z.valor, z.estimado, z.vencimento, z.recorrencia, z.responsavel_id AS ResponsavelId,
       r.nome AS Responsavel, z.status, z.valor_pago AS ValorPago, z.pago_em AS PagoEm, p.nome AS PagoPor, z.observacao
  FROM zippy_conta z
  LEFT JOIN usuario r ON r.id = z.responsavel_id
  LEFT JOIN usuario p ON p.id = z.pago_por";

        public async Task<IReadOnlyList<ZippyContaDto>> ContasAsync(DateOnly mes, CancellationToken ct = default)
        {
            var inicio = new DateOnly(mes.Year, mes.Month, 1);
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            // As do mes escolhido e, de qualquer mes, as que ainda estao em aberto e ja venceram.
            var rows = await connection.QueryAsync<ZippyContaDto>(new CommandDefinition(ContaSelect + @"
 WHERE z.status <> 'cancelada'
   AND ((z.vencimento >= @Inicio AND z.vencimento < @Fim) OR (z.status = 'a_pagar' AND z.vencimento < @Fim))
 ORDER BY (z.status = 'paga'), z.vencimento, z.id;",
                new { Inicio = inicio.ToDateTime(TimeOnly.MinValue), Fim = inicio.AddMonths(1).ToDateTime(TimeOnly.MinValue) }, cancellationToken: ct));
            return rows.ToList();
        }

        private static (string Descricao, string Categoria, string Recorrencia) Validar(SalvarContaRequest request)
        {
            var descricao = request.Descricao?.Trim();
            if (string.IsNullOrEmpty(descricao)) throw new GestaoCentralException(422, "Diga que conta é esta.");
            if (request.Valor < 0) throw new GestaoCentralException(422, "O valor não pode ser negativo.");
            var recorrencia = string.IsNullOrWhiteSpace(request.Recorrencia) ? "unica" : request.Recorrencia.Trim();
            if (!Recorrencias.Contains(recorrencia)) throw new GestaoCentralException(422, "Recorrência inválida.");
            var categoria = string.IsNullOrWhiteSpace(request.Categoria) ? "outros" : request.Categoria.Trim().ToLowerInvariant();
            return (descricao, categoria, recorrencia);
        }

        private static async Task<ZippyContaDto> LerContaAsync(NpgsqlConnection connection, NpgsqlTransaction? tx, long id, CancellationToken ct) =>
            await connection.QuerySingleOrDefaultAsync<ZippyContaDto>(new CommandDefinition(ContaSelect + " WHERE z.id = @Id;", new { Id = id }, tx, cancellationToken: ct))
            ?? throw new GestaoCentralException(404, "Conta não encontrada.");

        private static Task LogAsync(NpgsqlConnection connection, NpgsqlTransaction? tx, int usuarioId, Guid? loja, string acao, string? detalhe, CancellationToken ct) =>
            connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO gestao_acao_log (usuario_id, estabelecimento_id, acao, detalhe) VALUES (@Usuario, @Loja, @Acao, @Detalhe);",
                new { Usuario = usuarioId, Loja = loja, Acao = acao, Detalhe = detalhe }, tx, cancellationToken: ct));

        public async Task<ZippyContaDto> CriarContaAsync(SalvarContaRequest request, int usuarioId, CancellationToken ct = default)
        {
            var (descricao, categoria, recorrencia) = Validar(request);
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await connection.BeginTransactionAsync(ct);
            var id = await connection.ExecuteScalarAsync<long>(new CommandDefinition(@"
INSERT INTO zippy_conta (descricao, categoria, valor, estimado, vencimento, recorrencia, responsavel_id, observacao, criado_por)
VALUES (@Descricao, @Categoria, @Valor, @Estimado, @Vencimento, @Recorrencia, @ResponsavelId, @Observacao, @Usuario) RETURNING id;",
                new { Descricao = descricao, Categoria = categoria, request.Valor, request.Estimado, Vencimento = request.Vencimento.Date,
                      Recorrencia = recorrencia, request.ResponsavelId, Observacao = request.Observacao?.Trim(), Usuario = usuarioId }, tx, cancellationToken: ct));
            await LogAsync(connection, tx, usuarioId, null, "conta_criada", $"{descricao} · R$ {request.Valor:0.00}", ct);
            var dto = await LerContaAsync(connection, tx, id, ct);
            await tx.CommitAsync(ct);
            return dto;
        }

        public async Task<ZippyContaDto> AtualizarContaAsync(long id, SalvarContaRequest request, int usuarioId, CancellationToken ct = default)
        {
            var (descricao, categoria, recorrencia) = Validar(request);
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await connection.BeginTransactionAsync(ct);
            var antes = await LerContaAsync(connection, tx, id, ct);
            await connection.ExecuteAsync(new CommandDefinition(@"
UPDATE zippy_conta SET descricao = @Descricao, categoria = @Categoria, valor = @Valor, estimado = @Estimado, vencimento = @Vencimento,
       recorrencia = @Recorrencia, responsavel_id = @ResponsavelId, observacao = @Observacao WHERE id = @Id;",
                new { Id = id, Descricao = descricao, Categoria = categoria, request.Valor, request.Estimado, Vencimento = request.Vencimento.Date,
                      Recorrencia = recorrencia, request.ResponsavelId, Observacao = request.Observacao?.Trim() }, tx, cancellationToken: ct));
            await LogAsync(connection, tx, usuarioId, null, "conta_alterada", $"{antes.Descricao}: R$ {antes.Valor:0.00} → R$ {request.Valor:0.00}", ct);
            var dto = await LerContaAsync(connection, tx, id, ct);
            await tx.CommitAsync(ct);
            return dto;
        }

        public async Task<ZippyContaDto> PagarContaAsync(long id, PagarContaRequest request, int usuarioId, CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await connection.BeginTransactionAsync(ct);
            await connection.ExecuteAsync(new CommandDefinition("SELECT 1 FROM zippy_conta WHERE id = @Id FOR UPDATE;", new { Id = id }, tx, cancellationToken: ct));
            var conta = await LerContaAsync(connection, tx, id, ct);
            if (conta.Status != "a_pagar") throw new GestaoCentralException(409, "Esta conta já foi paga ou cancelada.");
            var valor = request.ValorPago ?? conta.Valor;
            if (valor < 0) throw new GestaoCentralException(422, "O valor não pode ser negativo.");
            await connection.ExecuteAsync(new CommandDefinition(@"
UPDATE zippy_conta SET status = 'paga', valor_pago = @Valor, pago_em = NOW(), pago_por = @Usuario, estimado = FALSE WHERE id = @Id;",
                new { Id = id, Valor = valor, Usuario = usuarioId }, tx, cancellationToken: ct));
            if (conta.Recorrencia != "unica")
            {
                // A proxima nasce com o valor pago agora, marcada como estimada ate alguem lancar o valor real.
                var proximo = conta.Recorrencia == "anual" ? conta.Vencimento.AddYears(1) : conta.Vencimento.AddMonths(1);
                await connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO zippy_conta (descricao, categoria, valor, estimado, vencimento, recorrencia, responsavel_id, observacao, origem_id, criado_por)
SELECT descricao, categoria, @Valor, TRUE, @Vencimento, recorrencia, responsavel_id, observacao, id, @Usuario FROM zippy_conta WHERE id = @Id
   AND NOT EXISTS (SELECT 1 FROM zippy_conta WHERE origem_id = @Id);",
                    new { Id = id, Valor = valor, Vencimento = proximo, Usuario = usuarioId }, tx, cancellationToken: ct));
            }
            await LogAsync(connection, tx, usuarioId, null, "conta_paga", $"{conta.Descricao} · R$ {valor:0.00}", ct);
            var dto = await LerContaAsync(connection, tx, id, ct);
            await tx.CommitAsync(ct);
            return dto;
        }

        public async Task CancelarContaAsync(long id, int usuarioId, CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await connection.BeginTransactionAsync(ct);
            var conta = await LerContaAsync(connection, tx, id, ct);
            if (conta.Status == "paga") throw new GestaoCentralException(409, "Conta paga não pode ser cancelada.");
            await connection.ExecuteAsync(new CommandDefinition("UPDATE zippy_conta SET status = 'cancelada' WHERE id = @Id;", new { Id = id }, tx, cancellationToken: ct));
            await LogAsync(connection, tx, usuarioId, null, "conta_cancelada", conta.Descricao, ct);
            await tx.CommitAsync(ct);
        }

        public async Task<IReadOnlyList<ResponsavelDto>> ResponsaveisAsync(CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            return (await connection.QueryAsync<ResponsavelDto>(new CommandDefinition(
                "SELECT u.id, u.nome FROM usuario u WHERE u.is_super_admin = TRUE ORDER BY u.nome;", cancellationToken: ct))).ToList();
        }

        public async Task<IReadOnlyList<PendenciaEstadoDto>> PendenciasEstadoAsync(CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            return (await connection.QueryAsync<PendenciaEstadoDto>(new CommandDefinition(@"
SELECT chave, adiado_ate AS AdiadoAte, dispensado_motivo AS DispensadoMotivo FROM gestao_pendencia_estado
 WHERE dispensado_motivo IS NOT NULL OR adiado_ate > NOW();", cancellationToken: ct))).ToList();
        }

        private static string Chave(string chave)
        {
            var value = chave?.Trim() ?? string.Empty;
            if (value.Length is 0 or > 200) throw new GestaoCentralException(422, "Pendência inválida.");
            return value;
        }

        public async Task AdiarAsync(string chave, DateTimeOffset ate, int usuarioId, CancellationToken ct = default)
        {
            var key = Chave(chave);
            if (ate <= _clock.GetUtcNow()) throw new GestaoCentralException(422, "Escolha uma data no futuro.");
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO gestao_pendencia_estado (chave, adiado_ate, dispensado_motivo, usuario_id, atualizado_em) VALUES (@Chave, @Ate, NULL, @Usuario, NOW())
ON CONFLICT (chave) DO UPDATE SET adiado_ate = EXCLUDED.adiado_ate, dispensado_motivo = NULL, usuario_id = EXCLUDED.usuario_id, atualizado_em = NOW();",
                new { Chave = key, Ate = ate, Usuario = usuarioId }, cancellationToken: ct));
        }

        public async Task DispensarAsync(string chave, string motivo, int usuarioId, CancellationToken ct = default)
        {
            var key = Chave(chave);
            var texto = motivo?.Trim();
            if (string.IsNullOrEmpty(texto)) throw new GestaoCentralException(422, "Diga por que esta pendência pode ser ignorada.");
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO gestao_pendencia_estado (chave, adiado_ate, dispensado_motivo, usuario_id, atualizado_em) VALUES (@Chave, NULL, @Motivo, @Usuario, NOW())
ON CONFLICT (chave) DO UPDATE SET adiado_ate = NULL, dispensado_motivo = EXCLUDED.dispensado_motivo, usuario_id = EXCLUDED.usuario_id, atualizado_em = NOW();",
                new { Chave = key, Motivo = texto, Usuario = usuarioId }, cancellationToken: ct));
        }

        public async Task ReabrirAsync(string chave, CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await connection.ExecuteAsync(new CommandDefinition("DELETE FROM gestao_pendencia_estado WHERE chave = @Chave;", new { Chave = Chave(chave) }, cancellationToken: ct));
        }

        public async Task<IReadOnlyList<GestaoNotaDto>> NotasAsync(Guid estabelecimentoId, CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            return (await connection.QueryAsync<GestaoNotaDto>(new CommandDefinition(@"
SELECT n.id, n.texto, n.lembrar_em AS LembrarEm, n.concluida_em AS ConcluidaEm, u.nome AS Autor, n.criado_em AS CriadoEm
  FROM gestao_nota n LEFT JOIN usuario u ON u.id = n.autor_id
 WHERE n.estabelecimento_id = @Id ORDER BY (n.concluida_em IS NOT NULL), n.criado_em DESC LIMIT 100;",
                new { Id = estabelecimentoId }, cancellationToken: ct))).ToList();
        }

        public async Task<GestaoNotaDto> CriarNotaAsync(Guid estabelecimentoId, SalvarNotaRequest request, int usuarioId, CancellationToken ct = default)
        {
            var texto = request.Texto?.Trim();
            if (string.IsNullOrEmpty(texto)) throw new GestaoCentralException(422, "Escreva a nota.");
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            var id = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(@"
INSERT INTO gestao_nota (estabelecimento_id, texto, lembrar_em, autor_id)
SELECT @Loja, @Texto, @Lembrar, @Usuario WHERE EXISTS (SELECT 1 FROM estabelecimentos WHERE id = @Loja) RETURNING id;",
                new { Loja = estabelecimentoId, Texto = texto, Lembrar = request.LembrarEm?.Date, Usuario = usuarioId }, cancellationToken: ct))
                ?? throw new GestaoCentralException(404, "Loja não encontrada.");
            return (await NotasAsync(estabelecimentoId, ct)).First(nota => nota.Id == id);
        }

        public async Task ConcluirNotaAsync(Guid estabelecimentoId, long notaId, int usuarioId, CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            var linhas = await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE gestao_nota SET concluida_em = NOW() WHERE id = @Id AND estabelecimento_id = @Loja AND concluida_em IS NULL;",
                new { Id = notaId, Loja = estabelecimentoId }, cancellationToken: ct));
            if (linhas == 0) throw new GestaoCentralException(404, "Nota não encontrada ou já concluída.");
        }

        public async Task<IReadOnlyList<LinhaDoTempoItemDto>> LinhaDoTempoAsync(Guid estabelecimentoId, CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            // Tudo o que aconteceu com a loja num lugar so: situacao comercial, cobrancas do CRM, notas e acoes da Gestao.
            return (await connection.QueryAsync<LinhaDoTempoItemDto>(new CommandDefinition(@"
SELECT * FROM (
  SELECT s.criado_em AS Em, 'situacao' AS Tipo, s.acao AS Titulo,
         CONCAT_WS(' · ', NULLIF(CONCAT_WS(' → ', s.situacao_antes, s.situacao_depois), ''), s.motivo) AS Detalhe, u.nome AS Autor
    FROM estabelecimento_situacao_log s LEFT JOIN usuario u ON u.id = s.usuario_id
   WHERE s.estabelecimento_id = @Id
  UNION ALL
  SELECT COALESCE(cb.pago_em, cb.vencimento), 'cobranca',
         CASE WHEN cb.status = 'paga' THEN 'pago' WHEN cb.status = 'cancelada' THEN 'cancelado'
              WHEN " + AssinaturaSql.SqlEmDivida("cb") + @" THEN 'atrasado' ELSE 'a_vencer' END,
         CONCAT(cb.descricao, ' · R$ ', TO_CHAR(CASE WHEN cb.status = 'paga' THEN COALESCE(cb.valor_pago, cb.valor) ELSE cb.valor END, 'FM999G990D00')), NULL
    FROM comercial_cobranca cb
   WHERE cb.id_estabelecimento = @Id AND cb.vencimento <= NOW() + INTERVAL '40 days'
  UNION ALL
  -- Anotacao da equipe no CRM: aparece como manual, nunca como pago.
  SELECT COALESCE(l.data_pagamento::timestamptz, l.data_vencimento::timestamptz), 'cobranca',
         CASE WHEN l.status = 'cancelado' THEN 'cancelado' ELSE 'manual' END,
         CONCAT('Lancamento manual do CRM · ', l.descricao, ' · R$ ', TO_CHAR(CASE WHEN l.status IN ('pago', 'parcial') THEN l.valor_pago ELSE l.valor_total END, 'FM999G990D00')), NULL
    FROM crm_lancamento l JOIN crm_contrato c ON c.id = l.contrato_id
   WHERE c.estabelecimento_id = @Id AND l.data_vencimento <= CURRENT_DATE + 40
  UNION ALL
  SELECT n.criado_em, 'nota', 'nota', n.texto, u.nome
    FROM gestao_nota n LEFT JOIN usuario u ON u.id = n.autor_id WHERE n.estabelecimento_id = @Id
  UNION ALL
  SELECT g.criado_em, 'gestao', g.acao, g.detalhe, u.nome
    FROM gestao_acao_log g LEFT JOIN usuario u ON u.id = g.usuario_id WHERE g.estabelecimento_id = @Id
) t ORDER BY Em DESC LIMIT 200;", new { Id = estabelecimentoId, InicioHoje = FusoComercial.InicioDeHoje(_clock.GetUtcNow()) }, cancellationToken: ct))).ToList();
        }

        public async Task<IReadOnlyList<UltimoAcessoDto>> UltimosAcessosAsync(CancellationToken ct = default)
        {
            // Cada login ou renovacao de sessao grava um refresh token: o mais recente e o ultimo acesso (AcessoService faz igual).
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            return (await connection.QueryAsync<UltimoAcessoDto>(new CommandDefinition(
                "SELECT t.id_usuario AS UsuarioId, MAX(t.created_at) AS UltimoAcesso FROM usuario_refresh_tokens t GROUP BY t.id_usuario;",
                cancellationToken: ct))).ToList();
        }

        public async Task<IReadOnlyList<LembreteDto>> LembretesAsync(CancellationToken ct = default)
        {
            // Notas abertas com lembrete que ja chegou: entram na fila do dia.
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            return (await connection.QueryAsync<LembreteDto>(new CommandDefinition(@"
SELECT n.id, n.estabelecimento_id AS EstabelecimentoId, e.nome_fantasia AS Loja, n.texto, n.lembrar_em AS LembrarEm, u.nome AS Autor
  FROM gestao_nota n JOIN estabelecimentos e ON e.id = n.estabelecimento_id LEFT JOIN usuario u ON u.id = n.autor_id
 WHERE n.concluida_em IS NULL AND n.lembrar_em <= @Hoje ORDER BY n.lembrar_em;",
                new { Hoje = Hoje.ToDateTime(TimeOnly.MinValue) }, cancellationToken: ct))).ToList();
        }

        public async Task RegistrarEntradaAsync(Guid estabelecimentoId, int usuarioId, CancellationToken ct = default)
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            // Loja inexistente violaria a FK de gestao_acao_log e viraria INTERNAL_ERROR: responde 404 previsivel.
            var linhas = await connection.ExecuteAsync(new CommandDefinition(@"
INSERT INTO gestao_acao_log (usuario_id, estabelecimento_id, acao, detalhe)
SELECT @Usuario, e.id, 'entrou_na_loja', NULL FROM estabelecimentos e WHERE e.id = @Loja;",
                new { Usuario = usuarioId, Loja = estabelecimentoId }, cancellationToken: ct));
            if (linhas == 0) throw new GestaoCentralException(404, "Loja não encontrada.");
        }

        public async Task<IReadOnlyList<MotoboyDaLojaDto>> MotoboysDaLojaAsync(Guid estabelecimentoId, CancellationToken ct = default)
        {
            // Vinculados e os que ja sairam (com o motivo), com o quanto entregaram na semana. O simulado vem marcado (P30): a
            // Gestao mostra "simulado" a parte, sem contar como vinculado.
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            return (await connection.QueryAsync<MotoboyDaLojaDto>(new CommandDefinition(@"
SELECT m.id AS MotoboyId, m.nome AS Nome, m.telefone AS Telefone, me.ativo AS Ativo, me.created_at_utc AS VinculadoEm,
       me.disabled_at_utc AS EncerradoEm, me.disabled_reason AS MotivoEncerramento,
       COALESCE(ent.n, 0)::int AS Entregas7d, ent.ultima AS UltimaEntregaEm, COALESCE(m.is_simulated, FALSE) AS Simulado
  FROM motoboy_estabelecimento me
  JOIN motoboy m ON m.id = me.motoboy_id
  LEFT JOIN LATERAL (
       SELECT COUNT(*) FILTER (WHERE rs.completed_at_utc >= NOW() - INTERVAL '7 days') AS n, MAX(rs.completed_at_utc) AS ultima
         FROM delivery_route_stops rs
        WHERE rs.estabelecimento_id = me.estabelecimento_id AND rs.motoboy_id = me.motoboy_id AND rs.stop_status = 'completed') ent ON TRUE
 WHERE me.estabelecimento_id = @Loja AND (COALESCE(m.is_simulated, FALSE) = FALSE OR me.ativo = TRUE)
 ORDER BY me.ativo DESC, ent.ultima DESC NULLS LAST, m.nome;", new { Loja = estabelecimentoId }, cancellationToken: ct))).ToList();
        }
    }
}
