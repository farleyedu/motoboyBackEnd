using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Text.Json;
using System.Text;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Interfaces;
using APIBack.Automation.Models;
using APIBack.DTOs.Gestao;
using APIBack.DTOs.Motoboy;
using APIBack.IdentidadeWhatsapp;
using APIBack.Model.Gestao;
using APIBack.Repository.Interface;
using APIBack.Security;
using APIBack.Service.Interface;
using Microsoft.Extensions.Logging;

namespace APIBack.Service
{
    public class GestaoService : IGestaoService, IIdentidadeWhatsappEscopo
    {
        private readonly IGestaoRepository _repository;
        private readonly ILogger<GestaoService> _logger;
        private readonly IWabaPhoneRepository? _wabaPhoneRepository;
        private readonly IAgenteRepository? _agenteRepository;
        private readonly IAcessoService? _acessoService;
        private readonly ICanaisWhatsappService? _canaisWhatsapp;
        private readonly ICanalCentralService? _canalCentral;
        private readonly IIdentidadeWhatsappService? _identidadeWhatsapp;

        public GestaoService(IGestaoRepository repository, ILogger<GestaoService> logger, IWabaPhoneRepository? wabaPhoneRepository = null, IAgenteRepository? agenteRepository = null, IAcessoService? acessoService = null, ICanaisWhatsappService? canaisWhatsapp = null, ICanalCentralService? canalCentral = null, IIdentidadeWhatsappService? identidadeWhatsapp = null)
        {
            _identidadeWhatsapp = identidadeWhatsapp;
            _canaisWhatsapp = canaisWhatsapp;
            _canalCentral = canalCentral;
            _repository = repository;
            _logger = logger;
            _wabaPhoneRepository = wabaPhoneRepository;
            _agenteRepository = agenteRepository;
            _acessoService = acessoService;
        }

        public async Task<IReadOnlyCollection<GestaoEmpresaDto>> ListarEmpresasAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanViewManagement(scope);

            var rows = await _repository.ListarEmpresasAsync(scope.IsSuperAdmin ? null : scope.EmpresaId);
            return rows.Select(MapEmpresa).ToArray();
        }

