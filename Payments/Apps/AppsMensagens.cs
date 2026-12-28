using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Services;
using APIBack.Payments.MercadoPago;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace APIBack.Payments.Apps
{
    public sealed class AppsAvisoCompraRequest
    {
        /// <summary>Id desta tentativa no sistema dos apps. A mesma referencia nunca manda duas mensagens, mesmo se a chamada repetir.</summary>
        public Guid Referencia { get; set; }
        /// <summary>Id da compra no sistema dos apps: junta as tentativas dela na contagem do mes.</summary>
        public Guid Compra { get; set; }
        /// <summary>WhatsApp de quem comprou, com DDD e sem o 55.</summary>
        public string? Telefone { get; set; }
        /// <summary>Fim do link da compra: completa o {{1}} do botao do modelo. O comeco do link fica fixo no modelo aprovado pela Meta.</summary>
        public string? Codigo { get; set; }
        public string? Nome { get; set; }
        public string? Produto { get; set; }
    }

    public sealed class AppsAvisoCompraDto
    {
        /// <summary>enviado | entregue | incerto (a Meta nao respondeu; pode ter chegado, entao nao repetir).</summary>
        public string Estado { get; set; } = string.Empty;
    }

    public sealed class AppsAvisosDto
    {
        /// <summary>Ligado na Zippy inteira e para esta loja, com numero escolhido.</summary>
        public bool Ligado { get; set; }
        public IReadOnlyList<AppsAvisoMudancaDto> Envios { get; set; } = Array.Empty<AppsAvisoMudancaDto>();
    }

    public sealed record AppsAvisoMudancaDto(Guid Referencia, string Estado, string? Motivo, DateTime Em);

    public interface IAppsMensagensService
    {
        Task<AppsAvisoCompraDto> AvisarCompraAsync(AppsAvisoCompraRequest r, CancellationToken ct);
        Task<AppsAvisosDto> AvisosAsync(DateTime desde, CancellationToken ct);
    }

    /// <summary>
    /// Manda o link da compra pelo numero oficial escolhido em Gestao > Plataforma, com o modelo aprovado na Meta. Quem chama nao escolhe texto,
    /// endereco nem nome da loja. O link abre a compra: nao vai para conversa, historico, banco nem log.
    /// </summary>
    public sealed class AppsMensagensService(AppSistemaAtual atual, IAvisoCompraStore store, ICanalRepository canais, AvisoCompraEnvio envio) : IAppsMensagensService
    {
        private Guid Loja => atual.Sistema?.IdEstabelecimento ?? Guid.Empty;

        public async Task<AppsAvisoCompraDto> AvisarCompraAsync(AppsAvisoCompraRequest r, CancellationToken ct)
        {
            var cfg = await store.ConfigAsync(Loja, ct);
            if (!cfg.Ligado || cfg.Parada) throw new PagamentoException(PagamentoCodigos.AvisoDesligado, 409, "O aviso de compra está desligado.");
            var canal = cfg.IdCanal is { } id ? await canais.ObterAsync(id) : null;
            if (!AvisoCompraNumero.Serve(canal)) throw PagamentoException.NaoConfigurado("O aviso de compra não está configurado.");
            return await envio.EnviarAsync(Loja, r.Referencia, r.Compra, canal!, r.Telefone, r.Codigo, r.Nome, r.Produto, cfg.LojaNome, false, ct);
        }

        public async Task<AppsAvisosDto> AvisosAsync(DateTime desde, CancellationToken ct)
        {
            var cfg = await store.ConfigAsync(Loja, ct);
            return new AppsAvisosDto
            {
                Ligado = cfg.Ligado && !cfg.Parada && cfg.IdCanal != null,
                Envios = (await store.MudancasAsync(Loja, desde, ct)).Select(m => new AppsAvisoMudancaDto(m.Referencia, m.Estado, m.Motivo, m.Em)).ToList()
            };
        }
    }

    /// <summary>Um envio: grava a tentativa, fala com a Meta uma vez e grava o resultado. Usado pela compra e pelo teste da Gestao.</summary>
    public sealed class AvisoCompraEnvio(IAvisoCompraStore store, WhatsAppSender sender, IOptions<AvisoCompraOptions> opcoes, ILogger<AvisoCompraEnvio> log)
    {
        private static readonly Regex TelefoneValido = new(@"^[1-9]\d(9\d{8}|[2-5]\d{7})\z", RegexOptions.CultureInvariant);
        private static readonly Regex CodigoValido = new(@"^[A-Za-z0-9_-]{32,64}\z", RegexOptions.CultureInvariant);

        public async Task<AppsAvisoCompraDto> EnviarAsync(Guid loja, Guid referencia, Guid compra, CanalWhatsapp canal, string? telefone, string? codigo,
            string? nome, string? produto, string? lojaNome, bool teste, CancellationToken ct)
        {
            if (telefone == null || !TelefoneValido.IsMatch(telefone)) throw PagamentoException.Invalida("Confira o WhatsApp, com DDD.", "telefone");
            if (codigo == null || !CodigoValido.IsMatch(codigo)) throw PagamentoException.Invalida("Código da compra inválido.", "codigo");
            if (referencia == Guid.Empty || compra == Guid.Empty) throw PagamentoException.Invalida("Referência inválida.", "referencia");

            var (novo, ja) = await store.IniciarAsync(loja, referencia, compra, teste, ct);
            if (!novo)
            {
                if (ja.Estado == AvisoEstado.Falhou) throw Recusado(ja.Motivo);
                return new AppsAvisoCompraDto { Estado = ja.Estado == AvisoEstado.Enviando ? AvisoEstado.Incerto : ja.Estado };
            }
            try
            {
                // Sem conversa (Guid.Empty): o envio nao vira mensagem gravada. O log do sender nao inclui o conteudo.
                var wamid = await sender.SendTemplateAsync(Guid.Empty, canal.PhoneNumberId, "55" + telefone, opcoes.Value.Modelo, "pt_BR",
                    new[] { AvisoCompraTexto.Nome(nome), AvisoCompraTexto.Produto(produto), AvisoCompraTexto.Loja(lojaNome) }, codigo,
                    incertoSemResposta: true, marca: AvisoCompraRecibos.Marca + ja.Id);
                await store.ConcluirAsync(ja.Id, AvisoEstado.Enviado, null, wamid);
                return new AppsAvisoCompraDto { Estado = AvisoEstado.Enviado };
            }
            catch (WhatsAppSender.EnvioIncertoException)
            {
                await store.ConcluirAsync(ja.Id, AvisoEstado.Incerto, null, null);
                return new AppsAvisoCompraDto { Estado = AvisoEstado.Incerto };
            }
            catch (HttpRequestException ex)
            {
                var motivo = AvisoMotivo.De(ex.Data[WhatsAppSender.CodigoDaMeta]?.ToString());
                await store.ConcluirAsync(ja.Id, AvisoEstado.Falhou, motivo, null);
                log.LogWarning("[apps.msg] ev=aviso_compra_falhou canal={Canal} motivo={Motivo}", canal.Id, motivo);
                throw Recusado(motivo);
            }
        }

        private static PagamentoException Recusado(string? motivo) => motivo == AvisoMotivo.SemWhatsapp
            ? new PagamentoException(PagamentoCodigos.AvisoSemWhatsapp, 422, "Este número não tem WhatsApp.", new Dictionary<string, object?> { ["motivo"] = motivo })
            : new PagamentoException(PagamentoCodigos.AvisoNaoEnviado, 502, "O WhatsApp não aceitou o envio.", new Dictionary<string, object?> { ["motivo"] = motivo ?? AvisoMotivo.Outro });
    }
}
