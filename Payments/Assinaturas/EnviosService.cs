using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Implantacao;
using APIBack.DTOs.Common;
using APIBack.Extensions;
using APIBack.GestaoMensagens;
using APIBack.Payments.MercadoPago;
using APIBack.Service;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace APIBack.Payments.Assinaturas
{
    public static class CanaisDeEnvio
    {
        public const string Chat = "chat";
        public const string WhatsappZippy = "whatsapp_zippy";
        public const string MeuWhatsapp = "meu_whatsapp";
    }

    public sealed class CriarEnvioRequest
    {
        /// <summary>comum | cobranca | cartao</summary>
        public string? Tipo { get; set; }
        public Guid? CobrancaId { get; set; }
        public string? Texto { get; set; }
        /// <summary>chat | whatsapp_zippy | meu_whatsapp</summary>
        public string? Canal { get; set; }
        /// <summary>Pessoa da loja no WhatsApp, quando há mais de uma.</summary>
        public string? ContatoId { get; set; }
        /// <summary>Número da Zippy; sem ele vale o primeiro disponível.</summary>
        public Guid? NumeroId { get; set; }
        /// <summary>Modelo aprovado na Meta, obrigatório fora da janela de 24 horas.</summary>
        public ModeloEnvio? Modelo { get; set; }
        public string? ChaveIdempotencia { get; set; }
    }

    public sealed class EnvioDto
    {
        public Guid Id { get; set; }
        public string Tipo { get; set; } = "comum";
        public Guid? CobrancaId { get; set; }
        public long? ChamadoId { get; set; }
        public string Canal { get; set; } = CanaisDeEnvio.Chat;
        public string? Link { get; set; }
        public string TextoPronto { get; set; } = string.Empty;
        /// <summary>enviado | aguardando_confirmacao | enviado_por_fora</summary>
        public string Situacao { get; set; } = EstadoMensagem.Enviado;
        /// <summary>Abre o WhatsApp pessoal com o texto pronto.</summary>
        public string? LinkWhatsapp { get; set; }
        public DateTimeOffset CriadoEm { get; set; }
    }

    public interface IEnviosService
    {
        Task<IReadOnlyList<EnvioDto>> ListarAsync(Guid loja, CancellationToken ct = default);
        Task<EnvioDto> EnviarAsync(Guid loja, CriarEnvioRequest r, AtorGestao ator, CancellationToken ct = default);
        Task<EnvioDto> ConfirmarAsync(Guid loja, Guid envio, AtorGestao ator, CancellationToken ct = default);
    }

    /// <summary>
    /// Cobrança, cadastro de cartão ou recado para a loja. Todo envio abre ou continua um chamado (uma conversa por cobrança);
    /// o WhatsApp sai pela mesma regra das mensagens da Gestão (janela de 24 h, modelo aprovado, confirmação manual).
    /// </summary>
    public sealed class EnviosService : IEnviosService
    {
        private const string Colunas = @"id, tipo, id_cobranca AS cobranca_id, chamado_id, canal, link, texto AS texto_pronto, situacao, link_whatsapp, criado_em";

        private readonly NpgsqlDataSource _db;
        private readonly IGestaoMensagensService _mensagens;
        private readonly IChamadosService _chamados;
        private readonly IConfiguration _configuration;

        public EnviosService(NpgsqlDataSource db, IGestaoMensagensService mensagens, IChamadosService chamados, IConfiguration configuration)
        {
            _db = db;
            _mensagens = mensagens;
            _chamados = chamados;
            _configuration = configuration;
        }

        public async Task<IReadOnlyList<EnvioDto>> ListarAsync(Guid loja, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<EnvioDto>(new CommandDefinition(
                $"SELECT {Colunas} FROM comercial_envio WHERE id_estabelecimento = @Loja ORDER BY criado_em DESC, id LIMIT 200",
                new { Loja = loja }, cancellationToken: ct))).ToList();
        }

        private string Link(string consulta) =>
            (ImplantacaoAcoes.EnderecoDoPainel(_configuration) ?? "https://zippygo.com.br") + "/apps/configuracoes/assinatura?" + consulta;

        private static string ComLink(string texto, string? link) =>
            link == null || texto.Contains(link, StringComparison.Ordinal) ? texto : $"{texto}\n\n{link}";

        public async Task<EnvioDto> EnviarAsync(Guid loja, CriarEnvioRequest r, AtorGestao ator, CancellationToken ct = default)
        {
            var tipo = (r.Tipo ?? "comum").Trim().ToLowerInvariant();
            if (tipo is not ("comum" or "cobranca" or "cartao")) throw PagamentoException.Invalida("Use comum, cobranca ou cartao.", "tipo");
            var canal = (r.Canal ?? string.Empty).Trim().ToLowerInvariant();
            if (canal is not (CanaisDeEnvio.Chat or CanaisDeEnvio.WhatsappZippy or CanaisDeEnvio.MeuWhatsapp))
                throw PagamentoException.Invalida("Use chat, whatsapp_zippy ou meu_whatsapp.", "canal");
            var modelo = canal == CanaisDeEnvio.WhatsappZippy ? r.Modelo : null;
            var texto = r.Texto?.Trim() ?? string.Empty;
            if (modelo == null && texto.Length == 0) throw PagamentoException.Invalida("Escreva a mensagem.", "texto");
            if (texto.Length > 3500) throw PagamentoException.Invalida("O texto passa de 3500 caracteres.", "texto");
            var chave = string.IsNullOrWhiteSpace(r.ChaveIdempotencia) ? Guid.NewGuid().ToString("N") : r.ChaveIdempotencia.Trim();
            if (chave.Length > 100) throw PagamentoException.Invalida("Chave de idempotência de até 100 caracteres.", "chaveIdempotencia");

            await using var cx = await _db.OpenConnectionAsync(ct);
            if (!await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS (SELECT 1 FROM estabelecimentos WHERE id = @Loja)",
                    new { Loja = loja }, cancellationToken: ct)))
                throw PagamentoException.NaoEncontrado("Estabelecimento não encontrado.");
            if (await PorChaveAsync(cx, loja, ator.UsuarioId, chave, ct) is { } repetido) return repetido;

            Guid? cobranca = null;
            string? link = null;
            var titulo = texto.Split('\n')[0];
            if (tipo == "cobranca")
            {
                var c = r.CobrancaId is { } id ? await AssinaturaSql.CobrancaAsync(cx, null, id, false, ct) : null;
                if (c == null || c.IdEstabelecimento != loja) throw PagamentoException.NaoEncontrado("Cobrança não encontrada.");
                if (!StatusCobrancaComercial.EmAberto(c.Status)) throw PagamentoException.Estado("Esta cobrança não está em aberto.", c.Status);
                cobranca = c.Id;
                link = Link($"pagar={c.Id}");
                titulo = $"Cobrança: {c.Descricao}";
            }
            else if (tipo == "cartao")
            {
                await ExigirCartaoAsync(cx, loja, ct);
                link = Link("cartao=1");
                titulo = "Cadastro do cartão";
            }
            if (titulo.Length > 90) titulo = titulo[..87] + "…";

            var textoPronto = ComLink(texto, link);
            long? chamado = null;
            MensagemDto mensagem;
            if (canal == CanaisDeEnvio.Chat)
            {
                chamado = await ConversaAsync(cx, loja, ator.UsuarioId, tipo, cobranca, titulo, ct);
                mensagem = await _mensagens.EnviarAsync(ator, Pedido(loja, null, "painel", textoPronto, null, chave, chamado), ct);
            }
            else
            {
                var numero = canal == CanaisDeEnvio.MeuWhatsapp ? CanaisMensagem.Pessoal : await NumeroDaZippyAsync(loja, r, ator, ct);
                mensagem = await _mensagens.EnviarAsync(ator, Pedido(loja, r.ContatoId, numero, modelo == null ? textoPronto : null, modelo, chave, null), ct);
                if (mensagem.Estado == EstadoMensagem.Falhou)
                    throw new PagamentoException("ENVIO_FALHOU", 502, mensagem.ErroDetalhe ?? "A mensagem não saiu. Tente de novo.");
                if (modelo != null) textoPronto = ComLink(mensagem.Texto ?? texto, link);
                chamado = await ConversaAsync(cx, loja, ator.UsuarioId, tipo, cobranca, titulo.Length > 0 ? titulo : "Mensagem da Zippy", ct);
            }

            // No WhatsApp pessoal a mensagem só entra na conversa depois da confirmação.
            var esperando = mensagem.Estado == EstadoMensagem.AguardandoConfirmacao;
            if (canal != CanaisDeEnvio.Chat && !esperando)
                await _chamados.ResponderAsync(chamado.Value, loja, ator.UsuarioId, true, textoPronto, null, ct);

            await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO comercial_envio (id, id_estabelecimento, tipo, id_cobranca, chamado_id, canal, texto, link, id_mensagem, link_whatsapp, situacao, autor_id, chave)