        public async Task<GestaoEmpresaDto> CriarEmpresaAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            SalvarEmpresaRequest request)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanCreateCompany(scope);
            ValidateSalvarEmpresaRequest(request);
            var responsavel = HasResponsavel(request.Responsavel) ? request.Responsavel : null;
            if (responsavel != null)
            {
                // Falha antes de criar a empresa: e-mail repetido ou invalido nao deixa a empresa pela metade.
                var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                ValidateRequired(responsavel.Nome, "responsavel.nome", "Nome do responsavel obrigatorio.", errors);
                ValidateRequired(responsavel.Email, "responsavel.email", "E-mail do responsavel obrigatorio.", errors);
                ValidateOptionalEmail(responsavel.Email, "responsavel.email", "E-mail do responsavel invalido.", errors);
                if (errors.Count == 0 && await _repository.EmailExisteAsync(responsavel.Email.Trim(), null))
                    AddError(errors, "responsavel.email", "E-mail do responsavel ja cadastrado.");
                if (request.InitialEstablishment == null)
                    AddError(errors, "responsavel.nome", "O responsavel precisa de uma loja: preencha a loja inicial.");
                ThrowIfValidationErrors(errors);
            }

            // Toda empresa com loja nasce com gerente: o informado ou, sem ele, o padrao (gerente.<loja>@zippy.com). Tudo na mesma transacao.
            GestaoProvisionamentoResultado? provisionamento = null;
            Guid createdId;
            GestaoGerentePadraoCommand? gerente = null;
            if (request.InitialEstablishment != null)
            {
                gerente = await MontarGerentePadraoAsync(userId, request.NomeFantasia, responsavel, podeCriar: true);
                provisionamento = await _repository.CriarEmpresaComEstabelecimentoAsync(request, request.InitialEstablishment, gerente);
                createdId = provisionamento.EmpresaId;
            }
            else
            {
                createdId = await _repository.CriarEmpresaAsync(request);
            }

            var created = await _repository.ObterEmpresaAsync(createdId)
                ?? throw new InvalidOperationException("Empresa criada mas nao encontrada na consulta de retorno.");

            var dto = MapEmpresa(created);
            if (provisionamento?.GerenteUserId is int gerenteUserId)
            {
                var (link, erro) = await GerarLinkDoGerenteAsync(userId, provisionamento.EstabelecimentoId, gerenteUserId, gerente!);
                dto.AcessoResponsavel = link;
                dto.AcessoResponsavelErro = erro;
            }

            return dto;
        }

        /// <summary>
        /// Gerente que a criacao garante. Com responsavel informado usa o nome e o e-mail dele; sem, o nome e "Gerente &lt;empresa&gt;" e o
        /// e-mail e gerado depois, a partir do slug da loja (so o login: nada e enviado para ele, o acesso e pelo link).
        /// </summary>
        private async Task<GestaoGerentePadraoCommand> MontarGerentePadraoAsync(int actorUserId, string? empresaNome, ResponsavelRequest? responsavel, bool podeCriar)
        {
            const string cargo = "gerente_estabelecimento";
            var padrao = await _repository.ListarPermissoesPadraoPorTipoAsync(new[] { cargo });
            var permissoes = padrao.TryGetValue(cargo, out var porModulo) && porModulo.Count > 0 ? JsonSerializer.Serialize(porModulo) : null;

            return new GestaoGerentePadraoCommand
            {
                Nome = string.IsNullOrWhiteSpace(responsavel?.Nome) ? GerentePadraoRules.Nome(empresaNome) : responsavel!.Nome.Trim(),
                Email = string.IsNullOrWhiteSpace(responsavel?.Email) ? null : responsavel!.Email.Trim(),
                SenhaHash = PasswordSecurity.Hash(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24))),
                PermissoesJson = permissoes,
                ActorUserId = actorUserId,
                CriarSePreciso = podeCriar
            };
        }

        /// <summary>Gera o link de primeiro acesso do gerente recem-criado. Se falhar, o gerente existe e o link se gera depois em "Acesso ao painel".</summary>
        private async Task<(AcessoLinkDto? Link, string? Erro)> GerarLinkDoGerenteAsync(
            int actorUserId, Guid estabelecimentoId, int gerenteUserId, GestaoGerentePadraoCommand gerente)
        {
            await TryEnsureAgenteAsync(
                new GestaoPersistenciaUsuarioCommand { EstablishmentRole = "gerente_estabelecimento", PermissoesCustomizadasJson = gerente.PermissoesJson },
                gerenteUserId);

            if (_acessoService == null) return (null, "O gerente foi criado, mas o servico de acesso esta indisponivel. Gere o link em Acesso ao painel, no modal da loja.");

            try
            {
                return (await _acessoService.GerarLinkAsync(estabelecimentoId, gerenteUserId, actorUserId), null);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Gerente {UsuarioId} criado, mas o link de primeiro acesso falhou.", gerenteUserId);
                return (null, "O gerente foi criado, mas nao foi possivel gerar o link. Gere em Acesso ao painel, no modal da loja.");
            }
        }

        public async Task<GestaoCompletarCadastroDto> CompletarCadastroAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEstabelecimentoId)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            if (!scope.IsSuperAdmin)
            {
                throw new UnauthorizedAccessException("Somente a Gestão completa o cadastro de uma loja.");
            }

            var loja = await _repository.ObterEstabelecimentoAsync(targetEstabelecimentoId)
                ?? throw new KeyNotFoundException("Estabelecimento nao encontrado.");
            var empresa = await _repository.ObterEmpresaAsync(loja.EmpresaId);
            var gerente = await MontarGerentePadraoAsync(userId, empresa?.NomeFantasia ?? loja.NomeFantasia, null, podeCriar: true);

            var resultado = await _repository.CompletarCadastroAsync(targetEstabelecimentoId, gerente);

            var dto = new GestaoCompletarCadastroDto { GerentesVinculados = resultado.GerentesVinculados };
            if (resultado.GerenteUserId is int gerenteUserId)
            {
                var (link, erro) = await GerarLinkDoGerenteAsync(userId, targetEstabelecimentoId, gerenteUserId, gerente);
                dto.AcessoGerente = link;
                dto.AcessoGerenteErro = erro;
            }

            return dto;
        }

        public async Task<AcessoLinkDto> CriarResponsavelAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEstabelecimentoId,
            ResponsavelRequest request)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            if (!scope.IsSuperAdmin)
            {
                throw new UnauthorizedAccessException("Somente a Gestão cria o acesso do responsável.");
            }

            var loja = await _repository.ObterEstabelecimentoAsync(targetEstabelecimentoId)
                ?? throw new KeyNotFoundException("Estabelecimento nao encontrado.");
            var soDestaLoja = string.Equals(request.Tipo, "estabelecimento", StringComparison.OrdinalIgnoreCase);
            if (soDestaLoja)
            {
                // Gerente do estabelecimento: so ve esta loja.
                return await CriarResponsavelCoreAsync(scope, userId, loja.EmpresaId, new[] { loja.Id }, request, "gerente_estabelecimento");
            }
            // Quem so cuida de pedidos (atendente), tambem so nesta loja.
            if (string.Equals(request.Tipo, "atendente", StringComparison.OrdinalIgnoreCase))
                return await CriarResponsavelCoreAsync(scope, userId, loja.EmpresaId, new[] { loja.Id }, request, "atendente");

            // Gerente da empresa: precisa enxergar todas as lojas, nao so a que abriu o modal.
            var lojas = await _repository.ListarEstabelecimentosAsync(loja.EmpresaId, null);
            var ids = lojas.Where(item => item.Ativo).Select(item => item.Id).ToArray();
            if (ids.Length == 0) ids = new[] { loja.Id };
            return await CriarResponsavelCoreAsync(scope, userId, loja.EmpresaId, ids, request, "gerente_empresa");
        }

        private static bool HasResponsavel(ResponsavelRequest? value) =>
            value != null && (!string.IsNullOrWhiteSpace(value.Nome) || !string.IsNullOrWhiteSpace(value.Email));

        /// <summary>
        /// Cria o gerente da empresa com senha aleatoria (marcada como pendente) e gera o link em que ele define a propria.
        /// A senha nunca e mostrada: o unico caminho para entrar e o link.
        /// </summary>
        private async Task<AcessoLinkDto> CriarResponsavelCoreAsync(
            GestaoEmpresaScope scope, int actorUserId, Guid empresaId, Guid[] estabelecimentoIds, ResponsavelRequest request, string tipoUsuario)
        {
            if (_acessoService == null)
            {
                throw new InvalidOperationException("Servico de acesso indisponivel.");
            }

            var input = new SalvarUsuarioRequest
            {
                Nome = request.Nome,
                Email = request.Email,
                Telefone = request.Telefone,
                SenhaInicial = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)),
                TipoUsuario = tipoUsuario,
                EmpresaId = empresaId,
                EstabelecimentoIds = estabelecimentoIds.ToList()
            };

            var command = await BuildSaveUsuarioCommandAsync(scope, actorUserId, input, null);
            command.SenhaPendente = true;
            var createdUserId = await _repository.SalvarUsuarioAsync(command);
            await TryEnsureAgenteAsync(command, createdUserId);
            return await _acessoService.GerarLinkAsync(estabelecimentoIds[0], createdUserId, actorUserId);
        }

        public async Task<GestaoEmpresaDto> AtualizarEmpresaAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEmpresaId,
            SalvarEmpresaRequest request)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageCompany(scope, targetEmpresaId);
            ValidateSalvarEmpresaRequest(request);

            await _repository.AtualizarEmpresaAsync(targetEmpresaId, request);

            var updated = await _repository.ObterEmpresaAsync(targetEmpresaId)
                ?? throw new KeyNotFoundException("Empresa nao encontrada.");

            return MapEmpresa(updated);
        }

        public async Task AtualizarStatusEmpresaAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEmpresaId,
            bool ativa)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageCompany(scope, targetEmpresaId);
            await _repository.AtualizarStatusEmpresaAsync(targetEmpresaId, ativa);
        }

        public async Task AtualizarPausaEmpresaAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEmpresaId,
            bool pausada)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageCompany(scope, targetEmpresaId);
            await _repository.AtualizarPausaEmpresaAsync(targetEmpresaId, pausada);
        }

        public async Task<IReadOnlyCollection<GestaoContatoPausadoDto>> ListarContatosPausadosAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEmpresaId)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageCompany(scope, targetEmpresaId);
            var rows = await _repository.ListarContatosPausadosAsync(targetEmpresaId);
            return rows.Select(MapContatoPausado).ToArray();
        }

        public async Task<IReadOnlyCollection<GestaoEstabelecimentoDto>> ListarEstabelecimentosAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanViewManagement(scope);

            var rows = await _repository.ListarEstabelecimentosAsync(
                scope.IsSuperAdmin ? null : scope.EmpresaId,
                scope.IsSuperAdmin || IsCompanyManager(scope) ? null : scope.EstabelecimentoId);

            var dtos = new List<GestaoEstabelecimentoDto>();
            foreach (var row in rows)
            {
                var wabaPhoneNumberId = _wabaPhoneRepository != null
                    ? await _wabaPhoneRepository.ObterPhoneNumberIdPorEstabelecimentoAsync(row.Id)
                    : null;
                var wabaDisplayPhone = _wabaPhoneRepository != null
                    ? await _wabaPhoneRepository.ObterDisplayPhonePorEstabelecimentoAsync(row.Id)
                    : null;
                dtos.Add(MapEstabelecimento(row, wabaPhoneNumberId, wabaDisplayPhone));
            }
            return dtos;
        }

        public async Task<GestaoEstabelecimentoDto> CriarEstabelecimentoAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            SalvarEstabelecimentoRequest request)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanCreateEstablishment(scope);
            if (!scope.IsSuperAdmin)
            {
                request.EmpresaId = scope.EmpresaId;
                if (!string.IsNullOrWhiteSpace(request.PlanoComercial))
                    throw new UnauthorizedAccessException("Somente a Gestão pode escolher um pacote comercial.");
                var modoTeste = ModosDoTeste.Normalizar(request.PlanoTeste);
                if (modoTeste is ModosDoTeste.Personalizado or ModosDoTeste.Nenhum)
                    throw new UnauthorizedAccessException("Somente a Gestão pode escolher o plano de teste.");
            }
            ValidateSalvarEstabelecimentoRequest(request, requireEmpresaId: true);

            // WhatsApp da loja nova: confere tudo (inclusive na Meta) ANTES de criar, para nao deixar loja pela metade por um ID errado.
            var whatsapp = await PrepararWhatsappAsync(userId, scope.IsSuperAdmin, request.Whatsapp);

            // A loja nova ja nasce acessivel: vinculada aos gerentes da empresa ou, se a empresa nao tem nenhum, com o gerente padrao.
            var empresa = await _repository.ObterEmpresaAsync(request.EmpresaId!.Value)
                ?? throw new KeyNotFoundException("Empresa nao encontrada.");
            var gerente = await MontarGerentePadraoAsync(userId, empresa.NomeFantasia, null, podeCriar: scope.IsSuperAdmin);
            var provisionamento = await _repository.CriarEstabelecimentoAsync(request, gerente);
            var createdId = provisionamento.EstabelecimentoId;

            if (whatsapp != null) await CriarWhatsappDaLojaAsync(whatsapp, createdId, request.NomeFantasia);

            // Com o bloco "whatsapp" zippy/central os campos legados waba* nao valem; sem ele (ou "proprio_depois") valem como sempre.
            if (_wabaPhoneRepository != null && whatsapp == null && HasWabaData(request))
            {
                var wabaSaved = await _wabaPhoneRepository.InserirOuAtualizarAsync(BuildWabaPhone(request, createdId));
                if (!wabaSaved)
                {
                    throw new InvalidOperationException(
                        "Estabelecimento criado, mas nao foi possivel salvar o numero de WhatsApp. Tente novamente em Editar estabelecimento.");
                }
            }

            var created = await _repository.ObterEstabelecimentoAsync(createdId)
                ?? throw new InvalidOperationException("Estabelecimento criado mas nao encontrado.");

            var createdWabaId = _wabaPhoneRepository != null
                ? await _wabaPhoneRepository.ObterPhoneNumberIdPorEstabelecimentoAsync(createdId)
                : null;

            var createdWabaDisplay = _wabaPhoneRepository != null
                ? await _wabaPhoneRepository.ObterDisplayPhonePorEstabelecimentoAsync(createdId)
                : null;

            var dto = MapEstabelecimento(created, createdWabaId, createdWabaDisplay);
            if (provisionamento.GerenteUserId is int gerenteUserId)
            {
                var (link, erro) = await GerarLinkDoGerenteAsync(userId, createdId, gerenteUserId, gerente);
                dto.AcessoGerente = link;
                dto.AcessoGerenteErro = erro;
            }

            return dto;
        }

        public async Task<GestaoEstabelecimentoDto> AtualizarEstabelecimentoAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEstabelecimentoId,
            SalvarEstabelecimentoRequest request)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            var current = await _repository.ObterEstabelecimentoAsync(targetEstabelecimentoId)
                ?? throw new KeyNotFoundException("Estabelecimento nao encontrado.");

            EnsureCanManageEstablishment(scope, current);

            if (!scope.IsSuperAdmin)
            {
                request.EmpresaId = current.EmpresaId;
                if (!string.IsNullOrWhiteSpace(request.PlanoComercial) &&
                    !string.Equals(request.PlanoComercial, current.PlanoComercial, StringComparison.OrdinalIgnoreCase))
                    throw new UnauthorizedAccessException("Somente a Gestão pode alterar o pacote comercial.");
            }
            ValidateSalvarEstabelecimentoRequest(request, requireEmpresaId: true);

            await _repository.AtualizarEstabelecimentoAsync(targetEstabelecimentoId, request);

            if (_wabaPhoneRepository != null && HasWabaData(request))
            {
                var wabaSaved = await _wabaPhoneRepository.InserirOuAtualizarAsync(BuildWabaPhone(request, targetEstabelecimentoId));
                if (!wabaSaved)
                {
                    throw new InvalidOperationException(
                        "O restante do estabelecimento foi salvo, mas o numero de WhatsApp nao pode ser gravado. Tente novamente.");
                }
            }

            var updated = await _repository.ObterEstabelecimentoAsync(targetEstabelecimentoId)
                ?? throw new KeyNotFoundException("Estabelecimento nao encontrado.");

            var updatedWabaId = _wabaPhoneRepository != null
                ? await _wabaPhoneRepository.ObterPhoneNumberIdPorEstabelecimentoAsync(targetEstabelecimentoId)
                : null;

            var updatedWabaDisplay = _wabaPhoneRepository != null
                ? await _wabaPhoneRepository.ObterDisplayPhonePorEstabelecimentoAsync(targetEstabelecimentoId)
                : null;

            return MapEstabelecimento(updated, updatedWabaId, updatedWabaDisplay);
        }

        public async Task AtualizarStatusEstabelecimentoAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            Guid targetEstabelecimentoId,
            bool ativa)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            var current = await _repository.ObterEstabelecimentoAsync(targetEstabelecimentoId)
                ?? throw new KeyNotFoundException("Estabelecimento nao encontrado.");

            EnsureCanManageEstablishment(scope, current);
            await _repository.AtualizarStatusEstabelecimentoAsync(targetEstabelecimentoId, ativa);
        }

        public Task<IReadOnlyCollection<GestaoUsuarioDto>> ListarUsuariosAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin)
        {
            return ListarUsuariosInternalAsync(BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin), null);
        }

        public async Task<GestaoUsuarioDto> CriarUsuarioAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            SalvarUsuarioRequest request,
            IReadOnlyDictionary<string, List<string>>? permissoesDoAtor = null)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageUsers(scope);

            var command = await BuildSaveUsuarioCommandAsync(scope, userId, request, null, permissoesDoAtor);
            var createdUserId = await _repository.SalvarUsuarioAsync(command);
            await TryEnsureAgenteAsync(command, createdUserId);
            var created = (await ListarUsuariosInternalAsync(scope, createdUserId)).FirstOrDefault();
            return created ?? throw new InvalidOperationException("Usuario criado mas nao encontrado no retorno.");
        }

        public async Task<GestaoUsuarioDto> AtualizarUsuarioAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            int targetUserId,
            SalvarUsuarioRequest request,
            IReadOnlyDictionary<string, List<string>>? permissoesDoAtor = null)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageUsers(scope);
            await EnsureTargetUserAccessibleAsync(scope, targetUserId, userId, blockSelfMutation: false, alteraConta: true);
            var telefoneAnterior = (await _repository.ObterUsuarioResumoAsync(targetUserId))?.TelefoneE164;

            var command = await BuildSaveUsuarioCommandAsync(scope, userId, request, targetUserId, permissoesDoAtor);
            await _repository.SalvarUsuarioAsync(command);
            await TryEnsureAgenteAsync(command, targetUserId);
            if (command.TelefoneInformado && !string.Equals(telefoneAnterior, command.TelefoneE164, StringComparison.Ordinal))
            {
                await TryRevogarWhatsappAsync(targetUserId, userId, MotivoRevogacaoWhatsapp.TelefoneAlterado);
            }

            var updated = (await ListarUsuariosInternalAsync(scope, targetUserId)).FirstOrDefault();
            return updated ?? throw new InvalidOperationException("Usuario atualizado mas nao encontrado no retorno.");
        }

        public async Task AtualizarStatusUsuarioAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            int targetUserId,
            string status)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageUsers(scope);
            await EnsureTargetUserAccessibleAsync(scope, targetUserId, userId, blockSelfMutation: true, alteraConta: true);

            var ativo = NormalizeToken(status) != "inativo";
            await _repository.AtualizarStatusUsuarioAsync(targetUserId, ativo);
            if (!ativo)
            {
                await TryRevogarWhatsappAsync(targetUserId, userId, MotivoRevogacaoWhatsapp.ContaInativa);
            }
        }

        public async Task RemoverUsuarioAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            int targetUserId)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageUsers(scope);
            await EnsureTargetUserAccessibleAsync(scope, targetUserId, userId, blockSelfMutation: true, alteraConta: true);
            await _repository.RemoverUsuarioAsync(targetUserId);
            await TryRevogarWhatsappAsync(targetUserId, userId, MotivoRevogacaoWhatsapp.AcessoRemovido);
        }

        /// <summary>O proprio usuario, ou quem gerencia usuarios com o alvo no escopo e acima do nivel dele.</summary>
        public async Task GarantirAcessoAsync(int atorUsuarioId, Guid? empresaId, Guid? estabelecimentoId, string? companyRole, string? establishmentRole,
            bool isSuperAdmin, int alvoUsuarioId, bool escrita)
        {
            if (atorUsuarioId == alvoUsuarioId)
            {
                return;
            }

            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageUsers(scope);
            await EnsureTargetUserAccessibleAsync(scope, alvoUsuarioId, atorUsuarioId, blockSelfMutation: false, alteraConta: escrita);
        }

        /// <summary>
        /// Nao derruba a alteracao do usuario: a autorizacao do WhatsApp ja confere telefone atual e conta ativa a cada mensagem,
        /// entao o acesso cai na hora mesmo se esta gravacao falhar. Aqui fica o registro (estado e auditoria).
        /// </summary>
        private async Task TryRevogarWhatsappAsync(int targetUserId, int actorUserId, string motivo)
        {
            if (_identidadeWhatsapp == null) return;
            try { await _identidadeWhatsapp.RevogarAsync(targetUserId, actorUserId, motivo); }
            catch (Exception ex) { _logger.LogError(ex, "Falha ao registrar revogacao do WhatsApp do usuario {Id} ({Motivo})", targetUserId, motivo); }
        }

        private static readonly string[] MotoboyVehicleTypes = { "moto", "bicicleta", "carro", "a_pe" };
        private static readonly string[] MotoboyPixTypes = { "cpf", "cnpj", "email", "telefone", "aleatoria" };
        private static readonly string[] MotoboyCadastroStatuses = { "ativo", "inativo", "bloqueado" };

        public async Task<MotoboyPerfilDto> ObterPerfilMotoboyAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            int motoboyId)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageUsers(scope);

            var row = await _repository.ObterPerfilMotoboyAsync(motoboyId)
                ?? throw new KeyNotFoundException("Motoboy nao encontrado.");
            var vinculos = await _repository.ListarVinculosMotoboyAsync(row.MotoboyId);
            await EnsureMotoboyAccessibleAsync(scope, row, vinculos, userId, alteraCadastro: false);

            return MapPerfilMotoboy(row, VinculosNoEscopo(scope, vinculos));
        }

        public async Task<MotoboyPerfilDto> AtualizarPerfilMotoboyAsync(
            int userId,
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin,
            int motoboyId,
            AtualizarMotoboyPerfilRequest request)
        {
            var scope = BuildScope(empresaId, estabelecimentoId, companyRole, establishmentRole, isSuperAdmin);
            EnsureCanManageUsers(scope);

            var row = await _repository.ObterPerfilMotoboyAsync(motoboyId)
                ?? throw new KeyNotFoundException("Motoboy nao encontrado.");
            var vinculos = await _repository.ListarVinculosMotoboyAsync(row.MotoboyId);
            await EnsureMotoboyAccessibleAsync(scope, row, vinculos, userId, alteraCadastro: true);

            var command = BuildMotoboyPerfilCommand(request);
            await _repository.AtualizarPerfilMotoboyAsync(row.MotoboyId, command);

            var updatedRow = await _repository.ObterPerfilMotoboyAsync(row.MotoboyId)
                ?? throw new InvalidOperationException("Perfil atualizado mas nao encontrado no retorno.");
            vinculos = await _repository.ListarVinculosMotoboyAsync(row.MotoboyId);
            return MapPerfilMotoboy(updatedRow, VinculosNoEscopo(scope, vinculos));
        }

        private async Task EnsureMotoboyAccessibleAsync(GestaoEmpresaScope scope, MotoboyPerfilRow row,
            IReadOnlyCollection<MotoboyPerfilVinculoRow> vinculos, int actorUserId, bool alteraCadastro)
        {
            if (row.UsuarioId.HasValue)
            {
                await EnsureTargetUserAccessibleAsync(scope, row.UsuarioId.Value, actorUserId, blockSelfMutation: false, alteraConta: alteraCadastro);
            }
            // Motoboy de teste do simulador pode nao ter usuario: o escopo vem so do vinculo com a loja.
            else if (!scope.IsSuperAdmin && !vinculos.Any(item => item.Ativo && NoEscopo(scope, item)))
            {
                throw new UnauthorizedAccessException("Motoboy fora do seu escopo.");
            }

            // O cadastro do motoboy (documentos, Pix, banco) vale para todas as lojas dele.
            if (alteraCadastro && !scope.IsSuperAdmin && vinculos.Any(item => item.Ativo && !NoEscopo(scope, item)))
            {
                throw new UnauthorizedAccessException(MensagemContaCompartilhada);
            }
        }

        private const string MensagemContaCompartilhada =
            "Esta pessoa tambem atua em outra loja ou empresa. So quem administra todos esses acessos, ou a Gestao Zippy, pode alterar a conta.";

        private static bool NoEscopo(GestaoEmpresaScope scope, MotoboyPerfilVinculoRow vinculo) =>
            IsCompanyManager(scope)
                ? vinculo.EmpresaId == scope.EmpresaId
                : vinculo.EstabelecimentoId == scope.EstabelecimentoId;

        private static IReadOnlyCollection<MotoboyPerfilVinculoRow> VinculosNoEscopo(
            GestaoEmpresaScope scope, IReadOnlyCollection<MotoboyPerfilVinculoRow> vinculos) =>
            scope.IsSuperAdmin ? vinculos : vinculos.Where(item => NoEscopo(scope, item)).ToArray();

        /// <summary>Internal (nao private) para ser testada direto por Tests/Unit/MotoboyPerfilTests.cs, sem mock de repositorio.</summary>
        internal static MotoboyPerfilUpdateCommand BuildMotoboyPerfilCommand(AtualizarMotoboyPerfilRequest request)
        {
            var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            string? cpf = null;
            if (!string.IsNullOrWhiteSpace(request.Cpf))
            {
                try
                {
                    cpf = ClienteRules.Cpf(request.Cpf);
                }
                catch (DeliveryDomainException)
                {
                    AddError(errors, "cpf", "CPF invalido.");
                }
            }

            if (request.DataNascimento.HasValue)
            {
                var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
                if (request.DataNascimento.Value > hoje || CalcularIdade(request.DataNascimento.Value, hoje) < 18)
                {
                    AddError(errors, "dataNascimento", "Data de nascimento invalida: motoboy deve ser maior de idade.");
                }
            }

            var tipoVeiculo = NormalizeToken(request.TipoVeiculo);
            if (!string.IsNullOrEmpty(tipoVeiculo) && Array.IndexOf(MotoboyVehicleTypes, tipoVeiculo) < 0)
            {
                AddError(errors, "tipoVeiculo", "Tipo de veiculo invalido. Use: " + string.Join(", ", MotoboyVehicleTypes) + ".");
            }

            var pixTipo = NormalizeToken(request.PixTipo);
            if (!string.IsNullOrEmpty(pixTipo) && Array.IndexOf(MotoboyPixTypes, pixTipo) < 0)
            {
                AddError(errors, "pixTipo", "Tipo de chave Pix invalido. Use: " + string.Join(", ", MotoboyPixTypes) + ".");
            }

            var statusCadastro = string.IsNullOrWhiteSpace(request.StatusCadastro) ? "ativo" : NormalizeToken(request.StatusCadastro);
            if (Array.IndexOf(MotoboyCadastroStatuses, statusCadastro) < 0)
            {
                AddError(errors, "statusCadastro", "Status invalido. Use: " + string.Join(", ", MotoboyCadastroStatuses) + ".");
            }

            ThrowIfValidationErrors(errors);

            return new MotoboyPerfilUpdateCommand
            {
                Nome = TrimOrNull(request.Nome),
                Telefone = TrimOrNull(request.Telefone),
                Cpf = cpf,
                DataNascimento = request.DataNascimento,
                Cep = TrimOrNull(request.Cep),
                Logradouro = TrimOrNull(request.Logradouro),
                Numero = TrimOrNull(request.Numero),
                Complemento = TrimOrNull(request.Complemento),
                Bairro = TrimOrNull(request.Bairro),
                Cidade = TrimOrNull(request.Cidade),
                Uf = string.IsNullOrWhiteSpace(request.Uf) ? null : request.Uf.Trim().ToUpperInvariant(),
                TipoVeiculo = string.IsNullOrEmpty(tipoVeiculo) ? null : tipoVeiculo,
                PlacaMoto = TrimOrNull(request.PlacaMoto)?.ToUpperInvariant(),
                MarcaMoto = TrimOrNull(request.MarcaMoto),
                ModeloMoto = TrimOrNull(request.ModeloMoto),
                RenavamMoto = TrimOrNull(request.RenavamMoto),
                CnhNumero = TrimOrNull(request.CnhNumero),
                CnhCategoria = string.IsNullOrWhiteSpace(request.CnhCategoria) ? null : request.CnhCategoria.Trim().ToUpperInvariant(),
                CnhValidade = request.CnhValidade,
                PixTipo = string.IsNullOrEmpty(pixTipo) ? null : pixTipo,
                PixChave = TrimOrNull(request.PixChave),
                BancoNome = TrimOrNull(request.BancoNome),
                BancoAgencia = TrimOrNull(request.BancoAgencia),
                BancoConta = TrimOrNull(request.BancoConta),
                StatusCadastro = statusCadastro
            };
        }

        private static MotoboyPerfilDto MapPerfilMotoboy(MotoboyPerfilRow row, IReadOnlyCollection<MotoboyPerfilVinculoRow> vinculos)
        {
            return new MotoboyPerfilDto
            {
                MotoboyId = row.MotoboyId,
                Nome = row.Nome,
                Avatar = row.Avatar,
                Telefone = row.Telefone,
                Cpf = row.Cpf,
                DataNascimento = row.DataNascimento,
                Cep = row.Cep,
                Logradouro = row.Logradouro,
                Numero = row.Numero,
                Complemento = row.Complemento,
                Bairro = row.Bairro,
                Cidade = row.Cidade,
                Uf = row.Uf,
                TipoVeiculo = row.TipoVeiculo,
                PlacaMoto = row.PlacaMoto,
                MarcaMoto = row.MarcaMoto,
                ModeloMoto = row.ModeloMoto,
                RenavamMoto = row.RenavamMoto,
                CnhNumero = row.CnhNumero,
                CnhCategoria = row.CnhCategoria,
                CnhValidade = row.CnhValidade,
                CnhVencida = row.CnhValidade.HasValue && row.CnhValidade.Value < DateOnly.FromDateTime(DateTime.UtcNow),
                PixTipo = row.PixTipo,
                PixChave = row.PixChave,
                BancoNome = row.BancoNome,
                BancoAgencia = row.BancoAgencia,
                BancoConta = row.BancoConta,
                StatusCadastro = row.StatusCadastro,
                Vinculos = vinculos.Select(v => new MotoboyPerfilVinculoDto
                {
                    EstabelecimentoId = v.EstabelecimentoId,
                    EstabelecimentoNome = v.EstabelecimentoNome,
                    Ativo = v.Ativo
                }).ToArray()
            };
        }

        private static int CalcularIdade(DateOnly nascimento, DateOnly referencia)
        {
            var idade = referencia.Year - nascimento.Year;
            if (nascimento > referencia.AddYears(-idade))
            {
                idade--;
            }
            return idade;
        }

        private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private async Task TryEnsureAgenteAsync(GestaoPersistenciaUsuarioCommand command, int userId)
        {
            if (_agenteRepository == null) return;

            bool customHas = false;
            if (!string.IsNullOrWhiteSpace(command.PermissoesCustomizadasJson))
            {
                try
                {
                    var parsed = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(command.PermissoesCustomizadasJson);
                    customHas = parsed != null
                        && parsed.TryGetValue("WhatsApp", out var actions)
                        && actions.Any(a => string.Equals(a, "assumir_conversa", StringComparison.OrdinalIgnoreCase));
                }
                catch { /* JSON inválido — ignora */ }
            }

            bool roleHas = false;
            if (!string.IsNullOrWhiteSpace(command.EstablishmentRole))
            {
                var role = RoleCatalog.Normalize(command.EstablishmentRole);
                var defaults = await _repository.ListarPermissoesPadraoPorTipoAsync(new[] { role });
                roleHas = defaults.TryGetValue(role, out var rolePerms)
                    && rolePerms.TryGetValue("WhatsApp", out var roleActions)
                    && roleActions.Any(a => string.Equals(a, "assumir_conversa", StringComparison.OrdinalIgnoreCase));
            }

            if (!customHas && !roleHas) return;

            try { await _agenteRepository.EnsureAgenteAsync(userId); }
            catch (Exception ex) { _logger.LogWarning(ex, "Falha ao garantir agente para usuario {Id}", userId); }
        }

        private async Task<IReadOnlyCollection<GestaoUsuarioDto>> ListarUsuariosInternalAsync(GestaoEmpresaScope scope, int? specificUserId)
        {
            EnsureCanViewManagement(scope);

            var summaries = await _repository.ListarUsuariosResumoAsync(
                scope.IsSuperAdmin ? null : scope.EmpresaId,
                scope.IsSuperAdmin || IsCompanyManager(scope) ? null : scope.EstabelecimentoId,
                scope.IsSuperAdmin);
            summaries = summaries.Where(item => scope.IsSuperAdmin || !item.IsSuperAdmin).ToArray();
            var summaryRows = specificUserId.HasValue
                ? summaries.Where(item => item.Id == specificUserId.Value).ToArray()
                : summaries.ToArray();

            if (summaryRows.Length == 0)
            {
                return Array.Empty<GestaoUsuarioDto>();
            }

            var companies = await _repository.ListarUsuarioEmpresasAsync(
                scope.IsSuperAdmin ? null : scope.EmpresaId,
                scope.IsSuperAdmin || IsCompanyManager(scope) ? null : scope.EstabelecimentoId,
                scope.IsSuperAdmin);
            var establishments = await _repository.ListarUsuarioEstabelecimentosAsync(
                scope.IsSuperAdmin ? null : scope.EmpresaId,
                scope.IsSuperAdmin || IsCompanyManager(scope) ? null : scope.EstabelecimentoId);
            var empresasDisponiveis = (await _repository.ListarEmpresasAsync(scope.IsSuperAdmin ? null : scope.EmpresaId))
                .ToDictionary(item => item.Id, item => item.NomeFantasia, EqualityComparer<Guid>.Default);

            var companyRows = specificUserId.HasValue
                ? companies.Where(item => item.UserId == specificUserId.Value).ToArray()
                : companies.ToArray();
            var establishmentRows = specificUserId.HasValue
                ? establishments.Where(item => item.UserId == specificUserId.Value).ToArray()
                : establishments.ToArray();

            var roles = companyRows.Select(item => RoleCatalog.Normalize(item.TipoAcesso))
                .Concat(establishmentRows.Select(item => RoleCatalog.Normalize(item.TipoAcesso)))
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var defaultPermissionsByRole = await _repository.ListarPermissoesPadraoPorTipoAsync(roles);

            var result = new List<GestaoUsuarioDto>(summaryRows.Length);
            foreach (var summary in summaryRows)
            {
                var userCompanies = companyRows.Where(item => item.UserId == summary.Id).ToList();
                var userEstablishments = establishmentRows.Where(item => item.UserId == summary.Id).ToList();

                var vinculos = new List<GestaoUsuarioVinculoDto>();
                foreach (var row in userEstablishments)
                {
                    vinculos.Add(new GestaoUsuarioVinculoDto
                    {
                        VinculoId = row.VinculoId,
                        EmpresaId = row.EmpresaId,
                        EstabelecimentoId = row.EstabelecimentoId,
                        EstabelecimentoNome = row.EstabelecimentoNome,
                        TipoEstabelecimento = row.TipoEstabelecimentoSlug,
                        TipoAcesso = RoleCatalog.Normalize(row.TipoAcesso),
                        Status = summary.DeletedAt.HasValue ? "inativo" : NormalizeStatus(row.Status),
                        OrigemEscopo = "estabelecimento",
                        Permissoes = BuildEffectivePermissions(defaultPermissionsByRole, row.TipoAcesso, row.PermissoesCustomizadas)
                    });
                }

                foreach (var row in userCompanies.OrderByDescending(item => RoleCatalog.Rank(item.TipoAcesso, summary.IsSuperAdmin)))
                {
                    vinculos.Add(new GestaoUsuarioVinculoDto
                    {
                        VinculoId = row.VinculoId,
                        EmpresaId = row.EmpresaId,
                        EstabelecimentoId = null,
                        EstabelecimentoNome = null,
                        TipoEstabelecimento = null,
                        TipoAcesso = summary.IsSuperAdmin ? "super_admin" : RoleCatalog.Normalize(row.TipoAcesso),
                        Status = summary.DeletedAt.HasValue ? "inativo" : NormalizeStatus(row.Status),
                        OrigemEscopo = "empresa",
                        Permissoes = BuildEffectivePermissions(defaultPermissionsByRole, row.TipoAcesso, null)
                    });
                }

                if (summary.IsSuperAdmin && vinculos.Count == 0)
                {
                    vinculos.Add(new GestaoUsuarioVinculoDto
                    {
                        VinculoId = Guid.NewGuid(),
                        EmpresaId = scope.EmpresaId,
                        EstabelecimentoId = null,
                        EstabelecimentoNome = null,
                        TipoEstabelecimento = null,
                        TipoAcesso = "super_admin",
                        Status = summary.DeletedAt.HasValue ? "inativo" : "ativo",
                        OrigemEscopo = "empresa",
                        Permissoes = null
                    });
                }

                vinculos = vinculos
                    .OrderByDescending(item => RoleCatalog.Rank(item.TipoAcesso, string.Equals(item.TipoAcesso, "super_admin", StringComparison.OrdinalIgnoreCase)))
                    .ThenBy(item => item.EstabelecimentoNome)
                    .ToList();

                var empresaVinculo = userCompanies.FirstOrDefault();
                var estabelecimentoVinculo = userEstablishments.FirstOrDefault();
                var empresaAtualId = empresaVinculo?.EmpresaId ?? estabelecimentoVinculo?.EmpresaId ?? scope.EmpresaId ?? Guid.Empty;
                var empresaAtualNome = empresaVinculo?.EmpresaNome
                    ?? (empresaAtualId != Guid.Empty && empresasDisponiveis.TryGetValue(empresaAtualId, out var nome)
                        ? nome
                        : string.Empty);

                result.Add(new GestaoUsuarioDto
                {
                    Id = summary.Id,
                    Nome = summary.Nome,
                    Email = summary.Email,
                    Telefone = summary.TelefoneE164,
                    Status = summary.DeletedAt.HasValue ? "inativo" : "ativo",
                    IsSuperAdmin = summary.IsSuperAdmin,
                    CreatedAt = summary.CreatedAt,
                    UltimoAcesso = null,
                    Veiculo = null,
                    RaioMaxKm = null,
                    TaxaBase = null,
                    Empresa = empresaAtualId == Guid.Empty
                        ? null
                        : new GestaoUsuarioEmpresaDto
                        {
                            Id = empresaAtualId,
                            Nome = empresaAtualNome
                        },
                    Vinculos = vinculos
                });
            }

            if (_identidadeWhatsapp != null)
            {
                try
                {
                    var estados = await _identidadeWhatsapp.EstadosAsync(summaryRows
                        .Select(item => new UsuarioIdentidade(item.Id, item.TelefoneE164, !item.DeletedAt.HasValue))
                        .ToArray());
                    foreach (var item in result)
                    {
                        item.WhatsappEstado = estados.TryGetValue(item.Id, out var estado) ? estado : EstadoVinculoWhatsapp.NaoVerificado;
                    }
                }
                catch (Exception ex)
                {
                    // Lista nao cai por causa do WhatsApp (ex.: migration _05 ainda nao aplicada); fica "nao_verificado".
                    _logger.LogWarning(ex, "Falha ao ler o estado do WhatsApp dos usuarios.");
                }
            }

            return result;
        }

        private async Task<GestaoPersistenciaUsuarioCommand> BuildSaveUsuarioCommandAsync(
            GestaoEmpresaScope scope,
            int actorUserId,
            SalvarUsuarioRequest request,
            int? targetUserId,
            IReadOnlyDictionary<string, List<string>>? permissoesDoAtor = null)
        {
            var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            ValidateRequired(request.Nome, "nome", "Nome obrigatorio.", errors);
            ValidateRequired(request.Email, "email", "E-mail obrigatorio.", errors);
            ValidateOptionalEmail(request.Email, "email", "E-mail invalido.", errors);
            string? telefoneE164 = null;
            if (request.Telefone != null && !APIBack.Automation.Helpers.TelefoneHelper.TryNormalizarE164(request.Telefone, out telefoneE164))
            {
                AddError(errors, "telefone", "Telefone invalido. Use DDD + numero (ex.: (34) 99148-0112).");
            }

            ValidateRequired(request.TipoUsuario, "tipoUsuario", "Tipo de usuario obrigatorio.", errors);
            if (!targetUserId.HasValue)
            {
                ValidateRequired(request.SenhaInicial, "senhaInicial", "Senha inicial obrigatoria.", errors);
            }
            ValidatePassword(request.SenhaInicial, "senhaInicial", !targetUserId.HasValue, errors);

            var tipoUsuario = RoleCatalog.Normalize(request.TipoUsuario);
            if (string.IsNullOrWhiteSpace(tipoUsuario))
            {
                AddError(errors, "tipoUsuario", "Tipo de usuario obrigatorio.");
            }

            var targetEmpresaId = scope.IsSuperAdmin ? request.EmpresaId : scope.EmpresaId;
            if (!targetEmpresaId.HasValue || targetEmpresaId.Value == Guid.Empty)
            {
                AddError(errors, "empresaId", "Empresa obrigatoria.");
            }

            if (!scope.IsSuperAdmin && request.EmpresaId.HasValue && scope.EmpresaId.HasValue && request.EmpresaId.Value != scope.EmpresaId.Value)
            {
                AddError(errors, "empresaId", "Voce so pode usar a empresa atual.");
            }

            var establishmentIds = request.EstabelecimentoIds?
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToArray() ?? Array.Empty<Guid>();

            if (tipoUsuario != "super_admin" && establishmentIds.Length == 0)
            {
                AddError(errors, "estabelecimentoIds", "Informe ao menos um estabelecimento.");
            }

            var selectedEstablishments = establishmentIds.Length > 0
                ? (await _repository.ListarEstabelecimentosPorIdsAsync(establishmentIds)).ToList()
                : new List<GestaoTargetEstabelecimento>();

            if (establishmentIds.Length > 0 && selectedEstablishments.Count != establishmentIds.Length)
            {
                AddError(errors, "estabelecimentoIds", "Um ou mais estabelecimentos informados nao existem.");
            }

            if (targetEmpresaId.HasValue)
            {
                foreach (var establishment in selectedEstablishments)
                {
                    if (establishment.EmpresaId != targetEmpresaId.Value)
                    {
                        AddError(errors, "estabelecimentoIds", "Todos os estabelecimentos devem pertencer a mesma empresa.");
                        break;
                    }
                }
            }

            if (selectedEstablishments.Any(item => !item.Ativo || !string.Equals(item.Status, "ativo", StringComparison.OrdinalIgnoreCase)))
            {
                AddError(errors, "estabelecimentoIds", "Selecione apenas estabelecimentos ativos.");
            }

            if (!scope.IsSuperAdmin && !IsCompanyManager(scope) && IsEstablishmentManager(scope))
            {
                if (!scope.EstabelecimentoId.HasValue)
                {
                    AddError(errors, "estabelecimentoIds", "Selecione um estabelecimento valido.");
                }
                else if (establishmentIds.Length == 0 || establishmentIds.Any(item => item != scope.EstabelecimentoId.Value))
                {
                    AddError(errors, "estabelecimentoIds", "Gerente de estabelecimento so pode atuar no estabelecimento atual.");
                }
            }

            if (!scope.IsSuperAdmin && RoleCatalog.IsManagerRole(tipoUsuario))
            {
                AddError(errors, "tipoUsuario", "Somente o super admin pode criar ou editar gerentes.");
            }

            string companyRole;
            string? establishmentRole;
            bool targetIsSuperAdmin = false;

            switch (tipoUsuario)
            {
                case "super_admin":
                    if (!scope.IsSuperAdmin)
                    {
                        AddError(errors, "tipoUsuario", "Somente o super admin pode criar outro super admin.");
                    }

                    companyRole = "dono";
                    establishmentRole = null;
                    targetIsSuperAdmin = true;
                    break;
                case "gerente_empresa":
                    if (establishmentIds.Length == 0)
                    {
                        AddError(errors, "estabelecimentoIds", "Gerente da empresa precisa de ao menos um estabelecimento.");
                    }

                    companyRole = "gerente_empresa";
                    establishmentRole = "gerente_estabelecimento";
                    break;
                case "gerente_estabelecimento":
                    if (establishmentIds.Length != 1)
                    {
                        AddError(errors, "estabelecimentoIds", "Gerente de estabelecimento exige exatamente um estabelecimento.");
                    }

                    companyRole = "colaborador";
                    establishmentRole = "gerente_estabelecimento";
                    break;
                default:
                    companyRole = "colaborador";
                    establishmentRole = tipoUsuario;
                    break;
            }

            if (!RoleCatalog.IsManagerRole(tipoUsuario))
            {
                foreach (var establishment in selectedEstablishments)
                {
                    if (!RoleCatalog.IsAllowedForEstablishmentType(tipoUsuario, establishment.TipoEstabelecimentoNome))
                    {
                        AddError(errors, "tipoUsuario", "Tipo de usuario nao permitido para um dos estabelecimentos selecionados.");
                        break;
                    }
                }
            }

            if (errors.Count == 0 && await _repository.EmailExisteAsync(request.Email.Trim(), targetUserId))
            {
                AddError(errors, "email", "E-mail ja cadastrado.");
            }

            if (errors.Count > 0)
            {
                throw new AdminUsuarioValidationException("Dados invalidos.", errors);
            }

            var modulosAtivosSelecionados = selectedEstablishments
                .SelectMany(e => EstabelecimentoModuleMapper.ToUiModules(e.Nome, e.ModulosAtivosRaw))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            string? permissionsJson;
            if (request.Permissoes != null && request.Permissoes.Count > 0)
            {
                var pedidas = request.Permissoes;
                // Dono e gerente da empresa recebem o catalogo inteiro; o gerente de uma loja so entrega o que pode.
                if (!scope.IsSuperAdmin && !IsCompanyManager(scope))
                {
                    pedidas = ConcessaoDePermissoes.Limitar(pedidas, await PermissoesConcediveisAsync(
                        permissoesDoAtor, establishmentRole, targetUserId, establishmentIds));
                }
                permissionsJson = JsonSerializer.Serialize(CardapioPermissionBridge.Apply(pedidas, modulosAtivosSelecionados.ToArray()));
            }
            else if (!targetUserId.HasValue && !string.IsNullOrWhiteSpace(establishmentRole))
            {
                // Nova criação sem permissões explícitas: usa template do cargo filtrado pelos módulos do estabelecimento
                var roleNorm = RoleCatalog.Normalize(establishmentRole);
                var padrao = await _repository.ListarPermissoesPadraoPorTipoAsync(new[] { roleNorm });
                if (padrao.TryGetValue(roleNorm, out var templatePorModulo) && templatePorModulo.Count > 0)
                {
                    var permissoesFiltradas = modulosAtivosSelecionados.Count > 0
                        ? templatePorModulo
                            .Where(kvp => modulosAtivosSelecionados.Contains(kvp.Key))
                            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase)
                        : templatePorModulo;
                    var permissoesAjustadas = CardapioPermissionBridge.Apply(permissoesFiltradas, modulosAtivosSelecionados.ToArray());
                    permissionsJson = permissoesAjustadas.Count > 0 ? JsonSerializer.Serialize(permissoesAjustadas) : null;
                }
                else
                {
                    permissionsJson = null;
                }
            }
            else
            {
                permissionsJson = null;
            }

            return new GestaoPersistenciaUsuarioCommand
            {
                UsuarioId = targetUserId,
                Nome = request.Nome.Trim(),
                Email = request.Email.Trim(),
                TelefoneE164 = telefoneE164,
                TelefoneInformado = request.Telefone != null,
                SenhaHash = string.IsNullOrWhiteSpace(request.SenhaInicial) ? null : PasswordSecurity.Hash(request.SenhaInicial.Trim()),
                IsSuperAdmin = targetIsSuperAdmin,
                EmpresaId = targetEmpresaId!.Value,
                CompanyRole = companyRole,
                EstablishmentRole = establishmentRole,
                EstabelecimentoIds = establishmentIds,
                PermissoesCustomizadasJson = permissionsJson,
                ActorUserId = actorUserId
            };
        }

        /// <summary>O que o ator tem, o padrao do cargo escolhido e o que a pessoa ja tinha nas lojas deste salvamento.</summary>
        private async Task<IReadOnlyCollection<IReadOnlyDictionary<string, List<string>>>> PermissoesConcediveisAsync(
            IReadOnlyDictionary<string, List<string>>? permissoesDoAtor, string? establishmentRole, int? targetUserId, Guid[] establishmentIds)
        {
            var fontes = new List<IReadOnlyDictionary<string, List<string>>>();
            if (permissoesDoAtor != null) fontes.Add(permissoesDoAtor);

            var cargo = RoleCatalog.Normalize(establishmentRole);
            if (!string.IsNullOrWhiteSpace(cargo))
            {
                var padrao = await _repository.ListarPermissoesPadraoPorTipoAsync(new[] { cargo });
                if (padrao.TryGetValue(cargo, out var porModulo)) fontes.Add(porModulo);
            }

            if (targetUserId.HasValue)
            {
                var vinculos = await _repository.ObterUsuarioEstabelecimentosAsync(targetUserId.Value);
                foreach (var vinculo in vinculos.Where(item => establishmentIds.Contains(item.EstabelecimentoId)))
                {
                    ParseCustomPermissionPayload(vinculo.PermissoesCustomizadas, out var gravadas, out _);
                    fontes.Add(gravadas);
                }
            }

            return fontes;
        }

        private async Task EnsureTargetUserAccessibleAsync(GestaoEmpresaScope scope, int targetUserId, int actorUserId, bool blockSelfMutation, bool alteraConta)
        {
            if (blockSelfMutation && targetUserId == actorUserId)
            {
                throw new UnauthorizedAccessException("Voce nao pode alterar ou remover o proprio usuario por este fluxo.");
            }

            var target = await _repository.ObterUsuarioResumoAsync(targetUserId)
                ?? throw new KeyNotFoundException("Usuario nao encontrado.");
            var companies = await _repository.ObterUsuarioEmpresasAsync(targetUserId);
            var establishments = await _repository.ObterUsuarioEstabelecimentosAsync(targetUserId);

            var accessible = scope.IsSuperAdmin || (!target.IsSuperAdmin &&
                (IsCompanyManager(scope)
                    ? scope.EmpresaId.HasValue && (companies.Any(item => item.EmpresaId == scope.EmpresaId.Value) || establishments.Any(item => item.EmpresaId == scope.EmpresaId.Value))
                    : scope.EstabelecimentoId.HasValue && establishments.Any(item => item.EstabelecimentoId == scope.EstabelecimentoId.Value)));

            if (!accessible)
            {
                throw new UnauthorizedAccessException("Usuario fora do seu escopo.");
            }

            var targetMaxRank = companies.Select(item => RoleCatalog.Rank(item.TipoAcesso, target.IsSuperAdmin))
                .Concat(establishments.Select(item => RoleCatalog.Rank(item.TipoAcesso, target.IsSuperAdmin)))
                .DefaultIfEmpty(RoleCatalog.Rank(target.IsSuperAdmin ? "super_admin" : string.Empty, target.IsSuperAdmin))
                .Max();
            var actorRank = Math.Max(
                RoleCatalog.Rank(scope.CompanyRole, scope.IsSuperAdmin),
                RoleCatalog.Rank(scope.EstablishmentRole, scope.IsSuperAdmin));

            if (!scope.IsSuperAdmin && actorRank <= targetMaxRank)
            {
                throw new UnauthorizedAccessException("Voce so pode gerenciar usuarios abaixo do seu nivel.");
            }

            // Senha, e-mail, status e exclusao valem para a conta inteira, nao so para o vinculo do ator.
            if (alteraConta && !scope.IsSuperAdmin &&
                (companies.Any(item => item.EmpresaId != scope.EmpresaId)
                    || establishments.Any(item => item.EmpresaId != scope.EmpresaId)
                    || (!IsCompanyManager(scope) && establishments.Any(item => item.EstabelecimentoId != scope.EstabelecimentoId))))
            {
                throw new UnauthorizedAccessException(MensagemContaCompartilhada);
            }
        }

        private static void ValidatePlanoDeTeste(SalvarEstabelecimentoRequest request, string fieldPrefix,
            Dictionary<string, List<string>> errors)
        {
            var modo = ModosDoTeste.Normalizar(request.PlanoTeste);
            if (modo == null)
            {
                AddError(errors, BuildFieldPath(fieldPrefix, "planoTeste"), "Opcao invalida: use padrao, personalizado ou nenhum.");
            }
            else if (modo == ModosDoTeste.Personalizado)
            {
                var escolhidos = request.ModulosTeste ?? new List<string>();
                if (escolhidos.Count == 0 || escolhidos.Any(m => !PlanoDeTeste.ModuloConhecido(m)))
                    AddError(errors, BuildFieldPath(fieldPrefix, "modulosTeste"), "Escolha modulos validos para o teste.");
            }
            else if (modo == ModosDoTeste.Nenhum && string.IsNullOrWhiteSpace(request.PlanoComercial))
            {
                AddError(errors, BuildFieldPath(fieldPrefix, "planoComercial"), "Escolha o plano da loja sem plano de teste.");
            }
        }

        private static void ValidateSalvarEmpresaRequest(SalvarEmpresaRequest request)
        {
            var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            ValidateRequired(request.NomeFantasia, "nomeFantasia", "Nome fantasia obrigatorio.", errors);
            ValidateOptionalCnpj(request.Cnpj, "cnpj", "CNPJ deve conter 14 digitos.", errors);
            ValidateOptionalEmail(request.Email, "email", "E-mail invalido.", errors);

            if (request.InitialEstablishment != null)
            {
                ValidateSalvarEstabelecimentoRequest(
                    request.InitialEstablishment,
                    requireEmpresaId: false,
                    fieldPrefix: "initialEstablishment.",
                    errors);
            }

            ThrowIfValidationErrors(errors);
        }

        private static void ValidateSalvarEstabelecimentoRequest(
            SalvarEstabelecimentoRequest request,
            bool requireEmpresaId,
            string fieldPrefix = "",
            Dictionary<string, List<string>>? externalErrors = null)
        {
            var errors = externalErrors ?? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            if (requireEmpresaId && (!request.EmpresaId.HasValue || request.EmpresaId.Value == Guid.Empty))
            {
                AddError(errors, BuildFieldPath(fieldPrefix, "empresaId"), "Empresa obrigatoria.");
            }

            ValidateRequired(
                request.NomeFantasia,
                BuildFieldPath(fieldPrefix, "nomeFantasia"),
                fieldPrefix.Length == 0 ? "Nome fantasia obrigatorio." : "Nome fantasia do estabelecimento obrigatorio.",
                errors);
            ValidateOptionalCnpj(
                request.CnpjLoja,
                BuildFieldPath(fieldPrefix, "cnpjLoja"),
                "CNPJ do estabelecimento deve conter 14 digitos.",
                errors);
            ValidateOptionalWhatsappE164(
                request.WhatsappE164,
                BuildFieldPath(fieldPrefix, "whatsappE164"),
                "WhatsApp deve estar em formato E.164 valido.",
                errors);
            ValidateOptionalEmail(
                request.Email,
                BuildFieldPath(fieldPrefix, "email"),
                "E-mail invalido.",
                errors);
            ValidateOptionalCep(
                request.Cep,
                BuildFieldPath(fieldPrefix, "cep"),
                "CEP deve conter 8 digitos.",
                errors);
            ValidateOptionalUf(
                request.Uf,
                BuildFieldPath(fieldPrefix, "uf"),
                "UF deve conter 2 letras.",
                errors);
            ValidateOptionalLatitude(
                request.Latitude,
                BuildFieldPath(fieldPrefix, "latitude"),
                errors);
            ValidateOptionalLongitude(
                request.Longitude,
                BuildFieldPath(fieldPrefix, "longitude"),
                errors);
            ValidateOptionalNonNegative(
                request.RaioEntregaKm,
                BuildFieldPath(fieldPrefix, "raioEntregaKm"),
                "Raio de entrega deve ser maior ou igual a zero.",
                errors);
            ValidateOptionalNonNegative(
                request.PedidoMinimo,
                BuildFieldPath(fieldPrefix, "pedidoMinimo"),
                "Pedido minimo deve ser maior ou igual a zero.",
                errors);
            ValidateOptionalNonNegative(
                request.TaxaEntregaFixa,
                BuildFieldPath(fieldPrefix, "taxaEntregaFixa"),
                "Taxa de entrega fixa deve ser maior ou igual a zero.",
                errors);
            ValidateOptionalNonNegative(
                request.TaxaEntregaPorKm,
                BuildFieldPath(fieldPrefix, "taxaEntregaPorKm"),
                "Taxa de entrega por km deve ser maior ou igual a zero.",
                errors);
            ValidateOptionalPositiveInt(
                request.TempoPreparoMin,
                BuildFieldPath(fieldPrefix, "tempoPreparoMin"),
                "Tempo de preparo deve ser maior que zero.",
                errors);
            ValidateWabaFields(request, fieldPrefix, errors);
            ValidatePlanoDeTeste(request, fieldPrefix, errors);

            if (externalErrors == null)
            {
                ThrowIfValidationErrors(errors);
            }
        }

        private static GestaoEmpresaDto MapEmpresa(GestaoEmpresaRow row)
        {
            return new GestaoEmpresaDto
            {
                Id = row.Id,
                IdInt = row.IdInt,
                NomeFantasia = row.NomeFantasia,
                RazaoSocial = row.RazaoSocial,
                Cnpj = row.Cnpj,
                Email = row.Email,
                Telefone = row.Telefone,
                Site = row.Site,
                ImagemCapa = null,
                CidadeBase = row.CidadeBase,
                TipoOrganizacao = string.IsNullOrWhiteSpace(row.TipoOrganizacao) ? "empresa" : row.TipoOrganizacao,
                Ativa = row.Ativa,
                Pausada = row.Pausada,
                StatusOperacional = !row.Ativa
                    ? "desativada"
                    : row.Pausada
                        ? "pausada"
                        : "ativo",
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                Plano = null
            };
        }

        private static GestaoContatoPausadoDto MapContatoPausado(GestaoContatoPausadoRow row)
        {
            return new GestaoContatoPausadoDto
            {
                ConversaId = row.ConversaId,
                EmpresaId = row.EmpresaId,
                EmpresaNome = row.EmpresaNome,
                EstabelecimentoId = row.EstabelecimentoId,
                EstabelecimentoNome = row.EstabelecimentoNome,
                ClienteId = row.ClienteId,
                ClienteNome = row.ClienteNome,
                Telefone = row.Telefone,
                PrimeiraMensagem = row.PrimeiraMensagem,
                UltimaMensagem = row.UltimaMensagem,
                PrimeiraMensagemEm = row.PrimeiraMensagemEm,
                UltimaMensagemEm = row.UltimaMensagemEm,
                Status = string.IsNullOrWhiteSpace(row.Status) ? "empresa_pausada" : row.Status
            };
        }

        private sealed record WhatsappDaLoja(AtendimentoAtor Ator, string Modo, string? PhoneNumberId);

        /// <summary>
        /// Valida o bloco whatsapp do cadastro. Nulo quando nao ha nada a criar na loja (sem bloco, ou "proprio_depois": o cliente conecta
        /// o numero dele depois, pelo painel). zippy e central so a Gestao.
        /// </summary>
        private async Task<WhatsappDaLoja?> PrepararWhatsappAsync(int userId, bool gestao, EstabelecimentoWhatsappRequest? bloco)
        {
            if (bloco == null) return null;

            var modo = (bloco.Modo ?? string.Empty).Trim().ToLowerInvariant();
            if (modo == "proprio_depois") return null;

            if (modo != "zippy" && modo != "central")
            {
                throw new WhatsappException(new WhatsappErro(WhatsappCodigos.CampoInvalido,
                    "Modo do WhatsApp invalido.",
                    "Escolha \"zippy\" (numero da Zippy), \"central\" (numero central de testes) ou \"proprio_depois\" (o cliente conecta o dele depois).",
                    "whatsapp.modo"));
            }

            if (!gestao) throw new UnauthorizedAccessException("Somente a Gestão pode criar a loja já com número de WhatsApp da Zippy ou o central de testes.");
            if (_canaisWhatsapp == null || _canalCentral == null) throw new InvalidOperationException("Servico de WhatsApp indisponivel.");

            var ator = new AtendimentoAtor(userId, true, null, (_, _) => true);
            if (modo == "zippy")
            {
                await _canaisWhatsapp.PreverNumeroZippyAsync(ator, bloco.PhoneNumberId);
                return new WhatsappDaLoja(ator, modo, bloco.PhoneNumberId?.Trim());
            }

            if (await _canalCentral.ObterAsync(ator) == null)
            {
                throw new WhatsappException(new WhatsappErro(WhatsappCodigos.CampoInvalido,
                    "Ainda nao existe o numero central de testes.",
                    "Cadastre o numero central em Gestao > Numero central de testes antes, ou escolha outro modo de WhatsApp para esta loja.",
                    "whatsapp.modo"));
            }

            return new WhatsappDaLoja(ator, modo, null);
        }

        private async Task CriarWhatsappDaLojaAsync(WhatsappDaLoja whatsapp, Guid estabelecimentoId, string nomeLoja)
        {
            try
            {
                if (whatsapp.Modo == "zippy")
                {
                    await _canaisWhatsapp!.CriarAsync(whatsapp.Ator, estabelecimentoId,
                        new CanalRequest(whatsapp.PhoneNumberId, null, nomeLoja, null, null, null, OrigemCanal.Zippy));
                }
                else
                {
                    await _canalCentral!.SalvarAsync(whatsapp.Ator, new CanalCentralRequest(null, null, null, estabelecimentoId));
                }
            }
            catch (WhatsappException ex)
            {
                // A loja ja existe: diz isso, para ninguem recriar a loja inteira por causa do WhatsApp.
                _logger.LogWarning("Loja {Loja} criada, mas o WhatsApp falhou: {Codigo}", estabelecimentoId, ex.Erro.Codigo);
                throw new WhatsappException(
                    ex.Erro with
                    {
                        Mensagem = "A loja foi criada, mas o WhatsApp nao foi conectado: " + ex.Erro.Mensagem,
                        ComoResolver = ex.Erro.ComoResolver + " Depois, conecte o numero em Editar loja > Numeros de WhatsApp."
                    },
                    ex.Http);
            }
        }

        private static bool HasWabaData(SalvarEstabelecimentoRequest request) =>
            !string.IsNullOrWhiteSpace(request.WabaPhoneNumberId) || !string.IsNullOrWhiteSpace(request.WabaDisplayPhone);

        private static WabaPhone BuildWabaPhone(SalvarEstabelecimentoRequest request, Guid estabelecimentoId) => new()
        {
            PhoneNumberId = request.WabaPhoneNumberId?.Trim() ?? string.Empty,
            DisplayPhoneNumber = NormalizeWabaDisplayPhone(request.WabaDisplayPhone),
            IdEstabelecimento = estabelecimentoId,
            Ativo = true,
            Descricao = request.NomeFantasia
        };

        /// <summary>So digitos com DDI; sem DDI (10 ou 11 digitos) assume Brasil. Vazio vira null (nao apaga o que ja existe).</summary>
        private static string? NormalizeWabaDisplayPhone(string? value)
        {
            var digits = ExtractDigits(value ?? string.Empty);
            if (digits.Length == 0) return null;
            return digits.Length is 10 or 11 ? "55" + digits : digits;
        }

        private static void ValidateWabaFields(SalvarEstabelecimentoRequest request, string fieldPrefix, Dictionary<string, List<string>> errors)
        {
            var phoneNumberId = request.WabaPhoneNumberId?.Trim();
            if (!string.IsNullOrEmpty(phoneNumberId))
            {
                // O ID da Meta tem uns 15 digitos; um telefone tem no maximo 13. Digitar o telefone aqui quebra o envio.
                if (!phoneNumberId.All(char.IsDigit) || phoneNumberId.Length <= 13)
                {
                    AddError(errors, BuildFieldPath(fieldPrefix, "wabaPhoneNumberId"),
                        "Informe o Phone Number ID da Meta (numero longo, ~15 digitos), nao o telefone. O telefone vai no campo ao lado.");
                }
            }

            if (!string.IsNullOrWhiteSpace(request.WabaDisplayPhone))
            {
                var normalized = NormalizeWabaDisplayPhone(request.WabaDisplayPhone) ?? string.Empty;
                if (normalized.Length < 12 || normalized.Length > 15 || normalized[0] == '0')
                {
                    AddError(errors, BuildFieldPath(fieldPrefix, "wabaDisplayPhone"),
                        "Telefone do WhatsApp invalido. Use DDI + DDD + numero (ex.: 5534991480112).");
                }
            }
        }

        private static GestaoEstabelecimentoDto MapEstabelecimento(GestaoEstabelecimentoRow row, string? wabaPhoneNumberId = null, string? wabaDisplayPhone = null)
        {
            var normalizedStatus = NormalizeStatus(row.Status);

            return new GestaoEstabelecimentoDto
            {
                Id = row.Id,
                EmpresaId = row.EmpresaId,
                TipoUnidade = row.TipoUnidade,
                NomeFantasia = row.NomeFantasia,
                CnpjLoja = row.CnpjLoja,
                InscricaoEstadual = row.InscricaoEstadual,
                InscricaoMunicipal = row.InscricaoMunicipal,
                Telefone = row.Telefone,
                WhatsappE164 = row.WhatsappE164,
                Email = row.Email,
                Logradouro = row.Logradouro,
                Numero = row.Numero,
                Complemento = row.Complemento,
                Bairro = row.Bairro,
                Cidade = row.Cidade,
                Uf = row.Uf,
                Cep = row.Cep,
                Latitude = row.Latitude,
                Longitude = row.Longitude,
                UrlLogo = row.UrlLogo,
                AceitaPedidos = row.AceitaPedidos,
                TimezoneIana = row.TimezoneIana,
                RaioEntregaKm = row.RaioEntregaKm,
                PedidoMinimo = row.PedidoMinimo,
                TaxaEntregaFixa = row.TaxaEntregaFixa,
                TaxaEntregaPorKm = row.TaxaEntregaPorKm,
                TempoPreparoMin = row.TempoPreparoMin,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                TipoEstabelecimentoId = row.TipoEstabelecimentoId,
                TipoEstabelecimentoSlug = row.TipoEstabelecimentoSlug,
                TipoEstabelecimentoNome = row.TipoEstabelecimentoNome,
                Slug = row.Slug,
                ModulosAtivos = EstabelecimentoModuleMapper.ToUiModules(row.NomeFantasia, row.ModulosAtivosRaw),
                PlanoComercial = row.PlanoComercial,
                Ativo = row.Ativo,
                Status = !row.Ativo && (normalizedStatus == "ativo" || normalizedStatus == "trial")
                    ? "inativo"
                    : normalizedStatus,
                Endereco = BuildAddress(row),
                WabaPhoneNumberId = wabaPhoneNumberId,
                WabaDisplayPhone = wabaDisplayPhone
            };
        }

        private static string? BuildAddress(GestaoEstabelecimentoRow row)
        {
            var main = string.Join(", ", new[] { row.Logradouro, row.Numero }.Where(item => !string.IsNullOrWhiteSpace(item)));
            var extras = string.Join(" - ", new[] { row.Complemento, row.Bairro }.Where(item => !string.IsNullOrWhiteSpace(item)));

            if (string.IsNullOrWhiteSpace(main))
            {
                return string.IsNullOrWhiteSpace(extras) ? null : extras;
            }

            if (string.IsNullOrWhiteSpace(extras))
            {
                return main;
            }

            return $"{main} - {extras}";
        }

        /// <summary>Internal: a autorizacao do WhatsApp (IdentidadeWhatsappService) usa a mesma regra de permissao efetiva.</summary>
        internal static Dictionary<string, List<string>>? BuildEffectivePermissions(
            Dictionary<string, Dictionary<string, List<string>>> defaultsByRole,
            string? role,
            string? rawCustomPermissions)
        {
            var result = ClonePermissionMap(defaultsByRole.TryGetValue(RoleCatalog.Normalize(role), out var defaults)
                ? defaults
                : null);

            ParseCustomPermissionPayload(rawCustomPermissions, out var grants, out var revokes);

            foreach (var grant in grants)
            {
                if (!result.TryGetValue(grant.Key, out var actions))
                {
                    actions = new List<string>();
                    result[grant.Key] = actions;
                }

                foreach (var action in grant.Value)
                {
                    if (!actions.Any(item => string.Equals(item, action, StringComparison.OrdinalIgnoreCase)))
                    {
                        actions.Add(action);
                    }
                }
            }

            foreach (var revoke in revokes)
            {
                if (!result.TryGetValue(revoke.Key, out var actions))
                {
                    continue;
                }

                actions.RemoveAll(action => revoke.Value.Any(item => string.Equals(item, action, StringComparison.OrdinalIgnoreCase)));
                if (actions.Count == 0)
                {
                    result.Remove(revoke.Key);
                }
            }

            return result.Count == 0 ? null : result;
        }

        private static Dictionary<string, List<string>> ClonePermissionMap(Dictionary<string, List<string>>? source)
        {
            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (source == null)
            {
                return result;
            }

            foreach (var item in source)
            {
                result[item.Key] = item.Value
                    .Where(action => !string.IsNullOrWhiteSpace(action))
                    .Select(action => action.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            return result;
        }

        private static void ParseCustomPermissionPayload(
            string? raw,
            out Dictionary<string, List<string>> grants,
            out Dictionary<string, List<string>> revokes)
        {
            grants = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            revokes = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            try
            {
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                grants = ReadPermissionMap(root, "grants")
                    ?? ReadPermissionMap(root, "allow")
                    ?? ReadPermissionMap(root, "permissions")
                    ?? ReadPermissionMap(root, "permissoes")
                    ?? ReadDirectPermissionMap(root)
                    ?? grants;

                revokes = ReadPermissionMap(root, "revokes")
                    ?? ReadPermissionMap(root, "deny")
                    ?? revokes;
            }
            catch
            {
                // Ignora payload invalido para nao quebrar a listagem.
            }
        }

        private static Dictionary<string, List<string>>? ReadPermissionMap(JsonElement root, string propertyName)
        {
            if (!root.TryGetProperty(propertyName, out var node) || node.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return ReadDirectPermissionMap(node);
        }

        private static Dictionary<string, List<string>>? ReadDirectPermissionMap(JsonElement node)
        {
            if (node.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in node.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var actions = property.Value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString())
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Select(item => item!.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (actions.Count > 0)
                {
                    result[property.Name] = actions;
                }
            }

            return result;
        }

        private static GestaoEmpresaScope BuildScope(
            Guid? empresaId,
            Guid? estabelecimentoId,
            string? companyRole,
            string? establishmentRole,
            bool isSuperAdmin)
        {
            return new GestaoEmpresaScope
            {
                IsSuperAdmin = isSuperAdmin,
                EmpresaId = empresaId,
                EstabelecimentoId = estabelecimentoId,
                CompanyRole = RoleCatalog.Normalize(companyRole),
                EstablishmentRole = RoleCatalog.Normalize(establishmentRole)
            };
        }

        private static bool IsCompanyManager(GestaoEmpresaScope scope)
        {
            return string.Equals(scope.CompanyRole, "dono", StringComparison.OrdinalIgnoreCase)
                || string.Equals(scope.CompanyRole, "gerente_empresa", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEstablishmentManager(GestaoEmpresaScope scope)
        {
            return string.Equals(scope.EstablishmentRole, "gerente_estabelecimento", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Sem empresa (ou sem loja, para o gerente da loja) a consulta viraria global: recusa em vez de abrir tudo.</summary>
        private static bool EscopoDefinido(GestaoEmpresaScope scope) =>
            scope.IsSuperAdmin || (scope.EmpresaId.HasValue && (IsCompanyManager(scope) || scope.EstabelecimentoId.HasValue));

        private static void EnsureCanViewManagement(GestaoEmpresaScope scope)
        {
            if (scope.IsSuperAdmin || ((IsCompanyManager(scope) || IsEstablishmentManager(scope)) && EscopoDefinido(scope)))
            {
                return;
            }

            throw new UnauthorizedAccessException("Seu perfil nao pode acessar a area de gestao.");
        }

        private static void EnsureCanCreateCompany(GestaoEmpresaScope scope)
        {
            if (!scope.IsSuperAdmin)
            {
                throw new UnauthorizedAccessException("Somente super admin pode criar empresas.");
            }
        }

        private static void EnsureCanManageCompany(GestaoEmpresaScope scope, Guid targetEmpresaId)
        {
            if (scope.IsSuperAdmin)
            {
                return;
            }

            if (IsCompanyManager(scope) && scope.EmpresaId.HasValue && scope.EmpresaId.Value == targetEmpresaId)
            {
                return;
            }

            throw new UnauthorizedAccessException("Voce nao pode gerenciar esta empresa.");
        }

        private static void EnsureCanCreateEstablishment(GestaoEmpresaScope scope)
        {
            // Estabelecimentos nascem so na empresa Gestao: ela liga os modulos, servicos e numeros de cada um.
            if (scope.IsSuperAdmin)
            {
                return;
            }

            throw new UnauthorizedAccessException("Somente a Gestao cria estabelecimentos.");
        }

        private static void EnsureCanManageEstablishment(GestaoEmpresaScope scope, GestaoEstabelecimentoRow current)
        {
            if (scope.IsSuperAdmin)
            {
                return;
            }

            if (IsCompanyManager(scope) && scope.EmpresaId.HasValue && scope.EmpresaId.Value == current.EmpresaId)
            {
                return;
            }

            if (IsEstablishmentManager(scope) && scope.EstabelecimentoId.HasValue && scope.EstabelecimentoId.Value == current.Id)
            {
                return;
            }

            throw new UnauthorizedAccessException("Voce nao pode gerenciar este estabelecimento.");
        }

        private static void EnsureCanManageUsers(GestaoEmpresaScope scope)
        {
            if (scope.IsSuperAdmin || ((IsCompanyManager(scope) || IsEstablishmentManager(scope)) && EscopoDefinido(scope)))
            {
                return;
            }

            throw new UnauthorizedAccessException("Seu perfil nao pode gerenciar usuarios.");
        }

        private static string NormalizeStatus(string? status)
        {
            return NormalizeToken(status) switch
            {
                "trial" => "trial",
                "suspenso" => "suspenso",
                "cancelado" => "cancelado",
                "pendente_aprovacao" => "pendente_aprovacao",
                "pausado" => "pausado",
                "recusado" => "recusado",
                "removido" => "removido",
                "inativo" => "inativo",
                "ativo" => "ativo",
                _ => "ativo"
            };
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

        private static void ValidateRequired(string? value, string field, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw ValidationException("Dados invalidos.", (field, message));
            }
        }

        private static void ValidateOptionalCnpj(string? value, string field, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (ExtractDigits(value).Length != 14)
            {
                throw ValidationException("Dados invalidos.", (field, message));
            }
        }

        private static void ValidateOptionalCnpj(string? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (ExtractDigits(value).Length != 14)
            {
                AddError(errors, field, message);
            }
        }

        private static void ValidateOptionalWhatsappE164(string? value, string field, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var normalized = NormalizeWhatsappE164(value);
            var digits = ExtractDigits(normalized);
            if (string.IsNullOrWhiteSpace(normalized) || digits.Length < 8 || digits.Length > 15 || digits[0] == '0')
            {
                throw ValidationException("Dados invalidos.", (field, message));
            }
        }

        private static void ValidateOptionalWhatsappE164(string? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var normalized = NormalizeWhatsappE164(value);
            var digits = ExtractDigits(normalized);
            if (string.IsNullOrWhiteSpace(normalized) || digits.Length < 8 || digits.Length > 15 || digits[0] == '0')
            {
                AddError(errors, field, message);
            }
        }

        private static void ValidateOptionalEmail(string? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            try
            {
                var parsed = new MailAddress(value.Trim());
                if (!string.Equals(parsed.Address, value.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    AddError(errors, field, message);
                }
            }
            catch
            {
                AddError(errors, field, message);
            }
        }

        private static void ValidatePassword(string? value, string field, bool required, Dictionary<string, List<string>> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (required)
                {
                    return;
                }

                return;
            }

            if (value.Trim().Length < 6)
            {
                AddError(errors, field, "Senha inicial deve conter ao menos 6 caracteres.");
            }
        }

        private static void ValidateOptionalCep(string? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (ExtractDigits(value).Length != 8)
            {
                AddError(errors, field, message);
            }
        }

        private static void ValidateOptionalUf(string? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var normalized = value.Trim();
            if (normalized.Length != 2 || !normalized.All(char.IsLetter))
            {
                AddError(errors, field, message);
            }
        }

        private static void ValidateOptionalLatitude(double? value, string field, Dictionary<string, List<string>> errors)
        {
            if (!value.HasValue)
            {
                return;
            }

            if (value.Value < -90 || value.Value > 90)
            {
                AddError(errors, field, "Latitude deve estar entre -90 e 90.");
            }
        }

        private static void ValidateOptionalLongitude(double? value, string field, Dictionary<string, List<string>> errors)
        {
            if (!value.HasValue)
            {
                return;
            }

            if (value.Value < -180 || value.Value > 180)
            {
                AddError(errors, field, "Longitude deve estar entre -180 e 180.");
            }
        }

        private static void ValidateOptionalNonNegative(decimal? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (!value.HasValue)
            {
                return;
            }

            if (value.Value < 0)
            {
                AddError(errors, field, message);
            }
        }

        private static void ValidateOptionalPositiveInt(int? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (!value.HasValue)
            {
                return;
            }

            if (value.Value <= 0)
            {
                AddError(errors, field, message);
            }
        }

        private static void ValidateRequired(string? value, string field, string message, Dictionary<string, List<string>> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                AddError(errors, field, message);
            }
        }

        private static RequestValidationException ValidationException(string message, params (string Field, string Message)[] errors)
        {
            var dict = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var error in errors)
            {
                AddError(dict, error.Field, error.Message);
            }

            return new RequestValidationException(message, dict);
        }

        private static void AddError(Dictionary<string, List<string>> errors, string field, string message)
        {
            if (!errors.TryGetValue(field, out var list))
            {
                list = new List<string>();
                errors[field] = list;
            }

            if (!list.Any(item => string.Equals(item, message, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(message);
            }
        }

        private static void ThrowIfValidationErrors(Dictionary<string, List<string>> errors)
        {
            if (errors.Count > 0)
            {
                throw new RequestValidationException("Dados invalidos.", errors);
            }
        }

        private static string BuildFieldPath(string prefix, string field)
        {
            return string.IsNullOrWhiteSpace(prefix)
                ? field
                : prefix + field;
        }

        private static string ExtractDigits(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length);
            foreach (var ch in value)
            {
                if (char.IsDigit(ch))
                {
                    builder.Append(ch);
                }
            }

            return builder.ToString();
        }

        private static string? NormalizeWhatsappE164(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var trimmed = value.Trim();
            var digits = ExtractDigits(trimmed);
            if (string.IsNullOrWhiteSpace(digits))
            {
                return null;
            }

            if (trimmed.StartsWith("+", StringComparison.Ordinal))
            {
                return "+" + digits;
            }

            return digits.StartsWith("55", StringComparison.Ordinal)
                ? "+" + digits
                : "+55" + digits;
        }
    }
}
