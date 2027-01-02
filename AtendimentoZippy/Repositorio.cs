using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using APIBack.ComprasZippy;
using Npgsql;

namespace APIBack.AtendimentoZippy
{
    public sealed class ConversaZippy
    {
        public Guid Id { get; set; }
        /// <summary>Loja que vende. Nulo = a loja da Zippy.</summary>
        public Guid? LojaId { get; set; }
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
        public string? Vende { get; set; }
        public string? Email { get; set; }
        /// <summary>Código da loja de demonstração desta pessoa; vai no link da compra.</summary>
        public string? DemonstracaoCodigo { get; set; }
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
        /// <summary>Quem atende por este número: a Zippy ou outra loja. Nulo = ninguém usa o número para vender.</summary>
        Task<ConfigZippy?> ConfigDoCanalAsync(Guid canalId, CancellationToken ct = default);
        /// <summary>A configuração de outra loja; quem nunca salvou recebe uma desligada.</summary>
        Task<ConfigZippy?> ConfigDaLojaAsync(Guid lojaId, CancellationToken ct = default);
        Task SalvarConfigAsync(ConfigZippy config, int usuarioId, CancellationToken ct = default);
        Task<ConversaZippy?> AbertaAsync(Guid canalId, string telefoneChave, CancellationToken ct = default);
        Task<ConversaZippy?> ObterAsync(Guid id, CancellationToken ct = default);
        /// <summary>Cria; se ja havia uma aberta para o telefone, devolve a que existe.</summary>
        Task<ConversaZippy> AbrirAsync(ConversaZippy nova, CancellationToken ct = default);
        /// <summary>A última conversa da pessoa com a loja, aberta ou não: o que ela já contou não é perguntado de novo.</summary>
        Task<ConversaZippy?> UltimaAsync(Guid canalId, string telefoneChave, Guid? lojaId, CancellationToken ct = default);
        /// <summary>Volta com a MESMA conversa que se encerrou sozinha, se a última mensagem for depois de <paramref name="desde"/>. Nulo = não há o que reabrir.</summary>
        Task<ConversaZippy?> ReabrirAsync(Guid canalId, string telefoneChave, Guid? lojaId, DateTime em, DateTime desde, CancellationToken ct = default);
        /// <summary>Fim em 24 h: encerra as que não devem nada e avisa, uma vez, as que esperam uma pessoa.</summary>
        Task<(int Encerradas, int Avisadas)> EncerrarParadasAsync(DateTime em, DateTime limite, CancellationToken ct = default);
        /// <summary>A loja existe: guarda o código e a conversa segue normal. Nulo = quem já comprou, o código antigo não vale mais.</summary>
        Task GuardarDemonstracaoAsync(Guid id, string? codigo, CancellationToken ct = default);
        /// <summary>A demonstração já virou a loja definitiva.</summary>
        Task<bool> DemonstracaoCompradaAsync(Guid compra, CancellationToken ct = default);
        /// <summary>A loja recém-criada ganha o nome que a pessoa contou na conversa.</summary>
        Task NomearLojaAsync(Guid estabelecimentoId, string negocio, CancellationToken ct = default);
        // Cada gravacao mexe so no que e dela: ingresso, robo e Gestao escrevem na mesma conversa ao mesmo tempo.
        /// <summary>O cliente escreveu: é daqui que contam as 24 h.</summary>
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
        Task<IReadOnlyList<ConversaZippy>> ListarAsync(Guid? lojaId, CancellationToken ct = default);
        /// <summary>Quem pediu o link da compra e ainda não teve resposta, dentro das 24 h em que o WhatsApp deixa responder.</summary>
        Task<IReadOnlyList<ConversaZippy>> PediramLinkAsync(DateTime desde, CancellationToken ct = default);
        /// <summary>Troca o aviso do pedido pelo resultado. Falso = outra chamada já pegou, ou uma pessoa assumiu.</summary>
        Task<bool> PegarPedidoDeLinkAsync(Guid id, string resultado, CancellationToken ct = default);
        /// <summary>Loja diferente da Zippy só vê o que foi trocado durante a conversa dela: o número pode ter sido de outra antes.</summary>
        Task<IReadOnlyList<MensagemZippy>> MensagensAsync(ConversaZippy conversa, CancellationToken ct = default);
        Task<IReadOnlyList<NumeroZippy>> NumerosAsync(CancellationToken ct = default);
        Task<IReadOnlyList<NumeroZippy>> NumerosDaLojaAsync(Guid lojaId, CancellationToken ct = default);
        Task AtualizarLeadAsync(Guid oportunidadeId, string? negocio, string? bairro, CancellationToken ct = default);
    }

