using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using APIBack.Infrastructure;

namespace APIBack.Acompanhamento.Implantacao
{
    public static class ItensImplantacao
    {
        public const string Loja = "loja", UsuarioDono = "usuario_dono", DonoEntrou = "dono_entrou", Cardapio = "cardapio",
            AreaEntrega = "area_entrega", Whatsapp = "whatsapp", PedidoTeste = "pedido_teste", Motoboy = "motoboy", Impressora = "impressora",
            ZcSuporte = "zc_suporte", ZcMercadoPago = "zc_mercado_pago", ZcProduto = "zc_produto", ZcCompraTeste = "zc_compra_teste", ZcPagina = "zc_pagina";
    }

    public static class EstadosItem
    {
        public const string Feito = "feito", EsperandoLoja = "esperando_loja", Livre = "livre", Travado = "travado";
    }

    public static class Caminhos
    {
        public const string Teste = "teste", Direto = "direto";
    }

    public static class GruposHistorico
    {
        public const string Marco = "marco", Contato = "contato", Implantacao = "implantacao";
    }

    public static class EtapasPedidoTeste
    {
        public const string Criado = "criado", Aceito = "aceito", ClienteAvisado = "cliente_avisado", Saiu = "saiu", Entregue = "entregue";
        public static readonly string[] Todas = { Criado, Aceito, ClienteAvisado, Saiu, Entregue };
    }

    // ---- fatos lidos do banco

    /// <summary>Um item pronto: quando e por quem. Nulos quando o banco nao sabe.</summary>
    public sealed record FatoItem(DateTimeOffset? Em, int? PorUsuarioId, string? Resultado = null);

    public sealed record RegistroItem(string Chave, DateTimeOffset? EsperandoDesde, DateTimeOffset? FeitoEm, int? FeitoPor);

    public sealed record EventoNovo(string Grupo, string Titulo, string? Detalhe, int? UsuarioId, DateTimeOffset Em, string? Chave = null);

    public sealed class FatosImplantacao
    {
        /// <summary>Entrada mais recente em implantacao (nulo: ainda na conquista).</summary>
        public DateTimeOffset? Inicio { get; set; }
        /// <summary>Saida da implantacao depois do inicio (nulo: ainda esta nela).</summary>
        public DateTimeOffset? Fim { get; set; }
        /// <summary>Modulos que valem para a loja agora: decidem a lista (vazio = a de sempre).</summary>
        public IReadOnlyCollection<string> Modulos { get; set; } = Array.Empty<string>();
        public Dictionary<string, FatoItem> Feitos { get; set; } = new();
        public Dictionary<string, RegistroItem> Registros { get; set; } = new();
        public DateTimeOffset? UltimoMovimento { get; set; }
        public int FalhasNossas { get; set; }
        public DateOnly? PausaAte { get; set; }
        public string? PausaMotivo { get; set; }
        public string? DonoNome { get; set; }
        /// <summary>Contato do lead (quem decide / oportunidade): sugere o usuario do dono (P7).</summary>
        public string? ContatoNome { get; set; }
        public string? ContatoWhatsapp { get; set; }
    }

    // ---- respostas

    /// <summary>
    /// <c>SoGestao</c>: item que a loja nao ve no "Para operar" (criar a loja, usuario do dono, dono entrar, pedido de teste, motoboy,
    /// impressora). <c>Prontidao</c>: codigo do item de <see cref="APIBack.Service.ProntidaoRegras"/> que este espelha (cardapio,
    /// area de entrega, WhatsApp): o estado vem de la, para a ficha e a loja nunca discordarem (P18).
    /// </summary>
    public sealed record ItemImplantacaoDto(
        string Chave, string Titulo, bool Obrigatorio, string Estado, string Quem, DateTimeOffset? FeitoEm, int? FeitoPorUsuarioId, string? Resultado,
        DateTimeOffset? EsperandoDesde, IReadOnlyList<string> DependeDe, IReadOnlyList<string> Faltam, bool SoGestao = false, string? Prontidao = null);

    /// <summary><c>Vencida</c>: a data passou e ninguem retomou (nada volta sozinho).</summary>
    public sealed record PausaImplantacaoDto(DateOnly Ate, string? Motivo, bool Vencida);

    public sealed record CaminhoDto(string Atual, bool PodeMudar, string Para, bool Liberado);

    public sealed record ImplantacaoDto(
        Guid AcompanhamentoId, Guid? OportunidadeId, Guid? EstabelecimentoId, string Fase, CaminhoDto Caminho, IReadOnlyList<ItemImplantacaoDto> Itens,
        int Feitos, int Obrigatorios, int Pendentes, string? ProximoItem, int? Dias, int MetaDias, int? ParadaHaDias, int FalhasNossas,
        PausaImplantacaoDto? Pausa, ContatoLeadDto? Contato = null, ProntidaoNaFichaDto? Prontidao = null);

