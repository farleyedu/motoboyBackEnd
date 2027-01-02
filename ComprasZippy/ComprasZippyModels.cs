using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Payments.Assinaturas;
using Npgsql;

namespace APIBack.ComprasZippy
{
    /// <summary>Seção ComprasZippy da configuração. Tudo nasce desligado: só o dono liga. Vender ou não depende do pagamento estar pronto (<see cref="ChaveDasVendas"/>), não daqui.</summary>
    public sealed class ComprasZippyOptions
    {
        public const string Secao = "ComprasZippy";
        /// <summary>Mandar WhatsApp ao cliente. Só depois de a Meta aprovar os modelos.</summary>
        public bool Mensagens { get; set; }
        public string Plano { get; set; } = "turbo";
        public decimal Preco { get; set; } = 94.99m;
        /// <summary>Duração combinada do preço. Quando acaba, o dono é avisado; o valor não sobe sozinho.</summary>
        public int MesesDePromocao { get; set; } = 6;
        public int DiasDeTeste { get; set; } = 15;
        public int DiasDeDemonstracao { get; set; } = 15;
        /// <summary>Super admin que fica responsável pela ficha. Vazio: o primeiro ativo.</summary>
        public int? ResponsavelUsuarioId { get; set; }
    }

    public static class FaseCompra
    {
        public const string Reservada = "reservada";
        public const string Aceita = "aceita";
        public const string Liberada = "liberada";
        public const string Desistida = "desistida";
        public const string Devolvida = "devolvida";
    }

    public static class TentativaCartao
    {
        public const string Incerta = "incerta";
        public const string EmAnalise = "em_analise";
        public const string Recusada = "recusada";
        public const string Aceita = "aceita";
    }

    public static class PausaMotivo
    {
        public const string SemPagamento = "sem_pagamento";
        public const string FimDaAssinatura = "fim_da_assinatura";
        public const string Devolucao = "devolucao";
        public const string Contestacao = "contestacao";
        public const string DemonstracaoVencida = "demonstracao_vencida";
    }

    public static class EstadoCompra
    {
        public const string EmAnalise = "em_analise";
        public const string Recusada = "recusada";
        public const string Preparando = "preparando";
        public const string Atencao = "atencao";
        public const string AcessoPronto = "acesso_pronto";
        public const string EmTeste = "em_teste";
        public const string Paga = "paga";
        public const string CobrancaFalhou = "cobranca_falhou";
        public const string CanceladaValendo = "cancelada_valendo";
        public const string Pausada = "pausada";
        public const string Devolvida = "devolvida";
        public const string AguardandoPix = "aguardando_pix";
    }

    public static class CompraCodigos
    {
        public const string Desligado = "compras_desligadas";
        public const string TesteJaUsado = "teste_ja_usado";
        public const string JaAssinante = "ja_assinante";
        public const string EstadoInvalido = "estado_invalido";
        public const string JaEntrou = "ja_entrou";
        public const string ForaDoPrazo = "fora_do_prazo";
        public const string NadaPago = "nada_pago";
    }