    public sealed class AtendimentoZippyRepositorio : IAtendimentoZippyRepositorio
    {
        private const string Colunas = @"id AS Id, id_estabelecimento AS LojaId, meio AS Meio, id_canal AS CanalId, telefone_chave AS TelefoneChave, telefone_e164 AS TelefoneE164, nome_perfil AS NomePerfil,
            origem AS Origem, anuncio_id AS AnuncioId, estado AS Estado, etapa AS Etapa, negocio AS Negocio, bairro AS Bairro,
            vende AS Vende, email AS Email, demonstracao_codigo AS DemonstracaoCodigo,
            oportunidade_id AS OportunidadeId, atencao AS Atencao, ultima_mensagem_em AS UltimaMensagemEm, criado_em AS CriadoEm, encerrada_em AS EncerradaEm";

        private readonly NpgsqlDataSource _db;

        private readonly IChaveDasVendas? _vendas;

        public AtendimentoZippyRepositorio(NpgsqlDataSource db, IChaveDasVendas? vendas = null) => (_db, _vendas) = (db, vendas);

        public async Task<ConfigZippy?> ConfigAsync(CancellationToken ct = default)
        {
            try
            {
                await using var cx = await _db.OpenConnectionAsync(ct);
                var l = await cx.QuerySingleOrDefaultAsync<(bool Ligado, Guid? Canal, int? Responsavel, bool Oferta, int Vagas, string Textos, bool Instagram)?>(new CommandDefinition(
                    "SELECT ligado, id_canal, responsavel_usuario_id, oferta_ligada, vagas, textos::text, instagram_ligado FROM atendimento_zippy_config WHERE id = 1", cancellationToken: ct));
                return l is not { } c ? null : new ConfigZippy
                {
                    VendasNoAr = _vendas != null && await _vendas.LigadaAsync(ct), Ligado = c.Ligado, InstagramLigado = c.Instagram, CanalId = c.Canal, ResponsavelUsuarioId = c.Responsavel, OfertaLigada = c.Oferta, Vagas = c.Vagas,
                    Textos = JsonSerializer.Deserialize<Dictionary<string, string>>(c.Textos) ?? new()
                };
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn) { return null; }
        }

        public async Task<ConfigZippy?> ConfigDoCanalAsync(Guid canalId, CancellationToken ct = default)
        {
            var zippy = await ConfigAsync(ct);
            return zippy == null || zippy.CanalId == canalId ? zippy : await DeOutraLojaAsync("id_canal = @id", canalId, ct);
        }

        public async Task<ConfigZippy?> ConfigDaLojaAsync(Guid lojaId, CancellationToken ct = default) =>
            await ConfigAsync(ct) == null ? null : await DeOutraLojaAsync("id_estabelecimento = @id", lojaId, ct) ?? new ConfigZippy { LojaId = lojaId, OfertaLigada = false, Vagas = 0 };

        private async Task<ConfigZippy?> DeOutraLojaAsync(string onde, Guid id, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            (Guid Loja, bool Ligado, Guid? Canal, string Textos)? l;
            try
            {
                l = await cx.QuerySingleOrDefaultAsync<(Guid Loja, bool Ligado, Guid? Canal, string Textos)?>(new CommandDefinition(
                    $"SELECT id_estabelecimento, ligado, id_canal, textos::text FROM atendimento_zippyclick_config WHERE {onde}", new { id }, cancellationToken: ct));
            }
            // Toda mensagem que chega passa por aqui: sem a tabela, o numero segue como o de qualquer loja.
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable) { return null; }
            return l is not { } c ? null : new ConfigZippy
            {
                LojaId = c.Loja, Ligado = c.Ligado, CanalId = c.Canal, OfertaLigada = false, Vagas = 0,
                Textos = JsonSerializer.Deserialize<Dictionary<string, string>>(c.Textos) ?? new()
            };
        }

        public async Task SalvarConfigAsync(ConfigZippy c, int usuarioId, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            if (c.LojaId != null)
            {
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO atendimento_zippyclick_config (id_estabelecimento, ligado, id_canal, textos, atualizado_por) VALUES (@LojaId, @Ligado, @CanalId, CAST(@Textos AS jsonb), @Usuario)
ON CONFLICT (id_estabelecimento) DO UPDATE SET ligado = EXCLUDED.ligado, id_canal = EXCLUDED.id_canal, textos = EXCLUDED.textos, atualizado_por = EXCLUDED.atualizado_por, atualizado_em = NOW()",
                    new { c.LojaId, c.Ligado, c.CanalId, Textos = JsonSerializer.Serialize(c.Textos), Usuario = usuarioId }, cancellationToken: ct));
                return;
            }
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
INSERT INTO atendimento_zippy_conversa (id, id_estabelecimento, meio, id_canal, telefone_chave, telefone_e164, nome_perfil, origem, anuncio_id, estado, etapa,
    negocio, bairro, vende, email, demonstracao_codigo, atencao, ultima_mensagem_em, ultima_do_cliente_em, criado_em)
