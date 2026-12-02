// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System.Threading.Tasks;
using APIBack.Automation.Dtos;
using APIBack.Automation.Interfaces;
using Dapper;
using Npgsql;

namespace APIBack.Automation.Infra
{
    public class SqlAgenteRepository : IAgenteRepository
    {
        private readonly string _connectionString;

        public SqlAgenteRepository(Microsoft.Extensions.Configuration.IConfiguration config)
        {
            _connectionString = config.GetConnectionString("DefaultConnection")
                                 ?? config["ConnectionStrings:DefaultConnection"]!;
        }

        public async Task<long?> ObterTelegramChatIdPorAgenteIdAsync(int agenteId)
        {
            const string sql = "SELECT NULLIF(telegramchatid, '')::bigint FROM agentes WHERE id = @Id LIMIT 1;";
            await using var cx = new NpgsqlConnection(_connectionString);
            var chatId = await cx.ExecuteScalarAsync<long?>(sql, new { Id = agenteId });
            return chatId;
        }

        public async Task<HandoverAgentDto?> ObterAgentePorIdAsync(int agenteId)
        {
            const string sql = @"SELECT a.id,
                                          u.nome,
                                          NULLIF(a.telegramchatid, '')::bigint AS TelegramChatId
                                     FROM agentes a
                                     LEFT JOIN usuario u ON u.id = a.usuarioid
                                    WHERE a.id = @Id
                                    LIMIT 1;";
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.QueryFirstOrDefaultAsync<HandoverAgentDto>(sql, new { Id = agenteId });
        }

        public async Task<HandoverAgentDto?> ObterAgenteSuporteAsync()
        {
            const string sql = @"SELECT a.id,
                                          u.nome,
                                          NULLIF(a.telegramchatid, '')::bigint AS TelegramChatId
                                     FROM agentes a
                                     LEFT JOIN usuario u ON u.id = a.usuarioid
                                    WHERE a.funcao = @Funcao::agente_funcao_enum
                                    ORDER BY a.id
                                    LIMIT 1;";
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.QueryFirstOrDefaultAsync<HandoverAgentDto>(sql, new { Funcao = "Suporte" });
        }

        public async Task<HandoverAgentDto?> ObterAgentePorUsuarioIdAsync(int usuarioId)
        {
            const string sql = @"SELECT a.id,
                                        u.nome,
                                        NULLIF(a.telegramchatid, '')::bigint AS TelegramChatId
                                   FROM agentes a
                                   LEFT JOIN usuario u ON u.id = a.usuarioid
                                  WHERE a.usuarioid = @UsuarioId
                                  ORDER BY a.id
                                  LIMIT 1;";
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.QueryFirstOrDefaultAsync<HandoverAgentDto>(sql, new { UsuarioId = usuarioId });
        }

        private const string PertenceALoja = @"
            (EXISTS (SELECT 1
                       FROM usuario_estabelecimentos ue
                      WHERE ue.id_usuario = a.usuarioid
                        AND ue.id_estabelecimento = @Loja
                        AND ue.ativo = TRUE
                        AND ue.status = 'ativo')
             OR EXISTS (SELECT 1
                          FROM usuario_empresas uemp
                          JOIN estabelecimentos e ON e.id_empresa = uemp.id_empresa
                         WHERE uemp.id_usuario = a.usuarioid
                           AND e.id = @Loja
                           AND uemp.ativo = TRUE
                           AND uemp.status = 'ativo'
                           AND uemp.tipo_acesso IN ('dono', 'gerente_empresa', 'admin')))";

        public async Task<HandoverAgentDto?> ObterAgenteDaLojaAsync(int agenteId, Guid idEstabelecimento)
        {
            const string sql = @"SELECT a.id,
                                        u.nome,
                                        NULLIF(a.telegramchatid, '')::bigint AS TelegramChatId
                                   FROM agentes a
                                   JOIN usuario u ON u.id = a.usuarioid
                                  WHERE a.id = @Id
                                    AND u.deleted_at IS NULL
                                    AND " + PertenceALoja + ";";
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.QueryFirstOrDefaultAsync<HandoverAgentDto>(sql, new { Id = agenteId, Loja = idEstabelecimento });
        }

        public async Task<IReadOnlyList<ConversationAgentDto>> ListarAgentesDaLojaAsync(Guid idEstabelecimento, int? usuarioLogadoId)
        {
            const string sql = @"SELECT a.id,
                                        a.usuarioid AS UsuarioId,
                                        COALESCE(u.nome, CONCAT('Agente ', a.id::text)) AS Nome
                                   FROM agentes a
                                   JOIN usuario u ON u.id = a.usuarioid
                                  WHERE u.deleted_at IS NULL
                                    AND (a.usuarioid = @Logado OR " + PertenceALoja + @")
                               ORDER BY COALESCE(u.nome, CONCAT('Agente ', a.id::text)), a.id;";
            await using var cx = new NpgsqlConnection(_connectionString);
            var rows = await cx.QueryAsync<ConversationAgentDto>(sql, new { Loja = idEstabelecimento, Logado = usuarioLogadoId });
            return rows.AsList();
        }

        public async Task<int?> ObterUsuarioDoAgenteAsync(int agenteId)
        {
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.ExecuteScalarAsync<int?>("SELECT usuarioid FROM agentes WHERE id = @Id;", new { Id = agenteId });
        }

        public async Task<HandoverAgentDto?> GarantirAgenteAsync(int usuarioId)
        {
            var existente = await ObterAgentePorUsuarioIdAsync(usuarioId);
            if (existente != null) return existente;

            // A trava por usuario evita dois registros quando dois cliques chegam juntos, mesmo sem indice unico no banco.
            const string sql = @"
INSERT INTO agentes (usuarioid, funcao, telegramchatid)
SELECT u.id, NULL, NULL
  FROM usuario u
 WHERE u.id = @UsuarioId
   AND NOT EXISTS (SELECT 1 FROM agentes WHERE usuarioid = @UsuarioId)
ON CONFLICT DO NOTHING;";
            await using (var cx = new NpgsqlConnection(_connectionString))
            {
                await cx.OpenAsync();
                await using var tx = await cx.BeginTransactionAsync();
                await cx.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtext('agentes.usuarioid'), @UsuarioId);", new { UsuarioId = usuarioId }, tx);
                await cx.ExecuteAsync(sql, new { UsuarioId = usuarioId }, tx);
                await tx.CommitAsync();
            }
            return await ObterAgentePorUsuarioIdAsync(usuarioId);
        }
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================