    /// <summary>
    /// O "Para operar" da loja, lido de <see cref="APIBack.Service.ProntidaoRegras"/> (visao da loja): o MESMO percentual, a mesma
    /// contagem e os mesmos itens. <c>PendentesSoGestao</c>: obrigatorios que so a Gestao tem (ex.: pedido de teste).
    /// <c>Pendentes</c> do <see cref="ImplantacaoDto"/> = PendenciasBloqueantes + PendentesSoGestao.
    /// </summary>
    public sealed record ProntidaoNaFichaDto(
        int Percentual, int PendenciasBloqueantes, bool PodeComecarAOperar, int PendentesSoGestao, IReadOnlyList<APIBack.Service.ProntidaoItemDto> Itens);

    /// <summary>Quem fechou com a gente (do lead): sugestao para o usuario do dono. Nulo quando o lead nao tem.</summary>
    public sealed record ContatoLeadDto(string? Nome, string? Whatsapp);

    public sealed record EtapaPedidoTesteDto(string Chave, DateTimeOffset? Em, bool Feita);

    public sealed record PedidoTesteDto(Guid Id, int? PedidoId, string Etapa, string? Proxima, bool Entregue, IReadOnlyList<EtapaPedidoTesteDto> Etapas, bool Repetido);

    public sealed record LojaCriadaDto(Guid AcompanhamentoId, Guid EstabelecimentoId, bool Criada);

    public sealed record UsuarioDonoDto(
        int UsuarioId, string Nome, string Email, string Perfil, bool Criado, string? Token, string? CaminhoConvite, string? LinkConvite,
        string? WhatsappUrl, DateTimeOffset? ExpiraEm);

    // ---- fatos internos

    public sealed record UsuarioLoja(int Id, string Nome, string Email, string? Telefone, string Perfil, bool SenhaPendente);

    public sealed class PedidoTesteRegistro
    {
        public Guid Id { get; set; }
        public Guid EstabelecimentoId { get; set; }
        public int? PedidoId { get; set; }
        public DateTimeOffset CriadoEm { get; set; }
        public DateTimeOffset? AceitoEm { get; set; }
        public DateTimeOffset? AvisadoEm { get; set; }
        public DateTimeOffset? SaiuEm { get; set; }
        public DateTimeOffset? EntregueEm { get; set; }
        /// <summary>status_pedido atual (nulo: pedido nao encontrado).</summary>
        public int? StatusPedido { get; set; }
        public DateTimeOffset? NotificadoEm { get; set; }
    }

    public sealed record DadosLojaPedido(string? Rua, string? Numero, string? Bairro, string? Cidade, string? Uf, double? Latitude, double? Longitude, string? Telefone);

    // ---- entradas

    public sealed class HorarioDiaRequest
    {
        /// <summary>0 = segunda ... 6 = domingo.</summary>
        public int DiaSemana { get; set; }
        public bool Fechado { get; set; }
        public string? Abre { get; set; }
        public string? Fecha { get; set; }
    }

    public sealed class CriarLojaRequest
    {
        public string? Nome { get; set; }
        /// <summary>CNPJ ou CPF, com ou sem mascara.</summary>
        public string? Cnpj { get; set; }
        public string? Telefone { get; set; }
        public string? Logradouro { get; set; }
        public string? Numero { get; set; }
        public string? Complemento { get; set; }
        public string? Bairro { get; set; }
        public string? Cidade { get; set; }
        public string? Uf { get; set; }
        public string? Cep { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public List<HorarioDiaRequest>? Horario { get; set; }
        public Guid? EmpresaId { get; set; }
        public Guid? EstabelecimentoId { get; set; }
        public int? DiaVencimento { get; set; }
        public string? EstabelecimentoTipoSlug { get; set; }
    }

    public sealed class CriarUsuarioDonoRequest
    {
        public string? Nome { get; set; }
        public string? Whatsapp { get; set; }
        /// <summary>O login e por e-mail.</summary>
        public string? Email { get; set; }
        /// <summary>dono | gerente | pedidos.</summary>
        public string? Perfil { get; set; }
    }

    public sealed class ReenviarConviteRequest
    {
        public int? UsuarioId { get; set; }
    }

    public sealed class CriarPedidoTesteRequest
    {
        /// <summary>Quem recebe os avisos. Padrao: o WhatsApp do dono.</summary>
        public string? Telefone { get; set; }
    }

    public sealed class EtapaPedidoTesteRequest
    {
        public string? Etapa { get; set; }
    }

    public sealed class CaminhoRequest
    {
        public string? Caminho { get; set; }
        public string? Motivo { get; set; }
    }

    public sealed class PausaImplantacaoRequest
    {
        [JsonConverter(typeof(FlexibleNullableDateOnlyJsonConverter))]
        public DateOnly? Ate { get; set; }
        public string? Motivo { get; set; }
    }
}