VALUES (@Id, @LojaId, @Meio, @CanalId, @TelefoneChave, @TelefoneE164, @NomePerfil, @Origem, @AnuncioId, @Estado, @Etapa,
    @Negocio, @Bairro, @Vende, @Email, @DemonstracaoCodigo, @Atencao, @UltimaMensagemEm, @UltimaMensagemEm, @CriadoEm)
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
            MudarAsync("ultima_mensagem_em = @em, ultima_do_cliente_em = @em, espera_avisada_em = NULL WHERE id = @id", new { id, em }, ct);

        public Task<ConversaZippy?> UltimaAsync(Guid canalId, string telefoneChave, Guid? lojaId, CancellationToken ct = default) =>
            UmaAsync("id_canal = @canalId AND telefone_chave = @telefoneChave AND id_estabelecimento IS NOT DISTINCT FROM @lojaId ORDER BY criado_em DESC LIMIT 1", new { canalId, telefoneChave, lojaId }, ct);

        public async Task<ConversaZippy?> ReabrirAsync(Guid canalId, string telefoneChave, Guid? lojaId, DateTime em, DateTime desde, CancellationToken ct = default)
        {
            // So a mais recente conta: se depois dela a pessoa pediu SAIR ou a equipe encerrou, fica encerrada.
            try
            {
                if (await MudarAsync(@"encerrada_em = NULL, encerrada_sozinha = FALSE, estado = CASE WHEN etapa IN ('assumida', 'fim') THEN 'humano' ELSE 'robo' END,
       ultima_mensagem_em = @em, ultima_do_cliente_em = @em, espera_avisada_em = NULL
 WHERE encerrada_sozinha AND encerrada_em IS NOT NULL AND ultima_mensagem_em > @desde
   AND id = (SELECT id FROM atendimento_zippy_conversa WHERE id_canal = @canalId AND telefone_chave = @telefoneChave AND id_estabelecimento IS NOT DISTINCT FROM @lojaId ORDER BY criado_em DESC LIMIT 1)",
                        new { canalId, telefoneChave, lojaId, em, desde }, ct) == 0) return null;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { /* outra mensagem ja abriu: vale a aberta */ }
            return await AbertaAsync(canalId, telefoneChave, ct);
        }

        // Alguem ainda deve resposta: uma pessoa ficou de falar, ou a resposta do robo nao chegou.
        private const string Devendo = @"((estado = 'humano' AND (etapa = 'fim' OR atencao IS NOT NULL)) OR COALESCE(atencao = ANY(@devendo) OR starts_with(atencao, @esperando), FALSE))";

        public async Task<(int Encerradas, int Avisadas)> EncerrarParadasAsync(DateTime em, DateTime limite, CancellationToken ct = default)
        {
            var p = new { em, limite, esperando = RegrasZippy.Esperando, devendo = new[] { RegrasZippy.FalhaIa, RegrasZippy.ConfiraEnvio, RegrasZippy.NaoEnviada, RegrasZippy.DemoFalhou } };
            var avisadas = await MudarAsync($@"espera_avisada_em = @em,
       atencao = CASE WHEN starts_with(atencao, @esperando) THEN atencao ELSE @esperando || COALESCE(' · ' || atencao, '') END
 WHERE encerrada_em IS NULL AND ultima_do_cliente_em < @limite AND espera_avisada_em IS NULL AND {Devendo}", p, ct);
            var encerradas = await MudarAsync($@"estado = 'encerrada', encerrada_em = @em, encerrada_sozinha = TRUE
 WHERE encerrada_em IS NULL AND ultima_do_cliente_em < @limite AND NOT {Devendo}", p, ct);
            return (encerradas, avisadas);
        }

        public Task GuardarDemonstracaoAsync(Guid id, string? codigo, CancellationToken ct = default) =>
            MudarAsync(@"demonstracao_codigo = @codigo, etapa = CASE WHEN estado = 'robo' THEN 'conversa' ELSE etapa END,
       atencao = CASE WHEN estado = 'robo' AND CAST(@codigo AS text) IS NOT NULL THEN @aviso ELSE atencao END WHERE id = @id", new { id, codigo, aviso = RegrasZippy.DemoCriada }, ct);

        public async Task<bool> DemonstracaoCompradaAsync(Guid compra, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await cx.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM compra_zippy WHERE compra = @compra AND demonstracao_compra IS NOT NULL)", new { compra }, cancellationToken: ct));
        }

        public async Task NomearLojaAsync(Guid estabelecimentoId, string negocio, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            await cx.ExecuteAsync(new CommandDefinition("UPDATE estabelecimentos SET nome_fantasia = @negocio WHERE id = @estabelecimentoId", new { estabelecimentoId, negocio }, cancellationToken: ct));
        }

        public async Task<IReadOnlyList<ConversaZippy>> PediramLinkAsync(DateTime desde, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<ConversaZippy>(new CommandDefinition(
                $"SELECT {Colunas} FROM atendimento_zippy_conversa WHERE encerrada_em IS NULL AND atencao = @pediu AND ultima_do_cliente_em > @desde ORDER BY ultima_do_cliente_em LIMIT 20",
                new { pediu = RegrasZippy.PediuLink, desde }, cancellationToken: ct))).AsList();
        }

        public async Task<bool> PegarPedidoDeLinkAsync(Guid id, string resultado, CancellationToken ct = default) =>
            await MudarAsync("atencao = @resultado WHERE id = @id AND atencao = @pediu AND encerrada_em IS NULL", new { id, resultado, pediu = RegrasZippy.PediuLink }, ct) == 1;

        public Task LigarLeadAsync(Guid id, Guid oportunidadeId, CancellationToken ct = default) =>
            MudarAsync("oportunidade_id = @oportunidadeId WHERE id = @id", new { id, oportunidadeId }, ct);

        public Task AvisarAsync(Guid id, string? atencao, CancellationToken ct = default) =>
            MudarAsync("atencao = @atencao WHERE id = @id", new { id, atencao }, ct);

        public Task AssumirAsync(Guid id, DateTime em, CancellationToken ct = default) =>
            MudarAsync("estado = 'humano', etapa = 'assumida', atencao = NULL, ultima_mensagem_em = @em WHERE id = @id AND encerrada_em IS NULL", new { id, em }, ct);

        public Task EncerrarAsync(Guid id, DateTime em, CancellationToken ct = default) =>
            MudarAsync("estado = 'encerrada', encerrada_em = @em WHERE id = @id AND encerrada_em IS NULL", new { id, em }, ct);

        public async Task<bool> PassoDoRoboAsync(ConversaZippy c, CancellationToken ct = default) =>
            await MudarAsync(@"estado = @Estado, etapa = @Etapa, negocio = @Negocio, bairro = @Bairro, vende = @Vende, email = @Email, atencao = COALESCE(@Atencao, atencao), encerrada_em = @EncerradaEm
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

        public async Task<IReadOnlyList<ConversaZippy>> ListarAsync(Guid? lojaId, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return (await cx.QueryAsync<ConversaZippy>(new CommandDefinition(
                $"SELECT {Colunas} FROM atendimento_zippy_conversa WHERE id_estabelecimento IS NOT DISTINCT FROM @lojaId ORDER BY atencao IS NULL, ultima_mensagem_em DESC LIMIT 200", new { lojaId }, cancellationToken: ct))).ToList();
        }

        public async Task<IReadOnlyList<MensagemZippy>> MensagensAsync(ConversaZippy c, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var linhas = await cx.QueryAsync<(Guid Id, string Direcao, string? Texto, string Estado, int? Autor, DateTime Em)>(new CommandDefinition(@"
SELECT id, direcao, texto, estado, autor_usuario_id, criado_em FROM gestao_mensagem
 WHERE canal_id = @CanalId AND telefone_chave = @TelefoneChave
   AND (CAST(@LojaId AS uuid) IS NULL OR (criado_em >= @Desde AND criado_em <= COALESCE(CAST(@Ate AS timestamptz), 'infinity')))
 ORDER BY criado_em DESC LIMIT 200", new { c.CanalId, c.TelefoneChave, c.LojaId, Desde = c.CriadoEm.AddMinutes(-1), Ate = c.EncerradaEm?.AddMinutes(1) }, cancellationToken: ct));
            return linhas.Reverse().Select(l => new MensagemZippy(l.Id, l.Direcao, l.Texto, l.Estado, l.Direcao == "saida" && l.Autor == null, l.Em)).ToList();
        }

        public Task<IReadOnlyList<NumeroZippy>> NumerosAsync(CancellationToken ct = default) => NumerosAsync(null, ct);

        public Task<IReadOnlyList<NumeroZippy>> NumerosDaLojaAsync(Guid lojaId, CancellationToken ct = default) => NumerosAsync(lojaId, ct);

        private async Task<IReadOnlyList<NumeroZippy>> NumerosAsync(Guid? lojaId, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            // Outra loja so escolhe entre os numeros dela; a central nunca.
            var quais = lojaId == null ? "(central OR teste OR id IN (SELECT canal_id FROM gestao_canal WHERE ativo))" : "NOT central AND id_estabelecimento = @lojaId";
            return (await cx.QueryAsync<(Guid Id, string Numero, string? Nome)>(new CommandDefinition(
                    $"SELECT id, numero_e164, nome FROM canal_whatsapp WHERE status <> 'inativo' AND {quais} ORDER BY central DESC, numero_e164", new { lojaId }, cancellationToken: ct)))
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
