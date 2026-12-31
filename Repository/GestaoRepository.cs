using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using APIBack.DTOs.Gestao;
using APIBack.Model.Gestao;
using APIBack.Repository.Interface;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace APIBack.Repository
{
    public class GestaoRepository : IGestaoRepository
    {
        private static readonly Regex SlugRegex = new("[^a-z0-9]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static bool _empresaOperacionalSchemaEnsured;
        private readonly string _connectionString;
        private readonly APIBack.Service.Interface.IAuthDecisionCache? _authCache;

        public GestaoRepository(IConfiguration configuration, APIBack.Service.Interface.IAuthDecisionCache? authCache = null)
        {
            _authCache = authCache;
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? configuration["ConnectionStrings:DefaultConnection"]
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' nao configurada.");
            EnsureEmpresaOperacionalSchema();
        }

        public async Task<IReadOnlyCollection<GestaoEmpresaRow>> ListarEmpresasAsync(Guid? empresaId)
        {
            const string sql = @"
SELECT  emp.id                    AS Id,
        emp.id_int                AS IdInt,
        emp.nome_fantasia         AS NomeFantasia,
        emp.razao_social          AS RazaoSocial,
        emp.cnpj                  AS Cnpj,
        emp.email                 AS Email,
        emp.telefone              AS Telefone,
        emp.site                  AS Site,
        COALESCE(
            MAX(NULLIF(e.cidade, '')) FILTER (WHERE COALESCE(e.ativo, TRUE) = TRUE AND COALESCE(e.status, 'ativo') = 'ativo'),
            MAX(NULLIF(e.cidade, ''))
        )                         AS CidadeBase,
        CASE
            WHEN EXISTS (
                SELECT 1
                  FROM estabelecimentos e2
                 WHERE e2.id_empresa = emp.id
                   AND e2.tipo_unidade = 'matriz'
                   AND lower(COALESCE(e2.nome_fantasia, '')) LIKE '%centro%'
            ) THEN 'centro'
            ELSE 'empresa'
        END                       AS TipoOrganizacao,
        (
            COALESCE(emp.ativo, TRUE) = TRUE
            AND COALESCE(BOOL_OR(COALESCE(e.ativo, TRUE) = TRUE AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')), TRUE)
        )                         AS Ativa,
        COALESCE(emp.pausada, FALSE) AS Pausada,
        emp.data_criacao          AS CreatedAt,
        emp.data_atualizacao      AS UpdatedAt
  FROM empresas emp
  LEFT JOIN estabelecimentos e ON e.id_empresa = emp.id
 WHERE (@EmpresaId IS NULL OR emp.id = @EmpresaId)
 GROUP BY emp.id, emp.id_int, emp.nome_fantasia, emp.razao_social, emp.cnpj, emp.email, emp.telefone, emp.site, emp.ativo, emp.pausada, emp.data_criacao, emp.data_atualizacao
 ORDER BY emp.nome_fantasia;";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoEmpresaRow>(sql, new { EmpresaId = empresaId });
            return rows.ToArray();
        }

        public async Task<GestaoEmpresaRow?> ObterEmpresaAsync(Guid empresaId)
        {
            return (await ListarEmpresasAsync(empresaId)).FirstOrDefault();
        }

        public async Task<Guid> CriarEmpresaAsync(SalvarEmpresaRequest request)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var empresaId = await EtapaAsync("inserir_empresa", () => InserirEmpresaAsync(connection, transaction, request));

            await transaction.CommitAsync();
            return empresaId;
        }

        public async Task<GestaoProvisionamentoResultado> CriarEmpresaComEstabelecimentoAsync(
            SalvarEmpresaRequest request,
            SalvarEstabelecimentoRequest estabelecimentoRequest,
            GestaoGerentePadraoCommand? gerente)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var empresaId = await EtapaAsync("inserir_empresa", () => InserirEmpresaAsync(connection, transaction, request));
            var estabelecimentoId = await InserirEstabelecimentoAsync(connection, transaction, estabelecimentoRequest, empresaId, "initialEstablishment.tipoEstabelecimentoSlug", exigirTipo: true);
            var acesso = await EtapaAsync("gerente", () => GarantirGerenteAsync(connection, transaction, empresaId, estabelecimentoId, gerente));

            await transaction.CommitAsync();
            InvalidarAcessoDosGerentes(acesso);
            return new GestaoProvisionamentoResultado(empresaId, estabelecimentoId, acesso.CriadoUserId, acesso.CriadoEmail, acesso.Vinculados.Count);
        }

        public async Task AtualizarEmpresaAsync(Guid empresaId, SalvarEmpresaRequest request)
        {
            const string sql = @"
UPDATE empresas
   SET nome_fantasia    = @NomeFantasia,
       razao_social     = @RazaoSocial,
       cnpj             = @Cnpj,
       telefone         = @Telefone,
       email            = @Email,
       site             = @Site,
       timezone_iana    = @TimezoneIana,
       data_atualizacao = NOW()
 WHERE id = @EmpresaId;";

            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(sql, new
            {
                EmpresaId = empresaId,
                NomeFantasia = NormalizeText(request.NomeFantasia),
                RazaoSocial = NormalizeNullable(request.RazaoSocial),
                Cnpj = NormalizeDocumentDigits(request.Cnpj),
                Telefone = NormalizeNullable(request.Telefone),
                Email = NormalizeNullable(request.Email),
                Site = NormalizeNullable(request.Site),
                TimezoneIana = "America/Sao_Paulo"
            });
        }

        public async Task AtualizarStatusEmpresaAsync(Guid empresaId, bool ativa)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            await connection.ExecuteAsync(@"
UPDATE empresas
   SET ativo = @Ativa,
       pausada = CASE WHEN @Ativa THEN pausada ELSE FALSE END,
       data_atualizacao = NOW()
 WHERE id = @EmpresaId;", new { EmpresaId = empresaId, Ativa = ativa }, transaction);

            if (ativa)
            {
                await connection.ExecuteAsync(@"
UPDATE estabelecimentos
   SET ativo = TRUE,
       data_atualizacao = NOW()
 WHERE id_empresa = @EmpresaId
   AND COALESCE(ativo, TRUE) = FALSE
   AND COALESCE(status, 'ativo') IN ('ativo', 'trial');", new { EmpresaId = empresaId }, transaction);

                await connection.ExecuteAsync(@"
UPDATE usuario_estabelecimentos ue
   SET ativo = TRUE,
       data_remocao = NULL,
       updated_at = NOW()
  FROM estabelecimentos e
 WHERE e.id = ue.id_estabelecimento
   AND e.id_empresa = @EmpresaId
   AND COALESCE(e.ativo, TRUE) = TRUE
   AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')
   AND COALESCE(ue.ativo, TRUE) = FALSE
   AND COALESCE(ue.status, 'ativo') = 'ativo';", new { EmpresaId = empresaId }, transaction);

                await connection.ExecuteAsync(@"
UPDATE usuario_empresas
   SET ativo = TRUE,
       data_remocao = NULL,
       updated_at = NOW()
 WHERE id_empresa = @EmpresaId
   AND COALESCE(ativo, TRUE) = FALSE
   AND COALESCE(status, 'ativo') = 'ativo';", new { EmpresaId = empresaId }, transaction);
            }
            else
            {
                await connection.ExecuteAsync(@"
UPDATE usuario_estabelecimentos ue
   SET ativo = FALSE,
       updated_at = NOW()
  FROM estabelecimentos e
 WHERE e.id = ue.id_estabelecimento
   AND e.id_empresa = @EmpresaId
   AND COALESCE(ue.ativo, TRUE) = TRUE
   AND COALESCE(ue.status, 'ativo') = 'ativo';", new { EmpresaId = empresaId }, transaction);

                await connection.ExecuteAsync(@"
UPDATE usuario_empresas
   SET ativo = FALSE,
       updated_at = NOW()
 WHERE id_empresa = @EmpresaId
   AND COALESCE(ativo, TRUE) = TRUE
   AND COALESCE(status, 'ativo') = 'ativo';", new { EmpresaId = empresaId }, transaction);

                await connection.ExecuteAsync(@"
UPDATE estabelecimentos
   SET ativo = FALSE,
       data_atualizacao = NOW()
 WHERE id_empresa = @EmpresaId
   AND COALESCE(ativo, TRUE) = TRUE
   AND COALESCE(status, 'ativo') IN ('ativo', 'trial');", new { EmpresaId = empresaId }, transaction);
            }

            await transaction.CommitAsync();
            _authCache?.InvalidateCompany(empresaId);
        }

        public async Task AtualizarPausaEmpresaAsync(Guid empresaId, bool pausada)
        {
            const string sql = @"
UPDATE empresas
   SET pausada = @Pausada,
       data_atualizacao = NOW()
 WHERE id = @EmpresaId
   AND COALESCE(ativo, TRUE) = TRUE;";

            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(sql, new { EmpresaId = empresaId, Pausada = pausada });
            _authCache?.InvalidateCompany(empresaId);
        }

        public async Task<IReadOnlyCollection<GestaoContatoPausadoRow>> ListarContatosPausadosAsync(Guid empresaId)
        {
            const string sql = @"
WITH primeiras AS (
    SELECT DISTINCT ON (m.id_conversa)
           m.id_conversa,
           m.conteudo AS primeira_mensagem,
           COALESCE(m.data_criacao, m.data_envio) AS primeira_mensagem_em
      FROM mensagens m
     WHERE m.direcao = 'entrada'::direcao_mensagem_enum
     ORDER BY m.id_conversa, COALESCE(m.data_criacao, m.data_envio) ASC
),
ultimas AS (
    SELECT DISTINCT ON (m.id_conversa)
           m.id_conversa,
           m.conteudo AS ultima_mensagem,
           COALESCE(m.data_criacao, m.data_envio) AS ultima_mensagem_em
      FROM mensagens m
     WHERE m.direcao = 'entrada'::direcao_mensagem_enum
     ORDER BY m.id_conversa, COALESCE(m.data_criacao, m.data_envio) DESC
)
SELECT c.id AS ConversaId,
       emp.id AS EmpresaId,
       emp.nome_fantasia AS EmpresaNome,
       e.id AS EstabelecimentoId,
       e.nome_fantasia AS EstabelecimentoNome,
       cl.id AS ClienteId,
       cl.nome AS ClienteNome,
       cl.telefone_e164 AS Telefone,
       p.primeira_mensagem AS PrimeiraMensagem,
       u.ultima_mensagem AS UltimaMensagem,
       p.primeira_mensagem_em AS PrimeiraMensagemEm,
       u.ultima_mensagem_em AS UltimaMensagemEm,
       COALESCE(NULLIF(c.status_atendimento, ''), 'empresa_pausada') AS Status
  FROM conversas c
  JOIN estabelecimentos e ON e.id = c.id_estabelecimento
  JOIN empresas emp ON emp.id = e.id_empresa
  JOIN clientes cl ON cl.id = c.id_cliente
  LEFT JOIN primeiras p ON p.id_conversa = c.id
  LEFT JOIN ultimas u ON u.id_conversa = c.id
 WHERE emp.id = @EmpresaId
   AND COALESCE(NULLIF(c.status_atendimento, ''), '') = 'empresa_pausada'
 ORDER BY COALESCE(u.ultima_mensagem_em, c.data_atualizacao, c.data_criacao) DESC;";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoContatoPausadoRow>(sql, new { EmpresaId = empresaId });
            return rows.ToArray();
        }

        public async Task<IReadOnlyCollection<GestaoEstabelecimentoRow>> ListarEstabelecimentosAsync(Guid? empresaId, Guid? estabelecimentoId)
        {
            const string sql = @"
SELECT  e.id                      AS Id,
        e.id_empresa              AS EmpresaId,
        e.tipo_unidade::text      AS TipoUnidade,
        e.nome_fantasia           AS NomeFantasia,
        e.cnpj_loja               AS CnpjLoja,
        e.inscricao_estadual      AS InscricaoEstadual,
        e.inscricao_municipal     AS InscricaoMunicipal,
        e.telefone                AS Telefone,
        e.whatsapp_e164           AS WhatsappE164,
        e.email                   AS Email,
        e.logradouro              AS Logradouro,
        e.numero                  AS Numero,
        e.complemento             AS Complemento,
        e.bairro                  AS Bairro,
        e.cidade                  AS Cidade,
        e.uf                      AS Uf,
        e.cep                     AS Cep,
        e.latitude                AS Latitude,
        e.longitude               AS Longitude,
        e.url_logo                AS UrlLogo,
        e.aceita_pedidos          AS AceitaPedidos,
        e.timezone_iana           AS TimezoneIana,
        e.raio_entrega_km         AS RaioEntregaKm,
        e.pedido_minimo           AS PedidoMinimo,
        e.taxa_entrega_fixa       AS TaxaEntregaFixa,
        e.taxa_entrega_por_km     AS TaxaEntregaPorKm,
        e.tempo_preparo_min       AS TempoPreparoMin,
        e.data_criacao            AS CreatedAt,
        e.data_atualizacao        AS UpdatedAt,
        e.id_tipo_estabelecimento AS TipoEstabelecimentoId,
        te.slug                   AS TipoEstabelecimentoSlug,
        te.nome                   AS TipoEstabelecimentoNome,
        e.slug                    AS Slug,
        e.modulos_ativos::text[]  AS ModulosAtivosRaw,
        e.plano_comercial         AS PlanoComercial,
        e.ativo                   AS Ativo,
        COALESCE(e.status, 'ativo') AS Status
  FROM estabelecimentos e
  LEFT JOIN tipo_estabelecimento te ON te.id = e.id_tipo_estabelecimento
 WHERE (@EmpresaId IS NULL OR e.id_empresa = @EmpresaId)
   AND (@EstabelecimentoId IS NULL OR e.id = @EstabelecimentoId) /*reservas*/
 ORDER BY e.nome_fantasia;";

            await using var connection = new NpgsqlConnection(_connectionString);
            // Reserva de compra sem cartao aceito nao e loja ainda: fora da lista (quem abre uma loja pelo id continua achando).
            var semReservas = estabelecimentoId == null ? await APIBack.ComprasZippy.CompraSql.SemReservasAsync(connection) : string.Empty;
            var rows = await connection.QueryAsync<GestaoEstabelecimentoRow>(sql.Replace("/*reservas*/", semReservas), new
            {
                EmpresaId = empresaId,
                EstabelecimentoId = estabelecimentoId
            });
            return rows.ToArray();
        }

        public async Task<GestaoEstabelecimentoRow?> ObterEstabelecimentoAsync(Guid estabelecimentoId)
        {
            return (await ListarEstabelecimentosAsync(null, estabelecimentoId)).FirstOrDefault();
        }

        public async Task<IReadOnlyCollection<GestaoTargetEstabelecimento>> ListarEstabelecimentosPorIdsAsync(IReadOnlyCollection<Guid> estabelecimentoIds)
        {
            if (estabelecimentoIds == null || estabelecimentoIds.Count == 0)
            {
                return Array.Empty<GestaoTargetEstabelecimento>();
            }

            const string sql = @"
SELECT  e.id                      AS Id,
        e.id_empresa              AS EmpresaId,
        emp.nome_fantasia         AS EmpresaNome,
        e.nome_fantasia           AS Nome,
        te.nome                   AS TipoEstabelecimentoNome,
        te.slug                   AS TipoEstabelecimentoSlug,
        COALESCE(e.ativo, TRUE)   AS Ativo,
        COALESCE(e.status, 'ativo') AS Status,
        e.modulos_ativos::text[]  AS ModulosAtivosRaw
  FROM estabelecimentos e
  JOIN empresas emp ON emp.id = e.id_empresa
  LEFT JOIN tipo_estabelecimento te ON te.id = e.id_tipo_estabelecimento
 WHERE e.id = ANY(@Ids);";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoTargetEstabelecimento>(sql, new
            {
                Ids = estabelecimentoIds.ToArray()
            });
            return rows.ToArray();
        }

        public async Task<GestaoProvisionamentoResultado> CriarEstabelecimentoAsync(SalvarEstabelecimentoRequest request, GestaoGerentePadraoCommand? gerente)
        {
            request.PlanoComercial = NormalizarPlano(request.PlanoComercial);
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var id = await InserirEstabelecimentoAsync(connection, transaction, request, null, "tipoEstabelecimentoSlug", exigirTipo: true);
            var acesso = await EtapaAsync("gerente", () => GarantirGerenteAsync(connection, transaction, request.EmpresaId!.Value, id, gerente));

            await transaction.CommitAsync();
            InvalidarAcessoDosGerentes(acesso);
            return new GestaoProvisionamentoResultado(request.EmpresaId.Value, id, acesso.CriadoUserId, acesso.CriadoEmail, acesso.Vinculados.Count);
        }

        private sealed class LojaParaCompletar
        {
            public Guid EmpresaId { get; set; }
            public Guid TipoId { get; set; }
            public string[] Modulos { get; set; } = Array.Empty<string>();
        }

        public async Task<GestaoProvisionamentoResultado> CompletarCadastroAsync(Guid estabelecimentoId, GestaoGerentePadraoCommand gerente)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var loja = await connection.QuerySingleOrDefaultAsync<LojaParaCompletar>(@"
SELECT id_empresa AS EmpresaId, id_tipo_estabelecimento AS TipoId, modulos_ativos::text[] AS Modulos
  FROM estabelecimentos WHERE id = @Id FOR UPDATE;", new { Id = estabelecimentoId }, transaction)
                ?? throw new KeyNotFoundException("Estabelecimento nao encontrado.");

            // So preenche o que falta: servico ja ligado ou desligado de proposito e vinculo ja existente ficam como estao.
            await LigarServicosPadraoAsync(connection, transaction, estabelecimentoId, loja.TipoId, loja.Modulos);
            var acesso = await GarantirGerenteAsync(connection, transaction, loja.EmpresaId, estabelecimentoId, gerente);

            await transaction.CommitAsync();
            InvalidarAcessoDosGerentes(acesso);
            return new GestaoProvisionamentoResultado(loja.EmpresaId, estabelecimentoId, acesso.CriadoUserId, acesso.CriadoEmail, acesso.Vinculados.Count);
        }

        public async Task AtualizarEstabelecimentoAsync(Guid estabelecimentoId, SalvarEstabelecimentoRequest request)
        {
            request.PlanoComercial = NormalizarPlano(request.PlanoComercial);
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var tipoEstabelecimentoId = await ResolverTipoEstabelecimentoIdAsync(connection, transaction, request, "tipoEstabelecimentoSlug");
            var tipoEstabelecimentoSlug = await ObterTipoEstabelecimentoSlugAsync(connection, transaction, tipoEstabelecimentoId)
                ?? NormalizeTypeSlug(request.TipoEstabelecimentoSlug, request.TipoEstabelecimentoNome);
            var modulosPlano = await ResolverModulosPlanoAsync(connection, transaction, request.PlanoComercial);
            var slugAtual = await connection.ExecuteScalarAsync<string?>(@"
SELECT slug
  FROM estabelecimentos
 WHERE id = @EstabelecimentoId
 LIMIT 1
 FOR UPDATE;", new
            {
                EstabelecimentoId = estabelecimentoId
            }, transaction);
            var slugPreferencial = string.IsNullOrWhiteSpace(request.Slug) ? slugAtual : request.Slug;
            var slug = await GarantirSlugDisponivelAsync(connection, transaction, slugPreferencial, request.NomeFantasia, estabelecimentoId);
            var pedidos = EstabelecimentoModuleMapper.ToDatabaseModules(request.ModulosAtivos, tipoEstabelecimentoSlug);
            // O plano nao traz os modulos do ZippyClick: os pedidos no cadastro somam.
            var modulos = modulosPlano?.ModulosAtivos.Union(ZippyClickModulos.So(pedidos)).ToArray() ?? pedidos;
            modulos = await FiltrarModulosConhecidosAsync(connection, transaction, modulos);
            // So o que ainda nao estava ligado; o que ja estava segue como a Gestao deixou.
            var zippyClickAntes = await connection.ExecuteScalarAsync<string[]?>(
                "SELECT modulos_ativos::text[] FROM estabelecimentos WHERE id = @Id;", new { Id = estabelecimentoId }, transaction);
            var zippyClickNovos = ZippyClickModulos.So(modulos).Except(zippyClickAntes ?? Array.Empty<string>()).ToArray();
            var tipoUnidade = NormalizeTipoUnidade(request.TipoUnidade);

            const string sql = @"
UPDATE estabelecimentos
   SET id_empresa = @EmpresaId,
       tipo_unidade = @TipoUnidade::tipo_unidade_enum,
       nome_fantasia = @NomeFantasia,
       cnpj_loja = @CnpjLoja,
       inscricao_estadual = @InscricaoEstadual,
       inscricao_municipal = @InscricaoMunicipal,
       telefone = @Telefone,
       whatsapp_e164 = @WhatsappE164,
       email = @Email,
       logradouro = @Logradouro,
       numero = @Numero,
       complemento = @Complemento,
       bairro = @Bairro,
       cidade = @Cidade,
       uf = @Uf,
       cep = @Cep,
       latitude = @Latitude,
       longitude = @Longitude,
       url_logo = @UrlLogo,
       aceita_pedidos = @AceitaPedidos,
       timezone_iana = @TimezoneIana,
       raio_entrega_km = @RaioEntregaKm,
       pedido_minimo = @PedidoMinimo,
       taxa_entrega_fixa = @TaxaEntregaFixa,
       taxa_entrega_por_km = @TaxaEntregaPorKm,
       tempo_preparo_min = @TempoPreparoMin,
       plano_comercial = CASE
           WHEN @PlanoComercial IS NOT NULL THEN @PlanoComercial
           WHEN plano_comercial IN ('partida','rota','turbo','frota')
            AND NOT (modulos_ativos @> @ModulosAtivos::modulo_enum[]
                 AND @ModulosAtivos::modulo_enum[] @> modulos_ativos)
           THEN 'personalizado' ELSE plano_comercial END,
       -- A base de motoboys so muda quando o plano muda (nao apaga um ajuste manual a cada edicao).
       motoboys_base = CASE WHEN @MotoboysBase IS NOT NULL AND plano_comercial IS DISTINCT FROM @PlanoComercial
                            THEN @MotoboysBase ELSE motoboys_base END,
       modulos_ativos = @ModulosAtivos::modulo_enum[],
       id_tipo_estabelecimento = @TipoEstabelecimentoId,
       slug = @Slug,
       data_atualizacao = NOW()
 WHERE id = @EstabelecimentoId;";

            await connection.ExecuteAsync(sql, new
            {
                EstabelecimentoId = estabelecimentoId,
                EmpresaId = request.EmpresaId,
                TipoUnidade = tipoUnidade,
                NomeFantasia = NormalizeText(request.NomeFantasia),
                CnpjLoja = NormalizeDocumentDigits(request.CnpjLoja),
                InscricaoEstadual = NormalizeNullable(request.InscricaoEstadual),
                InscricaoMunicipal = NormalizeNullable(request.InscricaoMunicipal),
                Telefone = NormalizeNullable(request.Telefone),
                WhatsappE164 = NormalizeWhatsappE164(request.WhatsappE164),
                Email = NormalizeNullable(request.Email),
                Logradouro = NormalizeNullable(request.Logradouro),
                Numero = NormalizeNullable(request.Numero),
                Complemento = NormalizeNullable(request.Complemento),
                Bairro = NormalizeNullable(request.Bairro),
                Cidade = NormalizeNullable(request.Cidade),
                Uf = NormalizeNullable(request.Uf)?.ToUpperInvariant(),
                Cep = NormalizeNullable(request.Cep),
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                UrlLogo = NormalizeNullable(request.UrlLogo),
                AceitaPedidos = request.AceitaPedidos ?? true,
                TimezoneIana = NormalizeNullable(request.TimezoneIana) ?? "America/Sao_Paulo",
                RaioEntregaKm = request.RaioEntregaKm ?? 0m,
                PedidoMinimo = request.PedidoMinimo ?? 0m,
                TaxaEntregaFixa = request.TaxaEntregaFixa ?? 0m,
                TaxaEntregaPorKm = request.TaxaEntregaPorKm ?? 0m,
                TempoPreparoMin = request.TempoPreparoMin ?? 20,
                ModulosAtivos = modulos,
                PlanoComercial = request.PlanoComercial,
                MotoboysBase = modulosPlano?.MotoboysBase,
                TipoEstabelecimentoId = tipoEstabelecimentoId,
                Slug = slug
            }, transaction);
            await ZippyClickModulos.FixarAsync(connection, transaction, estabelecimentoId, zippyClickNovos);

            await transaction.CommitAsync();
            _authCache?.InvalidateEstablishment(estabelecimentoId);
        }

        public async Task AtualizarStatusEstabelecimentoAsync(Guid estabelecimentoId, bool ativa)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var empresaId = await connection.ExecuteScalarAsync<Guid?>(@"
SELECT id_empresa
  FROM estabelecimentos
 WHERE id = @EstabelecimentoId
 LIMIT 1
 FOR UPDATE;", new { EstabelecimentoId = estabelecimentoId }, transaction);

            if (!empresaId.HasValue)
            {
                await transaction.RollbackAsync();
                return;
            }

            await connection.ExecuteAsync(@"
UPDATE estabelecimentos
   SET ativo = @Ativa,
       status = CASE
                    WHEN @Ativa AND COALESCE(status, 'ativo') = 'trial' THEN 'trial'
                    WHEN @Ativa THEN 'ativo'
                    ELSE 'suspenso'
                END,
       data_atualizacao = NOW()
 WHERE id = @EstabelecimentoId;", new { EstabelecimentoId = estabelecimentoId, Ativa = ativa }, transaction);

            if (ativa)
            {
                await connection.ExecuteAsync(@"
UPDATE usuario_estabelecimentos
   SET ativo = TRUE,
       data_remocao = NULL,
       updated_at = NOW()
 WHERE id_estabelecimento = @EstabelecimentoId
   AND COALESCE(ativo, TRUE) = FALSE
   AND COALESCE(status, 'ativo') = 'ativo';", new { EstabelecimentoId = estabelecimentoId }, transaction);
            }
            else
            {
                await connection.ExecuteAsync(@"
UPDATE usuario_estabelecimentos
   SET ativo = FALSE,
       updated_at = NOW()
 WHERE id_estabelecimento = @EstabelecimentoId
   AND COALESCE(ativo, TRUE) = TRUE
   AND COALESCE(status, 'ativo') = 'ativo';", new { EstabelecimentoId = estabelecimentoId }, transaction);
            }

            await SincronizarVinculosEmpresaPorEstabelecimentosAsync(connection, transaction, empresaId.Value);
            await transaction.CommitAsync();
            _authCache?.InvalidateEstablishment(estabelecimentoId);
            _authCache?.InvalidateCompany(empresaId.Value);
        }

        public async Task<IReadOnlyCollection<GestaoUsuarioResumoRow>> ListarUsuariosResumoAsync(
            Guid? empresaId,
            Guid? estabelecimentoId,
            bool incluirSuperAdminsGlobais)
        {
            const string sql = @"
SELECT DISTINCT
       u.id                   AS Id,
       COALESCE(u.nome, '')   AS Nome,
       COALESCE(u.email, '')  AS Email,
       COALESCE(u.is_super_admin, FALSE) AS IsSuperAdmin,
       u.telefone_e164        AS TelefoneE164,
       u.created_at           AS CreatedAt,
       u.deleted_at           AS DeletedAt
  FROM usuario u
 WHERE (@IncluirSuperAdminsGlobais OR NOT COALESCE(u.is_super_admin, FALSE))
   AND ((@IncluirSuperAdminsGlobais = TRUE AND COALESCE(u.is_super_admin, FALSE) = TRUE)
    OR EXISTS (
        SELECT 1
          FROM usuario_empresas uemp
         WHERE uemp.id_usuario = u.id
           AND COALESCE(uemp.ativo, TRUE) = TRUE
           AND COALESCE(uemp.status, 'ativo') = 'ativo'
           AND (@EmpresaId IS NULL OR uemp.id_empresa = @EmpresaId)
           AND (
                @EstabelecimentoId IS NULL
                OR EXISTS (
                    SELECT 1
                      FROM usuario_estabelecimentos ue2
                     WHERE ue2.id_usuario = u.id
                       AND ue2.id_estabelecimento = @EstabelecimentoId
                       AND COALESCE(ue2.ativo, TRUE) = TRUE
                       AND COALESCE(ue2.status, 'ativo') = 'ativo'
                )
           )
    )
    OR EXISTS (
        SELECT 1
          FROM usuario_estabelecimentos ue
          JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
         WHERE ue.id_usuario = u.id
           AND COALESCE(ue.ativo, TRUE) = TRUE
           AND COALESCE(ue.status, 'ativo') = 'ativo'
           AND (@EmpresaId IS NULL OR e.id_empresa = @EmpresaId)
           AND (@EstabelecimentoId IS NULL OR ue.id_estabelecimento = @EstabelecimentoId)
    ))
 ORDER BY Nome, Email;";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoUsuarioResumoRow>(sql, new
            {
                EmpresaId = empresaId,
                EstabelecimentoId = estabelecimentoId,
                IncluirSuperAdminsGlobais = incluirSuperAdminsGlobais
            });
            return rows.ToArray();
        }

        public async Task<IReadOnlyCollection<GestaoUsuarioEmpresaRow>> ListarUsuarioEmpresasAsync(
            Guid? empresaId,
            Guid? estabelecimentoId,
            bool incluirSuperAdminsGlobais)
        {
            var builder = new StringBuilder(@"
SELECT  uemp.id                  AS VinculoId,
        uemp.id_usuario          AS UserId,
        uemp.id_empresa          AS EmpresaId,
        emp.nome_fantasia        AS EmpresaNome,
        COALESCE(uemp.tipo_acesso, 'colaborador') AS TipoAcesso,
        COALESCE(uemp.status, 'ativo') AS Status,
        uemp.ativo               AS Ativo
  FROM usuario_empresas uemp
  JOIN empresas emp ON emp.id = uemp.id_empresa
 WHERE COALESCE(uemp.ativo, TRUE) = TRUE
   AND COALESCE(uemp.status, 'ativo') = 'ativo'
   AND (@EmpresaId IS NULL OR uemp.id_empresa = @EmpresaId)");

            if (estabelecimentoId.HasValue)
            {
                builder.Append(@"
   AND EXISTS (
        SELECT 1
          FROM usuario_estabelecimentos ue
         WHERE ue.id_usuario = uemp.id_usuario
           AND ue.id_estabelecimento = @EstabelecimentoId
           AND COALESCE(ue.ativo, TRUE) = TRUE
           AND COALESCE(ue.status, 'ativo') = 'ativo'
   )");
            }

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoUsuarioEmpresaRow>(builder.ToString(), new
            {
                EmpresaId = empresaId,
                EstabelecimentoId = estabelecimentoId,
                IncluirSuperAdminsGlobais = incluirSuperAdminsGlobais
            });
            return rows.ToArray();
        }

        public async Task<IReadOnlyCollection<GestaoUsuarioEstabelecimentoRow>> ListarUsuarioEstabelecimentosAsync(Guid? empresaId, Guid? estabelecimentoId)
        {
            const string sql = @"
SELECT  ue.id                     AS VinculoId,
        ue.id_usuario             AS UserId,
        e.id_empresa              AS EmpresaId,
        ue.id_estabelecimento     AS EstabelecimentoId,
        e.nome_fantasia           AS EstabelecimentoNome,
        te.nome                   AS TipoEstabelecimentoNome,
        te.slug                   AS TipoEstabelecimentoSlug,
        ue.tipo_acesso            AS TipoAcesso,
        COALESCE(ue.status, 'ativo') AS Status,
        ue.ativo                  AS Ativo,
        ue.permissoes_customizadas::text AS PermissoesCustomizadas
  FROM usuario_estabelecimentos ue
  JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
  LEFT JOIN tipo_estabelecimento te ON te.id = e.id_tipo_estabelecimento
 WHERE COALESCE(ue.ativo, TRUE) = TRUE
   AND COALESCE(ue.status, 'ativo') = 'ativo'
   AND (@EmpresaId IS NULL OR e.id_empresa = @EmpresaId)
   AND (@EstabelecimentoId IS NULL OR ue.id_estabelecimento = @EstabelecimentoId)
 ORDER BY ue.id_usuario, e.nome_fantasia;";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoUsuarioEstabelecimentoRow>(sql, new
            {
                EmpresaId = empresaId,
                EstabelecimentoId = estabelecimentoId
            });
            return rows.ToArray();
        }

        public async Task<Dictionary<string, Dictionary<string, List<string>>>> ListarPermissoesPadraoPorTipoAsync(IReadOnlyCollection<string> tiposAcesso)
        {
            if (tiposAcesso == null || tiposAcesso.Count == 0)
            {
                return new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
            }

            const string sql = @"
SELECT  pp.tipo_acesso          AS TipoAcesso,
        m.nome                  AS Modulo,
        pp.permissoes::text     AS Permissoes
  FROM permissoes_padrao pp
  JOIN modulos_disponiveis m ON m.id = pp.id_modulo
 WHERE pp.tipo_acesso = ANY(@TiposAcesso);";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<PermissaoPadraoRow>(sql, new { TiposAcesso = tiposAcesso.ToArray() });

            var result = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (!result.TryGetValue(row.TipoAcesso, out var moduloMap))
                {
                    moduloMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    result[row.TipoAcesso] = moduloMap;
                }

                moduloMap[row.Modulo] = ParsePermissionList(row.Permissoes);
            }

            return result;
        }

        public async Task<bool> EmailExisteAsync(string email, int? ignoreUserId = null)
        {
            const string sql = @"
SELECT EXISTS(
    SELECT 1
      FROM usuario
     WHERE lower(email) = lower(@Email)
       AND (@IgnoreUserId IS NULL OR id <> @IgnoreUserId)
);";

            await using var connection = new NpgsqlConnection(_connectionString);
            return await connection.ExecuteScalarAsync<bool>(sql, new { Email = email, IgnoreUserId = ignoreUserId });
        }

        public async Task<GestaoUsuarioResumoRow?> ObterUsuarioResumoAsync(int userId)
        {
            const string sql = @"
SELECT  id                      AS Id,
        COALESCE(nome, '')      AS Nome,
        COALESCE(email, '')     AS Email,
        COALESCE(is_super_admin, FALSE) AS IsSuperAdmin,
        telefone_e164           AS TelefoneE164,
        created_at              AS CreatedAt,
        deleted_at              AS DeletedAt
  FROM usuario
 WHERE id = @UserId
 LIMIT 1;";

            await using var connection = new NpgsqlConnection(_connectionString);
            return await connection.QueryFirstOrDefaultAsync<GestaoUsuarioResumoRow>(sql, new { UserId = userId });
        }

        public async Task<IReadOnlyCollection<GestaoUsuarioEmpresaRow>> ObterUsuarioEmpresasAsync(int userId)
        {
            const string sql = @"
SELECT  uemp.id                  AS VinculoId,
        uemp.id_usuario          AS UserId,
        uemp.id_empresa          AS EmpresaId,
        emp.nome_fantasia        AS EmpresaNome,
        COALESCE(uemp.tipo_acesso, 'colaborador') AS TipoAcesso,
        COALESCE(uemp.status, 'ativo') AS Status,
        uemp.ativo               AS Ativo
  FROM usuario_empresas uemp
  JOIN empresas emp ON emp.id = uemp.id_empresa
 WHERE uemp.id_usuario = @UserId
   AND COALESCE(uemp.ativo, TRUE) = TRUE
   AND COALESCE(uemp.status, 'ativo') = 'ativo';";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoUsuarioEmpresaRow>(sql, new { UserId = userId });
            return rows.ToArray();
        }

        public async Task<IReadOnlyCollection<GestaoUsuarioEstabelecimentoRow>> ObterUsuarioEstabelecimentosAsync(int userId)
        {
            const string sql = @"
SELECT  ue.id                     AS VinculoId,
        ue.id_usuario             AS UserId,
        e.id_empresa              AS EmpresaId,
        ue.id_estabelecimento     AS EstabelecimentoId,
        e.nome_fantasia           AS EstabelecimentoNome,
        te.nome                   AS TipoEstabelecimentoNome,
        te.slug                   AS TipoEstabelecimentoSlug,
        ue.tipo_acesso            AS TipoAcesso,
        COALESCE(ue.status, 'ativo') AS Status,
        ue.ativo                  AS Ativo,
        ue.permissoes_customizadas::text AS PermissoesCustomizadas
  FROM usuario_estabelecimentos ue
  JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
  LEFT JOIN tipo_estabelecimento te ON te.id = e.id_tipo_estabelecimento
 WHERE ue.id_usuario = @UserId
   AND COALESCE(ue.ativo, TRUE) = TRUE
   AND COALESCE(ue.status, 'ativo') = 'ativo';";

            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<GestaoUsuarioEstabelecimentoRow>(sql, new { UserId = userId });
            return rows.ToArray();
        }

        public async Task<int> SalvarUsuarioAsync(GestaoPersistenciaUsuarioCommand command)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            var userId = await SalvarUsuarioAsync(connection, transaction, command);

            await transaction.CommitAsync();
            _authCache?.InvalidateUser(userId);
            return userId;
        }

        private static async Task<int> SalvarUsuarioAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, GestaoPersistenciaUsuarioCommand command)
        {
            int userId;
            if (command.UsuarioId.HasValue)
            {
                const string sqlUpdate = @"
UPDATE usuario
   SET nome = @Nome,
       email = @Email,
       telefone_e164 = CASE WHEN @TelefoneInformado THEN @TelefoneE164 ELSE telefone_e164 END,
       senha = COALESCE(@SenhaHash, senha),
       senha_pendente = CASE WHEN @SenhaHash IS NULL THEN senha_pendente ELSE @SenhaPendente END,
       is_super_admin = @IsSuperAdmin,
       ultimo_estabelecimento_acessado = @UltimoEstabelecimentoAcessado,
       deleted_at = NULL,
       updated_at = NOW()
 WHERE id = @UserId;";

                await connection.ExecuteAsync(sqlUpdate, new
                {
                    UserId = command.UsuarioId.Value,
                    command.Nome,
                    command.Email,
                    command.TelefoneE164,
                    command.TelefoneInformado,
                    command.SenhaHash,
                    command.SenhaPendente,
                    command.IsSuperAdmin,
                    UltimoEstabelecimentoAcessado = command.EstabelecimentoIds.FirstOrDefault() == Guid.Empty
                        ? (Guid?)null
                        : command.EstabelecimentoIds.FirstOrDefault()
                }, transaction);

                userId = command.UsuarioId.Value;

                await connection.ExecuteAsync(@"
UPDATE usuario_empresas
   SET ativo = FALSE,
       status = 'removido',
       data_remocao = NOW(),
       updated_at = NOW()
 WHERE id_usuario = @UserId
   AND COALESCE(ativo, TRUE) = TRUE;", new { UserId = userId }, transaction);

                await connection.ExecuteAsync(@"
UPDATE motoboy_estabelecimento me
   SET ativo = FALSE,
       disabled_at_utc = NOW(),
       updated_at_utc = NOW()
  FROM motoboy alias
 WHERE alias.id_usuario = @UserId
   AND me.motoboy_id = alias.canonical_motoboy_id
   AND me.ativo = TRUE;", new { UserId = userId }, transaction);

                await connection.ExecuteAsync(@"
UPDATE usuario_estabelecimentos
   SET ativo = FALSE,
       status = 'removido',
       data_remocao = NOW(),
       updated_at = NOW()
 WHERE id_usuario = @UserId
   AND COALESCE(ativo, TRUE) = TRUE;", new { UserId = userId }, transaction);
            }
            else
            {
                const string sqlInsert = @"
INSERT INTO usuario (nome, email, telefone_e164, senha, senha_pendente, is_super_admin, ultimo_estabelecimento_acessado, provider, created_at, updated_at)
VALUES (@Nome, @Email, @TelefoneE164, @SenhaHash, @SenhaPendente, @IsSuperAdmin, @UltimoEstabelecimentoAcessado, 'local', NOW(), NOW())
RETURNING id;";

                userId = await connection.ExecuteScalarAsync<int>(sqlInsert, new
                {
                    command.Nome,
                    command.Email,
                    command.TelefoneE164,
                    command.SenhaHash,
                    command.SenhaPendente,
                    command.IsSuperAdmin,
                    UltimoEstabelecimentoAcessado = command.EstabelecimentoIds.FirstOrDefault() == Guid.Empty
                        ? (Guid?)null
                        : command.EstabelecimentoIds.FirstOrDefault()
                }, transaction);
            }

            const string sqlUsuarioEmpresa = @"
INSERT INTO usuario_empresas (
    id, id_usuario, id_empresa, tipo_acesso, status, convidado_por, aprovado_por,
    data_convite, data_aprovacao, ativo, created_at, updated_at)
VALUES (
    @Id, @UserId, @EmpresaId, @TipoAcesso, 'ativo', @ActorUserId, @ActorUserId,
    NOW(), NOW(), TRUE, NOW(), NOW())
ON CONFLICT (id_usuario, id_empresa) DO UPDATE
SET tipo_acesso     = EXCLUDED.tipo_acesso,
    status          = 'ativo',
    ativo           = TRUE,
    data_remocao    = NULL,
    aprovado_por    = EXCLUDED.aprovado_por,
    data_aprovacao  = NOW(),
    updated_at      = NOW();";

            await connection.ExecuteAsync(sqlUsuarioEmpresa, new
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                command.EmpresaId,
                TipoAcesso = string.IsNullOrWhiteSpace(command.CompanyRole) ? "colaborador" : command.CompanyRole,
                command.ActorUserId
            }, transaction);

            if (command.EstabelecimentoIds.Count > 0)
            {
                const string sqlUsuarioEstabelecimento = @"
INSERT INTO usuario_estabelecimentos (
    id, id_usuario, id_estabelecimento, tipo_acesso, status, convidado_por, aprovado_por,
    data_convite, data_aprovacao, permissoes_customizadas, ativo, created_at, updated_at)
VALUES (
    @Id, @UserId, @EstabelecimentoId, @TipoAcesso, 'ativo', @ActorUserId, @ActorUserId,
    NOW(), NOW(), @PermissoesCustomizadas::jsonb, TRUE, NOW(), NOW())
ON CONFLICT (id_usuario, id_estabelecimento) DO UPDATE
SET tipo_acesso              = EXCLUDED.tipo_acesso,
    status                   = 'ativo',
    ativo                    = TRUE,
    data_remocao             = NULL,
    aprovado_por             = EXCLUDED.aprovado_por,
    data_aprovacao           = NOW(),
    permissoes_customizadas  = EXCLUDED.permissoes_customizadas,
    updated_at               = NOW();";

                var establishmentRole = command.EstablishmentRole ?? "atendente";
                foreach (var estabelecimentoId in command.EstabelecimentoIds)
                {
                    await connection.ExecuteAsync(sqlUsuarioEstabelecimento, new
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        EstabelecimentoId = estabelecimentoId,
                        TipoAcesso = establishmentRole,
                        command.ActorUserId,
                        PermissoesCustomizadas = command.PermissoesCustomizadasJson
                    }, transaction);

                    if (string.Equals(establishmentRole, "motoboy", StringComparison.OrdinalIgnoreCase))
                    {
                        await EnsureMotoboyProfileAsync(connection, transaction, userId, estabelecimentoId, command.Nome);
                    }
                }
            }

            return userId;
        }

        private static async Task EnsureMotoboyProfileAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            int userId,
            Guid estabelecimentoId,
            string nome)
        {
            if (estabelecimentoId == Guid.Empty)
            {
                return;
            }

            var normalizedName = string.IsNullOrWhiteSpace(nome) ? "Motoboy" : nome.Trim();
            var motoboyId = await connection.ExecuteScalarAsync<int?>(@"
SELECT canonical_motoboy_id
  FROM motoboy
 WHERE id_usuario = @UserId
 ORDER BY CASE WHEN canonical_motoboy_id = id THEN 0 ELSE 1 END, id
 LIMIT 1
 FOR UPDATE;", new { UserId = userId }, transaction);

            if (!motoboyId.HasValue)
            {
                motoboyId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO motoboy (nome, status, id_usuario, id_estabelecimento, is_simulated)
VALUES (@Nome, 2, @UserId, @EstabelecimentoId, FALSE)
RETURNING id;", new
                {
                    Nome = normalizedName,
                    UserId = userId,
                    EstabelecimentoId = estabelecimentoId
                }, transaction);
            }

            if (!await MotoboyVinculoLimites.PodeAtivarAsync(connection, transaction, estabelecimentoId, motoboyId.Value))
                throw new InvalidOperationException(MotoboyVinculoLimites.MensagemLimite);

            await connection.ExecuteAsync(@"
UPDATE motoboy
   SET canonical_motoboy_id = id,
       nome = @Nome,
       id_estabelecimento = COALESCE(id_estabelecimento, @EstabelecimentoId),
       is_simulated = FALSE
 WHERE id = @MotoboyId;

INSERT INTO motoboy_estabelecimento (
    motoboy_id, estabelecimento_id, ativo, simulator_enabled,
    created_at_utc, updated_at_utc, disabled_at_utc)
VALUES (@MotoboyId, @EstabelecimentoId, TRUE, FALSE, NOW(), NOW(), NULL)
ON CONFLICT (motoboy_id, estabelecimento_id) DO UPDATE
   SET ativo = TRUE,
       simulator_enabled = FALSE,
       updated_at_utc = NOW(),
       disabled_at_utc = NULL,
       disabled_by_user_id = NULL,
       disabled_reason = NULL;", new
            {
                MotoboyId = motoboyId.Value,
                Nome = normalizedName,
                UserId = userId,
                EstabelecimentoId = estabelecimentoId
            }, transaction);
        }

        public async Task AtualizarStatusUsuarioAsync(int userId, bool ativo)
        {
            const string sql = @"
UPDATE usuario
   SET deleted_at = CASE WHEN @Ativo THEN NULL ELSE NOW() END,
       updated_at = NOW()
 WHERE id = @UserId;

UPDATE motoboy_estabelecimento me
   SET ativo = FALSE,
       disabled_at_utc = NOW(),
       updated_at_utc = NOW()
  FROM motoboy alias
 WHERE @Ativo = FALSE
   AND alias.id_usuario = @UserId
   AND me.motoboy_id = alias.canonical_motoboy_id
   AND me.ativo = TRUE;";

            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(sql, new { UserId = userId, Ativo = ativo });
            _authCache?.InvalidateUser(userId);
        }

        public async Task RemoverUsuarioAsync(int userId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();

            await connection.ExecuteAsync(@"
UPDATE usuario
   SET deleted_at = NOW(),
       updated_at = NOW()
 WHERE id = @UserId;", new { UserId = userId }, transaction);

            await connection.ExecuteAsync(@"
UPDATE usuario_empresas
   SET ativo = FALSE,
       status = 'removido',
       data_remocao = NOW(),
       updated_at = NOW()
 WHERE id_usuario = @UserId
   AND COALESCE(ativo, TRUE) = TRUE;", new { UserId = userId }, transaction);

            await connection.ExecuteAsync(@"
UPDATE usuario_estabelecimentos
   SET ativo = FALSE,
       status = 'removido',
       data_remocao = NOW(),
       updated_at = NOW()
 WHERE id_usuario = @UserId
   AND COALESCE(ativo, TRUE) = TRUE;", new { UserId = userId }, transaction);

            await connection.ExecuteAsync(@"
UPDATE motoboy_estabelecimento me
   SET ativo = FALSE,
       disabled_at_utc = NOW(),
       updated_at_utc = NOW()
  FROM motoboy alias
 WHERE alias.id_usuario = @UserId
   AND me.motoboy_id = alias.canonical_motoboy_id
   AND me.ativo = TRUE;", new { UserId = userId }, transaction);

            await transaction.CommitAsync();
            _authCache?.InvalidateUser(userId);
        }

        public async Task<MotoboyPerfilRow?> ObterPerfilMotoboyAsync(int motoboyId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await connection.QuerySingleOrDefaultAsync<MotoboyPerfilRow>(@"
SELECT m.id AS MotoboyId, m.id_usuario AS UsuarioId, m.nome AS Nome, m.avatar AS Avatar, m.telefone AS Telefone,
       m.cpf AS Cpf, m.data_nascimento AS DataNascimento,
       m.cep AS Cep, m.logradouro AS Logradouro, m.numero AS Numero, m.complemento AS Complemento,
       m.bairro AS Bairro, m.cidade AS Cidade, m.uf AS Uf,
       m.tipo_veiculo AS TipoVeiculo, m.placa_moto AS PlacaMoto, m.marca_moto AS MarcaMoto,
       m.modelo_moto AS ModeloMoto, m.renavam_moto AS RenavamMoto,
       m.cnh_numero AS CnhNumero, m.cnh_categoria AS CnhCategoria, m.cnh_validade AS CnhValidade,
       m.pix_tipo AS PixTipo, m.pix_chave AS PixChave,
       m.banco_nome AS BancoNome, m.banco_agencia AS BancoAgencia, m.banco_conta AS BancoConta,
       m.status_cadastro AS StatusCadastro
  FROM motoboy m
 WHERE m.id = COALESCE(
         (SELECT canonical_motoboy_id FROM motoboy WHERE id = @MotoboyId),
         @MotoboyId);",
                new { MotoboyId = motoboyId });
        }

        public async Task<IReadOnlyCollection<MotoboyPerfilVinculoRow>> ListarVinculosMotoboyAsync(int motoboyId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            var rows = await connection.QueryAsync<MotoboyPerfilVinculoRow>(@"
SELECT me.estabelecimento_id AS EstabelecimentoId, e.id_empresa AS EmpresaId, e.nome_fantasia AS EstabelecimentoNome, me.ativo AS Ativo
  FROM motoboy_estabelecimento me
  JOIN estabelecimentos e ON e.id = me.estabelecimento_id
 WHERE me.motoboy_id = COALESCE(
         (SELECT canonical_motoboy_id FROM motoboy WHERE id = @MotoboyId),
         @MotoboyId)
 ORDER BY e.nome_fantasia;",
                new { MotoboyId = motoboyId });
            return rows.ToArray();
        }

        public async Task AtualizarPerfilMotoboyAsync(int motoboyId, MotoboyPerfilUpdateCommand command)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(@"
UPDATE motoboy
   SET nome = COALESCE(@Nome, nome),
       telefone = COALESCE(@Telefone, telefone),
       cpf = @Cpf,
       data_nascimento = @DataNascimento,
       cep = @Cep,
       logradouro = @Logradouro,
       numero = @Numero,
       complemento = @Complemento,
       bairro = @Bairro,
       cidade = @Cidade,
       uf = @Uf,
       tipo_veiculo = @TipoVeiculo,
       placa_moto = @PlacaMoto,
       marca_moto = @MarcaMoto,
       modelo_moto = @ModeloMoto,
       renavam_moto = @RenavamMoto,
       cnh_numero = @CnhNumero,
       cnh_categoria = @CnhCategoria,
       cnh_validade = @CnhValidade,
       pix_tipo = @PixTipo,
       pix_chave = @PixChave,
       banco_nome = @BancoNome,
       banco_agencia = @BancoAgencia,
       banco_conta = @BancoConta,
       status_cadastro = @StatusCadastro
 WHERE id = COALESCE(
         (SELECT canonical_motoboy_id FROM motoboy WHERE id = @MotoboyId),
         @MotoboyId);",
                new
                {
                    MotoboyId = motoboyId,
                    command.Nome,
                    command.Telefone,
                    command.Cpf,
                    command.DataNascimento,
                    command.Cep,
                    command.Logradouro,
                    command.Numero,
                    command.Complemento,
                    command.Bairro,
                    command.Cidade,
                    command.Uf,
                    command.TipoVeiculo,
                    command.PlacaMoto,
                    command.MarcaMoto,
                    command.ModeloMoto,
                    command.RenavamMoto,
                    command.CnhNumero,
                    command.CnhCategoria,
                    command.CnhValidade,
                    command.PixTipo,
                    command.PixChave,
                    command.BancoNome,
                    command.BancoAgencia,
                    command.BancoConta,
                    command.StatusCadastro
                });
        }

        private async Task<Guid> InserirEmpresaAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, SalvarEmpresaRequest request)
        {
            const string sql = @"
INSERT INTO empresas (nome_fantasia, razao_social, cnpj, telefone, email, site, timezone_iana)
VALUES (@NomeFantasia, @RazaoSocial, @Cnpj, @Telefone, @Email, @Site, @TimezoneIana)
RETURNING id;";

            return await connection.ExecuteScalarAsync<Guid>(sql, new
            {
                NomeFantasia = NormalizeText(request.NomeFantasia),
                RazaoSocial = NormalizeNullable(request.RazaoSocial),
                Cnpj = NormalizeDocumentDigits(request.Cnpj),
                Telefone = NormalizeNullable(request.Telefone),
                Email = NormalizeNullable(request.Email),
                Site = NormalizeNullable(request.Site),
                TimezoneIana = "America/Sao_Paulo"
            }, transaction);
        }

        private async Task<Guid> InserirEstabelecimentoAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            SalvarEstabelecimentoRequest request,
            Guid? empresaIdOverride,
            string tipoEstabelecimentoField,
            bool exigirTipo = false)
        {
            request.PlanoComercial = NormalizarPlano(request.PlanoComercial);
            var empresaId = empresaIdOverride ?? request.EmpresaId;
            if (!empresaId.HasValue || empresaId == Guid.Empty)
            {
                throw new InvalidOperationException("Empresa obrigatoria para salvar estabelecimento.");
            }

            var tipoEstabelecimentoId = await ResolverTipoEstabelecimentoIdAsync(connection, transaction, request, tipoEstabelecimentoField, exigirTipo);
            var tipoEstabelecimentoSlug = await ObterTipoEstabelecimentoSlugAsync(connection, transaction, tipoEstabelecimentoId)
                ?? NormalizeTypeSlug(request.TipoEstabelecimentoSlug, request.TipoEstabelecimentoNome);
            var modulosPlano = await EtapaAsync("pacote_comercial", () => ResolverModulosPlanoAsync(connection, transaction, request.PlanoComercial));
            var slug = await EtapaAsync("slug", () => GarantirSlugDisponivelAsync(connection, transaction, request.Slug, request.NomeFantasia, null));
            var pedidos = EstabelecimentoModuleMapper.ToDatabaseModules(request.ModulosAtivos, tipoEstabelecimentoSlug);
            var modulos = modulosPlano?.ModulosAtivos.Union(ZippyClickModulos.So(pedidos)).ToArray() ?? pedidos;
            modulos = await EtapaAsync("modulos", () => FiltrarModulosConhecidosAsync(connection, transaction, modulos));
            var tipoUnidade = NormalizeTipoUnidade(request.TipoUnidade);

            const string sql = @"
INSERT INTO estabelecimentos (
    id_empresa, tipo_unidade, nome_fantasia, cnpj_loja, inscricao_estadual, inscricao_municipal,
    telefone, whatsapp_e164, email, logradouro, numero, complemento, bairro, cidade, uf, cep,
    latitude, longitude, url_logo, ativo, aceita_pedidos, timezone_iana, raio_entrega_km, pedido_minimo,
    taxa_entrega_fixa, taxa_entrega_por_km, tempo_preparo_min, modulos_ativos, plano_comercial, motoboys_base, id_tipo_estabelecimento, slug, status)
VALUES (
    @EmpresaId, @TipoUnidade::tipo_unidade_enum, @NomeFantasia, @CnpjLoja, @InscricaoEstadual, @InscricaoMunicipal,
    @Telefone, @WhatsappE164, @Email, @Logradouro, @Numero, @Complemento, @Bairro, @Cidade, @Uf, @Cep,
    @Latitude, @Longitude, @UrlLogo, TRUE, @AceitaPedidos, @TimezoneIana, @RaioEntregaKm, @PedidoMinimo,
    @TaxaEntregaFixa, @TaxaEntregaPorKm, @TempoPreparoMin, @ModulosAtivos::modulo_enum[], @PlanoComercial, @MotoboysBase, @TipoEstabelecimentoId, @Slug, 'ativo')
RETURNING id;";

            var novoId = await EtapaAsync("inserir_loja", () => connection.ExecuteScalarAsync<Guid>(sql, new
            {
                EmpresaId = empresaId.Value,
                TipoUnidade = tipoUnidade,
                NomeFantasia = NormalizeText(request.NomeFantasia),
                CnpjLoja = NormalizeDocumentDigits(request.CnpjLoja),
                InscricaoEstadual = NormalizeNullable(request.InscricaoEstadual),
                InscricaoMunicipal = NormalizeNullable(request.InscricaoMunicipal),
                Telefone = NormalizeNullable(request.Telefone),
                WhatsappE164 = NormalizeWhatsappE164(request.WhatsappE164),
                Email = NormalizeNullable(request.Email),
                Logradouro = NormalizeNullable(request.Logradouro),
                Numero = NormalizeNullable(request.Numero),
                Complemento = NormalizeNullable(request.Complemento),
                Bairro = NormalizeNullable(request.Bairro),
                Cidade = NormalizeNullable(request.Cidade),
                Uf = NormalizeNullable(request.Uf)?.ToUpperInvariant(),
                Cep = NormalizeNullable(request.Cep),
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                UrlLogo = NormalizeNullable(request.UrlLogo),
                AceitaPedidos = request.AceitaPedidos ?? true,
                TimezoneIana = NormalizeNullable(request.TimezoneIana) ?? "America/Sao_Paulo",
                RaioEntregaKm = request.RaioEntregaKm ?? 0m,
                PedidoMinimo = request.PedidoMinimo ?? 0m,
                TaxaEntregaFixa = request.TaxaEntregaFixa ?? 0m,
                TaxaEntregaPorKm = request.TaxaEntregaPorKm ?? 0m,
                TempoPreparoMin = request.TempoPreparoMin ?? 20,
                ModulosAtivos = modulos,
                PlanoComercial = request.PlanoComercial,
                MotoboysBase = modulosPlano?.MotoboysBase ?? MotoboyLimites.BaseTeste,
                TipoEstabelecimentoId = tipoEstabelecimentoId,
                Slug = slug
            }, transaction));

            var modoTeste = ModosDoTeste.Normalizar(request.PlanoTeste)
                ?? throw BuildValidationException("planoTeste", "Opcao de plano de teste invalida: use padrao, personalizado ou nenhum.");
            var escolhidos = modoTeste == ModosDoTeste.Personalizado
                ? EstabelecimentoModuleMapper.ToDatabaseModules(request.ModulosTeste, null)
                : null;
            var teste = await EtapaAsync("plano_de_teste", () => PlanoDeTeste.AplicarNaCriacaoAsync(connection, transaction, novoId, modoTeste, escolhidos, modulosDaLoja: modulos));
            await EtapaAsync("modulos_zippyclick", async () =>
            {
                await ZippyClickModulos.FixarAsync(connection, transaction, novoId, modulos);
                return true;
            });

            // Os servicos seguem o que a loja pode usar desde ja: o plano e o teste.
            await EtapaAsync("servicos_padrao", async () =>
            {
                await LigarServicosPadraoAsync(connection, transaction, novoId, tipoEstabelecimentoId, modulos.Union(teste).ToArray());
                return true;
            });
            return novoId;
        }

        /// <summary>
        /// Servicos que o tipo traz ligados por padrao (tipo_servico.padrao) e cujos modulos a loja tem. Sem isso a loja nasce sem
        /// servico nenhum e o numero de WhatsApp e o cardapio web nao tem o que atender. Tolera banco sem o catalogo de servicos.
        /// </summary>
        private static async Task LigarServicosPadraoAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid estabelecimentoId, Guid tipoEstabelecimentoId, string[] modulos)
        {
            var catalogoExiste = await connection.ExecuteScalarAsync<bool>(@"
SELECT to_regclass('estabelecimento_servico') IS NOT NULL
   AND to_regclass('tipo_servico') IS NOT NULL
   AND to_regclass('servico_catalogo') IS NOT NULL;", transaction: transaction);
            if (!catalogoExiste) return;

            await connection.ExecuteAsync(@"
INSERT INTO estabelecimento_servico (id_estabelecimento, servico_codigo)
SELECT @Loja, ts.servico_codigo
  FROM tipo_servico ts
  JOIN servico_catalogo sc ON sc.codigo = ts.servico_codigo AND sc.ativo
 WHERE ts.id_tipo_estabelecimento = @Tipo
   AND ts.padrao
   AND NOT EXISTS (SELECT 1 FROM unnest(sc.modulos_exigidos) AS m(nome) WHERE upper(m.nome) <> ALL(@Modulos::text[]))
ON CONFLICT DO NOTHING;",
                new { Loja = estabelecimentoId, Tipo = tipoEstabelecimentoId, Modulos = modulos.Select(m => m.ToUpperInvariant()).ToArray() }, transaction);
        }

        private sealed class AcessoGarantido
        {
            public int? CriadoUserId { get; init; }
            public string? CriadoEmail { get; init; }
            public IReadOnlyList<int> Vinculados { get; init; } = Array.Empty<int>();
        }

        /// <summary>
        /// Toda loja nasce com alguem que consegue entrar. Se a empresa ja tem gerente (da empresa ou dono), a loja nova e vinculada
        /// a todos eles; se nao tem, o gerente padrao e criado agora, com acesso a todas as lojas da empresa.
        /// </summary>
        private static async Task<AcessoGarantido> GarantirGerenteAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, Guid empresaId, Guid estabelecimentoId, GestaoGerentePadraoCommand? gerente)
        {
            var existentes = (await connection.QueryAsync<int>(@"
SELECT DISTINCT uemp.id_usuario
  FROM usuario_empresas uemp
  JOIN usuario u ON u.id = uemp.id_usuario
 WHERE uemp.id_empresa = @EmpresaId
   AND uemp.ativo = TRUE AND uemp.status = 'ativo'
   AND uemp.tipo_acesso IN ('gerente_empresa', 'dono')
   AND COALESCE(u.is_super_admin, FALSE) = FALSE
   AND u.deleted_at IS NULL;", new { EmpresaId = empresaId }, transaction)).ToList();

            if (existentes.Count > 0)
            {
                foreach (var userId in existentes)
                {
                    await VincularGerenteALojaAsync(connection, transaction, userId, estabelecimentoId, gerente?.PermissoesJson, gerente?.ActorUserId);
                }

                return new AcessoGarantido { Vinculados = existentes };
            }

            if (gerente == null || !gerente.CriarSePreciso) return new AcessoGarantido();

            var email = gerente.Email;
            if (string.IsNullOrWhiteSpace(email))
            {
                var slug = await connection.ExecuteScalarAsync<string?>("SELECT slug FROM estabelecimentos WHERE id = @Id;", new { Id = estabelecimentoId }, transaction);
                for (var tentativa = 1; ; tentativa++)
                {
                    email = GerentePadraoRules.Email(slug, tentativa);
                    var existe = await connection.ExecuteScalarAsync<bool>(
                        "SELECT EXISTS(SELECT 1 FROM usuario WHERE lower(email) = lower(@Email));", new { Email = email }, transaction);
                    if (!existe) break;
                }
            }

            // A loja que esta nascendo vem primeiro: o primeiro da lista vira o ultimo estabelecimento acessado, e o gerente
            // precisa entrar na loja que o admin acabou de criar, nao na mais antiga da empresa.
            var lojas = (await connection.QueryAsync<Guid>(
                "SELECT id FROM estabelecimentos WHERE id_empresa = @EmpresaId AND COALESCE(ativo, TRUE) = TRUE ORDER BY (id = @Loja) DESC, data_criacao, id;",
                new { EmpresaId = empresaId, Loja = estabelecimentoId }, transaction)).ToArray();

            var criadoId = await SalvarUsuarioAsync(connection, transaction, new GestaoPersistenciaUsuarioCommand
            {
                Nome = gerente.Nome.Trim(),
                Email = email!.Trim(),
                SenhaHash = gerente.SenhaHash,
                SenhaPendente = true,
                EmpresaId = empresaId,
                CompanyRole = "gerente_empresa",
                EstablishmentRole = "gerente_estabelecimento",
                EstabelecimentoIds = lojas,
                PermissoesCustomizadasJson = gerente.PermissoesJson,
                ActorUserId = gerente.ActorUserId
            });

            return new AcessoGarantido { CriadoUserId = criadoId, CriadoEmail = email.Trim(), Vinculados = new[] { criadoId } };
        }

        private static Task VincularGerenteALojaAsync(
            NpgsqlConnection connection, NpgsqlTransaction transaction, int userId, Guid estabelecimentoId, string? permissoesJson, int? actorUserId) =>
            connection.ExecuteAsync(@"
INSERT INTO usuario_estabelecimentos (
    id, id_usuario, id_estabelecimento, tipo_acesso, status, convidado_por, aprovado_por,
    data_convite, data_aprovacao, permissoes_customizadas, ativo, created_at, updated_at)
VALUES (
    @Id, @UserId, @EstabelecimentoId, 'gerente_estabelecimento', 'ativo', @Actor, @Actor,
    NOW(), NOW(), @Permissoes::jsonb, TRUE, NOW(), NOW())
ON CONFLICT (id_usuario, id_estabelecimento) DO NOTHING;",
                new { Id = Guid.NewGuid(), UserId = userId, EstabelecimentoId = estabelecimentoId, Permissoes = permissoesJson, Actor = actorUserId }, transaction);

        private void InvalidarAcessoDosGerentes(AcessoGarantido acesso)
        {
            foreach (var userId in acesso.Vinculados) _authCache?.InvalidateUser(userId);
        }

        /// <summary>
        /// Marca a etapa da criacao em que a falha aconteceu (P1 do teste de 07/12: o 500 nao dizia nada). Validacao e "nao
        /// encontrado" passam direto, porque ja tem resposta propria.
        /// </summary>
        private static async Task<T> EtapaAsync<T>(string etapa, Func<Task<T>> acao)
        {
            try
            {
                return await acao();
            }
            catch (Exception ex) when (ex is not RequestValidationException and not KeyNotFoundException and not GestaoCriacaoException)
            {
                throw new GestaoCriacaoException(etapa, ex);
            }
        }

        private async Task<Guid> ResolverTipoEstabelecimentoIdAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            SalvarEstabelecimentoRequest request,
            string fieldName,
            bool exigirTipo = false)
        {
            var requestedType =
                (request.TipoEstabelecimentoId.HasValue && request.TipoEstabelecimentoId.Value != Guid.Empty) ||
                !string.IsNullOrWhiteSpace(request.TipoEstabelecimentoSlug) ||
                !string.IsNullOrWhiteSpace(request.TipoEstabelecimentoNome);

            if (request.TipoEstabelecimentoId.HasValue && request.TipoEstabelecimentoId.Value != Guid.Empty)
            {
                var byId = await connection.ExecuteScalarAsync<Guid?>(@"
SELECT id
  FROM tipo_estabelecimento
 WHERE id = @Id
 LIMIT 1;", new { Id = request.TipoEstabelecimentoId.Value }, transaction);

                if (byId.HasValue)
                {
                    return byId.Value;
                }
            }

            var normalizedSlug = NormalizeTypeSlug(request.TipoEstabelecimentoSlug, request.TipoEstabelecimentoNome);
            if (!string.IsNullOrWhiteSpace(normalizedSlug))
            {
                var bySlug = await connection.ExecuteScalarAsync<Guid?>(@"
SELECT id
  FROM tipo_estabelecimento
 WHERE lower(slug) = lower(@Slug)
 ORDER BY ativo DESC NULLS LAST
 LIMIT 1;", new { Slug = normalizedSlug }, transaction);

                if (bySlug.HasValue)
                {
                    return bySlug.Value;
                }
            }

            if (!string.IsNullOrWhiteSpace(request.TipoEstabelecimentoNome))
            {
                var byName = await connection.ExecuteScalarAsync<Guid?>(@"
SELECT id
  FROM tipo_estabelecimento
 WHERE lower(nome) = lower(@Nome)
 ORDER BY ativo DESC NULLS LAST
 LIMIT 1;", new { Nome = request.TipoEstabelecimentoNome.Trim() }, transaction);

                if (byName.HasValue)
                {
                    return byName.Value;
                }
            }

            if (requestedType)
            {
                var requestedValue =
                    !string.IsNullOrWhiteSpace(request.TipoEstabelecimentoSlug)
                        ? request.TipoEstabelecimentoSlug.Trim()
                        : !string.IsNullOrWhiteSpace(request.TipoEstabelecimentoNome)
                            ? request.TipoEstabelecimentoNome.Trim()
                            : request.TipoEstabelecimentoId?.ToString();

                var message = string.IsNullOrWhiteSpace(requestedValue)
                    ? "Tipo de estabelecimento informado nao existe."
                    : $"Tipo de estabelecimento informado nao existe: {requestedValue}.";

                throw BuildValidationException(fieldName, message);
            }

            // Na criacao o tipo define papeis e servicos da loja: nao se chuta o primeiro do banco.
            if (exigirTipo)
            {
                throw BuildValidationException(fieldName, "Escolha o tipo de estabelecimento.");
            }

            var fallback = await connection.ExecuteScalarAsync<Guid?>(@"
SELECT id
  FROM tipo_estabelecimento
 ORDER BY ativo DESC NULLS LAST, nome
 LIMIT 1;", transaction: transaction);

            if (!fallback.HasValue)
            {
                throw BuildValidationException(fieldName, "Nenhum tipo de estabelecimento cadastrado.");
            }

            return fallback.Value;
        }

        private async Task<string?> ObterTipoEstabelecimentoSlugAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid tipoEstabelecimentoId)
        {
            return await connection.ExecuteScalarAsync<string?>(@"
SELECT slug
  FROM tipo_estabelecimento
 WHERE id = @Id
 LIMIT 1;", new { Id = tipoEstabelecimentoId }, transaction);
        }

        private static RequestValidationException BuildValidationException(string fieldName, string message)
        {
            return new RequestValidationException(
                "Dados invalidos.",
                new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
                {
                    [fieldName] = new List<string> { message }
                });
        }

        private async Task<string> GarantirSlugDisponivelAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            string? preferredSlug,
            string nomeFantasia,
            Guid? ignoreId)
        {
            var baseSlug = Slugify(string.IsNullOrWhiteSpace(preferredSlug) ? nomeFantasia : preferredSlug);
            if (string.IsNullOrWhiteSpace(baseSlug))
            {
                baseSlug = $"est-{Guid.NewGuid():N}"[..12];
            }

            var current = baseSlug;
            var counter = 2;
            while (true)
            {
                var exists = await connection.ExecuteScalarAsync<bool>(@"
SELECT EXISTS(
    SELECT 1
      FROM estabelecimentos
     WHERE lower(slug) = lower(@Slug)
       AND (@IgnoreId IS NULL OR id <> @IgnoreId)
);", new { Slug = current, IgnoreId = ignoreId }, transaction);

                if (!exists)
                {
                    return current;
                }

                current = $"{baseSlug}-{counter}";
                counter++;
            }
        }

        private static string NormalizeTipoUnidade(string? tipoUnidade)
        {
            return NormalizeToken(tipoUnidade) == "filial" ? "filial" : "matriz";
        }

        /// <summary>
        /// estabelecimentos.modulos_ativos e modulo_enum[]: gravar um valor que o enum ainda nao
        /// conhece derruba o salvamento. Nunca descarte silenciosamente um modulo solicitado:
        /// isso faria uma loja perder recurso quando o codigo chegasse antes da migration.
        /// </summary>
        private static string? NormalizarPlano(string? plano) =>
            string.IsNullOrWhiteSpace(plano) ? null : plano.Trim().ToLowerInvariant();

        private sealed class PacoteSelecionado
        {
            public string[] ModulosAtivos { get; set; } = Array.Empty<string>();
            public int MotoboysBase { get; set; }
        }

        private static async Task<PacoteSelecionado?> ResolverModulosPlanoAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string? plano)
        {
            if (string.IsNullOrWhiteSpace(plano) || string.Equals(plano, "personalizado", StringComparison.OrdinalIgnoreCase)) return null;
            var pacote = await connection.QuerySingleOrDefaultAsync<PacoteSelecionado>(
                "SELECT modulos_ativos::text[] AS ModulosAtivos, motoboys_base AS MotoboysBase FROM pacotes_comerciais WHERE chave=@Plano FOR SHARE;",
                new { Plano = plano.Trim().ToLowerInvariant() }, transaction);
            return pacote ?? throw new InvalidOperationException("Pacote comercial inválido ou migração pendente.");
        }

        private static async Task<string[]> FiltrarModulosConhecidosAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string[] modulos)
        {
            var conhecidos = (await connection.QueryAsync<string>(
                "SELECT unnest(enum_range(NULL::modulo_enum))::text;", transaction: transaction))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ausentes = modulos.Where(m => !conhecidos.Contains(m)).ToArray();
            if (ausentes.Length > 0)
                throw new InvalidOperationException(
                    $"A migracao de modulos ainda nao foi aplicada: {string.Join(", ", ausentes)}.");
            return modulos;
        }

        private static string NormalizeTypeSlug(string? slug, string? nome)
        {
            var normalizedSlug = NormalizeToken(slug);
            if (normalizedSlug == "admin")
            {
                return "restaurante";
            }

            if (!string.IsNullOrWhiteSpace(normalizedSlug))
            {
                return normalizedSlug;
            }

            var normalizedName = NormalizeToken(nome);
            return normalizedName switch
            {
                "administrativo" => "restaurante",
                "bar" => "restaurante",
                _ => normalizedName
            };
        }

        private static string Slugify(string value)
        {
            var normalized = NormalizeToken(value);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return string.Empty;
            }

            normalized = SlugRegex.Replace(normalized, "-");
            return normalized.Trim('-');
        }

        private static string NormalizeText(string? value)
        {
            return (value ?? string.Empty).Trim();
        }

        private static string? NormalizeNullable(string? value)
        {
            var normalized = NormalizeText(value);
            return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
        }

        private static string? NormalizeDocumentDigits(string? value)
        {
            var normalized = NormalizeNullable(value);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return null;
            }

            var builder = new StringBuilder(normalized.Length);
            foreach (var ch in normalized)
            {
                if (char.IsDigit(ch))
                {
                    builder.Append(ch);
                }
            }

            return builder.Length == 0 ? null : builder.ToString();
        }

        private static string? NormalizeWhatsappE164(string? value)
        {
            var normalized = NormalizeNullable(value);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return null;
            }

            var digits = NormalizeDocumentDigits(normalized);
            if (string.IsNullOrWhiteSpace(digits))
            {
                return null;
            }

            if (normalized.StartsWith("+", StringComparison.Ordinal))
            {
                return "+" + digits;
            }

            return digits.StartsWith("55", StringComparison.Ordinal)
                ? "+" + digits
                : "+55" + digits;
        }

        private static string NormalizeToken(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var normalized = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(normalized.Length);
            foreach (var ch in normalized)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(ch);
                }
            }

            return builder.ToString().Normalize(NormalizationForm.FormC);
        }

        private static List<string> ParsePermissionList(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new List<string>();
            }

            try
            {
                if (raw.TrimStart().StartsWith("[", StringComparison.Ordinal))
                {
                    var parsed = System.Text.Json.JsonSerializer.Deserialize<List<string>>(raw);
                    if (parsed != null)
                    {
                        return parsed
                            .Where(item => !string.IsNullOrWhiteSpace(item))
                            .Select(item => item.Trim())
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();
                    }
                }
            }
            catch
            {
                // Fallback
            }

            return raw
                .Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static async Task SincronizarVinculosEmpresaPorEstabelecimentosAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            Guid empresaId)
        {
            const string sqlDesativar = @"
UPDATE usuario_empresas uemp
   SET ativo = FALSE,
       updated_at = NOW()
 WHERE uemp.id_empresa = @EmpresaId
   AND COALESCE(uemp.status, 'ativo') = 'ativo'
   AND COALESCE(uemp.ativo, TRUE) = TRUE
   AND NOT EXISTS (
        SELECT 1
          FROM usuario_estabelecimentos ue
          JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
         WHERE ue.id_usuario = uemp.id_usuario
           AND e.id_empresa = uemp.id_empresa
           AND COALESCE(ue.ativo, TRUE) = TRUE
           AND COALESCE(ue.status, 'ativo') = 'ativo'
           AND COALESCE(e.ativo, TRUE) = TRUE
           AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')
   );";

            const string sqlReativar = @"
UPDATE usuario_empresas uemp
   SET ativo = TRUE,
       data_remocao = NULL,
       updated_at = NOW()
 WHERE uemp.id_empresa = @EmpresaId
   AND COALESCE(uemp.status, 'ativo') = 'ativo'
   AND COALESCE(uemp.ativo, TRUE) = FALSE
   AND EXISTS (
        SELECT 1
          FROM usuario_estabelecimentos ue
          JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
         WHERE ue.id_usuario = uemp.id_usuario
           AND e.id_empresa = uemp.id_empresa
           AND COALESCE(ue.ativo, TRUE) = TRUE
           AND COALESCE(ue.status, 'ativo') = 'ativo'
           AND COALESCE(e.ativo, TRUE) = TRUE
           AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')
   );";

            await connection.ExecuteAsync(sqlDesativar, new { EmpresaId = empresaId }, transaction);
            await connection.ExecuteAsync(sqlReativar, new { EmpresaId = empresaId }, transaction);
        }

        private void EnsureEmpresaOperacionalSchema()
        {
            if (_empresaOperacionalSchemaEnsured)
            {
                return;
            }

            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                connection.Open();
                connection.Execute("ALTER TABLE empresas ADD COLUMN IF NOT EXISTS ativo boolean NOT NULL DEFAULT TRUE;");
                connection.Execute("ALTER TABLE empresas ADD COLUMN IF NOT EXISTS pausada boolean NOT NULL DEFAULT FALSE;");
                connection.Execute("CREATE INDEX IF NOT EXISTS ix_empresas_operacional ON empresas (ativo, pausada);");
                _empresaOperacionalSchemaEnsured = true;
            }
            catch
            {
                // Mantem compatibilidade com ambientes onde o usuario de conexao nao pode executar DDL.
            }
        }

        private sealed class PermissaoPadraoRow
        {
            public string TipoAcesso { get; set; } = string.Empty;
            public string Modulo { get; set; } = string.Empty;
            public string? Permissoes { get; set; }
        }
    }
}
