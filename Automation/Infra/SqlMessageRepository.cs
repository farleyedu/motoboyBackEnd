// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System;
using System.Threading.Tasks;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Models;
using Dapper;
using Npgsql;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using APIBack.Automation.Services;

namespace APIBack.Automation.Infra
{
    public class SqlMessageRepository : IMessageRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<SqlMessageRepository> _logger;
        private static bool _indexesEnsured;

        public SqlMessageRepository(Microsoft.Extensions.Configuration.IConfiguration config, ILogger<SqlMessageRepository> logger)
        {
            _connectionString = config.GetConnectionString("DefaultConnection")
                                 ?? config["ConnectionStrings:DefaultConnection"]
                                 ?? throw new InvalidOperationException("Connection string 'DefaultConnection' nuo encontrada.");
            _logger = logger;

            // Garante �ndice �nico de id_provedor
            if (!_indexesEnsured)
            {
                try
                {
                    using var cx = new NpgsqlConnection(_connectionString);
                    cx.Execute("CREATE UNIQUE INDEX IF NOT EXISTS ux_mensagens_id_provedor ON mensagens (id_provedor);");
                    _indexesEnsured = true;
                }
                catch
                {
                }
            }
        }

        public async Task<bool> ExistsByProviderIdAsync(string providerMessageId)
        {
            const string sql = "SELECT 1 FROM mensagens WHERE id_provedor = @Id LIMIT 1;";
            await using var cx = new NpgsqlConnection(_connectionString);
            var r = await cx.ExecuteScalarAsync<int?>(sql, new { Id = providerMessageId });
            return r.HasValue;
        }

