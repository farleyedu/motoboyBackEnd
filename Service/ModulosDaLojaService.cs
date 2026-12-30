using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Fases;
using APIBack.Acompanhamento.Implantacao;
using APIBack.Model.Gestao;
using APIBack.Service.Interface;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace APIBack.Service
{
    /// <summary>
    /// As duas listas da loja. "Ligados" é a lista do plano: "DoPlano" é o que vem do plano e dos extras valendo, e as listas
    /// "PelaGestao" são os ajustes só desta loja. "DoTeste" é a lista do plano de teste (<c>TestePersonalizado</c> falso = loja
    /// antiga, o teste libera todos). "UsoDoTeste": null segue a fase, "sem" nunca usa o teste, "fixo" usa até a Gestão tirar.
    /// </summary>
    public sealed record ModulosDaLojaDto(bool EmTeste, IReadOnlyList<string> Ligados, IReadOnlyList<string> DoPlano,
        IReadOnlyList<string> LigadosPelaGestao, IReadOnlyList<string> DesligadosPelaGestao, string Fase, string ListaVigente,
        IReadOnlyList<string> DoTeste, bool TestePersonalizado, DateTimeOffset? FaseDesde, DateTimeOffset? FaseAte, string? ProximaFase,
        string? PlanoNome, DateTimeOffset? TesteConfirmadoEm, string ConjuntoSugerido, IReadOnlyList<ConjuntoDeModulos> Conjuntos,
        IReadOnlyList<string> Entra, IReadOnlyList<string> Sai, IReadOnlyList<FuncaoDaLojaDto> Funcoes, string? UsoDoTeste,
        /// <summary>Modulos que a loja tem como extra (liberacao da Gestao ou compra), com ate quando, quanto e se e cobrado.</summary>
        IReadOnlyList<ExtraDaLojaDto>? Extras = null,
        /// <summary>Modulo do plano que a Gestao desligou de proposito, com o motivo, quem e quando. So o que continua desligado.</summary>
        IReadOnlyList<MotivoDesligadoDto>? MotivosDesligado = null,
        /// <summary>Quantas vezes a loja usou cada modulo que sai no fim do teste. Vazio: a plataforma ainda nao mede uso por modulo.</summary>
        IReadOnlyList<UsoNoTesteDto>? UsoNoTeste = null);

    public sealed record ExtraDaLojaDto(string Modulo, DateTimeOffset? Ate, decimal Valor, bool Cobrado);

    public sealed record MotivoDesligadoDto(string Modulo, string Motivo, string? Por, DateTimeOffset? Em);

    public sealed record UsoNoTesteDto(string Modulo, int Vezes);

    public sealed record ConjuntoDeModulos(string Chave, string Nome, IReadOnlyList<string> Modulos);

    /// <summary>"Teste" e "Plano": verdadeiro = ligada naquela lista.</summary>
    public sealed record FuncaoDaLojaDto(string Chave, string Nome, string Modulo, bool Teste, bool Plano);

    /// <summary>O que a propria loja ve. "TesteConfirmado" marca o passo "Modulos do teste" no caminho.</summary>
    public sealed record ModulosDaMinhaLojaDto(string Fase, DateTimeOffset? FaseDesde, DateTimeOffset? FaseAte, string? ProximaFase,
        string? PlanoNome, string ListaVigente, IReadOnlyList<string> Vigentes, IReadOnlyList<string> Entra, IReadOnlyList<string> Sai,
        IReadOnlyList<string> FuncoesDesligadas, bool TesteConfirmado);

    /// <summary>O plano de teste padrão: só módulos, sem preço. Nunca entra no catálogo à venda.</summary>
    public sealed record PlanoDeTesteDto(IReadOnlyList<string> Modulos, DateTimeOffset? AtualizadoEm);

    public sealed class SalvarPlanoDeTesteRequest
    {
        public List<string> Modulos { get; set; } = new();
    }

    public sealed class ConfirmarTesteRequest
    {
        public string? Conjunto { get; set; }
        /// <summary>Vazio com um conjunto pronto = os modulos do conjunto.</summary>
        public List<string>? Modulos { get; set; }
    }

    /// <summary>Atalhos da confirmacao "Modulos do teste".</summary>
    public static class ConjuntosDeModulos
    {
        public const string Partida = "partida";

        private static readonly string[] DePartida = { "Cardapio", "CardapioWeb", "Pedidos", "Clientes", "Impressao", "iFood", "WhatsApp" };
        private static readonly string[] DeRota = DePartida.Append("Mapa").ToArray();
        private static readonly string[] DeTurbo = DeRota.Concat(new[] { "Delivery", "Remuneracao" }).ToArray();
        private static readonly string[] DeFrota = DeTurbo.Append("Inteligencia").ToArray();

        public static readonly IReadOnlyList<ConjuntoDeModulos> Todos = new ConjuntoDeModulos[]
        {
            new(Partida, "Partida", DePartida),
            new("rota", "Rota", DeRota),
            new("turbo", "Turbo", DeTurbo),
            new("frota", "Frota", DeFrota),
            new("personalizado", "Personalizado", Array.Empty<string>()),
        };

        public static ConjuntoDeModulos? Obter(string? chave) =>
            Todos.FirstOrDefault(c => string.Equals(c.Chave, chave?.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>O plano da proposta; sem um conjunto com esse nome, partida.</summary>
        public static string Sugerido(string? planoDaProposta) => Obter(planoDaProposta)?.Chave ?? Partida;
    }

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
        Task<ModulosDaLojaDto> ConfirmarTesteAsync(Guid loja, ConfirmarTesteRequest pedido, int? usuarioId, CancellationToken ct = default);
        Task<ModulosDaLojaDto> AlterarFuncaoAsync(Guid loja, string chave, AlterarModuloRequest pedido, int? usuarioId, CancellationToken ct = default);
        Task<ModulosDaMinhaLojaDto> ObterDaLojaAsync(Guid loja, CancellationToken ct = default);
        Task<ModulosDaLojaDto> ColocarNoPlanoDeTesteAsync(Guid loja, int? usuarioId, CancellationToken ct = default);
        Task<ModulosDaLojaDto> TirarDoPlanoDeTesteAsync(Guid loja, int? usuarioId, CancellationToken ct = default);
        Task<PlanoDeTesteDto> ObterPlanoDeTesteAsync(CancellationToken ct = default);
        Task<PlanoDeTesteDto> SalvarPlanoDeTesteAsync(SalvarPlanoDeTesteRequest pedido, int? usuarioId, CancellationToken ct = default);
    }

    /// <summary>
    /// Módulo avulso por loja, só pela Gestão, em qualquer fase. Não muda plano nem cobrança. No plano, o ajuste fica gravado à
    /// parte e o gatilho trg_modulos_da_gestao o reaplica quando o plano muda, um extra vence ou o cadastro é salvo. No teste,
    /// a Gestão edita a própria lista.
    /// </summary>
    public sealed class ModulosDaLojaService : IModulosDaLojaService
    {
        public const string CodigoInvalido = "MODULO_INVALIDO";
        public const string CodigoMotivoObrigatorio = "MOTIVO_OBRIGATORIO";
        public const string CodigoExigido = "MODULO_EXIGIDO";
        public const string CodigoFuncaoInvalida = "FUNCAO_INVALIDA";
        public const string CodigoConjuntoInvalido = "CONJUNTO_INVALIDO";
        public const string CodigoFaseInvalida = "FASE_INVALIDA";
        public const string CodigoSemPlano = "PLANO_NAO_DEFINIDO";
        public const string CodigoLojaOperando = "PLANO_TESTE_LOJA_OPERANDO";
        public const string CodigoSemMigracao = "PLANO_TESTE_INDISPONIVEL";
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
            var linha = await LerComFaseAsync(cx, null, loja, ct);
            return await CompletarAsync(cx, null, loja, linha, Montar(linha), ct);
        }

        /// <summary>Extras, motivos de desligamento e uso no teste: o que a ficha da loja mostra alem das listas.</summary>
        private static async Task<ModulosDaLojaDto> CompletarAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid loja, Linha linha, ModulosDaLojaDto dto, CancellationToken ct)
        {
            var extras = new List<ExtraDaLojaDto>();
            if (await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "comercial_liberacao", ct))
            {
                var liberados = await cx.QueryAsync<(string Chave, DateTime? Ate, decimal Valor, string Condicao)>(new CommandDefinition(@"
SELECT chave, valido_ate, preco_cobrado, condicao FROM comercial_liberacao
 WHERE id_estabelecimento = @Loja AND tipo = 'modulo' AND lista = 'plano' AND situacao IN ('ativa', 'aguardando_pagamento')
 ORDER BY criada_em", new { Loja = loja }, tx, cancellationToken: ct));
                extras.AddRange(liberados.Select(l => new ExtraDaLojaDto(NomeDoModulo(l.Chave) ?? l.Chave, Utc(l.Ate), l.Valor, l.Condicao != "cortesia" && l.Valor > 0)));
            }
            // Compra de extra feita pela propria loja (ou criada sem liberacao): so as que nenhuma liberacao ja explica.
            var temLiberacao = await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "comercial_liberacao", ct);
            var compras = await cx.QueryAsync<(string[] Modulos, DateTime? Fim, decimal Valor, bool Cortesia)>(new CommandDefinition($@"
SELECT modulos_ativos::text[], vigencia_fim, valor_total, cortesia FROM compra_extra ce
 WHERE ce.id_estabelecimento = @Loja AND ce.status = 'ativa' AND ce.vigencia_fim > NOW() AND cardinality(ce.modulos_ativos) > 0
   {(temLiberacao ? "AND NOT EXISTS (SELECT 1 FROM comercial_liberacao l WHERE l.id_compra = ce.id)" : string.Empty)}
 ORDER BY ce.created_at", new { Loja = loja }, tx, cancellationToken: ct));
            foreach (var c in compras)
                foreach (var m in Comerciais(c.Modulos))
                    extras.Add(new ExtraDaLojaDto(m, Utc(c.Fim), c.Valor, !c.Cortesia && c.Valor > 0));

            return dto with { Extras = extras, MotivosDesligado = await MotivosAsync(cx, tx, linha, ct), UsoNoTeste = Array.Empty<UsoNoTesteDto>() };
        }

        private static async Task<IReadOnlyList<MotivoDesligadoDto>> MotivosAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Linha linha, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(linha.MotivosJson)) return Array.Empty<MotivoDesligadoDto>();
            var lidos = new List<(string Chave, string Motivo, int? Por, DateTimeOffset? Em)>();
            try
            {
                using var doc = JsonDocument.Parse(linha.MotivosJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return Array.Empty<MotivoDesligadoDto>();
                foreach (var p in doc.RootElement.EnumerateObject())
                {
                    if (!linha.Desligados.Contains(p.Name, StringComparer.OrdinalIgnoreCase) || p.Value.ValueKind != JsonValueKind.Object) continue;
                    var motivo = p.Value.TryGetProperty("motivo", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
                    if (string.IsNullOrWhiteSpace(motivo)) continue;
                    int? por = p.Value.TryGetProperty("por", out var u) && u.ValueKind == JsonValueKind.Number && u.TryGetInt32(out var id) ? id : null;
                    DateTimeOffset? em = p.Value.TryGetProperty("em", out var e) && e.ValueKind == JsonValueKind.String
                        && DateTimeOffset.TryParse(e.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var data) ? data : null;
                    lidos.Add((p.Name, motivo!, por, em));
                }
            }
            catch (JsonException)
            {
                return Array.Empty<MotivoDesligadoDto>();
            }
            if (lidos.Count == 0) return Array.Empty<MotivoDesligadoDto>();
            var ids = lidos.Where(l => l.Por.HasValue).Select(l => l.Por!.Value).Distinct().ToArray();
            var nomes = ids.Length == 0 ? new Dictionary<int, string>()
                : (await cx.QueryAsync<(int Id, string? Nome)>(new CommandDefinition("SELECT id, COALESCE(nome, email) FROM usuario WHERE id = ANY(@Ids)", new { Ids = ids }, tx, cancellationToken: ct)))
                    .ToDictionary(x => x.Id, x => x.Nome ?? "Equipe");
            return lidos.Select(l => new MotivoDesligadoDto(Nomes(new[] { l.Chave }).FirstOrDefault() ?? l.Chave, l.Motivo,
                l.Por.HasValue ? nomes.GetValueOrDefault(l.Por.Value, "Equipe") : null, l.Em)).ToList();
        }

        public async Task<ModulosDaMinhaLojaDto> ObterDaLojaAsync(Guid loja, CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            var l = await LerComFaseAsync(cx, null, loja, ct);
            var dto = Montar(l);
            var emTeste = dto.ListaVigente == ListaTeste;
            var vigentes = emTeste ? l.Teste ?? l.Todos : l.Ativos;
            return new ModulosDaMinhaLojaDto(dto.Fase, dto.FaseDesde, dto.FaseAte, dto.ProximaFase, dto.PlanoNome, dto.ListaVigente,
                Comerciais(vigentes), dto.Entra, dto.Sai,
                dto.Funcoes.Where(f => !(emTeste ? f.Teste : f.Plano)).Select(f => f.Chave).ToList(),
                dto.TesteConfirmadoEm.HasValue);
        }

        public async Task<ModulosDaLojaDto> ConfirmarTesteAsync(Guid loja, ConfirmarTesteRequest pedido, int? usuarioId, CancellationToken ct = default)
        {
            var conjunto = ConjuntosDeModulos.Obter(pedido.Conjunto)
                ?? throw new ModuloDaLojaException(422, CodigoConjuntoInvalido, "Conjunto desconhecido: use partida, rota, turbo, frota ou personalizado.");
            var nomes = pedido.Modulos is { Count: > 0 } ? (IReadOnlyList<string>)pedido.Modulos : conjunto.Modulos;
            if (nomes.Count == 0)
                throw new ModuloDaLojaException(422, CodigoInvalido, "Escolha ao menos um módulo.");
            var chaves = nomes.Select(n => Chave(n) ?? throw new ModuloDaLojaException(422, CodigoInvalido, $"Módulo desconhecido: {n}.")).ToList();
            var teste = ModuleDependencies.Close(chaves.Append(Geral)).ToArray();

            return await MudarAsync(loja, usuarioId, "modulos_teste_confirmados", async (cx, tx, atual) =>
            {
                if (!ModulosVigentes.UsaListaDoTeste(atual.Situacao, atual.Uso))
                    throw new ModuloDaLojaException(409, CodigoFaseInvalida, "Os módulos do teste só são confirmados na implantação ou no teste.");
                // Conjunto pronto (partida, rota…) nunca traz o ZippyClick: o que a loja já tem dele continua.
                if (pedido.Modulos is not { Count: > 0 })
                    teste = teste.Union(ZippyClickModulos.So(atual.Teste ?? atual.Ativos), StringComparer.OrdinalIgnoreCase).ToArray();
                if (!ZippyClickModulos.TemMinimo(teste) && (ZippyClickModulos.Tem(teste) || await EhTipoZippyClickAsync(cx, tx, loja, ct)))
                    throw new ModuloDaLojaException(422, CodigoInvalido, ZippyClickModulos.MensagemMinimo);
                await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos
   SET modulos_teste = CAST(@Teste AS text[])::modulo_enum[], modulos_teste_conjunto = @Conjunto,
       modulos_teste_confirmado_em = NOW(), data_atualizacao = NOW()
 WHERE id = @Loja", new { Loja = loja, Teste = teste, Conjunto = conjunto.Chave }, tx, cancellationToken: ct));
                return $"{conjunto.Nome} · {string.Join(", ", Nomes(teste))}";
            }, ct);
        }

        public async Task<ModulosDaLojaDto> AlterarFuncaoAsync(Guid loja, string chave, AlterarModuloRequest pedido, int? usuarioId, CancellationToken ct = default)
        {
            var funcao = FuncoesDaLoja.Chave(chave)
                ?? throw new ModuloDaLojaException(422, CodigoFuncaoInvalida, "Função desconhecida.");
            var pedida = ListaPedida(pedido.Lista);

            return await MudarAsync(loja, usuarioId, pedido.Ligado ? "funcao_ligada" : "funcao_desligada", async (cx, tx, atual) =>
            {
                var lista = pedida.Length > 0 ? pedida : Vigente(atual);
                await AplicarFuncaoAsync(cx, tx, loja, funcao, lista, pedido.Ligado, ct);
                return Detalhe(funcao, lista, pedido.Motivo);
            }, ct);
        }

        /// <summary>Liga ou desliga uma função (chave oficial) na lista, dentro da transação de quem chamou.</summary>
        public static Task AplicarFuncaoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string funcao, string lista, bool ligar, CancellationToken ct)
        {
            var coluna = lista == ListaTeste ? "funcoes_desligadas_teste" : "funcoes_desligadas_plano";
            var nova = ligar ? $"array_remove({coluna}, @Funcao)" : $"array_append(array_remove({coluna}, @Funcao), @Funcao)";
            return cx.ExecuteAsync(new CommandDefinition(
                $"UPDATE estabelecimentos SET {coluna} = {nova}, data_atualizacao = NOW() WHERE id = @Loja",
                new { Loja = loja, Funcao = funcao }, tx, cancellationToken: ct));
        }

        /// <summary>Liga ou desliga um módulo (nome do painel) na lista, dentro da transação de quem chamou.</summary>
        public static async Task AplicarModuloAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string modulo, string lista, bool ligar,
            CancellationToken ct)
        {
            var chave = Chave(modulo) ?? throw new ModuloDaLojaException(422, CodigoInvalido, "Módulo desconhecido.");
            var atual = await LerAsync(cx, tx, loja, true, ct);
            if (lista == ListaTeste) await AlterarTesteAsync(cx, tx, loja, atual, chave, ligar, ct);
            else await AlterarPlanoAsync(cx, tx, loja, atual, chave, ligar, ct);
        }

        /// <summary>O plano da loja ou um extra valendo já dá este módulo.</summary>
        public static async Task<bool> VemDoPlanoOuExtraAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string modulo, CancellationToken ct)
        {
            var chave = Chave(modulo);
            return chave != null && (await LerAsync(cx, tx, loja, false, ct)).DoPlano.Contains(chave, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>A grafia oficial do módulo comercial no painel, ou null.</summary>
        public static string? NomeDoModulo(string? nome) => Chave(nome) is { } chave ? Nomes(new[] { chave }).FirstOrDefault() : null;

        /// <summary>Trava a loja, aplica a mudanca, registra no log da Gestao e limpa os caches de acesso.</summary>
        private async Task<ModulosDaLojaDto> MudarAsync(Guid loja, int? usuarioId, string acao,
            Func<NpgsqlConnection, NpgsqlTransaction, Linha, Task<string>> mudar, CancellationToken ct)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            var detalhe = await mudar(cx, tx, await LerAsync(cx, tx, loja, true, ct));
            await cx.ExecuteAsync(new CommandDefinition(
                "INSERT INTO gestao_acao_log (usuario_id, estabelecimento_id, acao, detalhe) VALUES (@U, @Loja, @Acao, @Detalhe)",
                new { U = usuarioId, Loja = loja, Acao = acao, Detalhe = detalhe }, tx, cancellationToken: ct));
            var linhaDepois = await LerComFaseAsync(cx, tx, loja, ct);
            var depois = await CompletarAsync(cx, tx, loja, linhaDepois, Montar(linhaDepois), ct);
            await tx.CommitAsync(ct);
            _acesso?.InvalidateEstablishment(loja);
            _cache.Remove(SituacaoComercialService.CacheKey(loja));
            return depois;
        }

        private static string ListaPedida(string? lista)
        {
            var pedida = (lista ?? string.Empty).Trim().ToLowerInvariant();
            return pedida is "" or ListaTeste or ListaPlano ? pedida
                : throw new ModuloDaLojaException(422, CodigoInvalido, "Lista desconhecida: use teste ou plano.");
        }

        private static string Detalhe(string alvo, string lista, string? motivo) => string.Join(" · ",
            new[] { alvo, lista == ListaTeste ? "no teste" : "no plano", string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim() }
                .Where(x => x != null));

        public async Task<ModulosDaLojaDto> AlterarAsync(Guid loja, string modulo, AlterarModuloRequest pedido, int? usuarioId, CancellationToken ct = default)
        {
            var chave = Chave(modulo)
                ?? throw new ModuloDaLojaException(422, CodigoInvalido, "Módulo desconhecido.");

            var pedida = ListaPedida(pedido.Lista);
            var motivo = string.IsNullOrWhiteSpace(pedido.Motivo) ? null : pedido.Motivo.Trim();

            return await MudarAsync(loja, usuarioId, pedido.Ligado ? "modulo_ligado" : "modulo_desligado", async (cx, tx, atual) =>
            {
                var lista = pedida.Length > 0 ? pedida : Vigente(atual);
                var nome = Nomes(new[] { chave }).FirstOrDefault() ?? chave;
                var doPlano = lista == ListaPlano && atual.DoPlano.Contains(chave, StringComparer.OrdinalIgnoreCase);
                var estavaDesligado = atual.Desligados.Contains(chave, StringComparer.OrdinalIgnoreCase);
                // Tirar do cliente algo que ele paga no plano nao se faz sem dizer por que.
                if (!pedido.Ligado && doPlano && (motivo == null || motivo.Length < 3))
                    throw new ModuloDaLojaException(400, CodigoMotivoObrigatorio, $"Diga por que {nome} está sendo desligado, mesmo sendo do plano (ao menos 3 letras).");
                if (motivo is { Length: > 300 }) motivo = motivo[..300];

                if (lista == ListaTeste)
                    await AlterarTesteAsync(cx, tx, loja, atual, chave, pedido.Ligado, ct);
                else
                    await AlterarPlanoAsync(cx, tx, loja, atual, chave, pedido.Ligado, ct, doPlano && !pedido.Ligado ? motivo : null, usuarioId);

                var onde = lista == ListaTeste ? "no teste" : null;
                var (titulo, detalhe) = (pedido.Ligado, doPlano, estavaDesligado) switch
                {
                    (false, true, _) => ($"{nome} desligado, mesmo sendo do plano", motivo),
                    (false, _, _) => ($"{nome} desligado", JornadaDaLoja.Juntar(onde, motivo)),
                    (true, _, true) => ($"{nome} religado", JornadaDaLoja.Juntar(onde, motivo)),
                    _ => ($"{nome} ligado", JornadaDaLoja.Juntar(onde, motivo)),
                };
                await JornadaDaLoja.RegistrarAsync(cx, tx, loja, usuarioId, titulo, detalhe, ct);
                return Detalhe(nome, lista, pedido.Motivo);
            }, ct);
        }

        public async Task<PlanoDeTesteDto> ObterPlanoDeTesteAsync(CancellationToken ct = default)
        {
            await using var cx = await _db.OpenConnectionAsync(ct);
            return await LerPlanoDeTesteAsync(cx, null, ct);
        }

        /// <summary>Vale para quem receber o plano de teste dali em diante: nenhuma loja existente muda.</summary>
        public async Task<PlanoDeTesteDto> SalvarPlanoDeTesteAsync(SalvarPlanoDeTesteRequest pedido, int? usuarioId, CancellationToken ct = default)
        {
            var nomes = pedido.Modulos ?? new List<string>();
            if (nomes.Count == 0)
                throw new ModuloDaLojaException(422, CodigoInvalido, "Escolha ao menos um módulo.");
            var chaves = nomes.Select(n => Chave(n) ?? throw new ModuloDaLojaException(422, CodigoInvalido, $"Módulo desconhecido: {n}.")).ToList();
            var modulos = PlanoDeTeste.Completar(chaves);

            await using var cx = await _db.OpenConnectionAsync(ct);
            await using var tx = await cx.BeginTransactionAsync(ct);
            if (!await PlanoDeTeste.DisponivelAsync(cx, tx, ct)) throw SemMigracao();
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE plano_teste_padrao SET modulos_ativos = CAST(@Modulos AS text[])::modulo_enum[], atualizado_em = NOW(), atualizado_por = @U",
                new { Modulos = modulos, U = usuarioId }, tx, cancellationToken: ct));
            await cx.ExecuteAsync(new CommandDefinition(
                "INSERT INTO gestao_acao_log (usuario_id, acao, detalhe) VALUES (@U, 'plano_teste_editado', @Detalhe)",
                new { U = usuarioId, Detalhe = string.Join(", ", Comerciais(modulos)) }, tx, cancellationToken: ct));
            var depois = await LerPlanoDeTesteAsync(cx, tx, ct);
            await tx.CommitAsync(ct);
            return depois;
        }

        private static async Task<PlanoDeTesteDto> LerPlanoDeTesteAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, CancellationToken ct)
        {
            if (!await PlanoDeTeste.DisponivelAsync(cx, tx, ct)) throw SemMigracao();
            var linha = await cx.QuerySingleAsync<(string[] Modulos, DateTime AtualizadoEm)>(new CommandDefinition(
                "SELECT modulos_ativos::text[], atualizado_em FROM plano_teste_padrao", transaction: tx, cancellationToken: ct));
            return new PlanoDeTesteDto(Comerciais(linha.Modulos), Utc(linha.AtualizadoEm));
        }

        /// <summary>
        /// A loja recebe uma cópia da lista atual do plano de teste. Na implantação e no teste ela segue a fase (o plano real entra
        /// ao operar); bloqueada, fica no teste até a Gestão tirar. Não desbloqueia e não muda plano nem cobrança.
        /// </summary>
        public Task<ModulosDaLojaDto> ColocarNoPlanoDeTesteAsync(Guid loja, int? usuarioId, CancellationToken ct = default) =>
            MudarAsync(loja, usuarioId, "plano_teste_colocado", async (cx, tx, atual) =>
            {
                // Loja operando: o que acontece com a cobranca ainda depende de decisao do dono.
                if (atual.Situacao == SituacoesComerciais.Ativo)
                    throw new ModuloDaLojaException(409, CodigoLojaOperando, "Loja operando ainda não pode voltar ao plano de teste.");
                var padrao = await PlanoDeTeste.LerAsync(cx, tx, ct) ?? throw SemMigracao();
                var teste = PlanoDeTeste.Completar(ZippyClickModulos.ListaDoTeste(padrao, atual.Ativos));
                var uso = atual.Situacao == SituacoesComerciais.Bloqueado ? UsoDoPlanoDeTeste.Fixo : null;
                await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos
   SET modulos_teste = CAST(@Teste AS text[])::modulo_enum[], plano_teste_uso = @Uso, modulos_teste_conjunto = @Conjunto,
       modulos_teste_confirmado_em = NOW(), data_atualizacao = NOW()
 WHERE id = @Loja", new { Loja = loja, Teste = teste, Uso = uso, Conjunto = ModosDoTeste.Padrao }, tx, cancellationToken: ct));
                await MudarCaminhoAsync(cx, tx, loja, atual.Situacao, Caminhos.Teste, ct);
                return string.Join(", ", Nomes(teste));
            }, ct);

        /// <summary>A loja passa a usar só os módulos do plano. Na implantação isso é o caminho direto (sem plano de teste).</summary>
        public Task<ModulosDaLojaDto> TirarDoPlanoDeTesteAsync(Guid loja, int? usuarioId, CancellationToken ct = default) =>
            MudarAsync(loja, usuarioId, "plano_teste_retirado", async (cx, tx, atual) =>
            {
                if (!await PlanoDeTeste.DisponivelAsync(cx, tx, ct)) throw SemMigracao();
                if (string.IsNullOrWhiteSpace(atual.Plano))
                    throw new ModuloDaLojaException(409, CodigoSemPlano, "Escolha antes o plano da loja.");
                await cx.ExecuteAsync(new CommandDefinition(
                    "UPDATE estabelecimentos SET plano_teste_uso = 'sem', data_atualizacao = NOW() WHERE id = @Loja",
                    new { Loja = loja }, tx, cancellationToken: ct));
                await MudarCaminhoAsync(cx, tx, loja, atual.Situacao, Caminhos.Direto, ct);
                return string.Join(", ", Nomes(atual.Ativos));
            }, ct);

        private static ModuloDaLojaException SemMigracao() =>
            new(503, CodigoSemMigracao, "O plano de teste ainda não está disponível.");

        /// <summary>"Sem plano de teste" é o caminho direto do acompanhamento; só muda na implantação de quem nunca operou.</summary>
        private static async Task MudarCaminhoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string situacao, string caminho,
            CancellationToken ct)
        {
            if (situacao != SituacoesComerciais.Implantacao ||
                !await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "acompanhamento", ct)) return;
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE acompanhamento a
   SET caminho = @Caminho, teste_quando_pronta = a.teste_quando_pronta AND @Caminho = 'teste', versao = a.versao + 1, atualizado_em = NOW()
  FROM estabelecimentos e
 WHERE a.estabelecimento_id = @Loja AND e.id = a.estabelecimento_id AND a.fase = 'implantacao' AND e.operacao_iniciada_em IS NULL",
                new { Loja = loja, Caminho = caminho }, tx, cancellationToken: ct));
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
                foreach (var m in await SaemComAsync(cx, tx, loja, chave, teste, ct)) teste.Remove(m);
            }

            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos SET modulos_teste = CAST(@Teste AS text[])::modulo_enum[], data_atualizacao = NOW() WHERE id = @Loja",
                new { Loja = loja, Teste = teste.ToArray() }, tx, cancellationToken: ct));
        }

        /// <summary>
        /// O que sai ao desligar o módulo. No ZippyClick, desligar o Checkout desliga junto o que depende dele, e a loja não pode
        /// ficar sem Checkout e sem Página; nos outros módulos segue a recusa de sempre.
        /// </summary>
        private static async Task<IReadOnlyList<string>> SaemComAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, string chave,
            IReadOnlyCollection<string> ligados, CancellationToken ct)
        {
            if (!ZippyClickModulos.Eh(chave))
            {
                Recusar(chave, ligados);
                return new[] { chave };
            }
            var saem = ModuleDependencies.RequiredBy(chave, ligados).Append(chave).ToList();
            var ficam = ligados.Except(saem, StringComparer.OrdinalIgnoreCase).ToList();
            if (ZippyClickModulos.TemMinimo(ligados) && !ZippyClickModulos.TemMinimo(ficam) &&
                (ZippyClickModulos.Tem(ficam) || await EhTipoZippyClickAsync(cx, tx, loja, ct)))
                throw new ModuloDaLojaException(409, CodigoExigido, ZippyClickModulos.MensagemMinimo);
            return saem;
        }

        private static async Task<bool> EhTipoZippyClickAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, CancellationToken ct) =>
            await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "tipo_estabelecimento", ct) &&
            ZippyClickModulos.EhTipo(await cx.ExecuteScalarAsync<string?>(new CommandDefinition(@"
SELECT t.slug FROM estabelecimentos e JOIN tipo_estabelecimento t ON t.id = e.id_tipo_estabelecimento WHERE e.id = @Loja",
                new { Loja = loja }, tx, cancellationToken: ct)));

        private static void Recusar(string chave, IEnumerable<string> ligados)
        {
            var exigem = ModuleDependencies.RequiredBy(chave, ligados);
            if (exigem.Count == 0) return;
            var nomes = Nomes(exigem);
            throw new ModuloDaLojaException(409, CodigoExigido,
                $"Desligue antes: {string.Join(", ", nomes)}.", new { exigidoPor = nomes });
        }

        private static async Task AlterarPlanoAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, Linha atual, string chave,
            bool ligar, CancellationToken ct, string? motivoDesligado = null, int? usuarioId = null)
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
                foreach (var m in await SaemComAsync(cx, tx, loja, chave, ativos, ct))
                {
                    ligados.Remove(m);
                    // Só precisa lembrar do desligamento o que o plano ou um extra ligaria de novo.
                    if (doPlano.Contains(m)) desligados.Add(m); else desligados.Remove(m);
                    ativos.Remove(m);
                }
            }

            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos
   SET modulos_ligados_gestao = @Ligados, modulos_desligados_gestao = @Desligados,
       modulos_ativos = CAST(@Ativos AS text[])::modulo_enum[], data_atualizacao = NOW()
 WHERE id = @Loja", new { Loja = loja, Ligados = ligados.ToArray(), Desligados = desligados.ToArray(), Ativos = ativos.ToArray() },
                tx, cancellationToken: ct));

            // O motivo de ter desligado algo do plano fica guardado; religar (ou desligar o que nao era do plano) apaga o aviso.
            if (motivoDesligado != null)
                await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos
   SET modulos_desligados_motivo = (COALESCE(modulos_desligados_motivo, '{}'::jsonb) - @Chave::text)
       || jsonb_build_object(@Chave::text, jsonb_build_object('motivo', @Motivo::text, 'por', @Por::int, 'em', NOW()))
 WHERE id = @Loja", new { Loja = loja, Chave = chave, Motivo = motivoDesligado, Por = usuarioId }, tx, cancellationToken: ct));
            else if (!string.IsNullOrWhiteSpace(atual.MotivosJson) && atual.MotivosJson != "{}")
                await cx.ExecuteAsync(new CommandDefinition(
                    "UPDATE estabelecimentos SET modulos_desligados_motivo = COALESCE(modulos_desligados_motivo, '{}'::jsonb) - @Chave::text WHERE id = @Loja",
                    new { Loja = loja, Chave = chave }, tx, cancellationToken: ct));
        }

        private sealed class Linha
        {
            public string Situacao { get; set; } = string.Empty;
            public string[] Ativos { get; set; } = Array.Empty<string>();
            public string[] DoPlano { get; set; } = Array.Empty<string>();
            public string[] Ligados { get; set; } = Array.Empty<string>();
            public string[] Desligados { get; set; } = Array.Empty<string>();
            public string[]? Teste { get; set; }
            public string? Uso { get; set; }
            public string[] Todos { get; set; } = Array.Empty<string>();
            public DateTime? TesteConfirmadoEm { get; set; }
            public string[] FuncoesTeste { get; set; } = Array.Empty<string>();
            public string[] FuncoesPlano { get; set; } = Array.Empty<string>();
            public DateTime? OperacaoIniciadaEm { get; set; }
            public DateTime? TesteTerminaEm { get; set; }
            public DateTime? BloqueadoEm { get; set; }
            public DateTime? CriadaEm { get; set; }
            public string? Plano { get; set; }
            // Preenchidos por LerComFaseAsync.
            public DateTime? FaseDesde { get; set; }
            public string? PlanoDaProposta { get; set; }
            public string? PlanoNome { get; set; }
            public string? Caminho { get; set; }
            public string? MotivosJson { get; set; }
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
       to_jsonb(e) ->> 'plano_teste_uso' AS Uso,
       ARRAY(SELECT m::text FROM unnest(enum_range(NULL::modulo_enum)) m WHERE left(m::text, 3) <> 'ZC_') AS Todos,
       e.modulos_teste_confirmado_em AS TesteConfirmadoEm,
       e.funcoes_desligadas_teste AS FuncoesTeste, e.funcoes_desligadas_plano AS FuncoesPlano,
       e.operacao_iniciada_em AS OperacaoIniciadaEm, e.teste_termina_em AS TesteTerminaEm, e.bloqueado_em AS BloqueadoEm,
       COALESCE(to_jsonb(e) ->> 'data_criacao', to_jsonb(e) ->> 'created_at')::timestamptz AS CriadaEm,
       e.plano_comercial AS Plano,
       (to_jsonb(e) -> 'modulos_desligados_motivo')::text AS MotivosJson
  FROM estabelecimentos e
 WHERE e.id = @Loja" + (travar ? " FOR UPDATE OF e" : string.Empty), new { Loja = loja }, tx, cancellationToken: ct))
            ?? throw new ModuloDaLojaException(404, "ESTABELECIMENTO_NAO_ENCONTRADO", "Estabelecimento não encontrado.");

        /// <summary>Alem das listas: desde quando esta na fase, o plano (da loja ou da proposta) e o caminho da implantacao.</summary>
        private static async Task<Linha> LerComFaseAsync(NpgsqlConnection cx, NpgsqlTransaction? tx, Guid loja, CancellationToken ct)
        {
            var l = await LerAsync(cx, tx, loja, false, ct);
            var p = new { Loja = loja, l.Situacao };

            if (await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "estabelecimento_situacao_log", ct))
                l.FaseDesde = await cx.ExecuteScalarAsync<DateTime?>(new CommandDefinition(@"
SELECT max(criado_em) FROM estabelecimento_situacao_log
 WHERE estabelecimento_id = @Loja AND situacao_depois = @Situacao AND situacao_antes IS DISTINCT FROM situacao_depois",
                    p, tx, cancellationToken: ct));
            l.FaseDesde ??= l.Situacao switch
            {
                SituacoesComerciais.Implantacao => l.CriadaEm,
                SituacoesComerciais.Bloqueado => l.BloqueadoEm,
                _ => l.OperacaoIniciadaEm,
            };

            if (await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "acompanhamento", ct) &&
                await AcompanhamentoSql.TabelaExisteAsync(cx, tx, "acompanhamento_proposta_versao", ct))
            {
                l.PlanoDaProposta = await cx.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(@"
SELECT v.dados->>'plano' FROM acompanhamento a JOIN acompanhamento_proposta_versao v ON v.oportunidade_id = a.oportunidade_id
 WHERE a.estabelecimento_id = @Loja AND v.status IN ('aceita', 'enviada', 'em_negociacao')
 ORDER BY (v.status = 'aceita') DESC, v.versao DESC LIMIT 1", p, tx, cancellationToken: ct));
                l.Caminho = await cx.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                    "SELECT " + AtivacaoDireta.CaminhoSql + " FROM acompanhamento a WHERE a.estabelecimento_id = @Loja",
                    p, tx, cancellationToken: ct));
            }

            var plano = (string.IsNullOrWhiteSpace(l.Plano) ? l.PlanoDaProposta : l.Plano)?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(plano))
                l.PlanoNome = await cx.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                        "SELECT nome FROM pacotes_comerciais WHERE chave = @Chave", new { Chave = plano }, tx, cancellationToken: ct))
                    ?? ConjuntosDeModulos.Obter(plano)?.Nome ?? plano;
            return l;
        }

        private static DateTimeOffset? Utc(DateTime? data) =>
            data.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(data.Value, DateTimeKind.Utc)) : null;

        /// <summary>Nomes do painel sem as areas administrativas, que nao sao modulo comercial.</summary>
        private static IReadOnlyList<string> Comerciais(IEnumerable<string> chaves) =>
            Nomes(chaves).Where(n => n is not ("Usuarios" or "Empresas" or "Estabelecimentos" or "Configuracoes")).ToList();

        private static string Vigente(Linha l) => ModulosVigentes.UsaListaDoTeste(l.Situacao, l.Uso) ? ListaTeste : ListaPlano;

        private static ModulosDaLojaDto Montar(Linha l)
        {
            var proxima = l.Situacao switch
            {
                SituacoesComerciais.Implantacao => l.OperacaoIniciadaEm.HasValue || l.Caminho == Caminhos.Direto
                    ? SituacoesComerciais.Ativo : SituacoesComerciais.Teste,
                SituacoesComerciais.Teste => SituacoesComerciais.Ativo,
                _ => null,
            };

            // O que muda do teste para o plano: so com o teste valendo e um plano com modulos definidos.
            var plano = Comerciais(l.Ativos);
            var teste = Comerciais(l.Teste ?? l.Todos);
            var compara = ModulosVigentes.UsaListaDoTeste(l.Situacao, l.Uso) && plano.Count > 0;

            return new(l.Situacao == SituacoesComerciais.Teste, Nomes(l.Ativos), Nomes(l.DoPlano), Nomes(l.Ligados), Nomes(l.Desligados),
                l.Situacao, Vigente(l), Nomes(l.Teste ?? l.Todos), l.Teste != null,
                Utc(l.FaseDesde), l.Situacao == SituacoesComerciais.Teste ? Utc(l.TesteTerminaEm) : null, proxima, l.PlanoNome,
                Utc(l.TesteConfirmadoEm), ConjuntosDeModulos.Sugerido(l.PlanoDaProposta), ConjuntosDeModulos.Todos,
                compara ? plano.Except(teste).ToList() : new List<string>(),
                compara ? teste.Except(plano).ToList() : new List<string>(),
                FuncoesDaLoja.Catalogo.Select(f => new FuncaoDaLojaDto(f.Chave, f.Nome, f.Modulo,
                    !l.FuncoesTeste.Contains(f.Chave), !l.FuncoesPlano.Contains(f.Chave))).ToList(), l.Uso);
        }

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
