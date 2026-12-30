using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace APIBack.AtendimentoZippy
{
    public sealed class ConversaZippy
    {
        public Guid Id { get; set; }
        /// <summary>whatsapp ou instagram.</summary>
        public string Meio { get; set; } = MeioZippy.Whatsapp;
        public Guid CanalId { get; set; }
        public string TelefoneChave { get; set; } = "";
        public string TelefoneE164 { get; set; } = "";
        public string? NomePerfil { get; set; }
        public string Origem { get; set; } = "";
        public string? AnuncioId { get; set; }
        public string Estado { get; set; } = EstadoZippy.Robo;
        public string Etapa { get; set; } = EtapaZippy.Novo;
        public string? Negocio { get; set; }
        public string? Bairro { get; set; }
        public Guid? OportunidadeId { get; set; }
        /// <summary>Por que a Gestao precisa olhar. Nulo = nada pendente.</summary>
        public string? Atencao { get; set; }
        public DateTime UltimaMensagemEm { get; set; }
        public DateTime CriadoEm { get; set; }
        public DateTime? EncerradaEm { get; set; }
    }

    public sealed record MensagemZippy(Guid Id, string Direcao, string? Texto, string Estado, bool Automatica, DateTime CriadoEm);
    public sealed record NumeroZippy(Guid CanalId, string Numero, string? Nome);

    public interface IAtendimentoZippyRepositorio
    {
        /// <summary>Nulo quando a migracao 20270110_01 ainda nao rodou: tudo segue como antes.</summary>
        Task<ConfigZippy?> ConfigAsync(CancellationToken ct = default);
        Task SalvarConfigAsync(ConfigZippy config, int usuarioId, CancellationToken ct = default);
        Task<ConversaZippy?> AbertaAsync(Guid canalId, string telefoneChave, CancellationToken ct = default);
        Task<ConversaZippy?> ObterAsync(Guid id, CancellationToken ct = default);
        /// <summary>Cria; se ja havia uma aberta para o telefone, devolve a que existe.</summary>
        Task<ConversaZippy> AbrirAsync(ConversaZippy nova, CancellationToken ct = default);
        // Cada gravacao mexe so no que e dela: ingresso, robo e Gestao escrevem na mesma conversa ao mesmo tempo.
        Task TocarAsync(Guid id, DateTime em, CancellationToken ct = default);
        Task LigarLeadAsync(Guid id, Guid oportunidadeId, CancellationToken ct = default);
        /// <summary>Marca (ou limpa, com nulo) o que a Gestao precisa olhar.</summary>
        Task AvisarAsync(Guid id, string? atencao, CancellationToken ct = default);
        /// <summary>Uma pessoa respondeu: o robo se cala.</summary>
        Task AssumirAsync(Guid id, DateTime em, CancellationToken ct = default);
        Task EncerrarAsync(Guid id, DateTime em, CancellationToken ct = default);
        /// <summary>Grava o passo do robo. Falso = alguem assumiu ou encerrou no meio: o robo nao responde.</summary>
        Task<bool> PassoDoRoboAsync(ConversaZippy conversa, CancellationToken ct = default);
        /// <summary>A Meta ja entregou esta mensagem antes.</summary>
        Task<bool> JaRecebidaAsync(string wamid, CancellationToken ct = default);
        /// <summary>Alguem da equipe (nao o robo) ja escreveu para este telefone por este numero desde o inicio da conversa.</summary>
        Task<bool> PessoaRespondeuAsync(Guid canalId, string telefoneChave, DateTime desde, CancellationToken ct = default);
        Task<IReadOnlyList<ConversaZippy>> ListarAsync(CancellationToken ct = default);
        Task<IReadOnlyList<MensagemZippy>> MensagensAsync(Guid canalId, string telefoneChave, CancellationToken ct = default);
        Task<IReadOnlyList<NumeroZippy>> NumerosAsync(CancellationToken ct = default);
        Task AtualizarLeadAsync(Guid oportunidadeId, string? negocio, string? bairro, CancellationToken ct = default);
    }

    public sealed class AtendimentoZippyRepositorio : IAtendimentoZippyRepositorio
    {
        private const string Colunas = @"id AS Id, meio AS Meio, id_canal AS CanalId, telefone_chave AS TelefoneChave, telefone_e164 AS TelefoneE164, nome_perfil AS NomePerfil,
            origem AS Origem, anuncio_id AS AnuncioId, estado AS Estado, etapa AS Etapa, negocio AS Negocio, bairro AS Bairro,
            oportunidade_id AS OportunidadeId, atencao AS Atencao, ultima_mensagem_em AS UltimaMensagemEm, criado_em AS CriadoEm, encerrada_em AS EncerradaEm";

        private readonly NpgsqlDataSource _db;

        public AtendimentoZippyRepositorio(NpgsqlDataSource db) => _db = db;

        public async Task<ConfigZippy?> ConfigAsync(CancellationToken ct = default)
        {
            try
            {
                await using var cx = await _db.OpenConnectionAsync(ct);
                var l = await cx.QuerySingleOrDefaultAsync<(bool Ligado, Guid? Canal, int? Responsavel, bool Oferta, int Vagas, string Textos, bool Instagram)?>(new CommandDefinition(
                    "SELECT ligado, id_canal, responsavel_usuario_id, oferta_ligada, vagas, textos::text, instagram_ligado FROM atendimento_zippy_config WHERE id = 1", cancellationToken: ct));
                return l is not { } c ? null : new ConfigZippy
                {
                    Ligado = c.Ligado, InstagramLigado = c.Instagram, CanalId = c.Canal, ResponsavelUsuarioId = c.Responsavel, OfertaLigada = c.Oferta, Vagas = c.Vagas,
                    Textos = JsonSerializer.Deserialize<Dictionary<string, string>>(c.Textos) ?? new()
                };
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn) { return null; }
        }

        public async Task SalvarConfigAsync(ConfigZippy c, int usuarioId, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE atendimento_zippy_config SET ligado = @Ligado, instagram_ligado = @InstagramLigado, id_canal = @CanalId, responsavel_usuario_id = @ResponsavelUsuarioId,
       oferta_ligada = @OfertaLigada, vagas = @Vagas, textos = CAST(@Textos AS jsonb), atualizado_por = @Usuario, atualizado_em = NOW()
 WHERE id = 1", new { c.Ligado, c.InstagramLigado, c.CanalId, c.ResponsavelUsuarioId, c.OfertaLigada, c.Vagas, Textos = JsonSerializer.Serialize(c.Textos), Usuario = usuarioId }, cancellationToken: ct));
        }

        private async Task<ConversaZippy?> UmaAsync(string onde, object parametros, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await cx.QueryFirstOrDefaultAsync<ConversaZippy>(new CommandDefinition(
                $"SELECT {Colunas} FROM atendimento_zippy_conversa WHERE {onde}", parametros, cancellationToken: ct));
        }

        public Task<ConversaZippy?> AbertaAsync(Guid canalId, string telefoneChave, CancellationToken ct = default) =>
            UmaAsync("id_canal = @canalId AND telefone_chave = @telefoneChave AND encerrada_em IS NULL", new { canalId, telefoneChave }, ct);

        public Task<ConversaZippy?> ObterAsync(Guid id, CancellationToken ct = default) => UmaAsync("id = @id", new { id }, ct);

        public async Task<ConversaZippy> AbrirAsync(ConversaZippy n, CancellationToken ct = default)
        {
            await using (var cx = await _db.OpenConnectionAsync(ct))
            {
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO atendimento_zippy_conversa (id, meio, id_canal, telefone_chave, telefone_e164, nome_perfil, origem, anuncio_id, estado, etapa, atencao, ultima_mensagem_em, criado_em)
VALUES (@Id, @Meio, @CanalId, @TelefoneChave, @TelefoneE164, @NomePerfil, @Origem, @AnuncioId, @Estado, @Etapa, @Atencao, @UltimaMensagemEm, @CriadoEm)
ON CONFLICT (id_canal, telefone_chave) WHERE encerrada_em IS NULL DO NOTHING", n, cancellationToken: ct));
            }
            return await AbertaAsync(n.CanalId, n.TelefoneChave, ct) ?? n;
        }

        private async Task<int> MudarAsync(string sql, object parametros, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await cx.ExecuteAsync(new CommandDefinition("UPDATE atendimento_zippy_conversa SET " + sql, parametros, cancellationToken: ct));
        }

        public Task TocarAsync(Guid id, DateTime em, CancellationToken ct = default) =>
            MudarAsync("ultima_mensagem_em = @em WHERE id = @id", new { id, em }, ct);

        public Task LigarLeadAsync(Guid id, Guid oportunidadeId, CancellationToken ct = default) =>
            MudarAsync("oportunidade_id = @oportunidadeId WHERE id = @id", new { id, oportunidadeId }, ct);

        public Task AvisarAsync(Guid id, string? atencao, CancellationToken ct = default) =>
            MudarAsync("atencao = @atencao WHERE id = @id", new { id, atencao }, ct);

        public Task AssumirAsync(Guid id, DateTime em, CancellationToken ct = default) =>
            MudarAsync("estado = 'humano', etapa = 'assumida', atencao = NULL, ultima_mensagem_em = @em WHERE id = @id AND encerrada_em IS NULL", new { id, em }, ct);

        public Task EncerrarAsync(Guid id, DateTime em, CancellationToken ct = default) =>
            MudarAsync("estado = 'encerrada', encerrada_em = @em WHERE id = @id AND encerrada_em IS NULL", new { id, em }, ct);

        public async Task<bool> PassoDoRoboAsync(ConversaZippy c, CancellationToken ct = default) =>
            await MudarAsync(@"estado = @Estado, etapa = @Etapa, negocio = @Negocio, bairro = @Bairro, atencao = COALESCE(@Atencao, atencao), encerrada_em = @EncerradaEm
 WHERE id = @Id AND estado = 'robo' AND encerrada_em IS NULL", c, ct) == 1;

        public async Task<bool> JaRecebidaAsync(string wamid, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await cx.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM wa_evento WHERE tipo = 'mensagem' AND chave = @wamid)", new { wamid }, cancellationToken: ct));
        }

        public async Task<bool> PessoaRespondeuAsync(Guid canalId, string telefoneChave, DateTime desde, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await cx.ExecuteScalarAsync<bool>(new CommandDefinition(@"
SELECT EXISTS (SELECT 1 FROM gestao_mensagem WHERE canal_id = @canalId AND telefone_chave = @telefoneChave AND direcao = 'saida'
               AND autor_usuario_id IS NOT NULL AND estado <> 'falhou' AND criado_em >= @desde)", new { canalId, telefoneChave, desde }, cancellationToken: ct));
        }

        public async Task<IReadOnlyList<ConversaZippy>> ListarAsync(CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<ConversaZippy>(new CommandDefinition(
                $"SELECT {Colunas} FROM atendimento_zippy_conversa ORDER BY atencao IS NULL, ultima_mensagem_em DESC LIMIT 200", cancellationToken: ct))).ToList();
        }

        public async Task<IReadOnlyList<MensagemZippy>> MensagensAsync(Guid canalId, string telefoneChave, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var linhas = await cx.QueryAsync<(Guid Id, string Direcao, string? Texto, string Estado, int? Autor, DateTime Em)>(new CommandDefinition(@"
SELECT id, direcao, texto, estado, autor_usuario_id, criado_em FROM gestao_mensagem
 WHERE canal_id = @canalId AND telefone_chave = @telefoneChave ORDER BY criado_em DESC LIMIT 200", new { canalId, telefoneChave }, cancellationToken: ct));
            return linhas.Reverse().Select(l => new MensagemZippy(l.Id, l.Direcao, l.Texto, l.Estado, l.Direcao == "saida" && l.Autor == null, l.Em)).ToList();
        }

        public async Task<IReadOnlyList<NumeroZippy>> NumerosAsync(CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<(Guid Id, string Numero, string? Nome)>(new CommandDefinition(
                    "SELECT id, numero_e164, nome FROM canal_whatsapp WHERE status <> 'inativo' AND (central OR teste OR id IN (SELECT canal_id FROM gestao_canal WHERE ativo)) ORDER BY central DESC, numero_e164", cancellationToken: ct)))
                .Select(l => new NumeroZippy(l.Id, l.Numero, l.Nome)).ToList();
        }

        public async Task AtualizarLeadAsync(Guid oportunidadeId, string? negocio, string? bairro, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            if (negocio != null)
                await cx.ExecuteAsync(new CommandDefinition(
                    "UPDATE crm_oportunidade SET nome_empresa = @negocio, nome_normalizado = @normalizado WHERE id = @oportunidadeId",
                    new { negocio, normalizado = Acompanhamento.Relacionamento.RelacionamentoRegras.NormalizarNome(negocio), oportunidadeId }, cancellationToken: ct));
            var detalhe = negocio != null ? $"negócio: {negocio}" : $"bairro: {bairro}";
            await cx.ExecuteAsync(new CommandDefinition(
                "INSERT INTO crm_oportunidade_historico (id_oportunidade, id_usuario, acao, detalhe) SELECT @oportunidadeId, responsavel_usuario_id, 'Contou pelo WhatsApp', @detalhe FROM crm_oportunidade WHERE id = @oportunidadeId",
                new { oportunidadeId, detalhe }, cancellationToken: ct));
        }
    }
}
