using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using APIBack.DTOs.Auth;
using APIBack.Model.Auth;
using APIBack.Model.Gestao;
using APIBack.Options;
using APIBack.Repository.Interface;
using APIBack.Security;
using APIBack.Service.Interface;
using Dapper;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.Service
{
    public class AuthService : IAuthService
    {
        private readonly string _connectionString;
        private readonly IConfiguration _configuration;
        private readonly IJwtService _jwtService;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _memoryCache;
        private readonly GoogleOAuthOptions _googleOAuthOptions;
        private readonly TimeSpan _oauthStateLifetime;
        private readonly ILogger<AuthService> _logger;
        private readonly IOperationalSessionRepository _operationalSessionRepository;
        private readonly IAuthDecisionCache? _authDecisionCache;
        private readonly bool _deliveryTrackingEnabled;
        private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);
        private const string GoogleProvider = "google";
        private const string GoogleAuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        private const string GoogleTokenEndpoint = "https://oauth2.googleapis.com/token";
        private const string GoogleUserInfoEndpoint = "https://www.googleapis.com/oauth2/v3/userinfo";
        private const string StateCachePrefix = "oauth:google:";
        private static readonly string[] DefaultGoogleScopes = { "openid", "profile", "email" };
        private static bool _empresaOperacionalSchemaEnsured;

        public AuthService(
            IConfiguration configuration,
            IJwtService jwtService,
            IHttpClientFactory httpClientFactory,
            IMemoryCache memoryCache,
            IOptions<GoogleOAuthOptions> googleOAuthOptions,
            IOptions<DeliveryTrackingOptions> deliveryTrackingOptions,
            ILogger<AuthService> logger,
            IOperationalSessionRepository operationalSessionRepository, IAuthDecisionCache? authDecisionCache = null)
        {
            _authDecisionCache = authDecisionCache;
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _jwtService = jwtService ?? throw new ArgumentNullException(nameof(jwtService));
            _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
            _memoryCache = memoryCache ?? throw new ArgumentNullException(nameof(memoryCache));
            _googleOAuthOptions = googleOAuthOptions?.Value ?? new GoogleOAuthOptions();
            if (_googleOAuthOptions.Scopes == null || _googleOAuthOptions.Scopes.Count == 0)
            {
                _googleOAuthOptions.Scopes = new List<string>(DefaultGoogleScopes);
            }

            _googleOAuthOptions.AllowedPostLoginRedirects ??= new List<string>();
            var ttlMinutes = _googleOAuthOptions.StateTtlMinutes <= 0 ? 5 : _googleOAuthOptions.StateTtlMinutes;
            _oauthStateLifetime = TimeSpan.FromMinutes(ttlMinutes);
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _operationalSessionRepository = operationalSessionRepository
                ?? throw new ArgumentNullException(nameof(operationalSessionRepository));
            _deliveryTrackingEnabled = deliveryTrackingOptions?.Value?.Enabled == true;
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                               ?? configuration["ConnectionStrings:DefaultConnection"]
                               ?? throw new InvalidOperationException("Connection string 'DefaultConnection' n\u00e3o encontrada.");
            EnsureEmpresaOperacionalSchema();
        }

        public async Task<TokenResponse> LoginAsync(LoginRequest request)
        {
            await using var connection = new NpgsqlConnection(_connectionString);

            const string sqlUsuario = @"
SELECT id,
       nome,
       email,
       senha,
       is_super_admin,
       ultimo_estabelecimento_acessado,
       provider,
       provider_id,
       deleted_at
  FROM usuario
 WHERE LOWER(email) = LOWER(@Email)
   AND deleted_at IS NULL";

            var usuario = await connection.QueryFirstOrDefaultAsync<UsuarioDb>(sqlUsuario, new { request.Email });

            if (usuario == null)
            {
                throw new UnauthorizedAccessException("Usuário ou senha inválidos.");
            }

            if (string.IsNullOrWhiteSpace(usuario.Senha) ||
                !PasswordSecurity.Verify(request.Senha, usuario.Senha))
            {
                throw new UnauthorizedAccessException("Usuário ou senha inválidos.");
            }

            if (!PasswordSecurity.IsHash(usuario.Senha))
            {
                usuario.Senha = PasswordSecurity.Hash(request.Senha);
                await AtualizarSenhaUsuarioAsync(connection, usuario.Id, usuario.Senha);
            }

            // O acesso à conta do app não depende de vínculo. A loja é selecionada
            // depois do login, somente entre os vínculos aprovados do motoboy.
            var isMotoboyApp = string.Equals(request.ClientApp, "motoboy", StringComparison.Ordinal);
            // App da equipe (Mesas): login neutro, sem loja e sem sessão de motoboy. A loja e o modo vêm depois
            // (GET /api/me/funcoes e POST /api/auth/definir-estabelecimento).
            var isEquipeApp = string.Equals(request.ClientApp, "equipe", StringComparison.Ordinal);
            var estabelecimentoId = isMotoboyApp || isEquipeApp ? null : await ResolverEstabelecimentoParaTokenAsync(connection, usuario);
            Guid? loginSessionId = null;
            if (isMotoboyApp)
                loginSessionId = await MotoboyLoginSessions.BeginAsync(connection, usuario.Id, request,
                    OperationalAvailability.UntilExplicitEnd.UtcDateTime, _operationalSessionRepository, _authDecisionCache);
            var response = await BuildTokenResponseAsync(connection, usuario, estabelecimentoId, loginSessionId);
            await PersistRefreshTokenAsync(connection, usuario.Id, response.RefreshToken, null, null, loginSessionId);
            return response;
        }

        // A selecao de estabelecimento tambem devolve um refresh token. Reutilizar
        // a persistencia do login evita entregar uma credencial que nao existe no banco.
        public Task<string> IssueRefreshTokenAsync(int userId) => IssueRefreshTokenAsync(userId, null);

        public async Task<string> IssueRefreshTokenAsync(int userId, Guid? loginSessionId)
        {
            if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
            var refreshToken = _jwtService.GenerateRefreshToken();
            await using var connection = new NpgsqlConnection(_connectionString);
            if (loginSessionId.HasValue && !await MotoboyLoginSessions.IsActiveAsync(connection, userId, loginSessionId.Value))
                throw new UnauthorizedAccessException("Esta sessão foi encerrada em outro aparelho.");
            await PersistRefreshTokenAsync(connection, userId, refreshToken, null, null, loginSessionId);
            return refreshToken;
        }

        public async Task<TokenResponse> RefreshTokenAsync(
            RefreshTokenRequest request,
            string? ipAddress,
            string? userAgent)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                throw new UnauthorizedAccessException("Refresh token inválido.");
            }

            var rawRefreshToken = request.RefreshToken.Trim();
            var refreshTokenHash = HashRefreshToken(rawRefreshToken);

            await using var connection = new NpgsqlConnection(_connectionString);
            var tokenAtual = await ObterRefreshTokenAsync(connection, refreshTokenHash);

            if (tokenAtual == null)
            {
                throw new UnauthorizedAccessException("Refresh token inválido.");
            }

            if (tokenAtual.MotoboyLoginSessionId.HasValue &&
                !await MotoboyLoginSessions.IsActiveAsync(connection, tokenAtual.UserId, tokenAtual.MotoboyLoginSessionId.Value))
                throw new UnauthorizedAccessException("Esta sessão foi encerrada em outro aparelho.");

            // Tolerancia de rotacao: duas abas (ou uma repeticao apos timeout, comum quando a API acorda
            // do repouso) apresentam o mesmo token quase junto. Um token trocado ha instantes ainda vale
            // uma vez; passou da janela, ou foi revogado por outro motivo (logout), e recusado.
            var rotatedRecently = tokenAtual.RevokedAt.HasValue
                && string.Equals(tokenAtual.ReasonRevoked, "rotated", StringComparison.Ordinal)
                && tokenAtual.RevokedAt.Value.ToUniversalTime() > DateTime.UtcNow - RefreshRotationGrace;
            if (tokenAtual.RevokedAt.HasValue && !rotatedRecently)
            {
                throw new UnauthorizedAccessException("Refresh token já foi revogado.");
            }

            if (tokenAtual.ExpiresAt <= DateTime.UtcNow)
            {
                await RevokeRefreshTokenAsync(connection, tokenAtual.Id, ipAddress, null, "expired");
                throw new UnauthorizedAccessException("Refresh token expirado.");
            }

            var usuario = await ObterUsuarioPorIdAsync(connection, tokenAtual.UserId);
            if (usuario == null || usuario.DeletedAt.HasValue)
            {
                await RevokeRefreshTokenAsync(connection, tokenAtual.Id, ipAddress, null, "user_not_found");
                throw new UnauthorizedAccessException("Usuário não encontrado para refresh token.");
            }

            var estabelecimentoId = await ResolverEstabelecimentoParaTokenAsync(
                connection, usuario, tokenAtual.MotoboyLoginSessionId.HasValue);

            var response = await BuildTokenResponseAsync(connection, usuario, estabelecimentoId, tokenAtual.MotoboyLoginSessionId);
            var newRefreshTokenHash = HashRefreshToken(response.RefreshToken);
            var novoRefreshTokenId = await PersistRefreshTokenAsync(connection, usuario.Id, response.RefreshToken, ipAddress, userAgent, tokenAtual.MotoboyLoginSessionId);

            // Na janela de tolerancia o token antigo ja esta revogado: a sessao nova segue independente.
            var rotacaoConcluida = rotatedRecently || await RevokeRefreshTokenAsync(
                connection,
                tokenAtual.Id,
                ipAddress,
                newRefreshTokenHash,
                "rotated");

            if (!rotacaoConcluida)
            {
                await RevokeRefreshTokenAsync(connection, novoRefreshTokenId, ipAddress, null, "rotation_conflict_cleanup");
                throw new UnauthorizedAccessException("Não foi possível concluir a rotação do refresh token.");
            }

            return response;
        }

        public async Task LogoutAsync(int userId, LogoutRequest request, string? ipAddress, string? userAgent)
        {
            if (userId <= 0)
            {
                throw new UnauthorizedAccessException("Usuário inválido.");
            }

            request ??= new LogoutRequest();
            _logger.LogInformation("Logout solicitado para usuário {UserId}. LogoutAll={LogoutAll} UserAgent={UserAgent}",
                userId, request.LogoutFromAllDevices, userAgent);

            await using var connection = new NpgsqlConnection(_connectionString);

            if (request.LogoutFromAllDevices || string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                await connection.ExecuteAsync("UPDATE motoboy_login_sessions SET revoked_at_utc=NOW(),revoke_reason='logout' WHERE id_usuario=@UserId AND revoked_at_utc IS NULL", new { UserId = userId });
                _authDecisionCache?.InvalidateUser(userId);
                await RevokeAllRefreshTokensAsync(connection, userId, ipAddress, "logout");
                if (_deliveryTrackingEnabled)
                {
                    await _operationalSessionRepository.EndActiveMobileSessionsForUserAsync(userId, "logout");
                }
                return;
            }

            var refreshTokenHash = HashRefreshToken(request.RefreshToken.Trim());
            var token = await ObterRefreshTokenAsync(connection, refreshTokenHash);

            if (token == null || token.UserId != userId)
            {
                return;
            }

            // Um logout atrasado do aparelho substituído não pode encerrar o turno novo.
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await connection.ExecuteAsync("SELECT id FROM usuario WHERE id=@UserId FOR UPDATE", new { UserId = userId }, transaction);
            if (token.MotoboyLoginSessionId.HasValue && !await MotoboyLoginSessions.IsActiveAsync(connection, userId, token.MotoboyLoginSessionId.Value)) return;

            await RevokeRefreshTokenAsync(connection, token.Id, ipAddress, null, "logout");
            if (token.MotoboyLoginSessionId.HasValue)
                await connection.ExecuteAsync("UPDATE motoboy_login_sessions SET revoked_at_utc=NOW(),revoke_reason='logout' WHERE session_id=@SessionId AND id_usuario=@UserId AND revoked_at_utc IS NULL", new { SessionId = token.MotoboyLoginSessionId, UserId = userId });
            if (_deliveryTrackingEnabled)
            {
                await _operationalSessionRepository.EndActiveMobileSessionsForUserAsync(userId, "logout");
            }
            await transaction.CommitAsync();
            _authDecisionCache?.InvalidateUser(userId);
        }

        public Task<OAuthAuthorizationResponse> IniciarLoginGoogleAsync(string? redirectUri)
        {
            var options = EnsureGoogleOAuthConfigurada();
            var effectiveRedirect = ResolveRedirectUri(redirectUri);
            var state = GenerateStateValue();
            var codeVerifier = GenerateCodeVerifier();
            var codeChallenge = ComputeCodeChallenge(codeVerifier);
            var scopes = options.Scopes != null && options.Scopes.Count > 0
                ? string.Join(' ', options.Scopes)
                : string.Join(' ', DefaultGoogleScopes);

            var query = new Dictionary<string, string?>
            {
                ["client_id"] = options.ClientId,
                ["redirect_uri"] = options.RedirectUri,
                ["response_type"] = "code",
                ["scope"] = scopes,
                ["state"] = state,
                ["access_type"] = string.IsNullOrWhiteSpace(options.AccessType) ? "online" : options.AccessType,
                ["include_granted_scopes"] = "true",
                ["code_challenge"] = codeChallenge,
                ["code_challenge_method"] = "S256"
            };

            if (!string.IsNullOrWhiteSpace(options.Prompt))
            {
                query["prompt"] = options.Prompt;
            }

            var authorizationUrl = QueryHelpers.AddQueryString(GoogleAuthEndpoint, query!);

            var entry = new OAuthStateCacheEntry
            {
                CodeVerifier = codeVerifier,
                RedirectUri = effectiveRedirect,
                CreatedAt = DateTimeOffset.UtcNow
            };

            _memoryCache.Set(BuildStateCacheKey(state), entry, _oauthStateLifetime);

            var response = new OAuthAuthorizationResponse
            {
                AuthorizationUrl = authorizationUrl,
                State = state,
                ExpiresAt = entry.CreatedAt.Add(_oauthStateLifetime)
            };

            return Task.FromResult(response);
        }

        public async Task<OAuthCallbackResult> ProcessarCallbackGoogleAsync(string code, string state)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("C\u00f3digo n\u00e3o informado.", nameof(code));
            }

            if (string.IsNullOrWhiteSpace(state))
            {
                throw new ArgumentException("Estado n\u00e3o informado.", nameof(state));
            }

            var options = EnsureGoogleOAuthConfigurada();
            var stateEntry = TryTakeStateEntry(state);

            if (stateEntry == null || string.IsNullOrWhiteSpace(stateEntry.CodeVerifier))
            {
                throw new InvalidOperationException("Estado OAuth inv\u00e1lido ou expirado.");
            }

            var tokenResponse = await ExchangeCodeForTokensAsync(options, code, stateEntry.CodeVerifier);
            var profile = await FetchGoogleProfileAsync(tokenResponse.AccessToken);

            await using var connection = new NpgsqlConnection(_connectionString);
            var usuario = await GarantirContaGoogleAsync(connection, profile);

            var estabelecimentoId = await ResolverEstabelecimentoParaTokenAsync(connection, usuario);

            var token = await BuildTokenResponseAsync(connection, usuario, estabelecimentoId);
            await PersistRefreshTokenAsync(connection, usuario.Id, token.RefreshToken, null, null);

            return new OAuthCallbackResult
            {
                Token = token,
                RedirectUri = stateEntry.RedirectUri
            };
        }

        public Task<string?> ConsumirRedirectGoogleAsync(string state)
        {
            if (string.IsNullOrWhiteSpace(state))
            {
                return Task.FromResult<string?>(null);
            }

            var entry = TryTakeStateEntry(state);
            return Task.FromResult(entry?.RedirectUri);
        }

        private GoogleOAuthOptions EnsureGoogleOAuthConfigurada()
        {
            if (_googleOAuthOptions == null || !_googleOAuthOptions.Enabled)
            {
                throw new InvalidOperationException("Login social com Google est\u00e1 desabilitado.");
            }

            if (string.IsNullOrWhiteSpace(_googleOAuthOptions.ClientId) ||
                string.IsNullOrWhiteSpace(_googleOAuthOptions.ClientSecret) ||
                string.IsNullOrWhiteSpace(_googleOAuthOptions.RedirectUri))
            {
                throw new InvalidOperationException("Configura\u00e7\u00f5es do Google OAuth est\u00e3o incompletas.");
            }

            if (_googleOAuthOptions.AllowedPostLoginRedirects == null ||
                _googleOAuthOptions.AllowedPostLoginRedirects.Count == 0)
            {
                throw new InvalidOperationException("Nenhum redirect permitido foi configurado para o login social.");
            }

            return _googleOAuthOptions;
        }

        private string ResolveRedirectUri(string? redirectUri)
        {
            if (!string.IsNullOrWhiteSpace(redirectUri) && IsRedirectAllowed(redirectUri))
            {
                return redirectUri;
            }

            if (!string.IsNullOrWhiteSpace(_googleOAuthOptions.DefaultPostLoginRedirect) &&
                IsRedirectAllowed(_googleOAuthOptions.DefaultPostLoginRedirect))
            {
                return _googleOAuthOptions.DefaultPostLoginRedirect!;
            }

            throw new InvalidOperationException("Redirect informado n\u00e3o \u00e9 permitido.");
        }

        private bool IsRedirectAllowed(string? redirectUri)
        {
            if (string.IsNullOrWhiteSpace(redirectUri) ||
                _googleOAuthOptions.AllowedPostLoginRedirects == null)
            {
                return false;
            }

            foreach (var allowed in _googleOAuthOptions.AllowedPostLoginRedirects)
            {
                if (string.IsNullOrWhiteSpace(allowed))
                {
                    continue;
                }

                if (redirectUri.StartsWith(allowed, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GenerateStateValue()
        {
            var random = RandomNumberGenerator.GetBytes(32);
            return Base64UrlEncode(random);
        }

        private static string GenerateCodeVerifier()
        {
            var random = RandomNumberGenerator.GetBytes(64);
            return Base64UrlEncode(random);
        }

        private static string ComputeCodeChallenge(string codeVerifier)
        {
            using var sha = SHA256.Create();
            var inputBytes = Encoding.ASCII.GetBytes(codeVerifier);
            var hash = sha.ComputeHash(inputBytes);
            return Base64UrlEncode(hash);
        }

        private static string Base64UrlEncode(byte[] input)
        {
            return Convert.ToBase64String(input)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private static string BuildStateCacheKey(string state) => $"{StateCachePrefix}{state}";

        private OAuthStateCacheEntry? TryTakeStateEntry(string state)
        {
            var cacheKey = BuildStateCacheKey(state);

            if (_memoryCache.TryGetValue<OAuthStateCacheEntry>(cacheKey, out var entry))
            {
                _memoryCache.Remove(cacheKey);
                return entry;
            }

            return null;
        }

        private async Task<GoogleTokenResponse> ExchangeCodeForTokensAsync(
            GoogleOAuthOptions options,
            string code,
            string codeVerifier)
        {
            var payload = new Dictionary<string, string?>
            {
                ["client_id"] = options.ClientId,
                ["client_secret"] = options.ClientSecret,
                ["code"] = code,
                ["redirect_uri"] = options.RedirectUri,
                ["grant_type"] = "authorization_code",
                ["code_verifier"] = codeVerifier
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, GoogleTokenEndpoint)
            {
                Content = new FormUrlEncodedContent(payload!)
            };

            var client = _httpClientFactory.CreateClient(GoogleProvider);
            var response = await client.SendAsync(request);
            var content = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Falha ao trocar c\u00f3digo do Google: {Status} - {Body}", response.StatusCode, content);
                throw new InvalidOperationException("N\u00e3o foi poss\u00edvel autenticar com o Google.");
            }

            try
            {
                var token = JsonSerializer.Deserialize<GoogleTokenResponse>(content, _jsonOptions);

                if (token == null || string.IsNullOrWhiteSpace(token.AccessToken))
                {
                    throw new InvalidOperationException("Resposta do Google n\u00e3o retornou um access token.");
                }

                return token;
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Erro ao analisar resposta de token do Google");
                throw new InvalidOperationException("Resposta do Google inv\u00e1lida.");
            }
        }

        private async Task<GoogleUserInfo> FetchGoogleProfileAsync(string accessToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, GoogleUserInfoEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            var client = _httpClientFactory.CreateClient(GoogleProvider);
            var response = await client.SendAsync(request);
            var content = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Falha ao obter perfil Google: {Status} - {Body}", response.StatusCode, content);
                throw new InvalidOperationException("N\u00e3o foi poss\u00edvel confirmar os dados da conta Google.");
            }

            try
            {
                var profile = JsonSerializer.Deserialize<GoogleUserInfo>(content, _jsonOptions)
                              ?? throw new InvalidOperationException("Perfil do Google inv\u00e1lido.");

                if (string.IsNullOrWhiteSpace(profile.Sub))
                {
                    throw new InvalidOperationException("Google n\u00e3o retornou o identificador da conta.");
                }

                if (string.IsNullOrWhiteSpace(profile.Email) || !profile.EmailVerified)
                {
                    throw new InvalidOperationException("Somente contas com e-mail Google verificado podem ser usadas.");
                }

                return profile;
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Erro ao desserializar perfil retornado pelo Google.");
                throw new InvalidOperationException("N\u00e3o foi poss\u00edvel interpretar o perfil retornado pelo Google.");
            }
        }

        private async Task<UsuarioDb> GarantirContaGoogleAsync(NpgsqlConnection connection, GoogleUserInfo profile)
        {
            const string sqlPorProvider = @"
SELECT id,
       nome,
       email,
       senha,
       is_super_admin,
       ultimo_estabelecimento_acessado,
       provider,
       provider_id,
       deleted_at
  FROM usuario
 WHERE provider = @Provider
   AND provider_id = @ProviderId
   AND deleted_at IS NULL
 LIMIT 1";

            var usuario = await connection.QueryFirstOrDefaultAsync<UsuarioDb>(sqlPorProvider, new
            {
                Provider = GoogleProvider,
                ProviderId = profile.Sub
            });

            if (usuario != null)
            {
                return usuario;
            }

            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            usuario = await connection.QueryFirstOrDefaultAsync<UsuarioDb>(
                sqlPorProvider + " FOR UPDATE",
                new { Provider = GoogleProvider, ProviderId = profile.Sub },
                transaction);

            if (usuario != null)
            {
                await transaction.CommitAsync();
                return usuario;
            }

            const string sqlPorEmail = @"
SELECT id,
       nome,
       email,
       senha,
       is_super_admin,
       ultimo_estabelecimento_acessado,
       provider,
       provider_id,
       deleted_at
  FROM usuario
 WHERE LOWER(email) = LOWER(@Email)
   AND deleted_at IS NULL
 ORDER BY id
 LIMIT 1
 FOR UPDATE";

            var usuarioPorEmail = await connection.QueryFirstOrDefaultAsync<UsuarioDb>(
                sqlPorEmail,
                new { Email = profile.Email },
                transaction);

            if (usuarioPorEmail != null)
            {
                const string sqlUpdate = @"
UPDATE usuario
   SET provider = @Provider,
       provider_id = @ProviderId,
       nome = COALESCE(@Nome, nome),
       updated_at = NOW()
 WHERE id = @UsuarioId";

                await connection.ExecuteAsync(sqlUpdate, new
                {
                    Provider = GoogleProvider,
                    ProviderId = profile.Sub,
                    Nome = profile.Name,
                    UsuarioId = usuarioPorEmail.Id
                }, transaction);

                usuarioPorEmail.Provider = GoogleProvider;
                usuarioPorEmail.ProviderId = profile.Sub;

                if (!string.IsNullOrWhiteSpace(profile.Name))
                {
                    usuarioPorEmail.Nome = profile.Name!;
                }

                await transaction.CommitAsync();
                return usuarioPorEmail;
            }

            var senha = PasswordSecurity.Hash(GenerateRandomPassword());

            const string sqlInsert = @"
INSERT INTO usuario (nome,
                     email,
                     senha,
                     is_super_admin,
                     ultimo_estabelecimento_acessado,
                     provider,
                     provider_id,
                     created_at,
                     updated_at)
VALUES (@Nome,
        @Email,
        @Senha,
        FALSE,
        NULL,
        @Provider,
        @ProviderId,
        NOW(),
        NOW())
RETURNING id";

            var novoId = await connection.ExecuteScalarAsync<int>(sqlInsert, new
            {
                Nome = profile.Name ?? profile.Email ?? "Conta Google",
                Email = profile.Email,
                Senha = senha,
                Provider = GoogleProvider,
                ProviderId = profile.Sub
            }, transaction);

            await transaction.CommitAsync();

            return new UsuarioDb
            {
                Id = novoId,
                Nome = profile.Name ?? profile.Email ?? "Conta Google",
                Email = profile.Email ?? string.Empty,
                Senha = senha,
                IsSuperAdmin = false,
                UltimoEstabelecimentoAcessado = null,
                Provider = GoogleProvider,
                ProviderId = profile.Sub,
                DeletedAt = null
            };
        }

        private static string GenerateRandomPassword()
        {
            var random = RandomNumberGenerator.GetBytes(48);
            return Base64UrlEncode(random);
        }

        private static readonly TimeSpan RefreshRotationGrace = TimeSpan.FromMinutes(2);

        private DateTime GetRefreshTokenExpirationUtc()
        {
            var jwtSection = _configuration.GetSection("Jwt");
            var refreshTokenExpirationDays = int.TryParse(jwtSection["RefreshTokenExpirationDays"], out var days)
                ? days
                : 90;

            // Janela deslizante: cada renovacao gera um token novo com o prazo cheio.
            return DateTime.UtcNow.AddDays(refreshTokenExpirationDays);
        }

        private static string HashRefreshToken(string refreshToken)
        {
            using var sha = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes(refreshToken);
            var hash = sha.ComputeHash(bytes);
            return Convert.ToHexString(hash);
        }

        private async Task<long> PersistRefreshTokenAsync(
            NpgsqlConnection connection,
            int userId,
            string rawRefreshToken,
            string? ipAddress,
            string? userAgent,
            Guid? loginSessionId = null)
        {
            var tokenHash = HashRefreshToken(rawRefreshToken);
            var expiresAt = loginSessionId.HasValue ? OperationalAvailability.UntilExplicitEnd.UtcDateTime : GetRefreshTokenExpirationUtc();

            const string sql = @"
INSERT INTO usuario_refresh_tokens (id_usuario,
                                    token_hash,
                                    expires_at,
                                    created_at,
                                    created_by_ip,
                                    user_agent,
                                    motoboy_login_session_id)
VALUES (@UserId,
        @TokenHash,
        @ExpiresAt,
        NOW(),
        @CreatedByIp,
        @UserAgent,
        @LoginSessionId)
RETURNING id";

            return await connection.ExecuteScalarAsync<long>(sql, new
            {
                UserId = userId,
                TokenHash = tokenHash,
                ExpiresAt = expiresAt,
                CreatedByIp = ipAddress,
                UserAgent = userAgent,
                LoginSessionId = loginSessionId
            });
        }

        private async Task<RefreshTokenDb?> ObterRefreshTokenAsync(NpgsqlConnection connection, string tokenHash)
        {
            const string sql = @"
SELECT id,
       id_usuario              AS UserId,
       token_hash              AS TokenHash,
       expires_at              AS ExpiresAt,
       created_at              AS CreatedAt,
       revoked_at              AS RevokedAt,
       revoked_by_ip           AS RevokedByIp,
       replaced_by_token_hash  AS ReplacedByTokenHash,
       reason_revoked          AS ReasonRevoked,
       motoboy_login_session_id AS MotoboyLoginSessionId
  FROM usuario_refresh_tokens
 WHERE token_hash = @TokenHash
 LIMIT 1";

            return await connection.QueryFirstOrDefaultAsync<RefreshTokenDb>(sql, new { TokenHash = tokenHash });
        }

        private async Task<int> RevokeAllRefreshTokensAsync(
            NpgsqlConnection connection,
            int userId,
            string? ipAddress,
            string reason)
        {
            const string sql = @"
UPDATE usuario_refresh_tokens
   SET revoked_at = NOW(),
       revoked_by_ip = @RevokedByIp,
       reason_revoked = @Reason
 WHERE id_usuario = @UserId
   AND revoked_at IS NULL";

            return await connection.ExecuteAsync(sql, new
            {
                UserId = userId,
                RevokedByIp = ipAddress,
                Reason = reason
            });
        }

        private async Task<bool> RevokeRefreshTokenAsync(
            NpgsqlConnection connection,
            long tokenId,
            string? ipAddress,
            string? replacedByTokenHash,
            string reason)
        {
            const string sql = @"
UPDATE usuario_refresh_tokens
   SET revoked_at = NOW(),
       revoked_by_ip = @RevokedByIp,
       replaced_by_token_hash = COALESCE(@ReplacedByTokenHash, replaced_by_token_hash),
       reason_revoked = @Reason
 WHERE id = @Id
   AND revoked_at IS NULL";

            var affectedRows = await connection.ExecuteAsync(sql, new
            {
                Id = tokenId,
                RevokedByIp = ipAddress,
                ReplacedByTokenHash = replacedByTokenHash,
                Reason = reason
            });

            return affectedRows > 0;
        }

        private async Task<UsuarioDb?> ObterUsuarioPorIdAsync(NpgsqlConnection connection, int userId)
        {
            const string sql = @"
SELECT id,
       nome,
       email,
       senha,
       is_super_admin,
       ultimo_estabelecimento_acessado,
       provider,
       provider_id,
       deleted_at
  FROM usuario
 WHERE id = @UserId
   AND deleted_at IS NULL";

            return await connection.QueryFirstOrDefaultAsync<UsuarioDb>(sql, new { UserId = userId });
        }

        private async Task<Guid> ObterPrimeiroEstabelecimentoDoUsuarioAsync(NpgsqlConnection connection, int userId)
        {
            var estabelecimentoId = await TentarObterPrimeiroEstabelecimentoAsync(
                connection,
                userId,
                "ORDER BY ue.data_criacao ASC");

            if (!estabelecimentoId.HasValue)
            {
                estabelecimentoId = await TentarObterPrimeiroEstabelecimentoAsync(
                    connection,
                    userId,
                    "ORDER BY ue.created_at ASC");
            }

            if (!estabelecimentoId.HasValue)
            {
                estabelecimentoId = await TentarObterPrimeiroEstabelecimentoAsync(
                    connection,
                    userId,
                    "ORDER BY ue.id ASC",
                    suppressUndefinedColumnLog: true);
            }

            if (!estabelecimentoId.HasValue)
            {
                throw new UnauthorizedAccessException(await ObterMotivoSemLojaAsync(connection, userId));
            }

            return estabelecimentoId.Value;
        }

        // O login recusado por falta de loja precisa dizer o que fazer: sem vinculo, empresa suspensa ou loja inativa.
        private static async Task<string> ObterMotivoSemLojaAsync(NpgsqlConnection connection, int userId)
        {
            var vinculo = await connection.QueryFirstOrDefaultAsync<MotivoSemLojaRow>(@"
SELECT (COALESCE(emp.ativo, TRUE) = TRUE AND COALESCE(emp.pausada, FALSE) = FALSE) AS EmpresaOk,
       (COALESCE(e.ativo, TRUE) = TRUE AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')) AS LojaOk
  FROM usuario_estabelecimentos ue
  JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
  JOIN empresas emp ON emp.id = e.id_empresa
 WHERE ue.id_usuario = @UserId AND ue.ativo = TRUE AND ue.status = 'ativo'
 ORDER BY ue.id
 LIMIT 1;", new { UserId = userId });

            if (vinculo is null)
                return "Seu acesso ainda não foi liberado para nenhuma loja. Fale com a Zippy.";
            if (!vinculo.EmpresaOk)
                return "A empresa está suspensa. Fale com a Zippy.";
            return "A loja está inativa. Fale com a Zippy.";
        }

        private sealed class MotivoSemLojaRow
        {
            public bool EmpresaOk { get; set; }
            public bool LojaOk { get; set; }
        }

        private async Task<Guid?> ResolverEstabelecimentoParaTokenAsync(
            NpgsqlConnection connection, UsuarioDb usuario, bool isMotoboyApp = false)
        {
            if (isMotoboyApp)
            {
                // Renovar a conta sem vínculo também deve funcionar. Um vínculo
                // revogado ou uma loja indisponível não impede procurar outra equipe.
                return await connection.ExecuteScalarAsync<Guid?>(@"
SELECT e.id
  FROM motoboy owner
  JOIN motoboy_estabelecimento me ON me.motoboy_id = COALESCE(owner.canonical_motoboy_id, owner.id)
  JOIN estabelecimentos e ON e.id = me.estabelecimento_id
  JOIN empresas emp ON emp.id = e.id_empresa
 WHERE owner.id_usuario = @UserId
   AND me.ativo = TRUE
   AND e.id = @EstabelecimentoId
   AND COALESCE(e.ativo, TRUE) = TRUE
   AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')
   AND COALESCE(emp.ativo, TRUE) = TRUE
   AND COALESCE(emp.pausada, FALSE) = FALSE
 LIMIT 1;", new { UserId = usuario.Id, EstabelecimentoId = usuario.UltimoEstabelecimentoAcessado });
            }

            if (usuario.IsSuperAdmin)
            {
                return usuario.UltimoEstabelecimentoAcessado;
            }

            return usuario.UltimoEstabelecimentoAcessado
                ?? await ObterPrimeiroEstabelecimentoDoUsuarioAsync(connection, usuario.Id);
        }

        private async Task<Guid?> TentarObterPrimeiroEstabelecimentoAsync(
            NpgsqlConnection connection,
            int userId,
            string orderByClause,
            bool suppressUndefinedColumnLog = false)
        {
            var sql = $@"
SELECT ue.id_estabelecimento
  FROM usuario_estabelecimentos ue
  JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
  JOIN empresas emp ON emp.id = e.id_empresa
 WHERE ue.id_usuario = @UserId
   AND ue.ativo = TRUE
   AND ue.status = 'ativo'
   AND COALESCE(e.ativo, TRUE) = TRUE
   AND COALESCE(e.status, 'ativo') IN ('ativo', 'trial')
   AND COALESCE(emp.ativo, TRUE) = TRUE
   AND COALESCE(emp.pausada, FALSE) = FALSE
 {orderByClause}
 LIMIT 1";

            try
            {
                return await connection.ExecuteScalarAsync<Guid?>(sql, new { UserId = userId });
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedColumn)
            {
                if (!suppressUndefinedColumnLog)
                {
                    _logger.LogWarning(
                        "Coluna de ordenacao ausente em usuario_estabelecimentos ao buscar primeiro estabelecimento. UserId={UserId} Clause={OrderByClause}",
                        userId,
                        orderByClause);
                }

                return null;
            }
        }

        private async Task<TokenResponse> BuildTokenResponseAsync(
            NpgsqlConnection connection,
            UsuarioDb usuario,
            Guid? estabelecimentoId,
            Guid? loginSessionId = null)
        {
            JwtPayload payload;
            EstabelecimentoInfo? estabelecimentoInfo = null;

            if (estabelecimentoId.HasValue)
            {
                var contexto = await ObterContextoEstabelecimentoAsync(
                    connection,
                    usuario.Id,
                    estabelecimentoId.Value,
                    usuario.IsSuperAdmin);

                if (!usuario.IsSuperAdmin && contexto.VinculoId == null &&
                    !TemAcessoGerencialEmpresa(contexto.TipoAcessoEmpresa))
                {
                    throw new UnauthorizedAccessException("Usuário não possui acesso ao estabelecimento selecionado.");
                }

                var permissoes = await ObterPermissoesAsync(
                    connection,
                    contexto.TipoAcessoEmpresa,
                    contexto.TipoAcesso,
                    contexto.PermissoesCustomizadas,
                    contexto.EstabelecimentoId);

                payload = new JwtPayload
                {
                    UserId = usuario.Id,
                    Nome = usuario.Nome ?? string.Empty,
                    Email = usuario.Email ?? string.Empty,
                    IsSuperAdmin = usuario.IsSuperAdmin,
                    EmpresaId = contexto.EmpresaId,
                    EmpresaNome = contexto.EmpresaNome,
                    TipoAcessoEmpresa = contexto.TipoAcessoEmpresa,
                    EmpresaVinculoId = contexto.EmpresaVinculoId,
                    EstabelecimentoId = contexto.EstabelecimentoId,
                    EstabelecimentoNome = contexto.EstabelecimentoNome,
                    TipoEstabelecimento = contexto.TipoEstabelecimento,
                    EstabelecimentoModulosAtivos = ResolveUiModules(contexto.EstabelecimentoNome, contexto.ModulosAtivosRaw),
                    TipoAcesso = string.IsNullOrWhiteSpace(contexto.TipoAcesso) ? null : contexto.TipoAcesso,
                    VinculoId = contexto.VinculoId == Guid.Empty ? null : contexto.VinculoId,
                    Permissoes = permissoes
                };

                var tipoAcessoTela = RoleCatalog.ResolveScreenRole(
                    contexto.TipoAcessoEmpresa,
                    contexto.TipoAcesso,
                    usuario.IsSuperAdmin);

                estabelecimentoInfo = new EstabelecimentoInfo
                {
                    Id = contexto.EstabelecimentoId,
                    Nome = contexto.EstabelecimentoNome ?? string.Empty,
                    Tipo = contexto.TipoEstabelecimento ?? string.Empty,
                    ModulosAtivos = ResolveUiModules(contexto.EstabelecimentoNome, contexto.ModulosAtivosRaw),
                    TipoAcesso = tipoAcessoTela
                };
            }
            else
            {
                payload = new JwtPayload
                {
                    UserId = usuario.Id,
                    Nome = usuario.Nome ?? string.Empty,
                    Email = usuario.Email ?? string.Empty,
                    IsSuperAdmin = usuario.IsSuperAdmin,
                    Permissoes = new Dictionary<string, List<string>>()
                };
            }

            var jwtSection = _configuration.GetSection("Jwt");
            var expirationMinutes = int.TryParse(jwtSection["ExpirationMinutes"], out var minutes)
                ? minutes
                : 60;

            payload.MotoboyLoginSessionId = loginSessionId;
            var accessToken = _jwtService.GenerateToken(payload);
            var refreshToken = _jwtService.GenerateRefreshToken();

            return new TokenResponse
            {
                MotoboyLoginSessionId = loginSessionId,
                AccessToken = accessToken,
                RefreshToken = refreshToken,
                ExpiresIn = expirationMinutes * 60,
                User = new UserInfo
                {
                    Id = usuario.Id,
                    Nome = usuario.Nome ?? string.Empty,
                    Email = usuario.Email ?? string.Empty,
                    IsSuperAdmin = usuario.IsSuperAdmin,
                    EmpresaAtual = payload.EmpresaId.HasValue
                        ? new EmpresaInfo
                        {
                            Id = payload.EmpresaId.Value,
                            Nome = payload.EmpresaNome ?? string.Empty,
                            TipoAcesso = payload.TipoAcessoEmpresa
                        }
                        : null,
                    EstabelecimentoAtual = estabelecimentoInfo
                }
            };
        }

        private async Task<EstabelecimentoContextoDb> ObterContextoEstabelecimentoAsync(
            NpgsqlConnection connection,
            int userId,
            Guid estabelecimentoId,
            bool isSuperAdmin)
        {
            var sql = @"
SELECT  e.id                    AS EstabelecimentoId,
        e.id_empresa            AS EmpresaId,
        emp.nome_fantasia       AS EmpresaNome,
        COALESCE(emp.ativo, TRUE) AS EmpresaAtiva,
        COALESCE(emp.pausada, FALSE) AS EmpresaPausada,
        e.nome_fantasia         AS EstabelecimentoNome,
        COALESCE(e.ativo, TRUE) AS EstabelecimentoAtivo,
        COALESCE(e.status, 'ativo') AS EstabelecimentoStatus,
        te.nome                 AS TipoEstabelecimento,
        " + ModulosVigentes.Sql("e") + @"::text[] AS ModulosAtivosRaw,
        ue.id                   AS VinculoId,
        ue.tipo_acesso          AS TipoAcesso,
        ue.permissoes_customizadas::text AS PermissoesCustomizadas,
        uemp.id                 AS EmpresaVinculoId,
        COALESCE(uemp.tipo_acesso, 'colaborador') AS TipoAcessoEmpresa
  FROM estabelecimentos e
  JOIN empresas emp ON emp.id = e.id_empresa
  JOIN tipo_estabelecimento te ON te.id = e.id_tipo_estabelecimento
  LEFT JOIN usuario_estabelecimentos ue 
         ON ue.id_estabelecimento = e.id 
        AND ue.id_usuario = @UserId 
        AND ue.ativo = TRUE
        AND ue.status = 'ativo'
  LEFT JOIN usuario_empresas uemp
         ON uemp.id_empresa = e.id_empresa
        AND uemp.id_usuario = @UserId
        AND uemp.ativo = TRUE
        AND uemp.status = 'ativo'
 WHERE e.id = @EstabelecimentoId";

            EstabelecimentoContextoDb? contexto;

            try
            {
                contexto = await connection.QueryFirstOrDefaultAsync<EstabelecimentoContextoDb>(sql, new
                {
                    UserId = userId,
                    EstabelecimentoId = estabelecimentoId
                });
            }
            catch (PostgresException ex) when (EhTabelaUsuarioEmpresasAusente(ex))
            {
                _logger.LogWarning(
                    "Tabela usuario_empresas ausente ao montar contexto do estabelecimento. Aplicando fallback legado. UserId={UserId} EstabelecimentoId={EstabelecimentoId}",
                    userId,
                    estabelecimentoId);

                contexto = await ObterContextoEstabelecimentoLegadoAsync(connection, userId, estabelecimentoId);
            }

            if (contexto == null)
            {
                throw new UnauthorizedAccessException("Estabelecimento não encontrado.");
            }

            if (!isSuperAdmin && (!contexto.EmpresaAtiva || contexto.EmpresaPausada))
            {
                throw new UnauthorizedAccessException("A empresa está suspensa. Fale com a Zippy.");
            }

            if (!isSuperAdmin && (!contexto.EstabelecimentoAtivo || !IsActiveEstablishmentStatus(contexto.EstabelecimentoStatus)))
            {
                throw new UnauthorizedAccessException("A loja está inativa. Fale com a Zippy.");
            }

            if (!isSuperAdmin && contexto.VinculoId == null &&
                !TemAcessoGerencialEmpresa(contexto.TipoAcessoEmpresa))
            {
                // Mesmo contrato da selecao e do inicio do turno: o vinculo aprovado
                // do motoboy canonico tambem autoriza contas anteriores ao onboarding.
                var motoboyAllowed = await connection.ExecuteScalarAsync<bool>(@"
SELECT EXISTS (
    SELECT 1 FROM motoboy owner
    JOIN motoboy canonical ON canonical.id = COALESCE(owner.canonical_motoboy_id, owner.id)
    JOIN motoboy_estabelecimento me ON me.motoboy_id = canonical.id
    WHERE owner.id_usuario = @UserId AND me.estabelecimento_id = @EstabelecimentoId
      AND me.ativo = TRUE AND canonical.is_simulated = FALSE
);", new { UserId = userId, EstabelecimentoId = estabelecimentoId });
                if (!motoboyAllowed)
                    throw new UnauthorizedAccessException("Usuário não possui vínculo ativo com este estabelecimento.");
                contexto.VinculoId = Guid.Empty;
                contexto.TipoAcesso = "motoboy";
                contexto.PermissoesCustomizadas = null;
            }

            return contexto;
        }

        private async Task<EstabelecimentoContextoDb?> ObterContextoEstabelecimentoLegadoAsync(
            NpgsqlConnection connection,
            int userId,
            Guid estabelecimentoId)
        {
            var sql = @"
SELECT  e.id                    AS EstabelecimentoId,
        e.id_empresa            AS EmpresaId,
        emp.nome_fantasia       AS EmpresaNome,
        COALESCE(emp.ativo, TRUE) AS EmpresaAtiva,
        COALESCE(emp.pausada, FALSE) AS EmpresaPausada,
        e.nome_fantasia         AS EstabelecimentoNome,
        COALESCE(e.ativo, TRUE) AS EstabelecimentoAtivo,
        COALESCE(e.status, 'ativo') AS EstabelecimentoStatus,
        te.nome                 AS TipoEstabelecimento,
        " + ModulosVigentes.Sql("e") + @"::text[] AS ModulosAtivosRaw,
        ue.id                   AS VinculoId,
        ue.tipo_acesso          AS TipoAcesso,
        ue.permissoes_customizadas::text AS PermissoesCustomizadas,
        NULL::uuid              AS EmpresaVinculoId,
        NULL::varchar           AS TipoAcessoEmpresa
  FROM estabelecimentos e
  JOIN empresas emp ON emp.id = e.id_empresa
  JOIN tipo_estabelecimento te ON te.id = e.id_tipo_estabelecimento
  LEFT JOIN usuario_estabelecimentos ue
         ON ue.id_estabelecimento = e.id
        AND ue.id_usuario = @UserId
        AND ue.ativo = TRUE
        AND ue.status = 'ativo'
 WHERE e.id = @EstabelecimentoId";

            return await connection.QueryFirstOrDefaultAsync<EstabelecimentoContextoDb>(sql, new
            {
                UserId = userId,
                EstabelecimentoId = estabelecimentoId
            });
        }

        private static bool EhTabelaUsuarioEmpresasAusente(PostgresException ex)
        {
            if (ex.SqlState != PostgresErrorCodes.UndefinedTable)
            {
                return false;
            }

            if (string.Equals(ex.TableName, "usuario_empresas", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return ex.MessageText?.IndexOf("usuario_empresas", StringComparison.OrdinalIgnoreCase) >= 0;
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
                _empresaOperacionalSchemaEnsured = true;
            }
            catch
            {
            }
        }

        private static bool IsActiveEstablishmentStatus(string? status)
        {
            return string.IsNullOrWhiteSpace(status) ||
                   string.Equals(status, "ativo", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "trial", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<Dictionary<string, List<string>>> ObterPermissoesAsync(
            NpgsqlConnection connection,
            string? tipoAcessoEmpresa,
            string? tipoAcessoEstabelecimento,
            string? permissoesCustomizadas,
            Guid estabelecimentoId)
        {
            var modules = await ObterModulosAtivosAsync(connection, estabelecimentoId);
            var funcoesDesligadas = await connection.ExecuteScalarAsync<string[]?>(
                "SELECT " + ModulosVigentes.FuncoesDesligadasSql("estabelecimentos") + " FROM estabelecimentos WHERE id = @Id",
                new { Id = estabelecimentoId });
            return EstablishmentPermissions.ResolveForAccess(permissoesCustomizadas, modules.ToArray(),
                tipoAcessoEmpresa, tipoAcessoEstabelecimento, funcoesDesligadas);
        }

        private static bool TemAcessoGerencialEmpresa(string? tipoAcessoEmpresa)
        {
            var role = RoleCatalog.Normalize(tipoAcessoEmpresa);
            return role is "dono" or "gerente_empresa";
        }

        private static Dictionary<string, List<string>> ParsePermissoesCustomizadas(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            }

            try
            {
                var result = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, List<string>>>(raw,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return result ?? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private async Task<HashSet<string>> ObterModulosAtivosAsync(NpgsqlConnection connection, Guid estabelecimentoId)
        {
            var sql = @"
SELECT unnest(" + ModulosVigentes.Sql("estabelecimentos") + @")::text
  FROM estabelecimentos
 WHERE id = @EstabelecimentoId
   AND (ativo IS NULL OR ativo = TRUE)";

            var modulos = await connection.QueryAsync<string>(sql, new { EstabelecimentoId = estabelecimentoId });
            return modulos
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private static async Task AtualizarSenhaUsuarioAsync(
            NpgsqlConnection connection,
            int userId,
            string senhaHash)
        {
            const string sql = @"
UPDATE usuario
   SET senha = @Senha,
       updated_at = NOW()
 WHERE id = @UserId";

            await connection.ExecuteAsync(sql, new { UserId = userId, Senha = senhaHash });
        }

        private static List<string> ResolveUiModules(string? establishmentName, string[]? rawModules)
        {
            return EstabelecimentoModuleMapper.ToUiModules(establishmentName ?? string.Empty, rawModules);
        }

        private static void ApplyCustomPermissions(
            Dictionary<string, List<string>> permissoesBase,
            string? permissoesCustomizadasRaw)
        {
            if (string.IsNullOrWhiteSpace(permissoesCustomizadasRaw))
            {
                return;
            }

            try
            {
                using var doc = JsonDocument.Parse(permissoesCustomizadasRaw);
                var root = doc.RootElement;

                // Compatibilidade legada: array simples de ações aplicada em todos os módulos já existentes.
                if (root.ValueKind == JsonValueKind.Array)
                {
                    var acoesGlobais = ReadActions(root);
                    if (acoesGlobais.Count == 0)
                    {
                        return;
                    }

                    foreach (var modulo in permissoesBase.Keys.ToList())
                    {
                        var lista = permissoesBase[modulo];
                        foreach (var acao in acoesGlobais)
                        {
                            if (!lista.Any(x => string.Equals(x, acao, StringComparison.OrdinalIgnoreCase)))
                            {
                                lista.Add(acao);
                            }
                        }
                    }

                    return;
                }

                if (root.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                var grants = ReadModuleMap(root, "grants")
                             ?? ReadModuleMap(root, "allow")
                             ?? ReadModuleMap(root, "permissoes")
                             ?? ReadModuleMap(root, "permissions");

                // Compatibilidade: objeto simples { "whatsapp": ["visualizar"] }.
                if (grants == null)
                {
                    grants = ReadDirectModuleMap(root);
                }

                var revokes = ReadModuleMap(root, "revokes")
                              ?? ReadModuleMap(root, "deny");

                if (grants != null)
                {
                    foreach (var kvp in grants)
                    {
                        if (!permissoesBase.TryGetValue(kvp.Key, out var existentes))
                        {
                            existentes = new List<string>();
                            permissoesBase[kvp.Key] = existentes;
                        }

                        foreach (var acao in kvp.Value)
                        {
                            if (!existentes.Any(x => string.Equals(x, acao, StringComparison.OrdinalIgnoreCase)))
                            {
                                existentes.Add(acao);
                            }
                        }
                    }
                }

                if (revokes != null)
                {
                    foreach (var kvp in revokes)
                    {
                        if (!permissoesBase.TryGetValue(kvp.Key, out var existentes) || existentes.Count == 0)
                        {
                            continue;
                        }

                        existentes.RemoveAll(acao =>
                            kvp.Value.Any(rev => string.Equals(rev, acao, StringComparison.OrdinalIgnoreCase)));
                    }
                }
            }
            catch
            {
                // Silencioso por compatibilidade com payloads legados malformados.
            }
        }

        private static Dictionary<string, List<string>>? ReadModuleMap(JsonElement root, string propertyName)
        {
            if (!root.TryGetProperty(propertyName, out var node) || node.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in node.EnumerateObject())
            {
                var modulo = prop.Name?.Trim();
                if (string.IsNullOrWhiteSpace(modulo))
                {
                    continue;
                }

                result[modulo] = ReadActions(prop.Value);
            }

            return result;
        }

        private static Dictionary<string, List<string>>? ReadDirectModuleMap(JsonElement root)
        {
            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in root.EnumerateObject())
            {
                var key = prop.Name?.Trim();
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                if (string.Equals(key, "grants", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "revokes", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "allow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "deny", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "permissions", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "permissoes", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (prop.Value.ValueKind != JsonValueKind.Array &&
                    prop.Value.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                result[key] = ReadActions(prop.Value);
            }

            return result.Count > 0 ? result : null;
        }

        private static List<string> ReadActions(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.String)
            {
                var single = node.GetString();
                return string.IsNullOrWhiteSpace(single)
                    ? new List<string>()
                    : new List<string> { single.Trim() };
            }

            if (node.ValueKind != JsonValueKind.Array)
            {
                return new List<string>();
            }

            var list = new List<string>();
            foreach (var item in node.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var action = item.GetString();
                if (!string.IsNullOrWhiteSpace(action))
                {
                    list.Add(action.Trim());
                }
            }

            return list
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static List<string> ParsePermissoes(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new List<string>();
            }

            raw = raw.Trim();

            try
            {
                if (raw.StartsWith("[", StringComparison.Ordinal))
                {
                    var list = JsonSerializer.Deserialize<List<string>>(raw);
                    if (list != null)
                    {
                        return list
                            .Where(p => !string.IsNullOrWhiteSpace(p))
                            .Select(p => p.Trim())
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();
                    }
                }
            }
            catch
            {
                // Ignora erros de parse de JSON e tenta fallback
            }

            var separadores = new[] { ',', ';', '|' };

            return raw
                .Split(separadores, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private sealed class OAuthStateCacheEntry
        {
            public string CodeVerifier { get; set; } = string.Empty;
            public string RedirectUri { get; set; } = string.Empty;
            public DateTimeOffset CreatedAt { get; set; }
        }

        private sealed class GoogleTokenResponse
        {
            [JsonPropertyName("access_token")]
            public string AccessToken { get; set; } = string.Empty;

            [JsonPropertyName("expires_in")]
            public int ExpiresIn { get; set; }

            [JsonPropertyName("refresh_token")]
            public string? RefreshToken { get; set; }

            [JsonPropertyName("scope")]
            public string? Scope { get; set; }

            [JsonPropertyName("token_type")]
            public string? TokenType { get; set; }

            [JsonPropertyName("id_token")]
            public string? IdToken { get; set; }
        }

        private sealed class GoogleUserInfo
        {
            [JsonPropertyName("sub")]
            public string? Sub { get; set; }

            [JsonPropertyName("email")]
            public string? Email { get; set; }

            [JsonPropertyName("email_verified")]
            public bool EmailVerified { get; set; }

            [JsonPropertyName("name")]
            public string? Name { get; set; }

            [JsonPropertyName("given_name")]
            public string? GivenName { get; set; }

            [JsonPropertyName("family_name")]
            public string? FamilyName { get; set; }

            [JsonPropertyName("picture")]
            public string? Picture { get; set; }
        }

        private sealed class UsuarioDb
        {
            public int Id { get; set; }
            public string Nome { get; set; } = string.Empty;
            public string Email { get; set; } = string.Empty;
            public string Senha { get; set; } = string.Empty;
            public bool IsSuperAdmin { get; set; }
            public Guid? UltimoEstabelecimentoAcessado { get; set; }
            public string? Provider { get; set; }
            public string? ProviderId { get; set; }
            public DateTime? DeletedAt { get; set; }
        }

        private sealed class EstabelecimentoContextoDb
        {
            public Guid EmpresaId { get; set; }
            public string? EmpresaNome { get; set; }
            public bool EmpresaAtiva { get; set; } = true;
            public bool EmpresaPausada { get; set; }
            public Guid? EmpresaVinculoId { get; set; }
            public string? TipoAcessoEmpresa { get; set; }
            public Guid EstabelecimentoId { get; set; }
            public string? EstabelecimentoNome { get; set; }
            public bool EstabelecimentoAtivo { get; set; } = true;
            public string? EstabelecimentoStatus { get; set; }
            public string? TipoEstabelecimento { get; set; }
            public string[]? ModulosAtivosRaw { get; set; }
            public Guid? VinculoId { get; set; }
            public string? TipoAcesso { get; set; }
            public string? PermissoesCustomizadas { get; set; }
        }

        private sealed class RefreshTokenDb
        {
            public Guid? MotoboyLoginSessionId { get; set; }
            public long Id { get; set; }
            public int UserId { get; set; }
            public string TokenHash { get; set; } = string.Empty;
            public DateTime ExpiresAt { get; set; }
            public DateTime CreatedAt { get; set; }
            public DateTime? RevokedAt { get; set; }
            public string? RevokedByIp { get; set; }
            public string? ReplacedByTokenHash { get; set; }
            public string? ReasonRevoked { get; set; }
        }

        private sealed class PermissaoRow
        {
            public string Modulo { get; set; } = string.Empty;
            public string? Permissoes { get; set; }
        }

    }
}


