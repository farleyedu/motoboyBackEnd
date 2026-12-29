using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace APIBack.AtendimentoZippy
{
    public sealed record MensagemInstagram(Guid Id, Guid ConversaId, string Direcao, string Texto, string Estado, int? AutorUsuarioId,
        string? Referencia, bool Comentario, DateTime CriadoEm);

    /// <summary>
    /// Mensagens do Direct. A conversa fica em atendimento_zippy_conversa com meio='instagram', id_canal vazio e
    /// telefone_chave = id da pessoa no Instagram.
    /// </summary>
    public interface IInstagramRepositorio
    {
        /// <summary>Falso = a referencia (mid ou id do comentario) ja estava gravada.</summary>
        Task<bool> InserirAsync(MensagemInstagram m, CancellationToken ct = default);
        Task<bool> ExisteAsync(string referencia, CancellationToken ct = default);
        Task ConcluirAsync(Guid id, string estado, string? referencia, CancellationToken ct = default);
        Task<IReadOnlyList<MensagemInstagram>> HistoricoAsync(string igsid, CancellationToken ct = default);
        /// <summary>Quando a ultima conversa desta pessoa foi encerrada.</summary>
        Task<DateTime?> EncerradaEmAsync(string igsid, CancellationToken ct = default);
        Task TrocarPessoaAsync(Guid conversaId, string igsid, CancellationToken ct = default);
    }

    public sealed class InstagramRepositorio(NpgsqlDataSource db) : IInstagramRepositorio
    {
        private async Task<int> ExecutarAsync(string sql, object p, CancellationToken ct)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return await cx.ExecuteAsync(new CommandDefinition(sql, p, cancellationToken: ct));
        }

        public async Task<bool> InserirAsync(MensagemInstagram m, CancellationToken ct = default) => await ExecutarAsync(@"
INSERT INTO atendimento_zippy_ig_mensagem (id, conversa_id, direcao, texto, estado, autor_usuario_id, referencia, comentario, criado_em)
VALUES (@Id, @ConversaId, @Direcao, @Texto, @Estado, @AutorUsuarioId, @Referencia, @Comentario, @CriadoEm)
ON CONFLICT (referencia) DO NOTHING", m, ct) == 1;

        public async Task<bool> ExisteAsync(string referencia, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return await cx.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM atendimento_zippy_ig_mensagem WHERE referencia = @referencia)", new { referencia }, cancellationToken: ct));
        }

        public Task ConcluirAsync(Guid id, string estado, string? referencia, CancellationToken ct = default) =>
            ExecutarAsync("UPDATE atendimento_zippy_ig_mensagem SET estado = @estado, referencia = COALESCE(@referencia, referencia) WHERE id = @id", new { id, estado, referencia }, ct);

        public async Task<IReadOnlyList<MensagemInstagram>> HistoricoAsync(string igsid, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            var linhas = await cx.QueryAsync<(Guid Id, Guid Conversa, string Direcao, string Texto, string Estado, int? Autor, string? Ref, bool Comentario, DateTime Em)>(new CommandDefinition(@"
SELECT m.id, m.conversa_id, m.direcao, m.texto, m.estado, m.autor_usuario_id, m.referencia, m.comentario, m.criado_em
  FROM atendimento_zippy_ig_mensagem m JOIN atendimento_zippy_conversa c ON c.id = m.conversa_id
 WHERE c.meio = 'instagram' AND c.telefone_chave = @igsid ORDER BY m.criado_em DESC LIMIT 200", new { igsid }, cancellationToken: ct));
            return linhas.Reverse().Select(l => new MensagemInstagram(l.Id, l.Conversa, l.Direcao, l.Texto, l.Estado, l.Autor, l.Ref, l.Comentario, l.Em)).ToList();
        }

        public async Task<DateTime?> EncerradaEmAsync(string igsid, CancellationToken ct = default)
        {
            await using var cx = await db.OpenConnectionAsync(ct);
            return await cx.ExecuteScalarAsync<DateTime?>(new CommandDefinition(
                "SELECT MAX(encerrada_em) FROM atendimento_zippy_conversa WHERE meio = 'instagram' AND telefone_chave = @igsid", new { igsid }, cancellationToken: ct));
        }

        public Task TrocarPessoaAsync(Guid conversaId, string igsid, CancellationToken ct = default) => ExecutarAsync(@"
UPDATE atendimento_zippy_conversa SET telefone_chave = @igsid WHERE id = @conversaId
   AND NOT EXISTS (SELECT 1 FROM atendimento_zippy_conversa o WHERE o.meio = 'instagram' AND o.telefone_chave = @igsid AND o.encerrada_em IS NULL)", new { conversaId, igsid }, ct);
    }
}
