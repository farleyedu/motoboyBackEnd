using System;
using System.Collections.Generic;
using System.Linq;

namespace APIBack.Atendimento
{
    /// <summary>Servico do catalogo (o que o cliente final pode fazer). Os modulos exigidos sao valores de modulo_enum.</summary>
    public sealed record ServicoCatalogoItem(
        string Codigo, string Nome, string? Descricao, IReadOnlyList<string> ModulosExigidos, int Ordem, bool Ativo);

    /// <summary>Servico que um tipo de estabelecimento permite e se ele nasce ligado.</summary>
    public sealed record ServicoDoTipo(string Codigo, bool Padrao);

    /// <summary>Servico ligado (ou desligado) numa loja.</summary>
    public sealed class ServicoDaLoja
    {
        public string Codigo { get; set; } = string.Empty;
        public bool Ativo { get; set; }
        public string ConfigJson { get; set; } = "{}";
    }

    public static class ModoAtendimento
    {
        public const string Bot = "bot";
        public const string Humano = "humano";
        public const string Hibrido = "hibrido";

        public static readonly IReadOnlyList<string> Todos = new[] { Bot, Humano, Hibrido };

        public static bool Valido(string? modo) => modo != null && ((IList<string>)Todos).Contains(modo);
    }

    public static class StatusCanal
    {
        public const string Configurando = "configurando";
        public const string Ativo = "ativo";
        public const string Erro = "erro";
        public const string Inativo = "inativo";
    }

    /// <summary>De quem e a conta Meta do numero: define quem guarda o token e por onde chegam as mensagens.</summary>
    public static class OrigemCanal
    {
        /// <summary>Numero criado na conta Meta da Zippy: usa o token global e o webhook global (/wa/webhook).</summary>
        public const string Zippy = "zippy";
        /// <summary>O cliente usa o Meta dele: token, app e webhook proprios (/wa/webhook/{chave}).</summary>
        public const string Proprio = "proprio";
        /// <summary>Numero compartilhado de testes (so a Gestao mexe).</summary>
        public const string Central = "central";
        /// <summary>
        /// A loja autorizou o app central ZippyGo pela propria Meta (Embedded Signup): a WABA e do cliente, o token de integracao fica
        /// na autorizacao (whatsapp_autorizacao_meta) e as mensagens chegam pelo webhook global (/wa/webhook).
        /// </summary>
        public const string Autorizado = "autorizado";

        public static bool Valida(string? origem) => origem is Zippy or Proprio or Central or Autorizado;

        /// <summary>A conta Meta e do cliente (proprio ou autorizado): o numero nunca usa o token global da Zippy.</summary>
        public static bool DoCliente(string? origem) => origem is Proprio or Autorizado;
    }

    public static class FinalidadeTeste
    {
        /// <summary>Loja de teste comum.</summary>
        public const string Geral = "geral";
        /// <summary>O destino e a loja real de Gestao, escolhida pelo operador por ID.</summary>
        public const string Gestao = "gestao";

        public static bool Valida(string? f) => f is Geral or Gestao;
    }

    /// <summary>
    /// Registro do numero na Cloud API (POST /{phone}/register), so na origem autorizado. dispensado = coexistencia com o app WhatsApp
    /// Business: o numero ja esta registrado e a API nunca deve registra-lo (nem desregistra-lo).
    /// </summary>
    public static class RegistroEstado
    {
        public const string NaoAplicavel = "nao_aplicavel";
        public const string Pendente = "pendente";
        public const string Registrado = "registrado";
        public const string Dispensado = "dispensado";
        public const string Erro = "erro";
    }

    /// <summary>
    /// Situacao do webhook do numero proprio. nao_aplicavel (zippy e central) -> pendente (aguardando registro na Meta) ->
    /// registrado (a Meta aceitou a URL) -> recebendo (chegou uma mensagem de verdade). erro: tentou registrar de novo e falhou.
    /// </summary>
    public static class WebhookEstado
    {
        public const string NaoAplicavel = "nao_aplicavel";
        public const string Pendente = "pendente";
        public const string Registrado = "registrado";
        public const string Recebendo = "recebendo";
        public const string Erro = "erro";

        /// <summary>Um evento de verdade chegou: a conexao funciona, qualquer que tenha sido o caminho do registro.</summary>
        public static string AoReceber(string origem, string estado) =>
            OrigemCanal.DoCliente(origem) && estado != NaoAplicavel ? Recebendo : estado;

        /// <summary>A Meta aceitou a URL (registro automatico ou a validacao do registro manual). Nunca desfaz "recebendo".</summary>
        public static string AoRegistrar(string estado) => estado is Pendente or Erro ? Registrado : estado;

        /// <summary>O registro automatico falhou: na conexao fica "pendente" (registro manual); ao tentar de novo, "erro".</summary>
        public static string AoFalharRegistro(string estado, bool primeiraTentativa) =>
            estado == Recebendo ? estado : primeiraTentativa ? Pendente : Erro;
    }

