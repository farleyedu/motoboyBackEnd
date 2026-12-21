using System;
using System.Collections.Generic;

namespace APIBack.DTOs.Cardapio
{
    public class CardapioCategoriaContractDto
    {
        public Guid Id { get; set; }
        public string Slug { get; set; } = string.Empty;
        public string Nome { get; set; } = string.Empty;
        public string? Emoji { get; set; }
        public string? Descricao { get; set; }
        public int Ordem { get; set; }
        public bool Ativo { get; set; }
    }

    public class SalvarCardapioCategoriaContractRequest
    {
        public string? Slug { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? Emoji { get; set; }
        public string? Descricao { get; set; }
        public int Ordem { get; set; } = 1;
        public bool Ativo { get; set; } = true;
    }

    public class CardapioAdicionalDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? Descricao { get; set; }
        public decimal Preco { get; set; }
        public bool Ativo { get; set; }
        public int Ordem { get; set; }
    }

    public class SalvarCardapioAdicionalRequest
    {
        public string Nome { get; set; } = string.Empty;
        public string? Descricao { get; set; }
        public decimal Preco { get; set; }
        public bool Ativo { get; set; } = true;
        public int Ordem { get; set; } = 1;
    }

    public class CardapioProdutoAdicionalLinkDto
    {
        public Guid AdicionalId { get; set; }
        public decimal? PrecoOverride { get; set; }
    }

    public class CardapioExtrasConfigDto
    {
        public string? Titulo { get; set; }
        public string? Subtitulo { get; set; }
    }

