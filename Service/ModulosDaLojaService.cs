using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Model.Gestao;
using APIBack.Service.Interface;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace APIBack.Service
{
    /// <summary>
    /// As duas listas da loja. "Ligados" é a lista do plano (vale quando opera): "DoPlano" é o que vem do plano e dos extras
    /// valendo, e as listas "PelaGestao" são os ajustes só desta loja. "DoTeste" é a lista da implantação e do teste;
    /// sem ajuste (<c>TestePersonalizado</c> falso) o teste libera todos.
    /// </summary>
    public sealed record ModulosDaLojaDto(bool EmTeste, IReadOnlyList<string> Ligados, IReadOnlyList<string> DoPlano,
        IReadOnlyList<string> LigadosPelaGestao, IReadOnlyList<string> DesligadosPelaGestao, string Fase, string ListaVigente,
        IReadOnlyList<string> DoTeste, bool TestePersonalizado);

    public sealed class AlterarModuloRequest
    {
        public bool Ligado { get; set; }
        public string? Motivo { get; set; }
        /// <summary>"teste" ou "plano". Sem informar, vale a lista em vigor na fase da loja.</summary>
        public string? Lista { get; set; }
    }

    public sealed class ModuloDaLojaException : Exception
    {
        public ModuloDaLojaException(int status, string codigo, string mensagem, object? detalhes = null) : base(mensagem)
        {
            Status = status;
            Codigo = codigo;
            Detalhes = detalhes;
        }

        public int Status { get; }
        public string Codigo { get; }
        public object? Detalhes { get; }
    }

    public interface IModulosDaLojaService
    {
        Task<ModulosDaLojaDto> ObterAsync(Guid loja, CancellationToken ct = default);
        Task<ModulosDaLojaDto> AlterarAsync(Guid loja, string modulo, AlterarModuloRequest pedido, int? usuarioId, CancellationToken ct = default);
    }

    /// <summary>
    /// Módulo avulso por loja, só pela Gestão, em qualquer fase. Não muda plano nem cobrança. No plano, o ajuste fica gravado à
    /// parte e o gatilho trg_modulos_da_gestao o reaplica quando o plano muda, um extra vence ou o cadastro é salvo. No teste,
    /// a Gestão edita a própria lista.
    /// </summary>
    public sealed class ModulosDaLojaService : IModulosDaLojaService
    {
        public const string CodigoInvalido = "MODULO_INVALIDO";
        public const string CodigoExigido = "MODULO_EXIGIDO";
        public const string ListaTeste = "teste";
        public const string ListaPlano = "plano";
        private const string Geral = "GERAL";

        private readonly NpgsqlDataSource _db;
        private readonly IMemoryCache _cache;
        private readonly IAuthDecisionCache? _acesso;

        public ModulosDaLojaService(NpgsqlDataSource db, IMemoryCache cache, IAuthDecisionCache? acesso = null)
        {
            _db = db;
            _cache = cache;
            _acesso = acesso;
        }

        public async Task<ModulosDaLojaDto> ObterAsync(Guid loja, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return Montar(await LerAsync(cx, null, loja, false, ct));
        }

        public async Task<ModulosDaLojaDto> AlterarAsync(Guid loja, string modulo, AlterarModuloRequest pedido, int? usuarioId, CancellationToken ct = default)
        {
            var chave = Chave(modulo)
                ?? throw new ModuloDaLojaException(422, CodigoInvalido, "Módulo desconhecido.");

            var pedida = (pedido.Lista ?? string.Empty).Trim().ToLowerInvariant();
            if (pedida is not ("" or ListaTeste or ListaPlano))
                throw new ModuloDaLojaException(422, CodigoInvalido, "Lista desconhecida: use teste ou plano.");

            await using var cx = await _db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            var atual = await LerAsync(cx, tx, loja, true, ct);
            var lista = pedida.Length > 0 ? pedida : Vigente(atual.Situacao);

            if (lista == ListaTeste)
                await AlterarTesteAsync(cx, tx, loja, atual, chave, pedido.Ligado, ct);
            else
                await AlterarPlanoAsync(cx, tx, loja, atual, chave, pedido.Ligado, ct);

            var motivo = string.IsNullOrWhiteSpace(pedido.Motivo) ? null : pedido.Motivo.Trim();
            var onde = lista == ListaTeste ? "no teste" : "no plano";
            await cx.ExecuteAsync(new CommandDefinition(
                "INSERT INTO gestao_acao_log (usuario_id, estabelecimento_id, acao, detalhe) VALUES (@U, @Loja, @Acao, @Detalhe)",
                new
                {
                    U = usuarioId, Loja = loja, Acao = pedido.Ligado ? "modulo_ligado" : "modulo_desligado",
                    Detalhe = string.Join(" · ", new[] { Nomes(new[] { chave }).FirstOrDefault() ?? chave, onde, motivo }.Where(x => x != null))
                }, tx, cancellationToken: ct));

            var depois = Montar(await LerAsync(cx, tx, loja, false, ct));
            await tx.CommitAsync(ct);
            _acesso?.InvalidateEstablishment(loja);
            _cache.Remove(SituacaoComercialService.CacheKey(loja));
            return depois;
        }

        /// <summary>A lista do teste é editada direto: a primeira mudança parte de "todos liberados".</summary>
        private static async Task AlterarTesteAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, Linha atual, string chave,
            bool ligar, CancellationToken ct)
        {
            var teste = new HashSet<string>(atual.Teste ?? atual.Todos, StringComparer.OrdinalIgnoreCase);
            if (ligar)
            {
                foreach (var m in ModuleDependencies.Close(new[] { chave })) teste.Add(m);
            }
            else
            {
                Recusar(chave, teste);
                teste.Remove(chave);
            }

            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos SET modulos_teste = CAST(@Teste AS text[])::modulo_enum[], data_atualizacao = NOW() WHERE id = @Loja",
                new { Loja = loja, Teste = teste.ToArray() }, tx, cancellationToken: ct));
        }

        private static void Recusar(string chave, IEnumerable<string> ligados)
        {
            var exigem = ModuleDependencies.RequiredBy(chave, ligados);
            if (exigem.Count == 0) return;
            var nomes = Nomes(exigem);
            throw new ModuloDaLojaException(409, CodigoExigido,
                $"Desligue antes: {string.Join(", ", nomes)}.", new { exigidoPor = nomes });
        }

        private static async Task AlterarPlanoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, Linha atual, string chave,
            bool ligar, CancellationToken ct)
        {
            var ativos = new HashSet<string>(atual.Ativos, StringComparer.OrdinalIgnoreCase);
            var doPlano = new HashSet<string>(atual.DoPlano, StringComparer.OrdinalIgnoreCase);
            var ligados = new HashSet<string>(atual.Ligados, StringComparer.OrdinalIgnoreCase);
            var desligados = new HashSet<string>(atual.Desligados, StringComparer.OrdinalIgnoreCase);

            if (ligar)
            {
                // Ligar um módulo liga junto o que ele precisa para funcionar.
                foreach (var m in ModuleDependencies.Close(new[] { chave }))
                {
                    if (m != chave && ativos.Contains(m)) continue;
                    desligados.Remove(m);
                    if (!doPlano.Contains(m)) ligados.Add(m);
                    ativos.Add(m);
                }
            }
            else
            {
                Recusar(chave, ativos);
                ligados.Remove(chave);
                // Só precisa lembrar do desligamento o que o plano ou um extra ligaria de novo.
                if (doPlano.Contains(chave)) desligados.Add(chave); else desligados.Remove(chave);
                ativos.Remove(chave);
            }

            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos
   SET modulos_ligados_gestao = @Ligados, modulos_desligados_gestao = @Desligados,
       modulos_ativos = CAST(@Ativos AS text[])::modulo_enum[], data_atualizacao = NOW()
 WHERE id = @Loja", new { Loja = loja, Ligados = ligados.ToArray(), Desligados = desligados.ToArray(), Ativos = ativos.ToArray() },
                tx, cancellationToken: ct));
        }

        private sealed class Linha
        {
            public string Situacao { get; set; } = string.Empty;
            public string[] Ativos { get; set; } = Array.Empty<string>();
            public string[] DoPlano { get; set; } = Array.Empty<string>();
            public string[] Ligados { get; set; } = Array.Empty<string>();
            public string[] Desligados { get; set; } = Array.Empty<string>();
            public string[]? Teste { get; set; }
            public string[] Todos { get; set; } = Array.Empty<string>();
        }

        private static async Task<Linha> LerAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid loja, bool travar, CancellationToken ct) =>
            await cx.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition(@"
SELECT e.situacao_comercial AS Situacao,
       COALESCE(e.modulos_ativos::text[], '{}'::text[]) AS Ativos,
       COALESCE((SELECT p.modulos_ativos::text[] FROM pacotes_comerciais p WHERE p.chave = e.plano_comercial), '{}'::text[])
       || COALESCE((SELECT array_agg(m::text) FROM compra_extra ce, unnest(ce.modulos_ativos) m
                     WHERE ce.id_estabelecimento = e.id AND ce.status = 'ativa' AND ce.vigencia_fim > NOW()), '{}'::text[]) AS DoPlano,
       e.modulos_ligados_gestao AS Ligados,
       e.modulos_desligados_gestao AS Desligados,
       CASE WHEN jsonb_typeof(to_jsonb(e) -> 'modulos_teste') = 'array'
            THEN ARRAY(SELECT jsonb_array_elements_text(to_jsonb(e) -> 'modulos_teste')) END AS Teste,
       enum_range(NULL::modulo_enum)::text[] AS Todos
  FROM estabelecimentos e
 WHERE e.id = @Loja" + (travar ? " FOR UPDATE OF e" : string.Empty), new { Loja = loja }, tx, cancellationToken: ct))
            ?? throw new ModuloDaLojaException(404, "ESTABELECIMENTO_NAO_ENCONTRADO", "Estabelecimento não encontrado.");

        private static string Vigente(string situacao) => ModulosVigentes.UsaListaDoTeste(situacao) ? ListaTeste : ListaPlano;

        private static ModulosDaLojaDto Montar(Linha l) =>
            new(l.Situacao == "teste", Nomes(l.Ativos), Nomes(l.DoPlano), Nomes(l.Ligados), Nomes(l.Desligados),
                l.Situacao, Vigente(l.Situacao), Nomes(l.Teste ?? l.Todos), l.Teste != null);

        private static IReadOnlyList<string> Nomes(IEnumerable<string> chaves) =>
            EstabelecimentoModuleMapper.ToUiModules(string.Empty, chaves.ToArray()).OrderBy(n => n, StringComparer.Ordinal).ToList();

        /// <summary>Do nome que o painel usa para o valor do banco. GERAL não se liga nem se desliga.</summary>
        private static string? Chave(string? nome)
        {
            if (string.IsNullOrWhiteSpace(nome)) return null;
            return EstabelecimentoModuleMapper.ToDatabaseModules(new[] { nome }, null)
                .Where(m => m != Geral)
                .FirstOrDefault(m => EstabelecimentoModuleMapper.ToUiModules(string.Empty, new[] { m })
                    .Any(u => string.Equals(u, nome.Trim(), StringComparison.OrdinalIgnoreCase)));
        }
    }
}
