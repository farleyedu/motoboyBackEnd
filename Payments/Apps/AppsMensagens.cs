using System;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Services;
using APIBack.Payments.MercadoPago;
using Microsoft.Extensions.Logging;

namespace APIBack.Payments.Apps
{
    public sealed class AppsAvisoCompraRequest
    {
        /// <summary>WhatsApp de quem comprou, com DDD e sem o 55.</summary>
        public string? Telefone { get; set; }
        /// <summary>Fim do link da compra: completa o {{1}} do botao do modelo. O comeco do link fica fixo no modelo aprovado pela Meta.</summary>
        public string? Codigo { get; set; }
    }

    public sealed class AppsAvisoCompraDto
    {
        /// <summary>enviado | incerto (a Meta nao respondeu; pode ter chegado, entao nao repetir).</summary>
        public string Estado { get; set; } = string.Empty;
    }

    public interface IAppsMensagensService
    {
        Task<AppsAvisoCompraDto> AvisarCompraAsync(AppsAvisoCompraRequest r);
    }

    /// <summary>
    /// Manda o link da compra pelo numero central da Zippy, com o modelo aprovado do sistema (<see cref="AppSistema.ModeloCompra"/>). Quem chama nao
    /// escolhe texto nem endereco. O link abre a compra: nao vai para conversa, historico nem log.
    /// </summary>
    public sealed class AppsMensagensService : IAppsMensagensService
    {
        private static readonly Regex TelefoneValido = new(@"^[1-9]\d(9\d{8}|[2-5]\d{7})\z", RegexOptions.CultureInvariant);
        private static readonly Regex CodigoValido = new(@"^[A-Za-z0-9_-]{32,64}\z", RegexOptions.CultureInvariant);

        private readonly AppSistemaAtual _atual;
        private readonly ICanalRepository _canais;
        private readonly WhatsAppSender _sender;
        private readonly ILogger<AppsMensagensService> _logger;

        public AppsMensagensService(AppSistemaAtual atual, ICanalRepository canais, WhatsAppSender sender, ILogger<AppsMensagensService> logger)
        {
            _atual = atual;
            _canais = canais;
            _sender = sender;
            _logger = logger;
        }

        public async Task<AppsAvisoCompraDto> AvisarCompraAsync(AppsAvisoCompraRequest r)
        {
            if (r.Telefone == null || !TelefoneValido.IsMatch(r.Telefone)) throw PagamentoException.Invalida("Confira o WhatsApp, com DDD.", "telefone");
            if (r.Codigo == null || !CodigoValido.IsMatch(r.Codigo)) throw PagamentoException.Invalida("Código da compra inválido.", "codigo");

            var modelo = _atual.Sistema?.ModeloCompra;
            var canal = string.IsNullOrWhiteSpace(modelo) ? null : await _canais.ObterCentralAsync();
            if (canal == null || canal.Status == StatusCanal.Inativo || string.IsNullOrWhiteSpace(canal.PhoneNumberId))
                throw PagamentoException.NaoConfigurado("O aviso de compra não está configurado.");
            try
            {
                // Sem conversa (Guid.Empty): o envio nao vira mensagem gravada. O log do sender nao inclui o conteudo.
                await _sender.SendTemplateAsync(Guid.Empty, canal.PhoneNumberId, "55" + r.Telefone, modelo!, _atual.Sistema!.ModeloCompraIdioma,
                    Array.Empty<string>(), r.Codigo, incertoSemResposta: true);
                return new AppsAvisoCompraDto { Estado = "enviado" };
            }
            catch (WhatsAppSender.EnvioIncertoException)
            {
                return new AppsAvisoCompraDto { Estado = "incerto" };
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning("[apps.msg] ev=aviso_compra_falhou canal={Canal} erro={Erro}", canal.Id, ex.GetType().Name);
                throw new PagamentoException(PagamentoCodigos.AvisoNaoEnviado, 502, "O WhatsApp não aceitou o envio.");
            }
        }
    }
}
