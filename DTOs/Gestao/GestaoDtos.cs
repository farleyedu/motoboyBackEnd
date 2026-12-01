using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using APIBack.Infrastructure;
using APIBack.Service;

namespace APIBack.DTOs.Gestao
{
    public class GestaoPlanoDto
    {
        public string? Nome { get; set; }
        public decimal? ValorMensal { get; set; }
        public string? Status { get; set; }
        public List<string> Beneficios { get; set; } = new();
        public string? ProximaCobranca { get; set; }
    }

    public class GestaoEmpresaDto
    {
        public Guid Id { get; set; }
        public int? IdInt { get; set; }
        public string NomeFantasia { get; set; } = string.Empty;
        public string? RazaoSocial { get; set; }
        public string? Cnpj { get; set; }
        public string? Email { get; set; }
        public string? Telefone { get; set; }
        public string? Site { get; set; }
        public string? ImagemCapa { get; set; }
        public string? CidadeBase { get; set; }
        public string TipoOrganizacao { get; set; } = "empresa";
        public bool Ativa { get; set; } = true;
        public bool Pausada { get; set; }
        public string StatusOperacional { get; set; } = "ativo";
        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public GestaoPlanoDto? Plano { get; set; }
        /// <summary>So na criacao: o link de primeiro acesso do responsavel, para a Gestao copiar e enviar.</summary>
        public AcessoLinkDto? AcessoResponsavel { get; set; }
        /// <summary>So na criacao: a empresa foi criada, mas o acesso do responsavel nao; o texto explica o que fazer.</summary>
        public string? AcessoResponsavelErro { get; set; }
    }

    public class GestaoEstabelecimentoDto
    {
        public Guid Id { get; set; }
        public Guid EmpresaId { get; set; }
        public string? TipoUnidade { get; set; }
        public string NomeFantasia { get; set; } = string.Empty;
        public string? CnpjLoja { get; set; }
        public string? InscricaoEstadual { get; set; }
        public string? InscricaoMunicipal { get; set; }
        public string? Telefone { get; set; }
        public string? WhatsappE164 { get; set; }
        public string? Email { get; set; }
        public string? Logradouro { get; set; }
        public string? Numero { get; set; }
        public string? Complemento { get; set; }
        public string? Bairro { get; set; }
        public string? Cidade { get; set; }
        public string? Uf { get; set; }
        public string? Cep { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? UrlLogo { get; set; }
        public bool AceitaPedidos { get; set; } = true;
        public string TimezoneIana { get; set; } = "America/Sao_Paulo";
        public decimal? RaioEntregaKm { get; set; }
        public decimal? PedidoMinimo { get; set; }
        public decimal? TaxaEntregaFixa { get; set; }
        public decimal? TaxaEntregaPorKm { get; set; }
        public int? TempoPreparoMin { get; set; }
        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public Guid? TipoEstabelecimentoId { get; set; }
        public string? TipoEstabelecimentoSlug { get; set; }
        public string? TipoEstabelecimentoNome { get; set; }
        public string? Slug { get; set; }
        public List<string> ModulosAtivos { get; set; } = new();
        public string? PlanoComercial { get; set; }
        public bool Ativo { get; set; } = true;
        public string Status { get; set; } = "ativo";
        public string? Endereco { get; set; }
        public string? WabaPhoneNumberId { get; set; }
        public string? WabaDisplayPhone { get; set; }
        /// <summary>So na criacao, quando a empresa ainda nao tinha gerente: o link de primeiro acesso do gerente padrao.</summary>
        public AcessoLinkDto? AcessoGerente { get; set; }
        public string? AcessoGerenteErro { get; set; }
    }

    /// <summary>Resultado de "Completar cadastro" de uma loja antiga.</summary>
    public class GestaoCompletarCadastroDto
    {
        /// <summary>Gerente padrao criado agora (a empresa nao tinha nenhum); nulo quando so houve vinculo.</summary>
        public AcessoLinkDto? AcessoGerente { get; set; }
        public string? AcessoGerenteErro { get; set; }
        public int GerentesVinculados { get; set; }
    }

    public class GestaoUsuarioEmpresaDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
    }

    public class GestaoUsuarioVinculoDto
    {
        public Guid VinculoId { get; set; }
        public Guid? EmpresaId { get; set; }
        public Guid? EstabelecimentoId { get; set; }
        public string? EstabelecimentoNome { get; set; }
        public string? TipoEstabelecimento { get; set; }
        public string? TipoAcesso { get; set; }
        public string Status { get; set; } = "ativo";
        public string OrigemEscopo { get; set; } = "estabelecimento";
        public Dictionary<string, List<string>>? Permissoes { get; set; }
    }