    public sealed class CompraRowZippy
    {
        public Guid Compra { get; set; }
        public string Origem { get; set; } = "compra";
        public string Fase { get; set; } = FaseCompra.Reservada;
        public string? Forma { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Whatsapp { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public Guid? OportunidadeId { get; set; }
        public Guid EmpresaId { get; set; }
        public Guid EstabelecimentoId { get; set; }
        public int IdUsuario { get; set; }
        public bool UsuarioExistente { get; set; }
        public DateTimeOffset? ConfirmadaEm { get; set; }
        public Guid? IdAssinatura { get; set; }
        public bool Escondida { get; set; }
        public string Plano { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public DateOnly? PromocaoAte { get; set; }
        public bool Gratis { get; set; }
        public DateTimeOffset CompradaEm { get; set; }
        public DateTimeOffset? TesteAte { get; set; }
        public DateTimeOffset? AutorizadaEm { get; set; }
        public string? Tentativa { get; set; }
        public DateTimeOffset? TentativaEm { get; set; }
        public string? Motivo { get; set; }
        public DateTimeOffset? AceitaEm { get; set; }
        public DateTimeOffset? LiberadaEm { get; set; }
        public DateTimeOffset? AcessoEnviadoEm { get; set; }
        public DateTimeOffset? FalhaEm { get; set; }
        public Guid? FalhaCobranca { get; set; }
        public DateTimeOffset? PausadaEm { get; set; }
        public string? PausaMotivo { get; set; }
        public string? PausaDispensada { get; set; }
        public DateTimeOffset? CanceladaEm { get; set; }
        public DateTimeOffset? DevolucaoPedidaEm { get; set; }
        public DateTimeOffset? DevolvidaEm { get; set; }
        public DateTimeOffset? ContestadaEm { get; set; }
        public DateTimeOffset? PagamentoConferidoEm { get; set; }
        public string? DemonstracaoCodigo { get; set; }
        public DateTimeOffset? DemonstracaoAte { get; set; }
        public Guid? DemonstracaoCompra { get; set; }
        public Guid? VeioDaDemonstracao { get; set; }
        public string? Retrato { get; set; }
        public int Versao { get; set; }
        public DateTimeOffset CriadaEm { get; set; }
        public DateTimeOffset AtualizadaEm { get; set; }
    }

    // ---------- contrato com o servidor das vendas (parte A) ----------

    public sealed record CompraZippyConfigDto(bool Ligado, string? PublicKey, string Ambiente, decimal Preco, int DiasTeste, int MesesDePromocao, bool Cartao, bool Pix);

    public sealed class CriarCompraZippyRequest
    {
        public Guid Compra { get; set; }
        /// <summary>cartao | pix</summary>
        public string? Forma { get; set; }
        public string? Nome { get; set; }
        /// <summary>Com DDD, sem o 55.</summary>
        public string? Whatsapp { get; set; }
        public string? Email { get; set; }
        public CartaoCheckoutRequest? Cartao { get; set; }
        public bool AutorizoRenovacao { get; set; }
        /// <summary>É só um pedido: quem decide se há teste é o servidor.</summary>
        public bool Gratis { get; set; }
        public string? Demonstracao { get; set; }
    }

    public sealed class LojaDaCompraAntigaRequest
    {
        public string? Nome { get; set; }
        public string? Whatsapp { get; set; }
        public string? Email { get; set; }
        public string? Forma { get; set; }
        public DateOnly? Ate { get; set; }
        /// <summary>O e-mail da compra já tinha conta e a pessoa prefere criar um acesso novo. Só vale antes de a loja ter dono.</summary>
        public string? NovoEmail { get; set; }
    }

    public sealed class ContatoCompraRequest { public string? Whatsapp { get; set; } public string? Email { get; set; } }

    public sealed class CartaoCompraRequest { public CartaoCheckoutRequest? Cartao { get; set; } public bool AutorizoRenovacao { get; set; } }

    public sealed record PixCompraDto(string? CopiaECola, string? QrCodeBase64, DateTimeOffset? ExpiraEm);

    public sealed record SituacaoCompraDto(Guid Compra, string Estado, Guid? LojaId, string? LojaNome, bool JaEntrou, bool AcessoEnviado, DateTimeOffset? TesteAte,
        DateTimeOffset? ProximaCobranca, decimal Valor, DateTimeOffset? ValidaAte, string? CartaoFinal, string? Motivo, PixCompraDto? Pix, int Versao);

    public sealed record EntrarCompraDto(string Url, DateTimeOffset? ExpiraEm);

    // ---------- painel ----------

    public sealed record LojaAConfirmarDto(Guid Compra, Guid LojaId, string LojaNome, DateTimeOffset CompradaEm);
    public sealed record LojaConfirmadaDto(Guid LojaId, string LojaNome);
    public sealed record AlertaCompraDto(Guid Compra, Guid? LojaId, string Tipo, DateTimeOffset Desde, string Texto);

    // ---------- dentro do backend (parte B) ----------

    public sealed record DadosDaCompra(Guid Compra, string Forma, string Nome, string Whatsapp, string Email, bool Gratis, string? CodigoDemonstracao);
    /// <summary>JaComprou: a compra foi feita antes de o site criar loja. Vale com as vendas desligadas, e a loja não pausa sozinha no fim.</summary>
    public sealed record DemonstracaoPedido(string Nome, string Whatsapp, string Email, CompraAntiga? JaComprou = null);
    /// <summary>A compra antiga, como o servidor das vendas a conhece. Ate: dia da próxima cobrança.</summary>
    public sealed record CompraAntiga(Guid Compra, string Forma, DateOnly? Ate);
    public sealed record DemonstracaoCriada(Guid Compra, Guid LojaId, string LojaNome, string Codigo, string UrlDeEntrada, DateTimeOffset ValidaAte, bool JaExistia);

    public interface ICriacaoDeLoja
    {
        /// <summary>Reserva ficha, loja, dono e assinatura, tudo junto. A mesma compra devolve sempre a mesma loja. Não dá acesso.</summary>
        Task<CompraRowZippy> CriarDaCompraAsync(DadosDaCompra dados, CancellationToken ct = default);
        /// <summary>Loja de demonstração, sem cobrança. Uma por número.</summary>
        Task<DemonstracaoCriada> CriarDemonstracaoAsync(DemonstracaoPedido pedido, CancellationToken ct = default);
    }

    public static class TiposMensagemZippy
    {
        public const string TesteAcabando = "teste_acabando";
        public const string CobrancaFalhou = "cobranca_falhou";
        public const string LojaPausada = "loja_pausada";
        public const string LojaVoltou = "loja_voltou";
        public const string LinkDeSenha = "link_de_senha";
    }

    public interface IMensagemZippy
    {
        /// <summary>
        /// Manda já, uma vez por <paramref name="referencia"/>. Devolve enviada | incerta | falhou | desligada. O <paramref name="botao"/>
        /// completa o endereço fixo do modelo e nunca vai para o log nem para o banco.
        /// </summary>
        Task<string> EnviarAsync(Guid compra, string tipo, string referencia, IReadOnlyList<string> parametros, string? botao, CancellationToken ct = default);
        /// <summary>Entra na fila junto com a transação de quem chama. Só para texto sem link secreto.</summary>
        Task EnfileirarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid compra, string tipo, string referencia, IReadOnlyList<string> parametros,
            DateTimeOffset validaAte, CancellationToken ct = default);
    }
}