    public class CardapioOptionItemDto
    {
        public Guid Id { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    public class CardapioOptionGroupDto
    {
        public Guid Id { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string? Subtitulo { get; set; }
        public bool Required { get; set; }
        public string Type { get; set; } = "checkbox";
        public List<CardapioOptionItemDto> Items { get; set; } = new();
    }

    public class CardapioProdutoContractDto
    {
        public Guid Id { get; set; }
        public Guid CategoriaId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? Descricao { get; set; }
        public decimal Preco { get; set; }
        public decimal? PrecoDe { get; set; }
        public string? BadgeDesconto { get; set; }
        public bool IsClub { get; set; }
        public string? Emoji { get; set; }
        public string? ImageUrl { get; set; }
        public bool EcoFriendly { get; set; }
        public bool Ativo { get; set; }
        public int Ordem { get; set; }
        public bool Disponivel { get; set; }
        public bool PublicadoWeb { get; set; }
        public List<CardapioProdutoAdicionalLinkDto> Adicionais { get; set; } = new();
        public CardapioExtrasConfigDto ExtrasConfig { get; set; } = new();
        public List<CardapioOptionGroupDto> OptionGroups { get; set; } = new();
    }

    public class SalvarCardapioProdutoContractRequest
    {
        public Guid CategoriaId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? Descricao { get; set; }
        public decimal Preco { get; set; }
        public decimal? PrecoDe { get; set; }
        public string? BadgeDesconto { get; set; }
        public bool IsClub { get; set; }
        public string? Emoji { get; set; }
        public string? ImageUrl { get; set; }
        public bool EcoFriendly { get; set; }
        public bool Ativo { get; set; } = true;
        public int Ordem { get; set; } = 1;
        public bool Disponivel { get; set; } = true;
        public bool PublicadoWeb { get; set; } = true;
        public List<CardapioProdutoAdicionalLinkDto> Adicionais { get; set; } = new();
        public CardapioExtrasConfigDto? ExtrasConfig { get; set; }
        public List<CardapioOptionGroupDto>? OptionGroups { get; set; }
    }

    public class CardapioWebConfigDto
    {
        public Guid EstabelecimentoId { get; set; }
        public string? NomePublico { get; set; }
        public string? Emoji { get; set; }
        public string? LogoUrl { get; set; }
        public string? BannerUrl { get; set; }
        public decimal? Rating { get; set; }
        public int? ReviewCount { get; set; }
        public string? DeliveryTimeLabel { get; set; }
        public decimal DeliveryFeeValue { get; set; }
        public string? DeliveryFeeLabel { get; set; }
        public decimal ServiceFeeValue { get; set; }
        public bool AceitaEntrega { get; set; }
        public bool AceitaRetirada { get; set; }
        public bool Publicado { get; set; }
    }

    public class SalvarCardapioWebConfigRequest
    {
        public string? NomePublico { get; set; }
        public string? Emoji { get; set; }
        public string? LogoUrl { get; set; }
        public string? BannerUrl { get; set; }
        public decimal? Rating { get; set; }
        public int? ReviewCount { get; set; }
        public string? DeliveryTimeLabel { get; set; }
        public decimal DeliveryFeeValue { get; set; }
        public string? DeliveryFeeLabel { get; set; }
        public decimal ServiceFeeValue { get; set; }
        public bool AceitaEntrega { get; set; } = true;
        public bool AceitaRetirada { get; set; } = true;
    }

    public class AtualizarPublicacaoCardapioWebRequest
    {
        public bool Publicado { get; set; }
    }

    public class CardapioPublicoAdicionalDto
    {
        public string Id { get; set; } = string.Empty;
        public Guid AdicionalId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? Descricao { get; set; }
        public decimal Preco { get; set; }
    }

    public class CardapioPublicoCategoriaContractDto
    {
        public Guid Id { get; set; }
        public string Slug { get; set; } = string.Empty;
        public string Nome { get; set; } = string.Empty;
        public string? Emoji { get; set; }
        public string? Descricao { get; set; }
        public int Ordem { get; set; }
        public bool Ativo { get; set; }
    }

    public class CardapioPublicoProdutoContractDto
    {
        public Guid Id { get; set; }
        public Guid CategoriaId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? Descricao { get; set; }
        public decimal Preco { get; set; }
        public decimal? PrecoDe { get; set; }
        public string? BadgeDesconto { get; set; }
        public bool IsClub { get; set; }
        public string? Emoji { get; set; }
        public string? ImageUrl { get; set; }
        public bool EcoFriendly { get; set; }
        public bool Ativo { get; set; }
        public bool Destaque { get; set; }
        public long QuantidadePedida30Dias { get; set; }
        public int Ordem { get; set; }
        public List<CardapioPublicoAdicionalDto> Adicionais { get; set; } = new();
        public CardapioExtrasConfigDto ExtrasConfig { get; set; } = new();
        public List<CardapioOptionGroupDto> OptionGroups { get; set; } = new();
    }

    public class CardapioHorarioPublicoDto
    {
        /// <summary>0 = domingo ... 6 = sabado.</summary>
        public int Dia { get; set; }
        public string Abre { get; set; } = string.Empty;
        public string Fecha { get; set; } = string.Empty;
    }

    public class CardapioPublicoSnapshotDto
    {
        public Guid EstabelecimentoId { get; set; }
        public string NomePublico { get; set; } = string.Empty;
        public string? Emoji { get; set; }
        public string? LogoUrl { get; set; }
        public string? BannerUrl { get; set; }
        public decimal? Rating { get; set; }
        public int? ReviewCount { get; set; }
        public string? DeliveryTimeLabel { get; set; }
        public decimal DeliveryFeeValue { get; set; }
        public string? DeliveryFeeLabel { get; set; }
        /// <summary>Taxa que vale para qualquer endereco (sem zona nem valor por km). Nulo: depende do endereco.</summary>
        public decimal? TaxaEntregaFixa { get; set; }
        /// <summary>Pedido a partir deste subtotal tem entrega gratis; nulo sem a regra.</summary>
        public decimal? EntregaGratisAcimaDe { get; set; }
        /// <summary>Pedido minimo da loja (soma dos itens, sem a entrega); nulo quando nao ha.</summary>
        public decimal? PedidoMinimo { get; set; }
        public decimal ServiceFeeValue { get; set; }
        public bool AceitaEntrega { get; set; }
        public bool AceitaRetirada { get; set; }
        /// <summary>Aceita pedido AGORA (interruptor da loja e horario de atendimento juntos).</summary>
        public bool AceitaPedidos { get; set; } = true;
        /// <summary>pausado ou fora_horario quando nao aceita.</summary>
        public string? MotivoFechado { get; set; }
        /// <summary>Quando abre de novo, por exemplo "hoje as 18:00".</summary>
        public string? AbreEm { get; set; }
        /// <summary>Aberta: "HH:mm" em que o turno de agora fecha. Nulo fechada ou sem horario.</summary>
        public string? FechaAs { get; set; }
        /// <summary>Endereco da loja em uma linha ("Rua X, 10 - Centro, Cidade/UF"); nulo sem cadastro.</summary>
        public string? Endereco { get; set; }
        /// <summary>Telefone da loja (Configuracoes > Loja); nulo sem cadastro.</summary>
        public string? Telefone { get; set; }
        /// <summary>Grade da semana, so os dias abertos (0 = domingo). Vazia sem grade.</summary>
        public List<CardapioHorarioPublicoDto> Horarios { get; set; } = new();
        /// <summary>Falso quando a loja nao tem como receber pedido pela internet (sem WhatsApp), esteja aberta ou nao.</summary>
        public bool AceitaPedidoOnline { get; set; } = true;
        /// <summary>Codigo do motivo (CARDAPIO_SEM_WHATSAPP); nulo quando aceita.</summary>
        public string? MotivoSemPedidoOnline { get; set; }
        public List<CardapioPublicoCategoriaContractDto> Categorias { get; set; } = new();
        public List<CardapioPublicoProdutoContractDto> Produtos { get; set; } = new();
    }
}
