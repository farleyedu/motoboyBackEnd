using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Services;
using APIBack.Payments.Apps;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.ComprasZippy
{
    public sealed record ModeloZippy(string Nome, string Texto, string Botao, string Endereco);

    /// <summary>
    /// Textos das mensagens, para o dono ler e enviar à aprovação da Meta (categoria Utilidade, pt_BR). Nada aqui é enviado para aprovação sozinho.
    /// Mudou um texto aprovado? Crie outro nome de modelo.
    /// </summary>
    public static class ModelosZippy
    {
        public static readonly IReadOnlyDictionary<string, ModeloZippy> Todos = new Dictionary<string, ModeloZippy>
        {
            [TiposMensagemZippy.TesteAcabando] = new("zippy_teste_acabando",
                "Oi, {{1}}! {{2}} para terminar o seu teste da Zippy. No dia {{3}} começa a sua assinatura, de {{4}} por mês. Se não quiser continuar, cancele antes no painel.",
                "Ver assinatura", "/apps/configuracoes/assinatura"),
            [TiposMensagemZippy.CobrancaFalhou] = new("zippy_cobranca_falhou",
                "Oi, {{1}}! O pagamento da sua assinatura da Zippy não passou. Troque o cartão ou pague com Pix até {{2}} para a sua loja não ser pausada.",
                "Resolver agora", "/apps/configuracoes/assinatura"),
            [TiposMensagemZippy.LojaPausada] = new("zippy_loja_pausada",
                "Oi, {{1}}! A sua loja na Zippy foi pausada por falta de pagamento. Nada foi apagado: assim que você pagar, ela volta na hora.",
                "Pagar e voltar", "/apps/configuracoes/assinatura"),
            [TiposMensagemZippy.LojaVoltou] = new("zippy_loja_voltou",
                "Oi, {{1}}! Recebemos o seu pagamento e a sua loja na Zippy já voltou, do jeito que estava. Boas vendas!",
                "Abrir o painel", "/"),
            [TiposMensagemZippy.LinkDeSenha] = new("zippy_link_de_senha",
                "Oi, {{1}}! Use o botão abaixo para criar a sua senha e entrar no painel da Zippy. O link é só seu: não repasse para ninguém.",
                "Criar minha senha", "/auth/definir-senha?token={{1}}")
        };
    }

    public sealed class MensagemZippy(NpgsqlDataSource db, WhatsAppSender sender, IAvisoCompraStore canalZippy, ICanalRepository canais, IOptions<ComprasZippyOptions> opcoes,
        ILogger<MensagemZippy> log) : IMensagemZippy
    {
        public Task EnfileirarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid compra, string tipo, string referencia, IReadOnlyList<string> parametros,
            DateTimeOffset validaAte, CancellationToken ct = default) => CompraSql.FilaAsync(cx, tx, compra, tipo, referencia, parametros, validaAte, ct);

        public async Task<string> EnviarAsync(Guid compra, string tipo, string referencia, IReadOnlyList<string> parametros, string? botao, CancellationToken ct = default)
        {
            if (!ModelosZippy.Todos.ContainsKey(tipo)) throw new ArgumentException("Tipo de mensagem desconhecido.", nameof(tipo));
            if (!opcoes.Value.Mensagens) return "desligada";
            await using var cx = await db.OpenConnectionAsync(ct);
            // Gravada antes de falar com a Meta: a mesma referência nunca sai duas vezes.
            var id = await cx.ExecuteScalarAsync<long?>(new CommandDefinition(@"
INSERT INTO compra_zippy_mensagem (compra, referencia, tipo, parametros, valida_ate, estado, tentativas, proxima_em) VALUES (@C, @R, @T, @P, NOW() + INTERVAL '1 hour', 'enviando', 1, NOW())
ON CONFLICT (referencia) DO NOTHING RETURNING id", new { C = compra, R = referencia, T = tipo, P = parametros.ToArray() }, cancellationToken: ct));
            if (id == null)
                return await cx.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT estado FROM compra_zippy_mensagem WHERE referencia = @R", new { R = referencia }, cancellationToken: ct)) switch
                {
                    "enviada" => "enviada", "falhou" or "vencida" => "falhou", _ => "incerta"
                };
            return await MandarAsync(cx, id.Value, compra, tipo, parametros, botao, ct);
        }

        /// <summary>Manda o que está na fila. Desligado: a fila espera e o que perde a validade não sai mais.</summary>
        public async Task<int> MandarFilaAsync(DateTimeOffset agora, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE compra_zippy_mensagem SET estado = 'vencida' WHERE estado = 'pendente' AND valida_ate <= @Agora;
UPDATE compra_zippy_mensagem SET estado = 'incerta' WHERE estado = 'enviando' AND proxima_em < @Agora - INTERVAL '10 minutes';", new { Agora = agora }, cancellationToken: ct));
            if (!opcoes.Value.Mensagens) return 0;
            var enviadas = 0;
            for (var i = 0; i < 100; i++)
            {
                var m = await cx.QueryFirstOrDefaultAsync<(long Id, Guid Compra, string Tipo, string[] Parametros)>(new CommandDefinition(@"
UPDATE compra_zippy_mensagem SET estado = 'enviando', tentativas = tentativas + 1, proxima_em = @Agora
 WHERE id = (SELECT id FROM compra_zippy_mensagem WHERE estado = 'pendente' AND proxima_em <= @Agora ORDER BY id LIMIT 1 FOR UPDATE SKIP LOCKED)
RETURNING id, compra, tipo, parametros", new { Agora = agora }, cancellationToken: ct));
                if (m.Id == 0) break;
                if (await MandarAsync(cx, m.Id, m.Compra, m.Tipo, m.Parametros, null, ct) == "enviada") enviadas++;
            }
            return enviadas;
        }

        private async Task<string> MandarAsync(NpgsqlConnection cx, long id, Guid compra, string tipo, IReadOnlyList<string> parametros, string? botao, CancellationToken ct)
        {
            async Task<string> Fim(string estado, string? motivo, bool deNovo = false)
            {
                await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE compra_zippy_mensagem SET estado = CASE WHEN @DeNovo AND tentativas < 5 THEN 'pendente' ELSE @E END, motivo = @M, proxima_em = CASE WHEN @DeNovo THEN NOW() + INTERVAL '10 minutes' ELSE proxima_em END,
       enviada_em = CASE WHEN @E = 'enviada' THEN NOW() END WHERE id = @Id", new { Id = id, E = estado, M = motivo, DeNovo = deNovo && botao == null }, cancellationToken: CancellationToken.None));
                return estado;
            }
            try
            {
                var cfg = await canalZippy.ConfigAsync(null, ct);
                var canal = cfg.IdCanal is { } c ? await canais.ObterAsync(c) : null;
                if (!AvisoCompraNumero.Serve(canal)) return await Fim("falhou", "sem_numero", deNovo: true);
                var telefone = await cx.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT whatsapp FROM compra_zippy WHERE compra = @C", new { C = compra }, cancellationToken: ct));
                if (telefone == null) return await Fim("falhou", "sem_compra");
                await sender.SendTemplateAsync(Guid.Empty, canal!.PhoneNumberId, "55" + telefone, ModelosZippy.Todos[tipo].Nome, "pt_BR",
                    parametros.Select(p => AvisoCompraTexto.Limpar(p, 60, "cliente")).ToArray(), botao, incertoSemResposta: true);
                return await Fim("enviada", null);
            }
            catch (WhatsAppSender.EnvioIncertoException) { return await Fim("incerta", null); }
            catch (HttpRequestException ex)
            {
                var motivo = AvisoMotivo.De(ex.Data[WhatsAppSender.CodigoDaMeta]?.ToString());
                log.LogWarning("[compras.msg] ev=falhou tipo={Tipo} motivo={Motivo}", tipo, motivo);
                return await Fim("falhou", motivo);
            }
        }
    }
}