VALUES (@Id, @Loja, @Tipo, @Cobranca, @Chamado, @Canal, @Texto, @Link, @Mensagem, @Whatsapp, @Situacao, @U, @Chave)
ON CONFLICT (autor_id, chave) DO NOTHING", new
            {
                Id = Guid.NewGuid(), Loja = loja, Tipo = tipo, Cobranca = cobranca, Chamado = chamado, Canal = canal, Texto = textoPronto, Link = link,
                Mensagem = mensagem.Id, Whatsapp = mensagem.LinkWhatsapp, Situacao = esperando ? EstadoMensagem.AguardandoConfirmacao : EstadoMensagem.Enviado,
                U = ator.UsuarioId, Chave = chave
            }, cancellationToken: ct));
            return (await PorChaveAsync(cx, loja, ator.UsuarioId, chave, ct))!;
        }

        private static EnviarMensagemRequest Pedido(Guid loja, string? contato, string canal, string? texto, ModeloEnvio? modelo, string chave, long? chamado) =>
            new(loja, null, contato, canal, texto, modelo, $"envio:{chave}", FinalidadeMensagem.Utilidade, false, chamado);

        private static async Task<EnvioDto?> PorChaveAsync(NpgsqlConnection cx, Guid loja, int autor, string chave, CancellationToken ct)
        {
            var achado = await cx.QueryFirstOrDefaultAsync<Guid?>(new CommandDefinition(
                "SELECT id_estabelecimento FROM comercial_envio WHERE autor_id = @U AND chave = @Chave", new { U = autor, Chave = chave }, cancellationToken: ct));
            if (achado == null) return null;
            if (achado != loja) throw PagamentoException.Invalida("Essa chave já foi usada em outra loja.", "chaveIdempotencia");
            return await cx.QueryFirstAsync<EnvioDto>(new CommandDefinition(
                $"SELECT {Colunas} FROM comercial_envio WHERE autor_id = @U AND chave = @Chave", new { U = autor, Chave = chave }, cancellationToken: ct));
        }

        /// <summary>Cartão é da assinatura, e só quando há o que cobrar.</summary>
        private static async Task ExigirCartaoAsync(NpgsqlConnection cx, Guid loja, CancellationToken ct)
        {
            var a = await AssinaturaSql.VivaAsync(cx, null, loja, false, ct)
                ?? throw PagamentoException.Regra(AssinaturaCodigos.SemAssinatura, "Cartão exige uma assinatura.");
            var itens = await cx.ExecuteScalarAsync<decimal>(new CommandDefinition(@"
SELECT COALESCE(SUM(preco_cobrado), 0) FROM comercial_liberacao
 WHERE id_estabelecimento = @Loja AND tipo <> 'plano' AND recorrente AND situacao = 'ativa'", new { Loja = loja }, cancellationToken: ct));
            if ((a.MudancaPreco ?? a.Preco) + itens <= 0)
                throw PagamentoException.Regra("SEM_COBRANCA", "A loja está em cortesia total: não há cartão a pedir.");
        }

        /// <summary>O primeiro número da Zippy disponível; com a janela aberta na frente. Sem nenhum disponível, o erro explica o porquê.</summary>
        private async Task<string> NumeroDaZippyAsync(Guid loja, CriarEnvioRequest r, AtorGestao ator, CancellationToken ct)
        {
            if (r.NumeroId is { } id) return $"{CanaisMensagem.PrefixoNumero}{id}";
            var opcoes = await _mensagens.OpcoesAsync(ator, loja, null, r.ContatoId, ct);
            return opcoes.Canais.Where(o => o.Canal.StartsWith(CanaisMensagem.PrefixoNumero) && o.Finalidade != "pessoal")
                       .OrderByDescending(o => o.Disponivel).ThenByDescending(o => o.JanelaAberta == true).FirstOrDefault()?.Canal
                ?? throw PagamentoException.Regra("SEM_NUMERO", "Não há número da Zippy conectado.");
        }

        /// <summary>A conversa da cobrança (reaberta se preciso) ou a aberta do mesmo tipo; sem ela, uma nova esperando a loja.</summary>
        private static async Task<long> ConversaAsync(NpgsqlConnection cx, Guid loja, int autor, string tipo, Guid? cobranca, string titulo, CancellationToken ct)
        {
            var p = new
            {
                Loja = loja, U = autor, Tipo = tipo, Cobranca = cobranca, Titulo = titulo, Categoria = tipo == "comum" ? "duvida" : "pagamento"
            };
            if (cobranca != null)
            {
                var daCobranca = await cx.ExecuteScalarAsync<long?>(new CommandDefinition(@"
UPDATE chamado SET status = CASE WHEN status = 'resolvido' THEN 'loja' ELSE status END, resolvido_em = NULL, encerrado_por = NULL, encerrado_em = NULL,
       atualizado_em = NOW()
 WHERE id_cobranca = @Cobranca RETURNING id", p, cancellationToken: ct));
                if (daCobranca.HasValue) return daCobranca.Value;
            }
            else
            {
                var aberta = await cx.ExecuteScalarAsync<long?>(new CommandDefinition(@"
SELECT id FROM chamado WHERE estabelecimento_id = @Loja AND tipo = @Tipo AND status <> 'resolvido' ORDER BY criado_em DESC, id DESC LIMIT 1",
                    p, cancellationToken: ct));
                if (aberta.HasValue) return aberta.Value;
            }
            return await cx.ExecuteScalarAsync<long?>(new CommandDefinition(@"
INSERT INTO chamado (estabelecimento_id, aberto_por, categoria, titulo, status, prazo_em, tipo, id_cobranca)
VALUES (@Loja, @U, @Categoria, @Titulo, 'loja', NOW() + INTERVAL '24 hours', @Tipo, @Cobranca)
ON CONFLICT (id_cobranca) WHERE id_cobranca IS NOT NULL DO NOTHING RETURNING id", p, cancellationToken: ct))
                ?? await cx.ExecuteScalarAsync<long>(new CommandDefinition("SELECT id FROM chamado WHERE id_cobranca = @Cobranca", p, cancellationToken: ct));
        }

        public async Task<EnvioDto> ConfirmarAsync(Guid loja, Guid envio, AtorGestao ator, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var sql = $"SELECT {Colunas} FROM comercial_envio WHERE id = @Id AND id_estabelecimento = @Loja";
            var p = new { Id = envio, Loja = loja };
            var e = await cx.QueryFirstOrDefaultAsync<EnvioDto>(new CommandDefinition(sql, p, cancellationToken: ct))
                ?? throw PagamentoException.NaoEncontrado("Envio não encontrado.");
            if (e.Situacao == EstadoMensagem.EnviadoPorFora) return e;
            if (e.Situacao != EstadoMensagem.AguardandoConfirmacao)
                throw PagamentoException.Estado("Só o envio pelo seu WhatsApp precisa de confirmação.", e.Situacao);
            var mensagem = await cx.ExecuteScalarAsync<Guid>(new CommandDefinition("SELECT id_mensagem FROM comercial_envio WHERE id = @Id", p, cancellationToken: ct));
            await _mensagens.ConfirmarEnvioExternoAsync(ator, mensagem, ct);
            var mudou = await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE comercial_envio SET situacao = 'enviado_por_fora', confirmado_em = NOW() WHERE id = @Id AND situacao = 'aguardando_confirmacao'",
                p, cancellationToken: ct));
            if (mudou == 1 && e.ChamadoId is { } chamado)
                await _chamados.ResponderAsync(chamado, loja, ator.UsuarioId, true, e.TextoPronto, null, ct);
            return await cx.QueryFirstAsync<EnvioDto>(new CommandDefinition(sql, p, cancellationToken: ct));
        }
    }

    [ApiController]
    public sealed class EnviosController : ControllerBase
    {
        private readonly IEnviosService _service;

        public EnviosController(IEnviosService service) => _service = service;

        [HttpGet("api/gestao/estabelecimentos/{id:guid}/envios")]
        public Task<IActionResult> Listar(Guid id) => Gestao(_ => _service.ListarAsync(id, HttpContext.RequestAborted));

        [HttpPost("api/gestao/estabelecimentos/{id:guid}/envios")]
        public Task<IActionResult> Enviar(Guid id, [FromBody] CriarEnvioRequest body) =>
            Gestao(ator => _service.EnviarAsync(id, body ?? new CriarEnvioRequest(), ator, HttpContext.RequestAborted));

        [HttpPost("api/gestao/estabelecimentos/{id:guid}/envios/{envio:guid}/confirmar")]
        public Task<IActionResult> Confirmar(Guid id, Guid envio) => Gestao(ator => _service.ConfirmarAsync(id, envio, ator, HttpContext.RequestAborted));

        private async Task<IActionResult> Gestao<T>(Func<AtorGestao, Task<T>> acao)
        {
            if (HttpContext.GetUserId() is not { } usuario) return StatusCode(401, ApiResponse<object>.Fail("Entre de novo."));
            if (!HttpContext.IsSuperAdmin()) return StatusCode(403, ApiResponse<object>.Fail("Só a Gestão da Zippy."));
            Response.Headers.CacheControl = "no-store";
            try { return Ok(ApiResponse<T>.Ok(await acao(new AtorGestao(usuario, null, true)))); }
            catch (PagamentoException ex) { return StatusCode(ex.Http, ApiResponse<object>.Fail(ex.Message, ex.Codigo, ex.Detalhes)); }
            catch (ChamadoException ex) { return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message)); }
            catch (GestaoMensagensException ex)
            {
                return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message, ex.Codigo, new { proximoPasso = ex.ProximoPasso, dados = ex.Detalhes }));
            }
        }
    }
}