        public async Task AddMessageAsync(Message mensagem, string? displayPhoneNumber, string? idWa)
        {
            // Timestamp base (UTC)
            DateTime quandoUtc;
            if (mensagem.DataHora == default)
                quandoUtc = DateTime.UtcNow;
            else if (mensagem.DataHora.Kind == DateTimeKind.Utc)
                quandoUtc = mensagem.DataHora;
            else if (mensagem.DataHora.Kind == DateTimeKind.Local)
                quandoUtc = mensagem.DataHora.ToUniversalTime();
            else
                quandoUtc = DateTime.SpecifyKind(mensagem.DataHora, DateTimeKind.Utc);

            var idMsg = mensagem.Id != Guid.Empty ? mensagem.Id : Guid.NewGuid();
            var direcao = mensagem.Direcao == DirecaoMensagem.Entrada ? "entrada" : "saida";
            var tipoOrigemWa = string.IsNullOrWhiteSpace(mensagem.TipoOriginal) ? mensagem.Tipo : mensagem.TipoOriginal;
            var criadaPor = string.IsNullOrWhiteSpace(mensagem.CriadaPor)
                            ? (mensagem.Direcao == DirecaoMensagem.Entrada ? "bot" : "agente:1")
                            : mensagem.CriadaPor!;
            var tipoMapeado = MessageTypeMapper.MapType(tipoOrigemWa, mensagem.Direcao, criadaPor);
            var tipo = string.IsNullOrWhiteSpace(tipoMapeado) ? "texto" : tipoMapeado;
            mensagem.Tipo = tipo;
            mensagem.TipoOriginal ??= tipoOrigemWa;
            mensagem.CriadaPor = criadaPor;
            var tipoOriginalLog = string.IsNullOrWhiteSpace(tipoOrigemWa) ? "(indefinido)" : tipoOrigemWa.Trim();
            _logger.LogInformation("[Conversa={Conversa}] [Mensagem={Mensagem}] Tipo WA={TipoWa} -> Tipo Banco={TipoBanco}", mensagem.IdConversa, idMsg, tipoOriginalLog, tipo);
            var status = MessageStatusMapper.NormalizeForDatabase(mensagem.Status, mensagem.Direcao);
            var idProv = !string.IsNullOrWhiteSpace(mensagem.IdProvedor) ? mensagem.IdProvedor : mensagem.IdMensagemWa;

            // timestamps derivadas
            DateTime? dataEnvio = null, dataEntrega = null, dataLeitura = null;
            var st = status.Trim().ToLowerInvariant();
            if (direcao == "entrada")
            {
                dataEnvio = quandoUtc;
                dataEntrega = quandoUtc;
            }
            else
            {
                switch (st)
                {
                    case "fila":
                    case MessageStatusMapper.Enviada:
                        dataEnvio = quandoUtc; break;
                    case MessageStatusMapper.Entregue:
                        dataEnvio = quandoUtc; dataEntrega = quandoUtc; break;
                    case MessageStatusMapper.Lida:
                        dataEnvio = quandoUtc; dataEntrega = quandoUtc; dataLeitura = quandoUtc; break;
                }
            }

            const string insertMsgBase = @"
INSERT INTO mensagens
  (id, id_conversa, direcao, tipo, status, id_provedor, codigo_erro, mensagem_erro, tentativas, criada_por,
   data_envio, data_entrega, data_leitura, data_criacao, conteudo__EXTRA_COLS__)
VALUES
  (@Id, @IdConversa,
   @Direcao::direcao_mensagem_enum,
   @Tipo::tipo_mensagem_enum,
   @Status::status_mensagem_enum,
   @IdProvedor, @CodigoErro, @MensagemErro, @Tentativas, @CriadaPor,
   @DataEnvio, @DataEntrega, @DataLeitura, @DataCriacao, @Conteudo__EXTRA_VALS__)
ON CONFLICT DO NOTHING;";

            const string updConv = @"
UPDATE conversas
   SET data_primeira_mensagem = COALESCE(data_primeira_mensagem, @Quando),
       data_ultima_mensagem   = GREATEST(COALESCE(data_ultima_mensagem, @Quando), @Quando),
       data_ultima_entrada    = CASE WHEN @Direcao = 'entrada' THEN @Quando ELSE data_ultima_entrada END,
       data_ultima_saida      = CASE WHEN @Direcao = 'saida'   THEN @Quando ELSE data_ultima_saida   END,
       janela_24h_inicio      = CASE
                                  WHEN @Direcao = 'entrada' AND (janela_24h_inicio IS NULL) THEN @Quando
                                  ELSE janela_24h_inicio
                                END,
       janela_24h_fim         = CASE
                                  WHEN @Direcao = 'entrada' THEN GREATEST(COALESCE(janela_24h_fim, @Quando + interval '24 hour'),
                                                                           @Quando + interval '24 hour')
                                  ELSE janela_24h_fim
                                END,
       qtd_nao_lidas          = CASE WHEN @Direcao = 'entrada' THEN COALESCE(qtd_nao_lidas,0) + 1 ELSE qtd_nao_lidas END,
       data_atualizacao       = NOW()
 WHERE id = @IdConversa;";

            await using var cx = new NpgsqlConnection(_connectionString);
            await cx.OpenAsync();
            var chatNovo = await APIBack.Atendimento.Chat.ChatSchema.ProntoAsync(cx);
            var insertMsg = chatNovo
                ? insertMsgBase.Replace("__EXTRA_COLS__", ", autor_tipo, resposta_a, resposta_provedor").Replace("__EXTRA_VALS__", ", @AutorTipo, @RespostaA, @RespostaProvedor")
                : insertMsgBase.Replace("__EXTRA_COLS__", string.Empty).Replace("__EXTRA_VALS__", string.Empty);
            mensagem.AutorTipo ??= APIBack.Atendimento.Chat.AutorDaMensagem.Inferir(mensagem.Direcao == DirecaoMensagem.Entrada, criadaPor);
            await using var tx = await cx.BeginTransactionAsync();

            // Garante que a conversa existe (id fornecido deve ser não vazio)
            if (mensagem.IdConversa == Guid.Empty)
                throw new ArgumentException("IdConversa obrigatório", nameof(mensagem));

            const string checkConv = "SELECT 1 FROM conversas WHERE id = @Id LIMIT 1;";
            var convExists = await cx.ExecuteScalarAsync<int?>(checkConv, new { Id = mensagem.IdConversa }, transaction: tx);
            if (!convExists.HasValue)
            {
                // Descobre id_estabelecimento pelo display_phone_number
                const string sqlWaba = "SELECT id_estabelecimento FROM waba_phone WHERE display_phone_number = @DisplayPhoneNumber LIMIT 1;";
                var idEstabelecimento = await cx.ExecuteScalarAsync<Guid?>(sqlWaba, new { DisplayPhoneNumber = displayPhoneNumber }, transaction: tx);
                if (!idEstabelecimento.HasValue || idEstabelecimento.Value == Guid.Empty)
                    throw new InvalidOperationException("Estabelecimento não encontrado para este WABA");

                // Resolve cliente por telefone E.164
                // Acha o cliente com ou sem o 9o digito (553491480112 e 5534991480112 sao a mesma pessoa); novo nasce canonico.
                var variantes = APIBack.Automation.Helpers.TelefoneHelper.Variantes(idWa);
                var telefoneE164 = variantes[0];
                const string sqlCliSel = "SELECT id FROM clientes WHERE telefone_e164 = ANY(@Tels) ORDER BY (telefone_e164 = @Tel) DESC, data_criacao LIMIT 1;";
                var idCliente = await cx.ExecuteScalarAsync<Guid?>(sqlCliSel, new { Tel = telefoneE164, Tels = variantes }, transaction: tx);
                if (!idCliente.HasValue || idCliente.Value == Guid.Empty)
                {
                    var novoClienteId = Guid.NewGuid();
                    var agora = DateTime.UtcNow;
                    const string sqlCliIns = @"
INSERT INTO clientes (id, id_estabelecimento, telefone_e164, data_criacao, data_atualizacao)
SELECT @Id, @IdEstabelecimento, @Telefone, @CriadoEm, @AtualizadoEm
WHERE NOT EXISTS (
  SELECT 1 FROM clientes WHERE id_estabelecimento = @IdEstabelecimento AND telefone_e164 = ANY(@Telefones)
)
RETURNING id;";
                    var insertedId = await cx.ExecuteScalarAsync<Guid?>(sqlCliIns, new
                    {
                        Id = novoClienteId,
                        IdEstabelecimento = idEstabelecimento,
                        Telefone = telefoneE164,
                        Telefones = variantes,
                        CriadoEm = agora,
                        AtualizadoEm = agora
                    }, transaction: tx);
                    if (insertedId.HasValue) idCliente = insertedId;
                    else idCliente = await cx.ExecuteScalarAsync<Guid?>(sqlCliSel, new { Tel = telefoneE164, Tels = variantes }, transaction: tx);
                    if (!idCliente.HasValue || idCliente.Value == Guid.Empty)
                        throw new InvalidOperationException("Falha ao criar cliente");
                }

                // Cria conversa
                var agoraUtc = DateTime.UtcNow;
                const string sqlConv = @"
INSERT INTO conversas
  (id, id_conversa_grupo, id_estabelecimento, id_cliente, canal, estado, id_agente_atribuido, data_primeira_mensagem, data_ultima_mensagem, data_ultima_entrada, data_ultima_saida, janela_24h_inicio, janela_24h_fim, qtd_nao_lidas, motivo_fechamento, data_criacao, data_atualizacao)
VALUES
  (@Id, @Id, @IdEstabelecimento, @IdCliente, 'whatsapp', 'aberto'::estado_conversa_enum, NULL, @Quando, @Quando, @Quando, NULL, @Quando, @Quando + interval '24 hour', 1, NULL, @Quando, @Quando)
ON CONFLICT (id) DO UPDATE SET
  data_ultima_mensagem = EXCLUDED.data_ultima_mensagem,
  data_atualizacao     = EXCLUDED.data_atualizacao;";

                await cx.ExecuteAsync(sqlConv, new
                {
                    Id = mensagem.IdConversa,
                    IdEstabelecimento = idEstabelecimento.Value,
                    IdCliente = idCliente.Value,
                    Quando = quandoUtc
                }, transaction: tx);
            }

            // Insere mensagem e atualiza conversa
            await cx.ExecuteAsync(insertMsg, new
            {
                Id = idMsg,
                IdConversa = mensagem.IdConversa,
                Direcao = direcao,
                Tipo = tipo,
                Status = status,
                IdProvedor = (object?)idProv,
                // O código de acesso do cliente (?c=…) nunca é gravado: o link vai inteiro pelo WhatsApp, mas no
                // banco (e portanto no histórico, prévia e busca do painel) o código fica oculto. Ver #109.
                Conteudo = APIBack.Service.ClienteLinkCardapioRules.MascararCodigo(mensagem.Conteudo),
                CodigoErro = (string?)mensagem.CodigoErro,
                MensagemErro = (string?)mensagem.MensagemErro,
                Tentativas = mensagem.Tentativas,
                CriadaPor = criadaPor,
                DataEnvio = dataEnvio,
                DataEntrega = dataEntrega,
                DataLeitura = dataLeitura,
                DataCriacao = quandoUtc,
                mensagem.AutorTipo,
                mensagem.RespostaA,
                mensagem.RespostaProvedor
            }, transaction: tx);

            if (chatNovo && mensagem.Midia is { } midia)
            {
                await cx.ExecuteAsync(@"
INSERT INTO mensagem_midia (id_mensagem, id_estabelecimento, tipo, mime, nome, bytes, duracao_segundos, legenda, provedor_midia_id, phone_number_id,
                            dados, id_arquivo, chave, situacao)
SELECT m.id, c.id_estabelecimento, @Tipo, @Mime, @Nome, @Bytes, @DuracaoSegundos, @Legenda, @ProvedorMidiaId, @PhoneNumberId,
       CAST(@Dados AS jsonb), @IdArquivo, @Chave, @Situacao
  FROM mensagens m JOIN conversas c ON c.id = m.id_conversa
 WHERE m.id = @IdMensagem
ON CONFLICT (id_mensagem) DO NOTHING;", new
                {
                    IdMensagem = idMsg, midia.Tipo, midia.Mime, midia.Nome, midia.Bytes, midia.DuracaoSegundos, midia.Legenda, midia.ProvedorMidiaId,
                    midia.PhoneNumberId, midia.Dados, midia.IdArquivo, midia.Chave, midia.Situacao
                }, transaction: tx);
            }

            await cx.ExecuteAsync(updConv, new
            {
                IdConversa = mensagem.IdConversa,
                Quando = quandoUtc,
                Direcao = direcao
            }, transaction: tx);

            await tx.CommitAsync();
            await NotifyMotoboysAsync(mensagem.IdConversa, idMsg, quandoUtc);
        }

