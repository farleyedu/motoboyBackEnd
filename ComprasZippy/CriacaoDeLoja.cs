using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Automation.Helpers;
using APIBack.Model.CRM;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;
using APIBack.Repository;
using APIBack.Security;
using APIBack.Service;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.ComprasZippy
{
    /// <summary>Cria ficha, empresa, loja, dono e assinatura numa transação só. Ou nasce tudo, ou não nasce nada.</summary>
    public sealed class CriacaoDeLoja(NpgsqlDataSource db, CrmRepository crm, CompraAcesso acesso, IOptions<ComprasZippyOptions> opcoes,
        IChaveDasVendas chave) : ICriacaoDeLoja
    {
        public const string OrigemDaFicha = "Compra no site";
        private ComprasZippyOptions Op => opcoes.Value;
        private static CommandDefinition Cmd(string sql, object? p, NpgsqlTransaction tx, CancellationToken ct) => new(sql, p, tx, cancellationToken: ct);

        public async Task<CompraRowZippy> CriarDaCompraAsync(DadosDaCompra d, CancellationToken ct = default)
        {
            if (d.Compra == Guid.Empty) throw PagamentoException.Invalida("Compra inválida.", "compra");
            var nome = CompraRegras.Nome(d.Nome);
            var zap = CompraRegras.Whatsapp(d.Whatsapp);
            var email = CompraRegras.Email(d.Email);
            var gratis = d.Gratis && d.Forma == FormasCompra.Cartao;
            var ligada = await chave.LigadaAsync(ct);

            await using var cx = await db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            await TravarContatosAsync(cx, tx, d.Compra, zap, email, ct);
            if (await CompraSql.LerAsync(cx, tx, d.Compra, ct) is { } existente) { await tx.CommitAsync(ct); return existente; }
            if (!ligada) throw new PagamentoException(CompraCodigos.Desligado, 503, "As vendas estão desligadas no momento.");

            await ExigirPodeComprarAsync(cx, tx, d.Compra, zap, email, gratis, ct);
            var agora = DateTimeOffset.UtcNow;
            DateTimeOffset? testeAte = gratis ? CompraRegras.FimDoTeste(agora, Op.DiasDeTeste) : null;

            CompraRowZippy? demo = null;
            if (!string.IsNullOrWhiteSpace(d.CodigoDemonstracao))
            {
                demo = await cx.QueryFirstOrDefaultAsync<CompraRowZippy?>(Cmd($@"
SELECT {CompraSql.Colunas} FROM compra_zippy WHERE demonstracao_codigo = @K AND origem = 'demonstracao' AND demonstracao_compra IS NULL FOR UPDATE",
                    new { K = d.CodigoDemonstracao.Trim() }, tx, ct))
                    ?? throw PagamentoException.Invalida("Este código de demonstração não vale mais.", "demonstracao");
                if (await cx.ExecuteScalarAsync<bool>(Cmd("SELECT EXISTS (SELECT 1 FROM compra_zippy WHERE veio_da_demonstracao = @D AND fase <> 'desistida')", new { D = demo.Compra }, tx, ct)))
                    throw PagamentoException.Estado("Já existe uma compra em andamento para esta demonstração.");
            }

            var base_ = demo ?? await CriarBaseAsync(cx, tx, nome, zap, email, FusoComercial.Data(testeAte ?? agora), esconder: true, ct);
            var a = await CriarAssinaturaAsync(cx, tx, base_.EstabelecimentoId, FusoComercial.Data(testeAte ?? agora), ct);
            await InserirAsync(cx, tx, new CompraRowZippy
            {
                Compra = d.Compra, Origem = "compra", Fase = FaseCompra.Reservada, Forma = d.Forma, Nome = nome, Whatsapp = zap, Email = email,
                OportunidadeId = base_.OportunidadeId, EmpresaId = base_.EmpresaId, EstabelecimentoId = base_.EstabelecimentoId, IdUsuario = base_.IdUsuario,
                UsuarioExistente = base_.UsuarioExistente, ConfirmadaEm = base_.ConfirmadaEm, IdAssinatura = a, Escondida = demo == null, Plano = Op.Plano, Valor = Op.Preco,
                PromocaoAte = Op.MesesDePromocao > 0 ? FusoComercial.Data(testeAte ?? agora).AddMonths(Op.MesesDePromocao) : null, Gratis = gratis, CompradaEm = agora,
                TesteAte = testeAte, VeioDaDemonstracao = demo?.Compra
            }, ct);
            var c = (await CompraSql.LerAsync(cx, tx, d.Compra, ct))!;
            // O mesmo número, sem o código, não junta nada: quem decide é o dono.
            if (demo == null && await cx.ExecuteScalarAsync<bool>(Cmd("SELECT EXISTS (SELECT 1 FROM compra_zippy WHERE origem = 'demonstracao' AND whatsapp = @W AND demonstracao_compra IS NULL)",
                    new { W = zap }, tx, ct)))
                await CompraSql.AlertarAsync(cx, tx, c, "demonstracao_separada", "Este número já tem uma loja de demonstração, mas comprou sem o código dela. São duas lojas.", ct);
            await PagamentoAuditoria.RegistrarAsync(cx, tx, c.EstabelecimentoId, "compra_zippy", c.Compra.ToString(), "loja_reservada", "sistema", null, new { c.Forma, c.Gratis, c.TesteAte, c.Valor }, ct);
            await tx.CommitAsync(ct);
            return c;
        }

        public async Task<DemonstracaoCriada> CriarDemonstracaoAsync(DemonstracaoPedido p, CancellationToken ct = default)
        {
            var nome = CompraRegras.Nome(p.Nome);
            var zap = CompraRegras.Whatsapp(p.Whatsapp);
            var email = CompraRegras.Email(p.Email);
            var ligada = await chave.LigadaAsync(ct);
            await using var cx = await db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            await TravarContatosAsync(cx, tx, Guid.Empty, zap, email, ct);
            var c = await cx.QueryFirstOrDefaultAsync<CompraRowZippy?>(Cmd($"SELECT {CompraSql.Colunas} FROM compra_zippy WHERE origem = 'demonstracao' AND whatsapp = @W", new { W = zap }, tx, ct));
            var jaExistia = c != null;
            if (p.JaComprou is { } antiga && antiga.Forma is not (FormasCompra.Cartao or FormasCompra.Pix)) throw PagamentoException.Invalida("Forma de pagamento inválida.", "forma");
            if (c == null)
            {
                // Quem já comprou não é uma venda nova: a chave das vendas não segura a loja dele.
                if (!ligada && p.JaComprou == null) throw new PagamentoException(CompraCodigos.Desligado, 503, "As vendas estão desligadas no momento.");
                var agora = DateTimeOffset.UtcNow;
                var ate = CompraRegras.FimDoTeste(agora, Op.DiasDeDemonstracao);
                if (p.JaComprou?.Ate is { } dia && FusoComercial.InicioDoDia(dia) is var cobranca && cobranca > agora && cobranca < agora.AddDays(40)) ate = cobranca;
                var nova = await CriarBaseAsync(cx, tx, nome, zap, email, FusoComercial.Data(ate), esconder: false, ct);
                nova.Compra = Guid.NewGuid();
                (nova.Origem, nova.Fase, nova.Nome, nova.Whatsapp, nova.Email, nova.Plano) = ("demonstracao", FaseCompra.Liberada, nome, zap, email, Op.Plano);
                nova.Forma = p.JaComprou?.Forma; // só a demonstração de quem já comprou tem forma de pagamento
                nova.CompradaEm = agora;
                nova.LiberadaEm = agora;
                nova.DemonstracaoAte = ate;
                nova.DemonstracaoCodigo = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
                await InserirAsync(cx, tx, nova, ct);
                if (!nova.UsuarioExistente) await CompraSql.DarAcessoAsync(cx, tx, nova, ct);
                await PagamentoAuditoria.RegistrarAsync(cx, tx, nova.EstabelecimentoId, "compra_zippy", nova.Compra.ToString(), "demonstracao_criada", "sistema", null, new { ate, compraAntiga = p.JaComprou?.Compra }, ct);
                c = nova;
            }
            else if (p.JaComprou != null && c.Forma == null)
            {
                // Já tinha a demonstração do WhatsApp: a mesma loja passa a ser a de quem comprou.
                await CompraSql.MudarAsync(cx, tx, c.Compra, "forma = @F", new { F = p.JaComprou.Forma }, ct);
            }
            await tx.CommitAsync(ct);
            var loja = await cx.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT nome_fantasia FROM estabelecimentos WHERE id = @L", new { L = c.EstabelecimentoId }, cancellationToken: ct));
            var entrar = await acesso.UrlAsync(c, ct);
            return new DemonstracaoCriada(c.Compra, c.EstabelecimentoId, loja ?? CompraRegras.NomeDaLoja(nome), c.DemonstracaoCodigo!, entrar.Url, c.DemonstracaoAte ?? c.CompradaEm, jaExistia);
        }

        /// <summary>Teste já usado só libera com novo sim para cobrar hoje; quem já assina não compra outra vez.</summary>
        public static async Task ExigirPodeComprarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid compra, string zap, string email, bool gratis, CancellationToken ct)
        {
            if (await cx.ExecuteScalarAsync<bool>(Cmd(@"
SELECT EXISTS (SELECT 1 FROM compra_zippy c JOIN assinatura a ON a.id = c.id_assinatura
 WHERE c.compra <> @C AND c.origem = 'compra' AND (c.whatsapp = @W OR lower(c.email) = @E) AND a.status IN ('pendente', 'ativa')
   AND (c.fase = 'aceita' OR (c.fase = 'liberada' AND a.cancelamento_solicitado_em IS NULL)
     OR (c.fase = 'reservada' AND c.tentativa IN ('incerta', 'em_analise') AND c.tentativa_em > NOW() - CASE c.tentativa WHEN 'incerta' THEN INTERVAL '20 minutes' ELSE INTERVAL '3 days' END)))",
                    new { C = compra, W = zap, E = email }, tx, ct)))
                throw new PagamentoException(CompraCodigos.JaAssinante, 409, "Já existe uma assinatura com este contato.");
            if (gratis && await cx.ExecuteScalarAsync<bool>(Cmd(@"
SELECT EXISTS (SELECT 1 FROM compra_zippy c WHERE c.compra <> @C AND c.origem = 'compra' AND c.gratis AND c.liberada_em IS NOT NULL AND (c.whatsapp = @W OR lower(c.email) = @E))
    OR EXISTS (SELECT 1 FROM usuario u JOIN usuario_estabelecimentos ue ON ue.id_usuario = u.id AND ue.tipo_acesso::text <> 'motoboy' JOIN estabelecimentos e ON e.id = ue.id_estabelecimento
                WHERE u.deleted_at IS NULL AND NOT COALESCE(u.is_super_admin, FALSE) AND (lower(u.email) = @E OR u.telefone_e164 = @T) AND e.teste_termina_em IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM compra_zippy d WHERE d.estabelecimento_id = e.id AND d.origem = 'demonstracao'))",
                    new { C = compra, W = zap, E = email, T = TelefoneHelper.ToE164(zap) }, tx, ct)))
                throw new PagamentoException(CompraCodigos.TesteJaUsado, 409, "O teste grátis já foi usado neste contato. Para continuar, a primeira mensalidade é cobrada hoje.");
        }

        public async Task<Guid> CriarAssinaturaAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, DateOnly inicio, CancellationToken ct)
        {
            var plano = await AssinaturaSql.PlanoAsync(cx, tx, Op.Plano, ct) ?? throw PagamentoException.NaoConfigurado("O plano das vendas não existe no catálogo.");
            var id = Guid.NewGuid();
            await cx.ExecuteAsync(Cmd(@"
INSERT INTO assinatura (id, id_estabelecimento, plano_chave, periodicidade, preco, status) VALUES (@Id, @L, @P, 'mensal', @V, 'pendente')",
                new { Id = id, L = loja, P = Op.Plano, V = Op.Preco }, tx, ct));
            var a = (await AssinaturaSql.PorIdAsync(cx, tx, id, true, ct))!;
            // O plano entra na loja quando ela começar a operar e o período estiver pago.
            await AssinaturaOperacoes.IniciarCicloAsync(cx, tx, a, plano.Nome, 1, inicio, ct, aplicado: false);
            return id;
        }

        internal static async Task TravarContatosAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid compra, string zap, string email, CancellationToken ct)
        {
            // Sempre na mesma ordem: duas compras cruzadas não travam uma à outra.
            var chaves = new[] { "e:" + email, "w:" + zap }.OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (compra != Guid.Empty) chaves.Insert(0, "c:" + compra.ToString("N"));
            foreach (var k in chaves)
                await cx.ExecuteAsync(Cmd("SELECT pg_advisory_xact_lock(hashtextextended('compra_zippy_criar:' || @K, 0))", new { K = k }, tx, ct));
        }

        private async Task<CompraRowZippy> CriarBaseAsync(NpgsqlConnection cx, NpgsqlTransaction tx, string nome, string zap, string email, DateOnly cobranca, bool esconder, CancellationToken ct)
        {
            var responsavel = await cx.ExecuteScalarAsync<int?>(Cmd(@"
SELECT id FROM usuario WHERE is_super_admin AND deleted_at IS NULL ORDER BY (id = @R) DESC NULLS LAST, id LIMIT 1", new { R = Op.ResponsavelUsuarioId }, tx, ct))
                ?? throw PagamentoException.NaoConfigurado("Falta definir quem cuida das vendas.");
            var telefone = TelefoneHelper.ToE164(zap);
            var loja = CompraRegras.NomeDaLoja(nome);
            var ficha = await cx.ExecuteScalarAsync<Guid>(Cmd(@"
INSERT INTO crm_oportunidade (nome_empresa, nome_contato, telefone, email, tipo, responsavel_usuario_id, coluna, status, proxima_acao, estimativa_json, origem, decisor, whatsapp_e164)
VALUES (@Loja, @Nome, @Tel, @Email, 'saas'::crm_tipo_servico, @R, 'conversa'::crm_kanban_col, 'ativo'::crm_oportunidade_status, 'Acompanhar a implantação', '{}'::jsonb, @Origem, @Nome, @Tel)
RETURNING id", new { Loja = loja, Nome = nome, Tel = telefone, Email = email, R = responsavel, Origem = esconder ? OrigemDaFicha : "Demonstração" }, tx, ct));
            var r = await crm.FecharOportunidadeNaTransacaoAsync(cx, tx, new CrmCloseOpportunityCommand
            {
                OportunidadeId = ficha, UsuarioId = responsavel, ResponsavelUsuarioId = responsavel, NomeEmpresa = loja, NomeContato = nome, Telefone = telefone, Email = email,
                Tipo = "saas", StatusInicial = "implantacao", DiaVencimento = Math.Min(cobranca.Day, 28), DataInicioCobranca = cobranca.ToDateTime(TimeOnly.MinValue),
                MensalidadeSaas = 0, SemLancamentos = true, RegistrarPropostaAceita = false, VincularAcompanhamento = false
            });

            var existente = await cx.QueryFirstOrDefaultAsync<(int Id, bool Novo)?>(Cmd(@"
SELECT u.id, (u.senha_pendente AND NOT EXISTS (SELECT 1 FROM usuario_estabelecimentos ue WHERE ue.id_usuario = u.id)
              AND EXISTS (SELECT 1 FROM compra_zippy c WHERE c.id_usuario = u.id AND NOT c.usuario_existente))
  FROM usuario u WHERE lower(u.email) = @E AND u.deleted_at IS NULL ORDER BY u.id LIMIT 1", new { E = email }, tx, ct));
            var usuario = existente?.Id ?? await cx.ExecuteScalarAsync<int>(Cmd(@"
INSERT INTO usuario (nome, email, telefone_e164, senha, senha_pendente, is_super_admin, ultimo_estabelecimento_acessado, provider, created_at, updated_at)
VALUES (@Nome, @Email, CASE WHEN EXISTS (SELECT 1 FROM usuario WHERE telefone_e164 = @Tel) THEN NULL ELSE @Tel END, @Senha, TRUE, FALSE, NULL, 'local', NOW(), NOW()) RETURNING id",
                new { Nome = nome, Email = email, Tel = telefone, Senha = PasswordSecurity.Hash(AcessoService.NovoToken()) }, tx, ct));

            // A reserva não aparece no funil; ao liberar, a ficha volta.
            if (esconder) await cx.ExecuteAsync(Cmd("UPDATE crm_oportunidade SET deleted_at = NOW() WHERE id = @F", new { F = ficha }, tx, ct));
            return new CompraRowZippy
            {
                OportunidadeId = ficha, EmpresaId = r.EmpresaId, EstabelecimentoId = r.EstabelecimentoId, IdUsuario = usuario,
                UsuarioExistente = existente is { Novo: false }, Escondida = esconder
            };
        }

        private static Task InserirAsync(NpgsqlConnection cx, NpgsqlTransaction tx, CompraRowZippy c, CancellationToken ct) => cx.ExecuteAsync(Cmd(@"
INSERT INTO compra_zippy (compra, origem, fase, forma, nome, whatsapp, email, oportunidade_id, empresa_id, estabelecimento_id, id_usuario, usuario_existente, confirmada_em,
    id_assinatura, escondida, plano, valor, promocao_ate, gratis, comprada_em, teste_ate, liberada_em, demonstracao_codigo, demonstracao_ate, veio_da_demonstracao)
VALUES (@Compra, @Origem, @Fase, @Forma, @Nome, @Whatsapp, @Email, @OportunidadeId, @EmpresaId, @EstabelecimentoId, @IdUsuario, @UsuarioExistente, @ConfirmadaEm,
    @IdAssinatura, @Escondida, @Plano, @Valor, @PromocaoAte, @Gratis, @CompradaEm, @TesteAte, @LiberadaEm, @DemonstracaoCodigo, @DemonstracaoAte, @VeioDaDemonstracao)", c, tx, ct));
    }

    /// <summary>O endereço para entrar no painel. Só gera link de criar senha para quem nunca entrou.</summary>
    public sealed class CompraAcesso(NpgsqlDataSource db, IAcessoService acessos, IConfiguration config)
    {
        public async Task<EntrarCompraDto> UrlAsync(CompraRowZippy c, CancellationToken ct)
        {
            var painel = APIBack.Acompanhamento.Implantacao.ImplantacaoAcoes.EnderecoDoPainel(config) ?? throw PagamentoException.NaoConfigurado("Falta o endereço do painel.");
            if (c.UsuarioExistente) return new(c.ConfirmadaEm == null ? $"{painel}/adicionar-loja?compra={c.Compra}" : $"{painel}/auth/login", null);
            await using var cx = await db.OpenConnectionAsync(ct);
            if (!await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT COALESCE((SELECT senha_pendente FROM usuario WHERE id = @U), FALSE)", new { U = c.IdUsuario }, cancellationToken: ct)))
                return new($"{painel}/auth/login", null);
            try
            {
                var l = await acessos.GerarLinkAsync(c.EstabelecimentoId, c.IdUsuario, null, ct);
                return new($"{painel}/auth/definir-senha?token={Uri.EscapeDataString(l.Token)}", l.ExpiraEm);
            }
            catch (AcessoException) { throw PagamentoException.Estado("O acesso a esta loja foi retirado. Fale com a Zippy."); }
        }
    }
}
