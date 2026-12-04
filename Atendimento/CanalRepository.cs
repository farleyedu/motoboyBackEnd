using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace APIBack.Atendimento
{
    public interface ICanalRepository
    {
        Task<IReadOnlyList<CanalWhatsapp>> ListarPorLojaAsync(Guid estabelecimentoId);
        Task<CanalWhatsapp?> ObterAsync(Guid canalId);
        /// <summary>Quem recebe uma mensagem que chegou por este ID da Meta (so numeros ativos).</summary>
        Task<CanalWhatsapp?> ObterAtivoPorPhoneNumberIdAsync(string phoneNumberId);
        /// <summary>Canal pelo telefone (so digitos, com DDI). Inclui numeros inativos: o cadastro precisa enxergar o dono.</summary>
        Task<CanalWhatsapp?> ObterPorNumeroAsync(string digitos);
        /// <summary>Canal pelo ID da Meta, em qualquer status: o cadastro precisa enxergar o dono.</summary>
        Task<CanalWhatsapp?> ObterPorPhoneNumberIdAsync(string phoneNumberId);
        /// <summary>Canal do numero proprio dono desta chave de webhook (/wa/webhook/{chave}), em qualquer status.</summary>
        Task<CanalWhatsapp?> ObterPorWebhookChaveAsync(string chave);
        /// <summary>Grava os dados do numero proprio (conta, app, segredos cifrados, chave e estado do webhook).</summary>
        Task GravarProprioAsync(CanalWhatsapp canal);
        /// <summary>Muda so a situacao do webhook. <paramref name="registradoEm"/> nulo mantem a data atual.</summary>
        Task DefinirWebhookAsync(Guid canalId, string estado, string? erro, DateTime? registradoEm);
        /// <summary>Primeiro numero em uso da loja (ativo ou ainda configurando), o mais antigo.</summary>
        Task<CanalWhatsapp?> ObterPrimeiroUsavelAsync(Guid estabelecimentoId);
        /// <summary>Numero que atende o servico na loja (para montar o link wa.me e enviar), o mais antigo ativo.</summary>
        Task<CanalWhatsapp?> ObterParaServicoAsync(Guid estabelecimentoId, string servicoCodigo);
        /// <summary>O numero central de testes (no maximo um), esteja ele onde estiver.</summary>
        Task<CanalWhatsapp?> ObterCentralAsync();
        /// <summary>Marca este canal como o central e desmarca o anterior, na mesma transacao.</summary>
        Task DefinirCentralAsync(Guid canalId);

        // ---- numeros de teste (varios; "central" = principal). Implementacao padrao so para nao quebrar fakes antigos. ----
        /// <summary>Todos os numeros de teste, o principal primeiro.</summary>
        Task<IReadOnlyList<CanalWhatsapp>> ListarTesteAsync() => throw new NotSupportedException();
        /// <summary>Numero de teste que serve de fallback: o principal se estiver em uso; senao o mais antigo em uso (nao inativo).</summary>
        Task<CanalWhatsapp?> ObterTesteUtilizavelAsync() => throw new NotSupportedException();
        /// <summary>Aplica a alteracao do numero de teste numa unica transacao (destino, servicos, principal, campos e auditoria).</summary>
        /// <exception cref="CanalConflitoException">Numero ou ID da Meta ja pertence a outro canal.</exception>
        Task AplicarTesteAsync(AlteracaoTeste alteracao) => throw new NotSupportedException();

        /// <exception cref="CanalConflitoException">O numero ou o ID da Meta ja existe (em qualquer loja).</exception>
        Task CriarAsync(CanalWhatsapp canal, IReadOnlyCollection<string> servicos);
        /// <exception cref="CanalConflitoException">O novo numero ou ID da Meta ja pertence a outro canal.</exception>
        Task AtualizarDadosAsync(CanalWhatsapp canal);
        Task AtualizarModoAsync(Guid canalId, string modo);
        Task AtualizarConfigAsync(Guid canalId, string configJson);
        Task DefinirServicosAsync(Guid canalId, IReadOnlyCollection<string> servicos);
        /// <summary>Passa o numero para outra loja: zera os servicos e volta para "configurando".</summary>
        Task MoverAsync(Guid canalId, Guid destinoEstabelecimentoId);
        Task RemoverAsync(Guid canalId);
        Task RegistrarAuditoriaAsync(Guid? canalId, string acao, Guid? origem, Guid? destino, int? usuarioId, string? detalheJson);
        Task MarcarRecebimentoAsync(Guid canalId);
        Task MarcarEnvioOkAsync(Guid canalId);
        Task MarcarErroAsync(Guid canalId, string erro, bool desativar);
        Task MarcarVerificadoAsync(Guid canalId, bool ok, string? erro);

        // ---- origem autorizado (Embedded Signup) ----
        /// <summary>
        /// Grava o canal como autorizado: origem, WABA, app integrador, autorizacao, coexistencia, estados de registro/webhook e status.
        /// Limpa os segredos do numero proprio (token, app secret, verify token, chave de URL), que deixam de valer neste canal.
        /// </summary>
        /// <exception cref="CanalConflitoException">O numero ou o ID da Meta ja pertence a outro canal.</exception>
        Task GravarAutorizadoAsync(CanalWhatsapp canal);
        /// <summary>
        /// Desconecta sem apagar: status inativo e data, mantendo o id (conversas, modelos e auditoria continuam ligados). Apaga o token e o
        /// app secret do numero proprio (reconectar pede de novo); mantem a URL e o verify token do webhook.
        /// </summary>
        Task DesativarAsync(Guid canalId);
        /// <summary>Canais nao inativos que usam esta WABA, de qualquer loja e origem, menos <paramref name="excetoCanal"/>.</summary>
        Task<int> ContarCanaisDaWabaAsync(string wabaId, Guid excetoCanal);
    }

    public sealed class SqlCanalRepository : ICanalRepository
    {
        private const string Colunas = @"
       id AS Id, id_estabelecimento AS IdEstabelecimento, phone_number_id AS PhoneNumberId, numero_e164 AS NumeroE164,
       nome AS Nome, token_cifrado AS TokenCifrado, central AS Central, teste AS Teste, finalidade_teste AS FinalidadeTeste, status AS Status, modo_atendimento AS ModoAtendimento,
       config::text AS ConfigJson, verificado_em AS VerificadoEm, ultimo_recebimento_em AS UltimoRecebimentoEm,
       ultimo_envio_ok_em AS UltimoEnvioOkEm, ultimo_erro AS UltimoErro, ultimo_erro_em AS UltimoErroEm,
       origem AS Origem, waba_id AS WabaId, app_id AS AppId, app_secret_cifrado AS AppSecretCifrado, webhook_chave AS WebhookChave,
       verify_token_cifrado AS VerifyTokenCifrado, webhook_estado AS WebhookEstado, webhook_erro AS WebhookErro,
       webhook_registrado_em AS WebhookRegistradoEm,
       id_autorizacao_meta AS IdAutorizacaoMeta, coexistencia AS Coexistencia, registro_estado AS RegistroEstado,
       registro_pin_cifrado AS RegistroPinCifrado, registro_tentativas AS RegistroTentativas, registro_tentado_em AS RegistroTentadoEm,
       estado_meta AS EstadoMeta, inscricao_waba_em AS InscricaoWabaEm, coexistencia_sincronizada_em AS CoexistenciaSincronizadaEm,
       desconectado_em AS DesconectadoEm,
       (SELECT a.token_cifrado FROM whatsapp_autorizacao_meta a
         WHERE a.id = canal_whatsapp.id_autorizacao_meta AND a.estado = 'ativa'
           AND (a.token_expira_em IS NULL OR a.token_expira_em > NOW())) AS TokenAutorizacaoCifrado,
       (SELECT a.estado FROM whatsapp_autorizacao_meta a WHERE a.id = canal_whatsapp.id_autorizacao_meta) AS AutorizacaoEstado";

        private readonly string _connectionString;

        public SqlCanalRepository(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? configuration["ConnectionStrings:DefaultConnection"]
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' nao encontrada.");
        }

        public async Task<IReadOnlyList<CanalWhatsapp>> ListarPorLojaAsync(Guid estabelecimentoId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            var canais = (await connection.QueryAsync<CanalWhatsapp>(
                $"SELECT {Colunas} FROM canal_whatsapp WHERE id_estabelecimento = @Id ORDER BY created_at_utc, numero_e164;",
                new { Id = estabelecimentoId })).ToList();
            await PreencherServicosAsync(connection, canais);
            return canais;
        }

        public async Task<CanalWhatsapp?> ObterAsync(Guid canalId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection, "WHERE id = @Id", new { Id = canalId });
        }

        public async Task<CanalWhatsapp?> ObterAtivoPorPhoneNumberIdAsync(string phoneNumberId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection, "WHERE phone_number_id = @Id AND status <> 'inativo'", new { Id = phoneNumberId.Trim() });
        }

        public async Task<CanalWhatsapp?> ObterPorNumeroAsync(string digitos)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            // Com e sem o 9 do celular brasileiro: a Meta manda o telefone de uma forma e o cadastro pode ter a outra.
            var numeros = AtendimentoRegras.VariantesDoNumero(digitos).Select(d => "+" + d).ToArray();
            return await ObterUmAsync(connection, "WHERE numero_e164 = ANY(@Numeros) ORDER BY (numero_e164 = @Exato) DESC", new { Numeros = numeros, Exato = "+" + digitos });
        }

        public async Task<CanalWhatsapp?> ObterPorPhoneNumberIdAsync(string phoneNumberId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection, "WHERE phone_number_id = @Id", new { Id = phoneNumberId.Trim() });
        }

        public async Task<CanalWhatsapp?> ObterPorWebhookChaveAsync(string chave)
        {
            if (string.IsNullOrWhiteSpace(chave) || chave.Length > 200) return null;

            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection, "WHERE webhook_chave = @Chave", new { Chave = chave });
        }

        public async Task GravarProprioAsync(CanalWhatsapp canal)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET origem = @Origem, waba_id = @WabaId, app_id = @AppId, app_secret_cifrado = @AppSecretCifrado, webhook_chave = @WebhookChave,
       verify_token_cifrado = @VerifyTokenCifrado, webhook_estado = @WebhookEstado, webhook_erro = @WebhookErro,
       webhook_registrado_em = @WebhookRegistradoEm, updated_at_utc = NOW()
 WHERE id = @Id;", canal);
        }

        public async Task DefinirWebhookAsync(Guid canalId, string estado, string? erro, DateTime? registradoEm)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET webhook_estado = @Estado, webhook_erro = @Erro, webhook_registrado_em = COALESCE(@RegistradoEm, webhook_registrado_em),
       updated_at_utc = NOW()
 WHERE id = @Id AND origem IN ('proprio', 'autorizado');", new { Id = canalId, Estado = estado, Erro = erro, RegistradoEm = registradoEm });
        }

        public async Task GravarAutorizadoAsync(CanalWhatsapp canal)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            try
            {
                await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET origem = 'autorizado', phone_number_id = @PhoneNumberId, numero_e164 = @NumeroE164, nome = @Nome, waba_id = @WabaId, app_id = @AppId,
       id_autorizacao_meta = @IdAutorizacaoMeta, coexistencia = @Coexistencia, registro_estado = @RegistroEstado,
       registro_pin_cifrado = @RegistroPinCifrado, registro_tentativas = @RegistroTentativas, registro_tentado_em = @RegistroTentadoEm,
       estado_meta = @EstadoMeta, inscricao_waba_em = @InscricaoWabaEm, coexistencia_sincronizada_em = @CoexistenciaSincronizadaEm,
       webhook_estado = @WebhookEstado, webhook_erro = @WebhookErro, webhook_registrado_em = @WebhookRegistradoEm,
       status = @Status, ultimo_erro = @UltimoErro, ultimo_erro_em = CASE WHEN @UltimoErro IS NULL THEN NULL ELSE NOW() END,
       desconectado_em = NULL, central = FALSE, teste = FALSE,
       token_cifrado = NULL, app_secret_cifrado = NULL, verify_token_cifrado = NULL, webhook_chave = NULL,
       updated_at_utc = NOW()
 WHERE id = @Id;", canal);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw Conflito(ex);
            }
        }

        public async Task DesativarAsync(Guid canalId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   -- Os segredos do numero proprio deixam de valer (reconectar pede os dados de novo); a URL do webhook e mantida.
   SET status = 'inativo', desconectado_em = NOW(), central = FALSE, token_cifrado = NULL, app_secret_cifrado = NULL, updated_at_utc = NOW()
 WHERE id = @Id;", new { Id = canalId });
        }

        public async Task<int> ContarCanaisDaWabaAsync(string wabaId, Guid excetoCanal)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM canal_whatsapp WHERE waba_id = @Waba AND id <> @Canal AND status <> 'inativo';",
                new { Waba = wabaId, Canal = excetoCanal });
        }

        public async Task<CanalWhatsapp?> ObterPrimeiroUsavelAsync(Guid estabelecimentoId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection,
                "WHERE id_estabelecimento = @Loja AND status IN ('ativo', 'configurando') ORDER BY created_at_utc",
                new { Loja = estabelecimentoId });
        }

        public async Task<CanalWhatsapp?> ObterParaServicoAsync(Guid estabelecimentoId, string servicoCodigo)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection,
                @"WHERE id_estabelecimento = @Loja AND status IN ('ativo', 'configurando')
                    AND EXISTS (SELECT 1 FROM canal_servico cs WHERE cs.id_canal = canal_whatsapp.id AND cs.servico_codigo = @Servico)
                  ORDER BY created_at_utc",
                new { Loja = estabelecimentoId, Servico = servicoCodigo });
        }

        public async Task<CanalWhatsapp?> ObterCentralAsync()
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection, "WHERE central", new { });
        }

        public async Task DefinirCentralAsync(Guid canalId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var tx = await connection.BeginTransactionAsync();
            // O principal anterior continua sendo numero de teste (com destino, token e historico); so deixa de ser o principal.
            await connection.ExecuteAsync("UPDATE canal_whatsapp SET central = FALSE, updated_at_utc = NOW() WHERE central AND id <> @Id;", new { Id = canalId }, tx);
            await connection.ExecuteAsync(
                "UPDATE canal_whatsapp SET central = TRUE, teste = TRUE, origem = 'central', updated_at_utc = NOW() WHERE id = @Id;", new { Id = canalId }, tx);
            await tx.CommitAsync();
        }

        public async Task<IReadOnlyList<CanalWhatsapp>> ListarTesteAsync()
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            var canais = (await connection.QueryAsync<CanalWhatsapp>($"SELECT {Colunas} FROM canal_whatsapp WHERE teste ORDER BY central DESC, created_at_utc;")).ToList();
            foreach (var c in canais)
            {
                c.Servicos = (await connection.QueryAsync<string>("SELECT servico_codigo FROM canal_servico WHERE id_canal = @Id ORDER BY servico_codigo;", new { c.Id })).ToList();
            }

            return canais;
        }

        public async Task<CanalWhatsapp?> ObterTesteUtilizavelAsync()
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            return await ObterUmAsync(connection, "WHERE teste AND status <> 'inativo' ORDER BY central DESC, created_at_utc", new { });
        }

        public async Task AplicarTesteAsync(AlteracaoTeste a)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var tx = await connection.BeginTransactionAsync();
            try
            {
                var origem = await connection.ExecuteScalarAsync<Guid?>(
                        "SELECT id_estabelecimento FROM canal_whatsapp WHERE id = @Id AND teste FOR UPDATE;", new { Id = a.CanalId }, tx)
                    ?? throw new KeyNotFoundException("Numero de teste nao encontrado.");
                var moveu = a.Destino.HasValue && a.Destino.Value != origem;

                if (a.Principal == true)
                {
                    await connection.ExecuteAsync("UPDATE canal_whatsapp SET central = FALSE, updated_at_utc = NOW() WHERE central AND id <> @Id;", new { Id = a.CanalId }, tx);
                }

                if (moveu)
                {
                    await connection.ExecuteAsync("DELETE FROM canal_servico WHERE id_canal = @Id;", new { Id = a.CanalId }, tx);
                    if (a.Servicos != null) await GravarServicosAsync(connection, tx, a.CanalId, a.Servicos);
                }

                await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET id_estabelecimento = COALESCE(@Destino, id_estabelecimento),
       nome = COALESCE(@Nome, nome),
       finalidade_teste = COALESCE(@Finalidade, finalidade_teste),
       central = COALESCE(@Principal, central),
       token_cifrado = COALESCE(@Token, token_cifrado),
       phone_number_id = COALESCE(@PhoneNumberId, phone_number_id),
       numero_e164 = COALESCE(@NumeroE164, numero_e164),
       status = CASE WHEN @Moveu OR @Token IS NOT NULL OR @Identidade THEN COALESCE(@Status, 'configurando') ELSE COALESCE(@Status, status) END,
       verificado_em = CASE WHEN @Moveu OR @Token IS NOT NULL OR @Identidade THEN NULL ELSE verificado_em END,
       ultimo_erro = CASE WHEN @Identidade THEN NULL ELSE ultimo_erro END,
       ultimo_erro_em = CASE WHEN @Identidade THEN NULL ELSE ultimo_erro_em END,
       updated_at_utc = NOW()
 WHERE id = @Id;",
                    new { Id = a.CanalId, a.Destino, a.Nome, a.Finalidade, a.Principal, Token = a.TokenCifrado, Moveu = moveu, a.Status,
                        a.PhoneNumberId, a.NumeroE164, Identidade = a.PhoneNumberId != null || a.NumeroE164 != null }, tx);

                await connection.ExecuteAsync(@"
INSERT INTO canal_whatsapp_auditoria (id_canal, acao, id_estabelecimento_origem, id_estabelecimento_destino, usuario_id, detalhe)
VALUES (@Canal, @Acao, @Origem, @Destino, @Usuario, CAST(@Detalhe AS jsonb));",
                    new { Canal = a.CanalId, a.Acao, Origem = origem, Destino = a.Destino ?? origem, Usuario = (int?)a.UsuarioId, Detalhe = a.DetalheJson }, tx);
                await tx.CommitAsync();
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw Conflito(ex);
            }
        }

        public async Task CriarAsync(CanalWhatsapp canal, IReadOnlyCollection<string> servicos)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var tx = await connection.BeginTransactionAsync();
            try
            {
                await connection.ExecuteAsync(@"
INSERT INTO canal_whatsapp (id, id_estabelecimento, phone_number_id, numero_e164, nome, token_cifrado, central, teste, finalidade_teste, status, modo_atendimento, config,
                            origem, waba_id, app_id, app_secret_cifrado, webhook_chave, verify_token_cifrado, webhook_estado, webhook_erro, webhook_registrado_em,
                            id_autorizacao_meta, coexistencia, registro_estado, registro_pin_cifrado, registro_tentativas, registro_tentado_em,
                            estado_meta, inscricao_waba_em, coexistencia_sincronizada_em)
VALUES (@Id, @IdEstabelecimento, @PhoneNumberId, @NumeroE164, @Nome, @TokenCifrado, @Central, @Teste, @FinalidadeTeste, @Status, @ModoAtendimento, CAST(@ConfigJson AS jsonb),
        @Origem, @WabaId, @AppId, @AppSecretCifrado, @WebhookChave, @VerifyTokenCifrado, @WebhookEstado, @WebhookErro, @WebhookRegistradoEm,
        @IdAutorizacaoMeta, @Coexistencia, @RegistroEstado, @RegistroPinCifrado, @RegistroTentativas, @RegistroTentadoEm,
        @EstadoMeta, @InscricaoWabaEm, @CoexistenciaSincronizadaEm);",
                    canal, tx);
                await GravarServicosAsync(connection, tx, canal.Id, servicos);
                await tx.CommitAsync();
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw Conflito(ex);
            }
        }

        public async Task AtualizarDadosAsync(CanalWhatsapp canal)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            try
            {
                await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET phone_number_id = @PhoneNumberId, numero_e164 = @NumeroE164, nome = @Nome, token_cifrado = @TokenCifrado,
       status = @Status, ultimo_erro = @UltimoErro,
       desconectado_em = CASE WHEN @Status = 'inativo' THEN desconectado_em ELSE NULL END, updated_at_utc = NOW()
 WHERE id = @Id;", canal);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw Conflito(ex);
            }
        }

        public async Task AtualizarModoAsync(Guid canalId, string modo)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(
                "UPDATE canal_whatsapp SET modo_atendimento = @Modo, updated_at_utc = NOW() WHERE id = @Id;",
                new { Id = canalId, Modo = modo });
        }

        public async Task AtualizarConfigAsync(Guid canalId, string configJson)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(
                "UPDATE canal_whatsapp SET config = CAST(@Config AS jsonb), updated_at_utc = NOW() WHERE id = @Id;",
                new { Id = canalId, Config = configJson });
        }

        public async Task DefinirServicosAsync(Guid canalId, IReadOnlyCollection<string> servicos)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var tx = await connection.BeginTransactionAsync();
            await connection.ExecuteAsync("DELETE FROM canal_servico WHERE id_canal = @Id;", new { Id = canalId }, tx);
            await GravarServicosAsync(connection, tx, canalId, servicos);
            await tx.CommitAsync();
        }

        public async Task MoverAsync(Guid canalId, Guid destinoEstabelecimentoId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var tx = await connection.BeginTransactionAsync();
            await connection.ExecuteAsync("DELETE FROM canal_servico WHERE id_canal = @Id;", new { Id = canalId }, tx);
            await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET id_estabelecimento = @Destino, status = 'configurando', verificado_em = NULL, updated_at_utc = NOW()
 WHERE id = @Id;", new { Id = canalId, Destino = destinoEstabelecimentoId }, tx);
            await tx.CommitAsync();
        }

        public async Task RemoverAsync(Guid canalId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync("DELETE FROM canal_whatsapp WHERE id = @Id;", new { Id = canalId });
        }

        public async Task RegistrarAuditoriaAsync(Guid? canalId, string acao, Guid? origem, Guid? destino, int? usuarioId, string? detalheJson)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(@"
INSERT INTO canal_whatsapp_auditoria (id_canal, acao, id_estabelecimento_origem, id_estabelecimento_destino, usuario_id, detalhe)
VALUES (@Canal, @Acao, @Origem, @Destino, @Usuario, CAST(@Detalhe AS jsonb));",
                new { Canal = canalId, Acao = acao, Origem = origem, Destino = destino, Usuario = usuarioId, Detalhe = detalheJson });
        }

        public async Task MarcarRecebimentoAsync(Guid canalId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            // Numero proprio/autorizado: a primeira mensagem de verdade e o que prova a conexao (configurando -> ativo; webhook -> recebendo).
            // Espelha WebhookEstado.AoReceber / StatusCanal.
            await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET ultimo_recebimento_em = NOW(),
       webhook_estado = CASE WHEN origem IN ('proprio', 'autorizado') THEN 'recebendo' ELSE webhook_estado END,
       webhook_erro = CASE WHEN origem IN ('proprio', 'autorizado') THEN NULL ELSE webhook_erro END,
       status = CASE WHEN origem IN ('proprio', 'autorizado') AND status = 'configurando' THEN 'ativo' ELSE status END
 WHERE id = @Id;", new { Id = canalId });
        }

        public async Task MarcarEnvioOkAsync(Guid canalId)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(
                "UPDATE canal_whatsapp SET ultimo_envio_ok_em = NOW(), ultimo_erro = NULL, ultimo_erro_em = NULL WHERE id = @Id;",
                new { Id = canalId });
        }

        public async Task MarcarErroAsync(Guid canalId, string erro, bool desativar)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   SET ultimo_erro = @Erro, ultimo_erro_em = NOW(), status = CASE WHEN @Desativar THEN 'erro' ELSE status END
 WHERE id = @Id;", new { Id = canalId, Erro = erro.Length > 500 ? erro[..500] : erro, Desativar = desativar });
        }

        public async Task MarcarVerificadoAsync(Guid canalId, bool ok, string? erro)
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.ExecuteAsync(@"
UPDATE canal_whatsapp
   -- Numero proprio so fica ativo quando chegar uma mensagem de verdade; o GET na Meta so prova que o ID e o token servem.
   SET status = CASE WHEN NOT @Ok THEN 'erro'
                     WHEN origem = 'proprio' AND ultimo_recebimento_em IS NULL THEN 'configurando'
                     -- Autorizado: quem decide 'ativo' e a ativacao (numero registrado + app inscrito); desconectado continua desconectado.
                     WHEN origem = 'autorizado' AND status IN ('configurando', 'inativo') THEN status
                     ELSE 'ativo' END,
       verificado_em = CASE WHEN @Ok THEN NOW() ELSE verificado_em END,
       ultimo_erro = CASE WHEN @Ok THEN NULL ELSE @Erro END,
       ultimo_erro_em = CASE WHEN @Ok THEN NULL ELSE NOW() END,
       updated_at_utc = NOW()
 WHERE id = @Id;", new { Id = canalId, Ok = ok, Erro = erro });
        }

        private static async Task<CanalWhatsapp?> ObterUmAsync(NpgsqlConnection connection, string filtro, object parametros)
        {
            var canal = await connection.QueryFirstOrDefaultAsync<CanalWhatsapp>(
                $"SELECT {Colunas} FROM canal_whatsapp {filtro} LIMIT 1;", parametros);
            if (canal != null) await PreencherServicosAsync(connection, new List<CanalWhatsapp> { canal });
            return canal;
        }

        private static async Task PreencherServicosAsync(NpgsqlConnection connection, List<CanalWhatsapp> canais)
        {
            if (canais.Count == 0) return;

            var linhas = await connection.QueryAsync<(Guid IdCanal, string Servico)>(
                "SELECT id_canal AS IdCanal, servico_codigo AS Servico FROM canal_servico WHERE id_canal = ANY(@Ids) ORDER BY servico_codigo;",
                new { Ids = canais.Select(c => c.Id).ToArray() });
            var porCanal = linhas.GroupBy(l => l.IdCanal).ToDictionary(g => g.Key, g => g.Select(l => l.Servico).ToList());
            foreach (var canal in canais)
            {
                canal.Servicos = porCanal.TryGetValue(canal.Id, out var lista) ? lista : new List<string>();
            }
        }

        private static Task GravarServicosAsync(NpgsqlConnection connection, NpgsqlTransaction tx, Guid canalId, IReadOnlyCollection<string> servicos) =>
            servicos.Count == 0
                ? Task.CompletedTask
                : connection.ExecuteAsync(
                    "INSERT INTO canal_servico (id_canal, servico_codigo) SELECT @Id, s FROM unnest(@Servicos::text[]) AS s ON CONFLICT DO NOTHING;",
                    new { Id = canalId, Servicos = servicos.ToArray() }, tx);

        private static CanalConflitoException Conflito(PostgresException ex) => ex.ConstraintName switch
        {
            "ux_canal_whatsapp_numero" => new CanalConflitoException("numero",
                "Este numero de WhatsApp ja esta cadastrado. Um numero pertence a uma loja so: use \"mover numero\" para troca-lo de loja."),
            "ux_canal_whatsapp_phone_number_id" => new CanalConflitoException("phoneNumberId",
                "Este Phone Number ID da Meta ja esta cadastrado. Um numero pertence a uma loja so: use \"mover numero\" para troca-lo de loja."),
            _ => new CanalConflitoException("canal", "Ja existe um canal com estes dados.")
        };
    }
}