        /// <summary>
        /// Avisa por tempo real (SignalR, via delivery_realtime_outbox) os motoboys com turno aberto que tem pedido ativo
        /// ligado a esta conversa/cliente, para o app buscar so a mensagem nova em vez de consultar a cada poucos segundos.
        /// Melhor esforco: roda depois do commit, em conexao propria; uma falha aqui nunca afeta o recebimento da mensagem.
        /// </summary>
        private async Task NotifyMotoboysAsync(Guid conversaId, Guid mensagemId, DateTime quandoUtc)
        {
            const string sql = @"
INSERT INTO delivery_realtime_outbox (event_id, event_name, target_group, estabelecimento_id, motoboy_id, aggregate_version, payload, occurred_at_utc)
SELECT gen_random_uuid(), 'delivery.chat.updated', 'delivery-session:' || replace(s.session_id::text, '-', ''),
       c.id_estabelecimento, st.motoboy_id, (EXTRACT(EPOCH FROM @Quando) * 1000)::bigint,
       jsonb_build_object('schemaVersion', 1, 'estabelecimentoId', c.id_estabelecimento, 'channel', 'client',
                          'threadKey', 'client:' || p.id, 'action', 'message', 'messageId', @MensagemId,
                          'version', (EXTRACT(EPOCH FROM @Quando) * 1000)::bigint),
       NOW()
  FROM conversas c
  JOIN pedido p ON p.id_estabelecimento = c.id_estabelecimento
               AND (p.conversa_id = c.id OR (c.id_cliente IS NOT NULL AND p.cliente_id = c.id_cliente))
  JOIN delivery_route_stops st ON st.pedido_id = p.id AND st.estabelecimento_id = c.id_estabelecimento
               AND st.stop_status IN ('assigned', 'en_route')
  JOIN motoboy_active_sessions s ON s.motoboy_id = st.motoboy_id AND s.id_estabelecimento = c.id_estabelecimento
               AND s.ended_at_utc IS NULL AND s.revoked_at IS NULL AND s.expires_at_utc > NOW()
 WHERE c.id = @ConversaId;";
            try
            {
                await using var cx = new NpgsqlConnection(_connectionString);
                await cx.OpenAsync();
                await cx.ExecuteAsync(sql, new { ConversaId = conversaId, MensagemId = mensagemId, Quando = quandoUtc });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso em tempo real ao motoboy nao enfileirado (conversa {Conversa}).", conversaId);
            }
        }