    /// <summary>Numero de WhatsApp de uma loja. O token nunca sai deste objeto em texto puro: so se sabe se existe.</summary>
    public sealed class CanalWhatsapp
    {
        public Guid Id { get; set; }
        public Guid IdEstabelecimento { get; set; }
        /// <summary>ID do numero na Meta (WhatsApp Business Manager), usado para enviar. Nao e o telefone.</summary>
        public string PhoneNumberId { get; set; } = string.Empty;
        /// <summary>Telefone que o cliente enxerga, normalizado: +DDI DDD numero.</summary>
        public string NumeroE164 { get; set; } = string.Empty;
        public string? Nome { get; set; }
        public string? TokenCifrado { get; set; }
        /// <summary>Numero central de testes: todas as lojas de teste usam este numero; recebe quem esta vinculado a ele agora.</summary>
        public bool Central { get; set; }
        /// <summary>Numero de teste da Zippy (varios; cada um atende uma loja por vez). <see cref="Central"/> e o principal entre eles.</summary>
        public bool Teste { get; set; }
        /// <summary>Para que serve o numero de teste (<c>FinalidadeTeste</c>); o ingressor da fila le este valor.</summary>
        public string FinalidadeTeste { get; set; } = Atendimento.FinalidadeTeste.Geral;
        /// <summary>E numero de teste da Zippy (so a Gestao mexe), inclusive o legado que so tem a marca de central.</summary>
        public bool DeTeste => Teste || Central;
        public bool TemToken => !string.IsNullOrWhiteSpace(TokenCifrado) || !string.IsNullOrWhiteSpace(TokenAutorizacaoCifrado);
        public string Status { get; set; } = StatusCanal.Configurando;
        public string ModoAtendimento { get; set; } = Atendimento.ModoAtendimento.Hibrido;
        public string ConfigJson { get; set; } = "{}";
        public DateTime? VerificadoEm { get; set; }
        public DateTime? UltimoRecebimentoEm { get; set; }
        public DateTime? UltimoEnvioOkEm { get; set; }
        public string? UltimoErro { get; set; }
        public DateTime? UltimoErroEm { get; set; }
        public List<string> Servicos { get; set; } = new();
        /// <summary>
        /// O que o numero atende de fato. Numero de teste nunca barra o pedido: atende delivery e cardapio web mesmo que o
        /// vinculo nao tenha sido gravado (loja que recebeu o numero antes de ter os servicos ligados).
        /// </summary>
        public IReadOnlyList<string> ServicosAtendidos =>
            SemBarreiraDeServico ? Servicos.Union(ServicosDoNumeroDeTeste, StringComparer.OrdinalIgnoreCase).ToList() : Servicos;
        /// <summary>Tudo o que a tela mostra como "Teste", inclusive o legado que so tem a origem central.</summary>
        public bool SemBarreiraDeServico => DeTeste || Origem == OrigemCanal.Central;
        private static readonly string[] ServicosDoNumeroDeTeste = { "delivery", "cardapio_web" };
        public string Origem { get; set; } = OrigemCanal.Zippy;
        /// <summary>Conta do WhatsApp Business (WABA) na Meta. So no numero proprio.</summary>
        public string? WabaId { get; set; }
        public string? AppId { get; set; }
        /// <summary>App secret do cliente, cifrado: assina os webhooks do numero proprio. Nunca sai em resposta.</summary>
        public string? AppSecretCifrado { get; set; }
        /// <summary>Parte secreta da URL do webhook deste canal (/wa/webhook/{chave}).</summary>
        public string? WebhookChave { get; set; }
        public string? VerifyTokenCifrado { get; set; }
        public string WebhookEstado { get; set; } = Atendimento.WebhookEstado.NaoAplicavel;
        public string? WebhookErro { get; set; }
        public DateTime? WebhookRegistradoEm { get; set; }

        // ---- origem autorizado (Embedded Signup) ----
        public Guid? IdAutorizacaoMeta { get; set; }
        /// <summary>Token da autorizacao ATIVA ligada ao canal (lido por subconsulta; nunca gravado a partir daqui). Nunca sai em resposta.</summary>
        public string? TokenAutorizacaoCifrado { get; set; }
        /// <summary>Estado da autorizacao ligada (ativa, revogada, expirada, erro); nulo sem autorizacao.</summary>
        public string? AutorizacaoEstado { get; set; }
        public bool Coexistencia { get; set; }
        public string RegistroEstado { get; set; } = Atendimento.RegistroEstado.NaoAplicavel;
        public string? RegistroPinCifrado { get; set; }
        public int RegistroTentativas { get; set; }
        public DateTime? RegistroTentadoEm { get; set; }
        /// <summary>status do numero na Meta (CONNECTED, PENDING...) na ultima consulta.</summary>
        public string? EstadoMeta { get; set; }
        public DateTime? InscricaoWabaEm { get; set; }
        public DateTime? CoexistenciaSincronizadaEm { get; set; }
        public DateTime? DesconectadoEm { get; set; }
    }

    /// <summary>Quem esta pedindo a operacao. "Gestao" e o super admin: so ele cria canais e liga servicos.</summary>
    public sealed record AtendimentoAtor(int UsuarioId, bool Gestao, Guid? EstabelecimentoId, Func<string, string, bool> TemPermissao);

    /// <summary>Violacao de unicidade: o numero (ou o ID da Meta) ja pertence a outra loja.</summary>
    public sealed class CanalConflitoException : Exception
    {
        public CanalConflitoException(string campo, string message) : base(message) => Campo = campo;
        public string Campo { get; }
    }
}