    public class GestaoUsuarioDto
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        /// <summary>Telefone gravado, sempre E.164 (+5534991480112).</summary>
        public string? Telefone { get; set; }
        /// <summary>Estado efetivo do vinculo do WhatsApp: nao_verificado, pendente, verificado, suspenso ou revogado.</summary>
        public string WhatsappEstado { get; set; } = "nao_verificado";
        public string Status { get; set; } = "ativo";
        public bool IsSuperAdmin { get; set; }
        public DateTime? CreatedAt { get; set; }
        public string? UltimoAcesso { get; set; }
        public string? Veiculo { get; set; }
        public decimal? RaioMaxKm { get; set; }
        public decimal? TaxaBase { get; set; }
        public GestaoUsuarioEmpresaDto? Empresa { get; set; }
        public List<GestaoUsuarioVinculoDto> Vinculos { get; set; } = new();
        public Dictionary<string, List<string>>? Permissoes { get; set; }
    }

    public class SalvarEmpresaRequest
    {
        public string NomeFantasia { get; set; } = string.Empty;
        public string? RazaoSocial { get; set; }
        public string? Cnpj { get; set; }
        public string? Email { get; set; }
        public string? Telefone { get; set; }
        public string? Site { get; set; }
        public string? ImagemCapa { get; set; }
        public string? CidadeBase { get; set; }
        public string? TipoOrganizacao { get; set; }
        public GestaoPlanoDto? Plano { get; set; }
        public SalvarEstabelecimentoRequest? InitialEstablishment { get; set; }
        /// <summary>Opcional: cria o gerente da empresa ja vinculado as lojas e devolve o link de primeiro acesso.</summary>
        public ResponsavelRequest? Responsavel { get; set; }
    }

    public class ResponsavelRequest
    {
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Telefone { get; set; }
        /// <summary>"empresa" (padrao): transita entre todas as lojas da empresa. "estabelecimento": so a loja do modal.</summary>
        public string? Tipo { get; set; }
    }

    public class SalvarEstabelecimentoRequest
    {
        [JsonConverter(typeof(LenientGuidConverter))]
        public Guid? EmpresaId { get; set; }
        public string? TipoUnidade { get; set; }
        public string NomeFantasia { get; set; } = string.Empty;
        public string? CnpjLoja { get; set; }
        public string? InscricaoEstadual { get; set; }
        public string? InscricaoMunicipal { get; set; }
        public string? Telefone { get; set; }
        public string? WhatsappE164 { get; set; }
        public string? Email { get; set; }
        public string? Logradouro { get; set; }
        public string? Numero { get; set; }
        public string? Complemento { get; set; }
        public string? Bairro { get; set; }
        public string? Cidade { get; set; }
        public string? Uf { get; set; }
        public string? Cep { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? UrlLogo { get; set; }
        public bool? AceitaPedidos { get; set; }
        public string? TimezoneIana { get; set; }
        public decimal? RaioEntregaKm { get; set; }
        public decimal? PedidoMinimo { get; set; }
        public decimal? TaxaEntregaFixa { get; set; }
        public decimal? TaxaEntregaPorKm { get; set; }
        public int? TempoPreparoMin { get; set; }
        [JsonConverter(typeof(LenientGuidConverter))]
        public Guid? TipoEstabelecimentoId { get; set; }
        public string? TipoEstabelecimentoSlug { get; set; }
        public string? TipoEstabelecimentoNome { get; set; }
        public string? Slug { get; set; }
        public List<string> ModulosAtivos { get; set; } = new();
        public string? PlanoComercial { get; set; }
        /// <summary>So na criacao, e so a Gestao: "padrao" (vazio), "personalizado" (ModulosTeste) ou "nenhum" (usa o plano).</summary>
        public string? PlanoTeste { get; set; }
        public List<string> ModulosTeste { get; set; } = new();
        /// <summary>ID do numero na Meta (WhatsApp Business Manager), usado para enviar mensagens.</summary>
        public string? WabaPhoneNumberId { get; set; }
        /// <summary>Telefone da loja no WhatsApp (o que o cliente ve); o cardapio web monta o link wa.me com ele.</summary>
        public string? WabaDisplayPhone { get; set; }
        /// <summary>So na criacao: como o WhatsApp da loja nasce. Nulo = nao mexe (os campos waba* acima continuam valendo).</summary>
        public EstabelecimentoWhatsappRequest? Whatsapp { get; set; }
    }

    /// <summary>
    /// modo: "zippy" (numero criado na conta Meta da Zippy: so o phoneNumberId), "central" (usa o numero central de testes) ou
    /// "proprio_depois" (o cliente conecta o numero dele depois, pelo painel). zippy e central so a Gestao.
    /// </summary>
    public class EstabelecimentoWhatsappRequest
    {
        public string? Modo { get; set; }
        public string? PhoneNumberId { get; set; }
    }

    public class SalvarUsuarioRequest
    {
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Telefone { get; set; }
        public string? SenhaInicial { get; set; }
        public string TipoUsuario { get; set; } = string.Empty;
        public Guid? EmpresaId { get; set; }
        public List<Guid> EstabelecimentoIds { get; set; } = new();
        public Dictionary<string, List<string>> Permissoes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public string? Veiculo { get; set; }
        public decimal? RaioMaxKm { get; set; }
        public decimal? TaxaBase { get; set; }
    }

    public class AtualizarStatusEmpresaRequest
    {
        public bool Ativa { get; set; }
    }

    public class AtualizarPausaEmpresaRequest
    {
        public bool Pausada { get; set; }
    }

    public class GestaoContatoPausadoDto
    {
        public Guid ConversaId { get; set; }
        public Guid EmpresaId { get; set; }
        public string EmpresaNome { get; set; } = string.Empty;
        public Guid EstabelecimentoId { get; set; }
        public string EstabelecimentoNome { get; set; } = string.Empty;
        public Guid ClienteId { get; set; }
        public string? ClienteNome { get; set; }
        public string? Telefone { get; set; }
        public string? PrimeiraMensagem { get; set; }
        public string? UltimaMensagem { get; set; }
        public DateTime? PrimeiraMensagemEm { get; set; }
        public DateTime? UltimaMensagemEm { get; set; }
        public string Status { get; set; } = "empresa_pausada";
    }

    public class AtualizarStatusEstabelecimentoRequest
    {
        public bool Ativa { get; set; }
    }

    public class AtualizarStatusUsuarioRequest
    {
        public string Status { get; set; } = string.Empty;
    }

    public class ConfirmarWhatsappRequest
    {
        public string? Codigo { get; set; }
    }
}