        public async Task<IReadOnlyList<Message>> GetByConversationAsync(Guid idConversa, int limit = 200)
        {
            const string sql = @"SELECT 
    m.id,
    m.id_conversa,
    m.direcao,
    m.tipo,
    m.status,
    m.id_provedor,
    m.codigo_erro,
    m.mensagem_erro,
    m.tentativas,
    m.criada_por,
    m.data_envio,
    m.data_entrega,
    m.data_leitura,
    m.data_criacao,
    m.conteudo
FROM mensagens m
JOIN conversas c ON c.id = m.id_conversa
WHERE m.id_conversa = @IdConversa
  AND c.estado NOT IN (
        'fechado_automaticamente'::estado_conversa_enum,
        'fechado_agente'::estado_conversa_enum,
        'arquivada'::estado_conversa_enum
  )
ORDER BY m.data_criacao ASC
LIMIT @Limit;
";

            await using var cx = new NpgsqlConnection(_connectionString);
            var list = await cx.QueryAsync<Message>(sql, new
            {
                IdConversa = idConversa,
                Limit = limit
            });
            return list.AsList();
        }

        public async Task<bool> AtualizarStatusPorProvedorAsync(string idProvedor, string status, string? codigoErro = null, string? mensagemErro = null)
        {
            var statusNormalizado = MessageStatusMapper.NormalizeForDatabase(status, DirecaoMensagem.Saida);

            // Nunca regride: um recibo "enviada" atrasado nao pode desfazer "entregue", nem "entregue" desfazer "lida".
            const string sql = @"
UPDATE mensagens
   SET status = @Status::status_mensagem_enum,
       codigo_erro = COALESCE(@CodigoErro, codigo_erro),
       mensagem_erro = COALESCE(@MensagemErro, mensagem_erro),
       data_envio = CASE WHEN @Status IN ('enviada', 'entregue', 'lida') THEN COALESCE(data_envio, NOW()) ELSE data_envio END,
       data_entrega = CASE WHEN @Status IN ('entregue', 'lida') THEN COALESCE(data_entrega, NOW()) ELSE data_entrega END,
       data_leitura = CASE WHEN @Status = 'lida' THEN COALESCE(data_leitura, NOW()) ELSE data_leitura END
 WHERE id_provedor = @IdProvedor
   AND direcao = 'saida'::direcao_mensagem_enum
   AND NOT (status::text = 'lida' AND @Status <> 'lida')
   AND NOT (status::text = 'entregue' AND @Status IN ('enviada', 'fila', 'falhou'));
UPDATE conversas SET data_atualizacao = NOW()
 WHERE @Status = 'falhou' AND id IN (SELECT id_conversa FROM mensagens WHERE id_provedor = @IdProvedor);";

            await using var cx = new NpgsqlConnection(_connectionString);
            var existe = await cx.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM mensagens WHERE id_provedor = @IdProvedor AND direcao = 'saida'::direcao_mensagem_enum);",
                new { IdProvedor = idProvedor });
            if (!existe) return false;

            await cx.ExecuteAsync(sql, new { IdProvedor = idProvedor, Status = statusNormalizado, CodigoErro = codigoErro, MensagemErro = mensagemErro });
            return true;
        }

        public async Task<Guid?> ObterConversaDaMensagemAsync(Guid idMensagem)
        {
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.ExecuteScalarAsync<Guid?>("SELECT id_conversa FROM mensagens WHERE id = @Id;", new { Id = idMensagem });
        }

        public async Task<Guid?> ObterConversaPorProvedorAsync(string idProvedor)
        {
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.ExecuteScalarAsync<Guid?>("SELECT id_conversa FROM mensagens WHERE id_provedor = @IdProvedor LIMIT 1;", new { IdProvedor = idProvedor });
        }

        public async Task<string?> StatusAtualAsync(Guid idMensagem)
        {
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.ExecuteScalarAsync<string?>("SELECT status::text FROM mensagens WHERE id = @Id;", new { Id = idMensagem });
        }

        public async Task<string?> StatusAtualPorProvedorAsync(string idProvedor)
        {
            await using var cx = new NpgsqlConnection(_connectionString);
            return await cx.ExecuteScalarAsync<string?>("SELECT status::text FROM mensagens WHERE id_provedor = @IdProvedor LIMIT 1;", new { IdProvedor = idProvedor });
        }

        public async Task VincularProvedorAsync(Guid idMensagem, string idProvedor)
        {
            await using var cx = new NpgsqlConnection(_connectionString);
            await cx.ExecuteAsync("UPDATE mensagens SET id_provedor = @IdProvedor WHERE id = @Id;", new { Id = idMensagem, IdProvedor = idProvedor });
        }

        public async Task AtualizarStatusAsync(Guid idMensagem, string status, string? codigoErro = null, string? mensagemErro = null)
        {
            var statusNormalizado = MessageStatusMapper.NormalizeForDatabase(status, DirecaoMensagem.Saida);

            const string sql = @"
UPDATE mensagens
   SET status = @Status::status_mensagem_enum,
       codigo_erro = @CodigoErro,
       mensagem_erro = @MensagemErro,
       data_envio = CASE
           WHEN @Status IN ('enviada', 'entregue', 'lida')
               THEN COALESCE(data_envio, NOW())
           ELSE data_envio
       END,
       data_entrega = CASE
           WHEN @Status IN ('entregue', 'lida')
               THEN COALESCE(data_entrega, NOW())
           ELSE data_entrega
       END,
       data_leitura = CASE
           WHEN @Status IN ('lida')
               THEN COALESCE(data_leitura, NOW())
           ELSE data_leitura
       END
 WHERE id = @Id
   AND NOT (status::text = 'lida' AND @Status <> 'lida')
   AND NOT (status::text = 'entregue' AND @Status IN ('enviada', 'fila', 'falhou'));
-- Falha de envio muda a fila (aviso de falha): a lista com ?desde= precisa enxergar.
UPDATE conversas SET data_atualizacao = NOW() WHERE @Status = 'falhou' AND id = (SELECT id_conversa FROM mensagens WHERE id = @Id);";

            await using var cx = new NpgsqlConnection(_connectionString);
            await cx.ExecuteAsync(sql, new
            {
                Id = idMensagem,
                Status = statusNormalizado,
                CodigoErro = codigoErro,
                MensagemErro = mensagemErro
            });
        }
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================




