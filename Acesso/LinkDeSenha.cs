using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using APIBack.Atendimento;
using APIBack.Automation.Services;
using APIBack.ComprasZippy;
using APIBack.Payments.Apps;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.Acesso
{
    /// <summary>Quem pediu o link de senha. O envio sai depois da resposta: o tempo dela não conta se o e-mail existe.</summary>
    public interface IFilaDoLinkDeSenha
    {
        void Pedir(int usuarioId);
    }

    public interface IEnvioDoLinkDeSenha
    {
        /// <summary>enviada | incerta | falhou | desligada | limite | sem_acesso. Só "enviada" encerra o pedido que está na Gestão.</summary>
        Task<string> EnviarAsync(int usuarioId, CancellationToken ct = default);
    }

    /// <summary>Número da Zippy manda o modelo aprovado. O token só vai no botão: nunca em log nem no banco.</summary>
    public interface ICarteiroDoLink
    {
        Task<(string Estado, string? Motivo)> MandarAsync(string telefone, string nome, string token, CancellationToken ct);
    }

    public sealed class FilaDoLinkDeSenha(IServiceScopeFactory escopos, ILogger<FilaDoLinkDeSenha> log) : BackgroundService, IFilaDoLinkDeSenha
    {
        // Cheia ou reiniciada, nada se perde: o pedido já está gravado para a Gestão.
        private readonly Channel<int> _fila = Channel.CreateBounded<int>(new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

        public void Pedir(int usuarioId) => _fila.Writer.TryWrite(usuarioId);

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            await foreach (var usuario in _fila.Reader.ReadAllAsync(ct))
            {
                try
                {
                    using var escopo = escopos.CreateScope();
                    await escopo.ServiceProvider.GetRequiredService<IEnvioDoLinkDeSenha>().EnviarAsync(usuario, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch (Exception ex) { log.LogWarning(ex, "[acesso.link] ev=falhou"); }
            }
        }
    }

    public sealed class CarteiroDoLink(IAvisoCompraStore config, ICanalRepository canais, WhatsAppSender sender) : ICarteiroDoLink
    {
        public async Task<(string Estado, string? Motivo)> MandarAsync(string telefone, string nome, string token, CancellationToken ct)
        {
            var canal = (await config.ConfigAsync(null, ct)).IdCanal is { } c ? await canais.ObterAsync(c) : null;
            if (!AvisoCompraNumero.Serve(canal)) return ("falhou", "sem_numero");
            try
            {
                await sender.SendTemplateAsync(Guid.Empty, canal!.PhoneNumberId, telefone, ModelosZippy.Todos[TiposMensagemZippy.LinkDeSenha].Nome, "pt_BR",
                    new[] { nome }, token, incertoSemResposta: true);
                return ("enviada", null);
            }
            catch (WhatsAppSender.EnvioIncertoException) { return ("incerta", null); }
            catch (HttpRequestException ex) { return ("falhou", AvisoMotivo.De(ex.Data[WhatsAppSender.CodigoDaMeta]?.ToString())); }
        }
    }

    /// <summary>
    /// Manda o link para o WhatsApp do cadastro. Quem veio de uma compra e ficou sem número no cadastro (o número já era de outra pessoa) recebe pelo
    /// número da compra. Compra feita com o e-mail de quem já tinha painel NUNCA serve: aquele número foi só digitado.
    /// </summary>
    public sealed class EnvioDoLinkDeSenha(NpgsqlDataSource db, ICarteiroDoLink carteiro, IMensagemZippy compras, IOptions<ComprasZippyOptions> opcoes,
        ILogger<EnvioDoLinkDeSenha> log) : IEnvioDoLinkDeSenha
    {
        public const int PorDia = 5;
        public const int MinutosEntre = 2;

        private sealed record Alvo(string Nome, string? Telefone, bool SenhaPendente, Guid? Compra);

        public async Task<string> EnviarAsync(int usuarioId, CancellationToken ct = default)
        {
            if (!opcoes.Value.Mensagens) return "desligada";
            await using var cx = await db.OpenConnectionAsync(ct);
            Alvo alvo;
            long envio;
            var token = AcessoService.NovoToken();
            var hash = AcessoService.HashToken(token);
            await using (var tx = await cx.BeginTransactionAsync(ct))
            {
                // A trava no usuário põe pedidos simultâneos em fila: o limite vale para todos eles.
                var achado = await cx.QuerySingleOrDefaultAsync<Alvo>(new CommandDefinition(@"
SELECT u.nome AS Nome, u.telefone_e164 AS Telefone, u.senha_pendente AS SenhaPendente,
       (SELECT c.compra FROM compra_zippy c WHERE c.id_usuario = u.id AND NOT c.usuario_existente AND c.fase = 'liberada' ORDER BY c.comprada_em DESC NULLS LAST LIMIT 1) AS Compra
  FROM usuario u
 WHERE u.id = @U AND u.deleted_at IS NULL AND NOT COALESCE(u.is_super_admin, FALSE)
   AND EXISTS (SELECT 1 FROM usuario_estabelecimentos ue WHERE ue.id_usuario = u.id AND COALESCE(ue.ativo, TRUE) AND COALESCE(ue.status, 'ativo') = 'ativo'
                  AND ue.tipo_acesso::text <> 'motoboy')
 FOR UPDATE OF u;", new { U = usuarioId }, tx, cancellationToken: ct));
                if (achado == null) return "sem_acesso";
                alvo = achado;
                if (await cx.ExecuteScalarAsync<bool>(new CommandDefinition(@"
SELECT COUNT(*) FILTER (WHERE criado_em > NOW() - make_interval(mins => @Min)) > 0 OR COUNT(*) >= @Dia
  FROM usuario_link_envio WHERE id_usuario = @U AND criado_em > NOW() - INTERVAL '1 day';", new { U = usuarioId, Min = MinutosEntre, Dia = PorDia }, tx, cancellationToken: ct)))
                    return "limite";
                envio = await cx.ExecuteScalarAsync<long>(new CommandDefinition("INSERT INTO usuario_link_envio (id_usuario) VALUES (@U) RETURNING id;", new { U = usuarioId }, tx, cancellationToken: ct));
                // Os links anteriores continuam valendo: um pedido feito por outra pessoa não pode derrubar o link do dono. Criar a senha encerra todos.
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO usuario_convites (id_usuario, tipo, token_hash, expira_em) VALUES (@U, @Tipo, @Hash, @Expira);", new
                {
                    U = usuarioId, Tipo = alvo.SenhaPendente ? "convite" : "redefinicao", Hash = hash,
                    Expira = DateTimeOffset.UtcNow + (alvo.SenhaPendente ? AcessoService.ValidadeConvite : AcessoService.ValidadeRedefinicao)
                }, tx, cancellationToken: ct));
                await tx.CommitAsync(ct);
            }

            (string Estado, string? Motivo) r;
            try
            {
                var nome = AvisoCompraTexto.Limpar((alvo.Nome ?? string.Empty).Trim().Split(' ')[0], 60, "cliente");
                var telefone = new string((alvo.Telefone ?? string.Empty).Where(char.IsDigit).ToArray());
                r = telefone.Length >= 12 ? await carteiro.MandarAsync(telefone, nome, token, ct)
                    : alvo.Compra is { } compra ? (await compras.EnviarAsync(compra, TiposMensagemZippy.LinkDeSenha, $"senha:{envio}", new[] { nome }, token, ct), null)
                    : ("falhou", "sem_whatsapp");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "[acesso.link] ev=erro");
                r = ("falhou", "erro");
            }
            if (r.Estado == "desligada") r = ("falhou", "desligada");
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE usuario_link_envio SET estado = @E, motivo = @M, concluido_em = NOW() WHERE id = @Id;
DELETE FROM usuario_convites WHERE token_hash = @Hash AND @E = 'falhou';
UPDATE usuario_convites SET usado_em = NOW() WHERE id_usuario = @U AND tipo = 'solicitacao' AND usado_em IS NULL AND @E = 'enviada';",
                new { E = r.Estado, M = r.Motivo, Id = envio, Hash = hash, U = usuarioId }, cancellationToken: CancellationToken.None));
            if (r.Estado != "enviada") log.LogWarning("[acesso.link] ev={Estado} motivo={Motivo}", r.Estado, r.Motivo);
            return r.Estado;
        }
    }
}
