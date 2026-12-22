using System.Text.Json;
using APIBack.Acontecimentos;
using APIBack.DTOs.Configuracoes;
using APIBack.GestaoLogica.Equipe;
using APIBack.Repository.Interface;
using APIBack.Security;
using Dapper;
using Npgsql;

namespace APIBack.GestaoLogica.Caixa;

/// <summary>
/// Caixa do dia pelo livro. Gaveta e cofre são contas <c>caixa</c>; o esperado é o saldo da gaveta. Abertura acerta a gaveta no
/// fundo de troco (transferência com o cofre); sangria, suprimento e recolhimento são transferências; pagamento em dinheiro é
/// despesa paga na gaveta; devolução estorna a venda (ou vira despesa "devolução de venda"). Fechamento: contagem às cegas
/// gravada, justificativa obrigatória se não bater, falta = despesa <c>quebra_de_caixa</c>, sobra = receita <c>sobra_de_caixa</c>.
/// </summary>
public interface ICaixaService
{
    Task<CaixaDoDia?> CarregarDia(Guid loja, DateOnly dia, CancellationToken ct);
    /// <summary>Só o estado do caixa do dia, sem montar a fita: é o que a venda precisa conferir antes de gravar.</summary>
    Task<(bool Aberto, bool Aguardando)> SituacaoDoDia(Guid loja, DateOnly dia, CancellationToken ct);
    Task<CaixaDoDia> Abrir(Guid loja, int usuario, GestaoPapeis.Acesso acesso, AbrirCaixaRequest req, CancellationToken ct);
    Task<CaixaDoDia> RegistrarMovimento(Guid loja, int usuario, GestaoPapeis.Acesso acesso, MovimentoCaixaRequest req, CancellationToken ct);
    Task<ConferenciaDaContagem> ConferirContagem(Guid loja, int usuario, DateOnly dia, ContagemCaixa contagem, CancellationToken ct);
    Task<CaixaDoDia> Fechar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, FecharCaixaRequest req, CancellationToken ct);
    // Caixa atrasado (expediente anterior), prorrogação e regularização (CaixaService.Atraso.cs).
    Task<CaixaDoDia> Regularizar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, RegularizarCaixaRequest req, CancellationToken ct);
    Task<ProrrogacaoDoCaixa> Prorrogar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, ProrrogarCaixaRequest req, CancellationToken ct);
    /// <summary>Recusa (409 CAIXA_ATRASADO) venda e movimento novos quando o Caixa aberto é de um expediente anterior.</summary>
    Task ExigirNaoAtrasado(Guid loja, CancellationToken ct);
    Task<IReadOnlyList<FechamentoDto>> Fechamentos(Guid loja, DateOnly mes, CancellationToken ct);
    Task<FechamentoDto> AjustarFechamento(Guid loja, int usuario, DateOnly dia, AjustarFechamentoRequest req, CancellationToken ct);
    Task<DateOnly> Hoje(Guid loja, CancellationToken ct);
    Task<APagarNaGaveta> APagar(Guid loja, CancellationToken ct);
    Task<SolicitacaoDto> Solicitar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid movimentoId, SolicitarCorrecaoRequest req, CancellationToken ct);
    Task<CaixaDoDia> EstornarMovimento(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid movimentoId, EstornarMovimentoRequest req, CancellationToken ct);
    Task<IReadOnlyList<SolicitacaoDto>> Solicitacoes(Guid loja, int usuario, GestaoPapeis.Acesso acesso, string? status, DateOnly? dia, CancellationToken ct);
    /// <summary>Respostas do gerente aos pedidos desta pessoa que ela ainda não leu, de qualquer dia.</summary>
    Task<IReadOnlyList<SolicitacaoDto>> RespostasNaoLidas(Guid loja, int usuario, GestaoPapeis.Acesso acesso, CancellationToken ct);
    Task MarcarRespostaLida(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid solicitacaoId, CancellationToken ct);
    Task<SolicitacaoDto> Decidir(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid solicitacaoId, DecisaoRequest req, CancellationToken ct);
    Task<CorrigirFundoResposta> CorrigirFundo(Guid loja, int usuario, GestaoPapeis.Acesso acesso, DateOnly dia, CorrigirFundoRequest req, CancellationToken ct);
    Task<CorrigirFundoResposta> TrocarForma(Guid loja, int usuario, GestaoPapeis.Acesso acesso, DateOnly dia, TrocarFormaRequest req, CancellationToken ct);
    // 6C5: aba Motoboys (acerto em lote) e recebimento do que ficou a receber (CaixaService.Acertos.cs).
    Task<IReadOnlyList<MotoboyDoDia>> MotoboysDoDia(Guid loja, DateOnly dia, CancellationToken ct);
    Task<AcertoDto> Acertar(Guid loja, int usuario, GestaoPapeis.Acesso acesso, AcertoRequest req, CancellationToken ct);
    Task<IReadOnlyList<AcertoDto>> Acertos(Guid loja, DateOnly dia, CancellationToken ct);
    Task<SituacaoAcertoMotoboy> SituacaoDoMotoboy(Guid loja, int motoboyId, CancellationToken ct);
    /// <summary>6C6: conferência dos pedidos do próprio motoboy (app), pelos lotes da 6C5. Pendentes e lotes desde <paramref name="desde"/>.</summary>
    Task<ConferenciasDoMotoboy> ConferenciasDoMotoboy(Guid loja, int motoboyId, DateTimeOffset desde, CancellationToken ct);
    Task<AcertoDto> CorrigirAcerto(Guid loja, int usuario, GestaoPapeis.Acesso acesso, Guid acertoId, CorrigirAcertoRequest req, CancellationToken ct);
    Task<IReadOnlyList<VendaAReceber>> AReceberNoCaixa(Guid loja, CancellationToken ct);
    Task<CaixaDoDia> Receber(Guid loja, int usuario, GestaoPapeis.Acesso acesso, RecebimentoRequest req, CancellationToken ct);
    /// <summary>Paga no Caixa um pedido ainda em operação, sem concluí-lo (CaixaService.Antecipado.cs).</summary>
    Task<CaixaDoDia> ReceberAntecipado(Guid loja, int usuario, GestaoPapeis.Acesso acesso, RecebimentoAntecipadoRequest req, CancellationToken ct);
    /// <summary>Venda de balcão que segue o fluxo já paga: o dinheiro entra no livro no ato, como adiantamento.</summary>
    Task RegistrarAdiantamentoDoBalcao(Guid loja, int usuario, int pedidoId, string forma, decimal total, DateOnly hoje, CancellationToken ct);
    // Aprovação do fechamento pelo gerente (CaixaService.Aprovacao.cs).
    Task<ConfigDoCaixa> Config(Guid loja, CancellationToken ct);
    Task<ConfigDoCaixa> SalvarConfig(Guid loja, int usuario, SalvarConfigDoCaixaRequest req, CancellationToken ct);
    Task<IReadOnlyList<FechamentoAguardando>> Aguardando(Guid loja, CancellationToken ct);
    Task<CaixaDoDia> DecidirFechamento(Guid loja, int usuario, GestaoPapeis.Acesso acesso, DateOnly dia, DecisaoDoFechamentoRequest req, CancellationToken ct);
    // Abrir de novo depois de fechar: novo turno ou reabrir o mesmo (CaixaService.Turnos.cs).
    Task<OperacaoDoCaixa> Operacao(Guid loja, CancellationToken ct, GestaoPapeis.Acesso? acesso = null);
    /// <summary>Recusa venda nova se o caixa do dia não está aberto, espera o gerente ou é de um expediente que já passou.</summary>
    async Task ExigirVendaNova(Guid loja, DateOnly dia, CancellationToken ct)
    {
        await ExigirNaoAtrasado(loja, ct);
        if (dia != await Hoje(loja, ct)) throw new GestaoException("CAMPO_INVALIDO", "O caixa registra só o dia de hoje.", 422);
        var (aberto, aguardando) = await SituacaoDoDia(loja, dia, ct);
        CaixaRegras.ExigirCaixaParaVender(aberto, aguardando);
    }
    Task<CaixaDoDia> NovoTurno(Guid loja, int usuario, GestaoPapeis.Acesso acesso, NovoTurnoRequest req, CancellationToken ct);
    Task<CaixaDoDia> Reabrir(Guid loja, int usuario, GestaoPapeis.Acesso acesso, ReabrirCaixaRequest req, CancellationToken ct);
}

public sealed partial class CaixaService(NpgsqlDataSource dataSource, IAcontecimentosService livro, TimeProvider? relogio = null,
    IEquipeService? equipe = null, IChegadaService? chegadas = null, IHorarioOperacaoRepository? horarios = null,
    Microsoft.Extensions.Logging.ILogger<CaixaService>? logger = null) : ICaixaService
{
    public const string LojaFechada = "LOJA_FECHADA";

    /// <summary>
    /// Estado operacional oficial da loja (o mesmo de Configurações > Operação: horário, abertura manual e pausa). Sem o repositório
    /// (testes que não tratam disso) não há o que consultar e a regra não se aplica.
    /// </summary>
    private async Task<StoreOperationDto?> EstadoDaLoja(Guid loja, CancellationToken ct) =>
        horarios is null ? null : await horarios.ObterEstadoAsync(loja, ct);

    /// <summary>
    /// Caixa nenhum abre (primeira abertura, novo turno ou reabertura) com a loja fechada operacionalmente. Vale no servidor: a tela só
    /// orienta. Consulta e procedimentos administrativos (fechar, aprovar, corrigir) não passam por aqui.
    /// </summary>
    private async Task ExigirLojaAberta(Guid loja, CancellationToken ct)
    {
        var estado = await EstadoDaLoja(loja, ct);
        if (estado is null || estado.AbertoAgora) return;
        throw new GestaoException(LojaFechada, CaixaRegras.MensagemLojaFechada(estado.MotivoFechada, estado.ProximaAbertura), 409);
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;

    public const string TipoAbertura = "abertura_caixa", TipoSangria = "sangria", TipoSuprimento = "suprimento",
        TipoPagamento = "pagamento_dinheiro", TipoDevolucao = "devolucao_venda", TipoFechamento = "fechamento_caixa",
        TipoRecolhimento = "recolhimento", TipoAjusteFechamento = "ajuste_fechamento_caixa";

    private sealed record Contas(Guid Gaveta, Guid Cofre);

    private sealed class DiaRow
    {
        public DateTime Dia { get; set; }
        public decimal Fundo { get; set; }
        public int AbertoPor { get; set; }
        public DateTime AbertoEm { get; set; }
        public int? FechadoPor { get; set; }
        public DateTime? FechadoEm { get; set; }
        public Guid? FechamentoId { get; set; }
        public decimal? Esperado { get; set; }
        public decimal? Contado { get; set; }
        public string? Maquininha { get; set; }
        public string? MaquininhaEsperado { get; set; }
        public string? Justificativa { get; set; }
        public decimal? Fica { get; set; }
        public decimal? Cofre { get; set; }
        public string? AbertoPorNome { get; set; }
        public string? FechadoPorNome { get; set; }
        public DateTime? EnvioEm { get; set; }
        public int? EnvioPor { get; set; }
        public string? Envio { get; set; }
        public string? EnvioPorNome { get; set; }
        public DateTime? DevolvidoEm { get; set; }
        public int? DevolvidoPor { get; set; }
        public string? DevolucaoMotivo { get; set; }
        public string? DevolvidoPorNome { get; set; }
        public string? AprovadoPorNome { get; set; }
        public int Versao { get; set; }
        public int Turno { get; set; } = 1;
        public DateTime? CicloDesde { get; set; }
        public Guid? RecolhimentoId { get; set; }
        public int? AprovadoPor { get; set; }
        public DateTime? AprovadoEm { get; set; }
        public string? ConferenciaDigital { get; set; }
        /// <summary>Último fechamento de um dia anterior a este (o caixa que passou da meia-noite empurra o começo da janela).</summary>
        public DateTime? FechadoAntes { get; set; }
    }

    private const string ColunasDia = @"dia, fundo, aberto_por, aberto_em, fechado_por, fechado_em, fechamento_id, esperado, contado,
       maquininha::text AS maquininha, maquininha_esperado::text AS maquininha_esperado, justificativa, fica, cofre,
       (SELECT u.nome::text FROM usuario u WHERE u.id = aberto_por) AS aberto_por_nome,
       (SELECT u.nome::text FROM usuario u WHERE u.id = fechado_por) AS fechado_por_nome,
       envio_em, envio_por, envio::text AS envio, (SELECT u.nome::text FROM usuario u WHERE u.id = envio_por) AS envio_por_nome,
       devolvido_em, devolvido_por, devolucao_motivo, (SELECT u.nome::text FROM usuario u WHERE u.id = devolvido_por) AS devolvido_por_nome,
       (SELECT u.nome::text FROM usuario u WHERE u.id = aprovado_por) AS aprovado_por_nome,
       versao, turno, ciclo_desde, recolhimento_id, aprovado_por, aprovado_em, conferencia_digital::text AS conferencia_digital,
       (SELECT max(x.fechado_em) FROM gestao_caixa_dias x
         WHERE x.estabelecimento_id = gestao_caixa_dias.estabelecimento_id AND x.dia < gestao_caixa_dias.dia) AS fechado_antes";

    /// <summary>
    /// O dia em operação do caixa (o "hoje" de todas as regras do caixa): o dia do caixa aberto (ou esperando o gerente), mesmo depois
    /// da meia-noite ou da virada; sem caixa aberto, o dia pela virada da loja (antes da virada ainda é o dia anterior).
    /// </summary>
    public async Task<DateOnly> Hoje(Guid loja, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        return (await LerBase(c, loja, null, ct)).EmOperacao;
    }

    /// <summary>Roda <paramref name="leitura"/> numa conexão própria do pool: leituras independentes andam juntas em vez de uma atrás da outra.</summary>
    private async Task<T> EmOutraConexao<T>(Func<NpgsqlConnection, Task<T>> leitura, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        return await leitura(c);
    }

    public async Task<CaixaDoDia?> CarregarDia(Guid loja, DateOnly dia, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var b = await LerBase(c, loja, dia, ct);
        if (dia > b.EmOperacao && dia > b.Calendario) return null;
        var row = b.Do(dia);
        // Cada ida ao banco custa a distância até ele (prompts 26 e 30). O que não depende de outra leitura vai junto: no mesmo comando ou,
        // quando é pesado, em outra conexão ao mesmo tempo.
        var contasTarefa = livro.Contas(loja, ct);
        if (row is null)
        {
            var semDia = await contasTarefa;
            return new CaixaDoDia(dia, false, null, null, 0, Array.Empty<LinhaFita>(), Array.Empty<PedidoEmAberto>(), null,
                ContaMaquininha: TemMaquininha(semDia), Avisos: AvisosDoCaixa(loja, semDia, Array.Empty<LinhaFita>(), Array.Empty<string?>()));
        }
        // Pedido em aberto é pendência do dia em operação, aberto ou já fechado (o resumo precisa dizer o que ficou para o próximo turno);
        // dia passado não reconstrói o que estava ativo (o banco guarda só o status atual).
        var emAbertoTarefa = dia == b.EmOperacao
            ? EmOutraConexao(async x => await PedidosEmAbertoQuery.Carregar(x, loja, TemMaquininha(await contasTarefa), ct), ct)
            : Task.FromResult<IReadOnlyList<PedidoEmAberto>>(Array.Empty<PedidoEmAberto>());
        var contas = await ContasDoCaixa(c, loja, null, ct);
        var aberto = row.FechadoEm is null && row.EnvioEm is null;
        var (inicio, fim) = JanelaDoCaixa(row, b.Fuso);
        // Do 2º turno em diante a fita é só do turno (a gaveta); as vendas e o resultado do dia precisam de todos os turnos. O livro é lido
        // uma vez, pela janela maior, e as duas fitas saem da mesma leitura.
        var doDia = row.Turno > 1 ? JanelaDoCaixa(row, b.Fuso, diaTodo: true) : (inicio, fim);
        var livroTarefa = LerLivroDaFita(loja, b.Fuso, contasTarefa, doDia.Item1 < inicio ? doDia.Item1 : inicio, fim, ct);
        var detalhes = await LerDetalhes(c, loja, row, inicio, fim);
        var lido = await livroTarefa;
        var fundo = detalhes.CorrecoesFundo.Count == 0 ? row.Fundo : detalhes.CorrecoesFundo[^1].FundoNovo;
        var fita = Fita(loja, lido, contas.Gaveta, inicio, fim, aberto, detalhes.PendentesPorMovimento, detalhes.PendentesPorLinha);
        var contasDoLivro = await contasTarefa;
        var envio = row.FechadoEm is null && EnvioDe(row) is { } envioDoDia ? envioDoDia with { Contagens = ContagensDoCiclo(row, detalhes) } : null;
        return new CaixaDoDia(dia, aberto, Utc(row.AbertoEm), row.AbertoPor, fundo, fita, await emAbertoTarefa,
            row.FechadoEm is null ? null : Fechamento(row, detalhes), row.AbertoPorNome, row.Fundo, detalhes.CorrecoesFundo, detalhes.Pendentes,
            envio,
            row.FechadoEm is null ? DevolucaoDe(row) : null, row.AprovadoPorNome,
            row.Turno, detalhes.Anteriores, AprovacaoPendente: row.FechadoEm is not null && row.AprovadoEm is null,
            FitaDoDia: row.Turno > 1 ? Fita(loja, lido, contas.Gaveta, doDia.Item1, fim) : null,
            ContaMaquininha: TemMaquininha(contasDoLivro), Avisos: AvisosDoCaixa(loja, contasDoLivro, fita, detalhes.VendasSemConta));
    }

    public async Task<(bool Aberto, bool Aguardando)> SituacaoDoDia(Guid loja, DateOnly dia, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var row = await Dia(c, loja, dia);
        if (row is null || row.FechadoEm is not null) return (false, false);
        var aguardando = EnvioDe(row) is not null;
        return (!aguardando && row.EnvioEm is null, aguardando);
    }

    public async Task<CaixaDoDia> Abrir(Guid loja, int usuario, GestaoPapeis.Acesso acesso, AbrirCaixaRequest req, CancellationToken ct)
    {
        if (req.Fundo < 0 || decimal.Round(req.Fundo, 2) != req.Fundo) throw Invalido("Fundo de troco: zero ou mais, até 2 casas.");
        var hoje = await SoHoje(loja, req.Dia, ct);
        await using (var c = await dataSource.OpenConnectionAsync(ct))
        {
            if (await Dia(c, loja, hoje) is not null) return (await CarregarDia(loja, hoje, ct))!;
            await ExigirLojaAberta(loja, ct);
            // Nenhum caixa abre com fechamento esperando o gerente (enviado ou fechado pelo operador sem aprovação).
            await SemPendencia(c, loja);
            var contas = await ContasDoCaixa(c, loja, usuario, ct);
            // A partir da 6C5 o dinheiro da entrega com motoboy espera o acerto nesta conta (VendaDoPedido usa se existir).
            await GarantirContaMotoboys(c, loja, usuario, ct);
            // Sem conta de maquininha a loja abre do mesmo jeito; Pix/cartão pagos caem em "Maquininha a conciliar" (ver DestinoDoPagamentoDigital).
            await TentarGarantirContaAConciliar(c, loja, usuario, ct);
            var gaveta = await Saldo(loja, contas.Gaveta, ct);
            // Abrir põe a gaveta no fundo de troco: o que falta vem do cofre, o que sobra vai para ele.
            var acerto = CaixaRegras.R2(req.Fundo - gaveta);
            var pedido = new PublicarAcontecimentoRequest
            {
                ChaveIdempotencia = $"caixa:abertura:{hoje:yyyy-MM-dd}", Tipo = TipoAbertura, Modulo = ModuloGestao.Caixa,
                DataFato = _relogio.GetUtcNow(), Descricao = $"Abertura do caixa · fundo R$ {req.Fundo:N2}",
                Origem = new OrigemRef { Tipo = "caixa", Id = hoje.ToString("yyyy-MM-dd") },
                Dados = JsonSerializer.SerializeToElement(new { fundo = req.Fundo, gavetaAntes = gaveta }, Json),
                Lancamentos = acerto == 0 ? new() : Transferencia(acerto > 0 ? contas.Cofre : contas.Gaveta,
                    acerto > 0 ? contas.Gaveta : contas.Cofre, Math.Abs(acerto), hoje, "Acerto do fundo de troco"),
            };
            GestaoPapeis.ValidarPublicacao(acesso, pedido, hoje, hoje);
            await using var tx = await c.BeginTransactionAsync(ct);
            // Duas aberturas ao mesmo tempo (dois aparelhos, refresh, reconexão): uma de cada vez por loja. A segunda vê o que a primeira
            // fez: o mesmo dia devolve o caixa que já abriu; outro dia aberto recusa (nunca dois caixas abertos incompatíveis).
            await c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@chave, 0))", new { chave = $"caixa:{loja}" }, tx);
            var aberto = await c.ExecuteScalarAsync<DateTime?>(
                "SELECT min(dia) FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND fechado_em IS NULL AND dia <> @dia",
                new { loja, dia = hoje.ToDateTime(TimeOnly.MinValue) }, tx);
            if (aberto is { } outro)
                throw new GestaoException("CAIXA_ABERTO_OUTRO_DIA", $"O caixa de {outro:dd/MM} ainda está aberto: feche esse caixa antes de abrir o de {hoje:dd/MM}.", 409);
            if (await c.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND dia = @dia)",
                    new { loja, dia = hoje.ToDateTime(TimeOnly.MinValue) }, tx))
                await tx.RollbackAsync(ct);
            else
            {
                var r = await livro.Publicar(c, tx, loja, usuario, pedido, ct);
                await c.ExecuteAsync(@"
INSERT INTO gestao_caixa_dias (estabelecimento_id, dia, fundo, aberto_por, aberto_em, abertura_id)
VALUES (@loja, @dia, @Fundo, @usuario, @agora, @id) ON CONFLICT DO NOTHING",
                    new { loja, dia = hoje.ToDateTime(TimeOnly.MinValue), req.Fundo, usuario, agora = _relogio.GetUtcNow(), id = r.Id }, tx);
                await tx.CommitAsync(ct);
            }
        }
        return (await CarregarDia(loja, hoje, ct))!;
    }

    public async Task<CaixaDoDia> RegistrarMovimento(Guid loja, int usuario, GestaoPapeis.Acesso acesso, MovimentoCaixaRequest req,
        CancellationToken ct)
    {
        DateOnly hoje;
        Contas contas;
        object horario;
        await using (var c = await dataSource.OpenConnectionAsync(ct))
        {
            var b = await LerBase(c, loja, req.Dia, ct);
            hoje = SoHoje(b, req.Dia);
            if (string.IsNullOrWhiteSpace(req.ChaveIdempotencia)) throw Invalido("Envie a chave de idempotência.");
            // Movimento novo (sangria, suprimento, pagamento, devolução) não entra em Caixa de expediente que já passou.
            RecusarAtrasado(b);
            ExigirAberto(b.Do(hoje));
            contas = await ContasDoCaixa(c, loja, null, ct);
            horario = AuditoriaDoHorario(b, hoje);
        }
        // Uma saída por vez: conferir o saldo e gravar acontecem com a gaveta travada. A resposta é montada já sem a trava.
        await using (await TravarGaveta(loja, ct))
            await GravarMovimento(loja, usuario, acesso, req, hoje, contas, horario, ct);
        return (await CarregarDia(loja, hoje, ct))!;
    }

    private async Task GravarMovimento(Guid loja, int usuario, GestaoPapeis.Acesso acesso, MovimentoCaixaRequest req, DateOnly hoje,
        Contas contas, object horario, CancellationToken ct)
    {
        var motivo = string.IsNullOrWhiteSpace(req.Motivo) ? null : req.Motivo.Trim();
        var chave = req.ChaveIdempotencia!.Trim();
        // Diária e compra pela gaveta tratam o próprio reenvio (podem precisar terminar o que ficou pela metade).
        var quita = req.Tipo == MovimentoCaixa.Pagamento && (req.PessoaId is not null || req.LancamentoId is not null);
        // Com a gaveta travada, as três perguntas vão ao mesmo tempo.
        var saldoTarefa = Saldo(loja, contas.Gaveta, ct);
        var diaTarefa = EmOutraConexao(x => Dia(x, loja, hoje), ct);
        var jaGravado = await ChaveUsada(loja, chave);
        // Reenvio do que já gravou: responde como gravado, sem publicar de novo (o livro veria outro horário e recusaria a chave).
        if (jaGravado && !quita)
        {
            if (!await MesmoMovimento(loja, chave, req, motivo))
                throw new GestaoException("IDEMPOTENCIA_CONFLITO", "Esta chave já foi usada com outro conteúdo.", 409);
            return;
        }
        // De novo com a gaveta travada: o fechamento pode ter terminado enquanto este movimento esperava a vez.
        if (!jaGravado) ExigirAberto(await diaTarefa);
        var gaveta = await saldoTarefa;
        CaixaRegras.ValidarMovimento(req.Tipo, req.Valor, jaGravado ? Math.Max(gaveta, req.Valor) : gaveta);
        var agora = _relogio.GetUtcNow();
        var dados = JsonSerializer.SerializeToElement(new { movimento = req.Tipo, motivo, referencia = req.Referencia, dia = hoje, auditoria = horario }, Json);

        // Devolução ligada a um pedido não passa do que entrou em dinheiro por ele, menos o que já foi devolvido (#88). Só em movimento
        // novo: o reenvio (jaGravado) já respondeu acima, e aqui a soma anterior já incluiria esta devolução.
        if (req.Tipo == MovimentoCaixa.Devolucao && !jaGravado && !string.IsNullOrWhiteSpace(req.Referencia)
            && await DevolvivelDoPedido(loja, hoje, req.Referencia!, ct) is { } limite && req.Valor > limite + 0.004m)
            throw Invalido($"A devolução do pedido #{req.Referencia!.Trim().TrimStart('#')} não pode passar de R$ {limite:N2} (o valor do pedido, menos o que já foi devolvido).");

        if (req.Tipo == MovimentoCaixa.Devolucao && await VendaParaEstornar(loja, hoje, req.Referencia, req.Valor, contas.Gaveta, ct) is { } venda)
        {
            // A venda inteira em dinheiro volta: estorno da venda (a receita sai do dia e o dinheiro sai da gaveta).
            if (!acesso.PodeLancar) throw new GestaoException("SEM_PERMISSAO", "Você não pode registrar no caixa.", 403);
            await livro.Estornar(loja, usuario, venda, new EstornoRequest
            {
                ChaveIdempotencia = req.ChaveIdempotencia.Trim(), Motivo = Cortar($"{PrefixoDaDevolucao}{motivo ?? "pedido devolvido"}", 300),
                ConfirmacaoHumana = true,
            }, ct);
            return;
        }

        if (req.Tipo == MovimentoCaixa.Pagamento && (req.PessoaId is not null || req.LancamentoId is not null))
        {
            // Diária ou compra paga pela gaveta: quita o que já está a pagar (não cria outra despesa) e o dinheiro sai da gaveta.
            if (!acesso.PodeLancar) throw new GestaoException("SEM_PERMISSAO", "Você não pode registrar no caixa.", 403);
            await PagarPelaGaveta(loja, usuario, req, hoje, contas.Gaveta, motivo, ct);
            return;
        }

        var pedido = new PublicarAcontecimentoRequest
        {
            ChaveIdempotencia = req.ChaveIdempotencia.Trim(), Modulo = ModuloGestao.Caixa, DataFato = agora, Dados = dados,
        };
        switch (req.Tipo)
        {
            case MovimentoCaixa.Sangria:
                pedido.Tipo = TipoSangria;
                pedido.Descricao = Cortar($"Sangria · {motivo ?? "cofre"}", 300);
                pedido.Lancamentos = Transferencia(contas.Gaveta, req.ContaId ?? contas.Cofre, req.Valor, hoje, pedido.Descricao);
                break;
            case MovimentoCaixa.Suprimento:
                pedido.Tipo = TipoSuprimento;
                pedido.Descricao = Cortar($"Suprimento · {motivo ?? "reforço de troco"}", 300);
                pedido.Lancamentos = Transferencia(req.ContaId ?? contas.Cofre, contas.Gaveta, req.Valor, hoje, pedido.Descricao);
                break;
            case MovimentoCaixa.Pagamento:
                if (motivo is null) throw Invalido("Diga para quem foi o pagamento.");
                pedido.Tipo = TipoPagamento;
                pedido.Descricao = Cortar($"{motivo} · pago em dinheiro", 300);
                pedido.Lancamentos = new() { Saida(Natureza.Despesa, req.Valor, contas.Gaveta, hoje, "despesas_caixa", pedido.Descricao) };
                break;
            default: // devolução sem venda no livro (ou parcial)
                if (motivo is null) throw Invalido("Diga o motivo da devolução.");
                pedido.Tipo = TipoDevolucao;
                // O pedido fica em dados.referencia (gravado acima): a fita e o extrato ligam a devolução a ele por aí (#89). Não se usa
                // Origem porque o livro só aceita uma origem por acontecimento, e a venda do pedido já a ocupa.
                pedido.Descricao = Cortar($"Devolução · {motivo}" + (req.Referencia is null ? "" : $" · pedido {req.Referencia}"), 300);
                pedido.Lancamentos = new() { Saida(Natureza.Despesa, req.Valor, contas.Gaveta, hoje, "devolucao_de_venda", pedido.Descricao) };
                break;
        }
        GestaoPapeis.ValidarPublicacao(acesso, pedido, hoje, hoje);
        await livro.Publicar(loja, usuario, pedido, ct);
    }

    private async Task<bool> MesmoMovimento(Guid loja, string chave, MovimentoCaixaRequest req, string? motivo)
    {
        await using var c = await dataSource.OpenConnectionAsync();
        return await c.ExecuteScalarAsync<bool>(@"
SELECT EXISTS (SELECT 1 FROM gestao_acontecimentos a
 WHERE a.estabelecimento_id = @loja AND a.chave_idempotencia = @chave
   AND (SELECT max(abs(l.valor)) FROM gestao_lancamentos l WHERE l.estabelecimento_id = a.estabelecimento_id AND l.acontecimento_id = a.id) = @valor
   AND ((a.correcao = 'estorno' AND @tipo = @devolucao)
        OR (a.dados->>'movimento' = @tipo AND a.dados->>'motivo' IS NOT DISTINCT FROM CAST(@motivo AS text)
            AND a.dados->>'referencia' IS NOT DISTINCT FROM CAST(@referencia AS text))))",
            new { loja, chave, valor = req.Valor, tipo = req.Tipo, devolucao = MovimentoCaixa.Devolucao, motivo, referencia = req.Referencia });
    }

    private static string ChaveDaGaveta(Guid loja) => $"caixa-gaveta:{loja}";

    /// <summary>
    /// Trava a gaveta da loja até o retorno ser descartado. Usa chave e conexão próprias porque o livro grava em outras conexões:
    /// com a chave do caixa ("caixa:{loja}") uma delas poderia esperar por esta para sempre.
    /// </summary>
    private async Task<NpgsqlConnection> TravarGaveta(Guid loja, CancellationToken ct)
    {
        var c = await dataSource.OpenConnectionAsync(ct);
        try
        {
            // Descartar a conexão desfaz a transação e solta a trava.
            await c.BeginTransactionAsync(ct);
            await c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@chave, 0))", new { chave = ChaveDaGaveta(loja) });
            return c;
        }
        catch { await c.DisposeAsync(); throw; }
    }

    public async Task<APagarNaGaveta> APagar(Guid loja, CancellationToken ct) =>
        new(equipe is null ? Array.Empty<PessoaAPagar>() : await equipe.APagarPorPessoa(loja, ct), await ComprasAPagar(loja, ct));

    private async Task PagarPelaGaveta(Guid loja, int usuario, MovimentoCaixaRequest req, DateOnly hoje, Guid gaveta, string? motivo,
        CancellationToken ct)
    {
        var chave = req.ChaveIdempotencia!.Trim();
        if (req.PessoaId is { } pessoaId)
        {
            if (equipe is null) throw new GestaoException("NAO_ENCONTRADO", "A Equipe não está disponível.", 404);
            var devido = (await equipe.APagarPorPessoa(loja, ct)).FirstOrDefault(p => p.PessoaId == pessoaId);
            // Nova tentativa com a mesma chave (o primeiro envio pode já ter pago): a Equipe não paga duas vezes.
            if (devido is null && !await ChaveUsada(loja, chave)) throw Invalido("Esta pessoa não tem nada a receber.");
            if (devido is not null && req.Valor > devido.APagar) throw Invalido($"{devido.Nome} tem {devido.APagar:N2} a receber: pague até esse valor.");
            await equipe.Pagar(loja, usuario, new PagamentoRequest(chave, pessoaId, gaveta, hoje, req.Valor), ct);
            return;
        }
        var compra = (await ComprasAPagar(loja, ct)).FirstOrDefault(x => x.LancamentoId == req.LancamentoId);
        if (compra is null && !await ChaveUsada(loja, chave)) throw Invalido("Esta compra não está a pagar.");
        if (compra is not null && compra.Valor != req.Valor) throw Invalido($"A compra se paga inteira: {compra.Valor:N2}.");
        await livro.Liquidar(loja, usuario, new LiquidarRequest
        {
            ChaveIdempotencia = chave, LancamentoId = req.LancamentoId!.Value, ContaId = gaveta, DataPagamento = hoje,
            Descricao = Cortar(motivo is null ? null : $"{motivo} · pago em dinheiro", 300),
        }, ct);
    }

    private async Task<bool> ChaveUsada(Guid loja, string chave)
    {
        await using var c = await dataSource.OpenConnectionAsync();
        return await c.ExecuteScalarAsync<bool>(@"SELECT EXISTS (SELECT 1 FROM gestao_acontecimentos WHERE estabelecimento_id = @loja
   AND (chave_idempotencia = @chave OR left(chave_idempotencia, @n) = @prefixo))", new { loja, chave, prefixo = chave + ":", n = chave.Length + 1 });
    }

    /// <summary>Compras a pagar fora do cartão (o cartão vai para a fatura), com o valor líquido, das mais antigas às mais novas.</summary>
    private async Task<IReadOnlyList<CompraAPagar>> ComprasAPagar(Guid loja, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        return (await c.QueryAsync<(Guid Id, Guid AcontecimentoId, string Descricao, decimal Valor, DateTime? Vencimento)>(@"
SELECT s.id, a.id, coalesce(s.descricao, a.descricao),
       s.valor + coalesce((SELECT sum(x.valor) FROM gestao_lancamentos x
                            WHERE x.estabelecimento_id = s.estabelecimento_id AND x.corrige_lancamento_id = s.id), 0),
       s.data_vencimento
  FROM gestao_acontecimentos a
  JOIN gestao_lancamentos_situacao s ON s.estabelecimento_id = a.estabelecimento_id AND s.acontecimento_id = a.id AND s.corrige_lancamento_id IS NULL
 WHERE a.estabelecimento_id = @loja AND a.modulo = 'compras' AND a.corrige_id IS NULL
   AND s.status = 'a_pagar' AND s.natureza = 'despesa' AND s.fatura_mes IS NULL
 ORDER BY s.data_vencimento NULLS LAST, a.data_fato, s.linha
 LIMIT 100", new { loja }))
            .Where(x => x.Valor > 0)
            .Select(x => new CompraAPagar(x.Id, x.AcontecimentoId, x.Descricao, x.Valor, x.Vencimento is { } v ? DateOnly.FromDateTime(v) : null))
            .ToList();
    }

    public async Task<ConferenciaDaContagem> ConferirContagem(Guid loja, int usuario, DateOnly dia, ContagemCaixa contagem, CancellationToken ct)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var b = await LerBase(c, loja, dia, ct);
        var hoje = SoHoje(b, dia);
        var contado = CaixaRegras.TotalContado(contagem);
        var conf = await CalcularConferencia(c, loja, ExigirAberto(b.Do(hoje)), b.Fuso, ct);
        // Às cegas na primeira vez: a pessoa conta primeiro; só depois recebe o esperado. Toda contagem fica gravada (sequência, cega, substituída).
        var (id, sequencia, cega) = await GravarContagem(c, null, loja, hoje, usuario, contagem, contado, conf.Esperado, "conferencia", conf.Digital);
        return Resposta(conf, contado, id, sequencia, cega);
    }

    /// <param name="aoLer">Chamado com a base já lida, antes de fechar (o atraso precisa ser anotado como estava antes do fechamento).</param>
    private async Task<CaixaDoDia> FecharDia(Guid loja, int usuario, GestaoPapeis.Acesso acesso, FecharCaixaRequest req, CancellationToken ct,
        Action<BaseDoCaixa>? aoLer = null)
    {
        await using var c = await dataSource.OpenConnectionAsync(ct);
        // O fechamento também lê o saldo da gaveta e grava: nenhuma saída entra no meio. Descartar a conexão desfaz a transação e solta a trava.
        await using var trava = await dataSource.OpenConnectionAsync(ct);
        await trava.BeginTransactionAsync(ct);
        var b = await LerBase(trava, loja, req.Dia, ct, travar: ChaveDaGaveta(loja));
        aoLer?.Invoke(b);
        var hoje = SoHoje(b, req.Dia);
        var contado = CaixaRegras.TotalContado(req.Contagem);
        var row = ExigirAberto(b.Do(hoje));
        var ultimaTarefa = req.ContagemId is null ? Task.FromResult<ContagemGravada?>(null) : UltimaDoCiclo(trava, null, loja, hoje);
        // Mesma função da contagem: gaveta pelo livro, digital pela fita da janela real do caixa.
        ConferenciaAgora conf;
        try { conf = await CalcularConferencia(c, loja, row, b.Fuso, ct); }
        finally { await ultimaTarefa; }
        if (req.Digital is not null && req.ContagemId is null)
            throw new GestaoException("CONFERENCIA_INCOMPLETA", "Faça a contagem antes de fechar: falta o id da contagem.", 422);
        if (req.ContagemId is { } contagemId) ValidarContagemDoFechamento(await ultimaTarefa, contagemId, contado, conf);
        var esperado = conf.Esperado;
        var diferenca = CaixaRegras.Diferenca(esperado, contado);
        CaixaRegras.ExigirJustificativa(diferenca, req.Justificativa);
        // Vazio nunca é zero; divergente exige justificativa da forma. Cliente antigo (sem "digital") vale o "maquininha" numérico.
        var digital = CaixaRegras.ConferirDigital(conf.Digital, req.Digital, req.Digital is null ? req.Maquininha : null, req.Justificativa);
        var (fica, cofre) = CaixaRegras.Repartir(contado, req.Fica);
        var maqEsperado = FormaCaixa.Maquininha.ToDictionary(f => f, f => conf.Digital[f].Esperado);
        var maquininha = FormaCaixa.Maquininha.ToDictionary(f => f, f => digital[f].Informado ?? 0m);
        var justificativa = diferenca == 0 ? null : Cortar(req.Justificativa!.Trim(), 300);
        // Operador: gaveta fora da tolerância OU qualquer forma digital divergente vai para o gerente. Só a gaveta gera quebra/sobra.
        if (acesso.Papel != GestaoPapeis.Gerente && CaixaRegras.PrecisaDoGerente(diferenca, b.Config.ToleranciaFechamento, digital.Values))
        {
            await Enviar(c, loja, usuario, hoje, req, esperado, contado, diferenca, maquininha, maqEsperado, justificativa, fica, digital,
                b.Config.ToleranciaFechamento, ct);
            return (await CarregarDia(loja, hoje, ct))!;
        }
        // Gerente (ou acima) fecha já aprovado; o fechamento do operador espera o gerente antes de abrir outro caixa.
        return await Concluir(c, loja, usuario, acesso, row, hoje, req.Contagem, contado, esperado, maquininha, maqEsperado, justificativa, fica, cofre,
            fechadoPor: usuario, aprovadoPor: acesso.Papel == GestaoPapeis.Gerente ? usuario : null, hoje, ct, digital);
    }

    /// <summary>Publica o fechamento (e o recolhimento ao cofre) no livro e fecha o dia. <paramref name="publicaComo"/> assina no livro.</summary>
    private async Task<CaixaDoDia> Concluir(NpgsqlConnection c, Guid loja, int publicaComo, GestaoPapeis.Acesso acesso, DiaRow row, DateOnly hoje,
        ContagemCaixa contagem, decimal contado, decimal esperado, IReadOnlyDictionary<string, decimal> maquininha,
        IReadOnlyDictionary<string, decimal> maqEsperado, string? justificativa, decimal fica, decimal cofre, int fechadoPor, int? aprovadoPor,
        DateOnly agora, CancellationToken ct, IReadOnlyDictionary<string, ConferenciaDigitalForma>? digital = null)
    {
        var usuario = publicaComo;
        var contas = await ContasDoCaixa(c, loja, null, ct);
        var diferenca = CaixaRegras.Diferenca(esperado, contado);
        var dia = hoje.ToString("yyyy-MM-dd");
        // Depois de reabrir ou de um novo turno o dia fecha de novo: a versão separa as chaves do livro.
        var sufixo = SufixoDaVersao(row);

        var fechamento = new PublicarAcontecimentoRequest
        {
            ChaveIdempotencia = $"caixa:fechamento:{dia}{sufixo}", Tipo = TipoFechamento, Modulo = ModuloGestao.Caixa, DataFato = _relogio.GetUtcNow(),
            Descricao = diferenca == 0 ? "Fechamento do caixa · bateu" : $"Fechamento do caixa · {(diferenca < 0 ? "faltou" : "sobrou")} R$ {Math.Abs(diferenca):N2}",
            Origem = new OrigemRef { Tipo = "caixa", Id = dia + sufixo },
            Dados = JsonSerializer.SerializeToElement(new
            {
                contagem, esperado, contado, diferenca, justificativa, maquininha, maquininhaEsperado = maqEsperado,
                maquininhaConfere = FormaCaixa.Maquininha.ToDictionary(f => f, f => CaixaRegras.MaquininhaConfere(maquininha[f], maqEsperado[f])),
                fica, cofre, conferenciaDigital = digital,
            }, Json),
            Lancamentos = diferenca switch
            {
                < 0 => new() { Saida(Natureza.Despesa, -diferenca, contas.Gaveta, hoje, "quebra_de_caixa", "Quebra de caixa") },
                > 0 => new() { new LancamentoRequest { Natureza = Natureza.Receita, Valor = diferenca, ContaId = contas.Gaveta, DataPagamento = hoje,
                    Categoria = "sobra_de_caixa", Descricao = "Sobra de caixa" } },
                _ => new(),
            },
        };
        GestaoPapeis.ValidarPublicacao(acesso, fechamento, hoje, agora);
        await using var tx = await c.BeginTransactionAsync(ct);
        // A contagem é de quem contou (o operador, mesmo quando o gerente aprova sem recontar).
        await GravarContagem(c, tx, loja, hoje, fechadoPor, contagem, contado, esperado, "fechamento");
        var f = await livro.Publicar(c, tx, loja, usuario, fechamento, ct);
        Guid? recolhimento = null;
        if (cofre > 0)
            recolhimento = (await livro.Publicar(c, tx, loja, usuario, new PublicarAcontecimentoRequest
            {
                ChaveIdempotencia = $"caixa:recolhimento:{dia}{sufixo}", Tipo = TipoRecolhimento, Modulo = ModuloGestao.Caixa, DataFato = _relogio.GetUtcNow(),
                Descricao = $"Recolhimento ao cofre · R$ {cofre:N2}", Origem = new OrigemRef { Tipo = "caixa", Id = dia + sufixo },
                Lancamentos = Transferencia(contas.Gaveta, contas.Cofre, cofre, hoje, "Recolhimento ao cofre"),
            }, ct)).Id;
        var n = await c.ExecuteAsync(@"
UPDATE gestao_caixa_dias SET fechado_por = @fechadoPor, fechado_em = @agora, fechamento_id = @fechamentoId, recolhimento_id = @recolhimento,
       esperado = @esperado, contado = @contado, maquininha = CAST(@maquininha AS jsonb), maquininha_esperado = CAST(@maqEsperado AS jsonb),
       justificativa = @justificativa, fica = @fica, cofre = @cofre, aprovado_por = @aprovadoPor,
       conferencia_digital = CAST(@conferenciaDigital AS jsonb),
       aprovado_em = CASE WHEN CAST(@aprovadoPor AS integer) IS NULL THEN NULL ELSE @agora END
 WHERE estabelecimento_id = @loja AND dia = @dia AND fechado_em IS NULL", new
        {
            loja, dia = hoje.ToDateTime(TimeOnly.MinValue), fechadoPor, aprovadoPor, agora = _relogio.GetUtcNow(), fechamentoId = f.Id, recolhimento, esperado,
            contado, maquininha = JsonSerializer.Serialize(maquininha), maqEsperado = JsonSerializer.Serialize(maqEsperado), justificativa, fica, cofre,
            conferenciaDigital = digital is null ? null : JsonSerializer.Serialize(digital, Json),
        }, tx);
        if (n == 0) throw new GestaoException("FECHADO", "O caixa de hoje já foi fechado.", 409);
        await tx.CommitAsync(ct);
        return (await CarregarDia(loja, hoje, ct))!;
    }

    public async Task<IReadOnlyList<FechamentoDto>> Fechamentos(Guid loja, DateOnly mes, CancellationToken ct)
    {
        mes = new DateOnly(mes.Year, mes.Month, 1);
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var dias = await c.QueryAsync<DiaRow>($@"SELECT {ColunasDia} FROM gestao_caixa_dias
 WHERE estabelecimento_id = @loja AND fechado_em IS NOT NULL AND dia >= @de AND dia < @ate ORDER BY dia DESC",
            new { loja, de = mes.ToDateTime(TimeOnly.MinValue), ate = mes.AddMonths(1).ToDateTime(TimeOnly.MinValue) });
        // Uma leitura só para o mês: cada fechamento fica com as correções de fundo feitas entre a abertura e o fechamento dele.
        var doMes = await CorrecoesDoFundoNoPeriodo(c, loja, mes, mes.AddMonths(1));
        var lista = new List<FechamentoDto>();
        foreach (var d in dias) lista.Add(await Fechamento(c, loja, d));
        // Turnos que fecharam antes de um novo turno no mesmo dia: continuam sendo fechamentos (só não se ajustam mais).
        lista.AddRange(await TurnosEncerrados(c, loja, mes));
        lista = lista.Select(f => f with { CorrecoesFundo = doMes.Where(x => x.Dia == f.Dia && x.Em <= f.Fechamento && (f.Turno == 1 || x.Em >= f.Abertura)).ToList() }).ToList();
        return lista.OrderByDescending(f => f.Dia).ThenByDescending(f => f.Turno).ToList();
    }

    public async Task<FechamentoDto> AjustarFechamento(Guid loja, int usuario, DateOnly dia, AjustarFechamentoRequest req, CancellationToken ct)
    {
        var motivo = req.Motivo?.Trim();
        if (motivo is null || motivo.Length < 3) throw Invalido("Diga o motivo da correção (mínimo de 3 letras).");
        if (req.ContadoNovo < 0 || decimal.Round(req.ContadoNovo, 2) != req.ContadoNovo) throw Invalido("Valor contado inválido.");
        var chave = string.IsNullOrWhiteSpace(req.ChaveIdempotencia) ? null : req.ChaveIdempotencia.Trim();
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var row = await Dia(c, loja, dia);
        if (row?.FechadoEm is null) throw new GestaoException("NAO_ENCONTRADO", "Não há fechamento neste dia.", 404);
        var contas = await ContasDoCaixa(c, loja, null, ct);
        // Com chave, o id do ajuste sai dela: o reenvio acha o mesmo ajuste. Sem chave (painel antigo), um id novo.
        var ajusteId = chave is null ? Guid.NewGuid() : CaixaRegras.IdDaChave($"ajuste:{loja}:{dia:yyyy-MM-dd}:{chave}");
        var hoje = await Hoje(loja, ct);
        // A recontagem fala do dia do fechamento: entra no Financeiro com a data dele, para a quebra daquele dia já sair corrigida
        // (antes caía no dia do ajuste e o dia do fechamento seguia com a quebra velha). Mês já fechado só aceita correção: aí fica hoje.
        var mesesFechados = await livro.MesesFechados(loja, ct);
        var dataDaRecontagem = CaixaRegras.DataDaRecontagem(dia, hoje, mesesFechados);
        // O fechamento nunca é reescrito: a diferença da recontagem vira mais sobra ou mais quebra, com motivo.
        await using var tx = await c.BeginTransactionAsync(ct);
        // Um ajuste por vez no mesmo dia: o segundo clique espera o primeiro e lê o contado já ajustado.
        await c.ExecuteAsync("SELECT 1 FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND dia = @dia FOR UPDATE",
            new { loja, dia = dia.ToDateTime(TimeOnly.MinValue) }, tx);
        if (chave is not null && await c.QuerySingleOrDefaultAsync<decimal?>(
                "SELECT contado_novo FROM gestao_caixa_ajustes WHERE estabelecimento_id = @loja AND id = @ajusteId", new { loja, ajusteId }, tx) is { } jaGravado)
        {
            if (jaGravado != req.ContadoNovo) throw new GestaoException("IDEMPOTENCIA_CONFLITO", "Esta chave já foi usada com outro ajuste.", 409);
            await tx.CommitAsync(ct);
            return await Fechamento(c, loja, row);
        }
        var ultimo = await c.QuerySingleOrDefaultAsync<decimal?>(
            @"SELECT contado_novo FROM gestao_caixa_ajustes WHERE estabelecimento_id = @loja AND dia = @dia
   AND (CAST(@desde AS timestamptz) IS NULL OR em >= @desde) ORDER BY em DESC, id DESC LIMIT 1",
            new { loja, dia = dia.ToDateTime(TimeOnly.MinValue), desde = row.CicloDesde }, tx);
        var atual = ultimo ?? row.Contado!.Value;
        var delta = CaixaRegras.R2(req.ContadoNovo - atual);
        if (delta == 0) throw Invalido("O valor novo é igual ao atual.");
        // O dinheiro de um caixa já fechado foi para o cofre (o troco que ficou virou o fundo do próximo): a sobra ou a quebra da
        // recontagem entra no cofre. Na gaveta ela mudava o esperado do caixa aberto (de outro dia) sem aparecer na fita dele
        // (teste de 11/12: atrasado de 10/12 esperando R$ 162,50 com a fita em R$ 150 por causa do ajuste de 09/12).
        var r = await livro.Publicar(c, tx, loja, usuario, new PublicarAcontecimentoRequest
        {
            ChaveIdempotencia = $"caixa:ajuste:{dia:yyyy-MM-dd}:{ajusteId}", Tipo = TipoAjusteFechamento, Modulo = ModuloGestao.Caixa,
            DataFato = _relogio.GetUtcNow(), Descricao = Cortar($"Correção do fechamento de {dia:dd/MM}: {motivo}", 300),
            Origem = new OrigemRef { Tipo = "caixa_ajuste", Id = ajusteId.ToString() },
            Dados = JsonSerializer.SerializeToElement(new { dia, contadoAnterior = atual, contadoNovo = req.ContadoNovo, motivo }, Json),
            Lancamentos = new()
            {
                delta < 0
                    ? Recontagem(Saida(Natureza.Despesa, -delta, contas.Cofre, dataDaRecontagem, "quebra_de_caixa", "Quebra de caixa (recontagem)"))
                    : Recontagem(new LancamentoRequest { Natureza = Natureza.Receita, Valor = delta, ContaId = contas.Cofre, DataPagamento = dataDaRecontagem,
                        Categoria = "sobra_de_caixa", Descricao = "Sobra de caixa (recontagem)" }),
            },
        }, ct);
        await c.ExecuteAsync(@"
INSERT INTO gestao_caixa_ajustes (id, estabelecimento_id, dia, por, em, contado_anterior, contado_novo, motivo, acontecimento_id)
VALUES (@ajusteId, @loja, @dia, @usuario, @agora, @atual, @ContadoNovo, @motivo, @acontecimento)", new
        {
            ajusteId, loja, dia = dia.ToDateTime(TimeOnly.MinValue), usuario, agora = _relogio.GetUtcNow(), atual, req.ContadoNovo, motivo,
            acontecimento = r.Id,
        }, tx);
        await tx.CommitAsync(ct);
        return await Fechamento(c, loja, row);
    }

    // ---------------------------------------------------------------- apoio

    /// <summary>O que a fita precisa do banco. Lido uma vez, serve para mais de uma fita (a do turno e a do dia inteiro).</summary>
    private sealed record LivroDaFita(TimeZoneInfo Fuso, IReadOnlyList<AcontecimentoDto> Acontecimentos, IReadOnlyDictionary<Guid, AcontecimentoDto> PorId,
        IReadOnlyList<ContaDto> Contas, IReadOnlyDictionary<Guid, int> PedidoDoLancamento, IReadOnlyDictionary<Guid, string> SentidoDoLancamento,
        IReadOnlyDictionary<string, (string Anterior, string Nova)> Trocas, IReadOnlySet<Guid> DeAcerto, IReadOnlyDictionary<Guid, string?> QuemCorrigiuOFundo);

    /// <param name="inicio">Início da janela do caixa (ver JanelaDoCaixa).</param>
    /// <param name="fim">Fechamento do caixa; aberto, sem fim (a madrugada do dia seguinte ainda é dele).</param>
    private async Task<LivroDaFita> LerLivroDaFita(Guid loja, TimeZoneInfo fuso, Task<IReadOnlyList<ContaDto>> contas, DateTimeOffset inicio,
        DateTimeOffset? fim, CancellationToken ct)
    {
        // A janela real do caixa: de `inicio` até `fim` (aberto, até agora), sem o limite de 500 da linha do tempo (a lista é paginada).
        // O caixa que passa da meia-noite continua sendo do dia em que abriu.
        var acontecimentos = await livro.Janela(loja, inicio, fim ?? _relogio.GetUtcNow(), ct);
        // O estorno/ajuste pode estar na janela e a venda original fora dela (venda de ontem estornada hoje): busca o original.
        var porId = acontecimentos.ToDictionary(a => a.Id);
        var fora = acontecimentos.Select(a => a.CorrigeId).OfType<Guid>().Where(id => !porId.ContainsKey(id)).Distinct().ToArray();
        var foraTarefa = Task.WhenAll(fora.Select(id => livro.Obter(loja, id, ct)));
        var ids = porId.Keys.Concat(fora).ToArray();
        var pedidos = new Dictionary<Guid, int>();
        var sentidos = new Dictionary<Guid, string>();
        // Formas trocadas (Pix ↔ cartão), por linha; vale a última aprovada.
        var trocas = new Dictionary<string, (string Anterior, string Nova)>();
        var quemCorrigiuOFundo = new Dictionary<Guid, string?>();
        // O que veio de acerto de motoboy (dinheiro, Pix ou cartão) não se desfaz pela fita.
        var deAcerto = new HashSet<Guid>();
        if (ids.Length > 0)
        {
            await using var c = await dataSource.OpenConnectionAsync(ct);
            var temAcerto = await Existe(c, null, "gestao_caixa_acerto_itens");
            await using var r = await c.QueryMultipleAsync(new CommandDefinition(@"
SELECT l.id, l.sentido, CASE WHEN a.tipo = 'venda' AND a.origem_tipo = 'pedido' AND a.origem_id ~ '^[0-9]+$' THEN a.origem_id::text END
  FROM gestao_lancamentos l
  JOIN gestao_acontecimentos a ON a.estabelecimento_id = l.estabelecimento_id AND a.id = l.acontecimento_id
 WHERE l.estabelecimento_id = @loja AND l.id = ANY(@lancamentos);
SELECT linha, forma_anterior, forma_nova FROM gestao_caixa_solicitacoes
 WHERE estabelecimento_id = @loja AND tipo = 'trocar_forma' AND status = 'aprovada' AND acontecimento_id = ANY(@ids) ORDER BY decidido_em, id;
SELECT a.acontecimento_id, u.nome::text FROM gestao_caixa_fundo_ajustes a LEFT JOIN usuario u ON u.id = a.por
 WHERE a.estabelecimento_id = @loja AND a.acontecimento_id = ANY(@ids);" + (temAcerto ? "\n" + SqlDeAcerto : ""),
                new { loja, ids, lancamentos = acontecimentos.SelectMany(a => a.Liquidacoes).Select(q => q.LancamentoId).Distinct().ToArray() },
                cancellationToken: ct));
            foreach (var (id, sentido, pedido) in await r.ReadAsync<(Guid, string, string?)>())
            {
                sentidos[id] = sentido;
                if (pedido is not null) pedidos[id] = int.Parse(pedido);
            }
            foreach (var (linha, anterior, nova) in await r.ReadAsync<(string, string, string)>()) trocas[linha] = (anterior, nova);
            foreach (var (id, nome) in await r.ReadAsync<(Guid, string?)>()) quemCorrigiuOFundo[id] = nome;
            if (temAcerto) deAcerto = (await r.ReadAsync<Guid>()).ToHashSet();
        }
        foreach (var original in await foraTarefa)
            if (original is not null) porId[original.Id] = original;
        return new LivroDaFita(fuso, acontecimentos, porId, await contas, pedidos, sentidos, trocas, deAcerto, quemCorrigiuOFundo);
    }

    /// <summary>Fita do dia a partir do livro: abertura, vendas (todas as formas) e o que mexeu na gaveta entre <paramref name="inicio"/> e <paramref name="fim"/>.</summary>
    private IReadOnlyList<LinhaFita> Fita(Guid loja, LivroDaFita lido, Guid gaveta, DateTimeOffset inicio, DateTimeOffset? fim,
        bool diaAberto = false, IReadOnlyDictionary<Guid, Guid>? pendentes = null, IReadOnlyDictionary<string, Guid>? trocasPendentes = null)
    {
        LinhaFita Marca(LinhaFita l, AcontecimentoDto a)
        {
            var estornada = a.CorrigidoPor.Count > 0;
            var pendente = pendentes is not null && pendentes.TryGetValue(a.Id, out var s) ? s : (Guid?)null;
            var troca = trocasPendentes is not null && trocasPendentes.TryGetValue(l.Id, out var t) ? t : (Guid?)null;
            return l with { Estornada = estornada, SolicitacaoPendente = pendente ?? troca,
                Corrigivel = diaAberto && !estornada && pendente is null && troca is null && !lido.DeAcerto.Contains(a.Id) && Estornavel(a, gaveta) };
        }
        var (fuso, porId, trocas, contasDoLivro, pedidoDoLancamento) = (lido.Fuso, lido.PorId, lido.Trocas, lido.Contas, lido.PedidoDoLancamento);
        var acontecimentos = lido.Acontecimentos.Where(a => a.DataFato >= inicio && (fim is null || a.DataFato <= fim)).ToList();
        // Linha em Pix ou cartão da maquininha: aplica a troca e diz se dá para trocar de novo.
        LinhaFita Digital(LinhaFita l, AcontecimentoDto a)
        {
            if (l.Destino != FormaDestino.Maquininha || l.Canal == CanalDaLinha.Online) return l;
            if (trocas.TryGetValue(l.Id, out var t)) l = l with { Forma = t.Nova, FormaAnterior = t.Anterior, Pendencia = null };
            var troca = trocasPendentes is not null && trocasPendentes.TryGetValue(l.Id, out var s) ? s : (Guid?)null;
            var livre = a.CorrigidoPor.Count == 0 && l.SolicitacaoPendente is null && troca is null;
            return l with { Estornada = a.CorrigidoPor.Count > 0, SolicitacaoPendente = l.SolicitacaoPendente ?? troca,
                PodeTrocarForma = diaAberto && livre };
        }
        // A linha negativa de um estorno sai na mesma forma (já trocada) da linha que ela desfaz.
        string FormaTrocada(string linhaOriginal, string forma) => trocas.TryGetValue(linhaOriginal, out var t) ? t.Nova : forma;
        string LinhaDoLancamento(AcontecimentoDto original, LancamentoDto correcao) =>
            $"{original.Id}:{original.Lancamentos.FirstOrDefault(x => x.Id == correcao.CorrigeLancamentoId)?.Linha}";
        var motoboys = contasDoLivro.Where(k => k.Tipo == TipoConta.Recebivel && k.Subtipo == APIBack.GestaoLogica.Vendas.VendaDoPedido.SubtipoMotoboys)
            .Select(k => k.Id).ToHashSet();
        // Para onde foi o dinheiro de cada linha (gaveta física, maquininha, repasse do iFood…) e de que pedido ele veio: o pedido vem do
        // vínculo do livro (origem da venda; para recebimentos, a venda que a liquidação quitou), nunca do texto da descrição.
        var adiantamentos = contasDoLivro.Where(k => k.Tipo == TipoConta.Recebivel && k.Subtipo == APIBack.GestaoLogica.Vendas.VendaDoPedido.SubtipoAdiantamentos)
            .Select(k => k.Id).ToHashSet();
        string DestinoDe(Guid? conta) => conta is not { } k ? "outro" : k == gaveta ? FormaDestino.Gaveta : motoboys.Contains(k) ? FormaDestino.Motoboy
            : adiantamentos.Contains(k) ? FormaDestino.Adiantamento
            : contasDoLivro.FirstOrDefault(x => x.Id == k)?.Subtipo switch { "maquininha" or APIBack.GestaoLogica.Vendas.VendaDoPedido.SubtipoAConciliar => FormaDestino.Maquininha, "ifood" => FormaDestino.Ifood, _ => "outro" };
        static int? PedidoDaOrigem(AcontecimentoDto a) =>
            a.Origem is { Tipo: "pedido" } o && int.TryParse(o.Id, out var id) ? id : null;
        var pedidoDaVenda = porId.Values.Where(a => a.Tipo == "venda").Select(a => (a.Id, Pedido: PedidoDaOrigem(a)))
            .Where(x => x.Pedido.HasValue).ToDictionary(x => x.Id, x => x.Pedido!.Value);
        // Adiantamento do dia: o estorno dele (pedido cancelado) precisa saber de que pedido e de que forma veio.
        var doAdiantamento = porId.Values.Where(a => a.Tipo == APIBack.GestaoLogica.Vendas.VendaDoPedido.TipoAdiantamento)
            .ToDictionary(a => a.Id, a => (Pedido: PedidoDaOrigem(a), Forma: a.Dados.TryGetProperty("forma", out var f) ? f.GetString() ?? FormaCaixa.Dinheiro : FormaCaixa.Dinheiro));
        // Venda cuja linha na maquininha ainda é "a receber" com o motoboy na rua: conta no esperado, mas a lista marca "com motoboy".
        static bool ComMotoboy(AcontecimentoDto venda, LancamentoDto l) =>
            l.Status == StatusLancamento.AReceber && venda.Dados.TryGetProperty("motoboyId", out var m) && m.ValueKind == JsonValueKind.Number;
        // Online = pago por link, integração ou Pix do chat (a venda grava dados.canal); nunca entra no esperado da maquininha física.
        static string CanalDa(JsonElement dados) =>
            dados.ValueKind == JsonValueKind.Object && dados.TryGetProperty("canal", out var c) && c.ValueKind == JsonValueKind.String && c.GetString() == CanalDaLinha.Online
                ? CanalDaLinha.Online : CanalDaLinha.Maquininha;
        // A forma do recebimento (6C5) vem de Dados.forma; o texto no fim da descrição fica só de reserva (recebimento antigo).
        static string? FormaDoRecebimento(AcontecimentoDto a) =>
            a.Dados.ValueKind == JsonValueKind.Object && a.Dados.TryGetProperty("forma", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString()
            : a.Descricao.Contains(" recebido no caixa · ") ? a.Descricao[(a.Descricao.LastIndexOf('·') + 1)..].Trim() : null;
        static (string? Forma, List<(string? Forma, decimal Valor)> Partes) FormaEPartes(AcontecimentoDto venda)
        {
            var forma = venda.Dados.TryGetProperty("forma", out var fx) && fx.ValueKind == JsonValueKind.String ? fx.GetString() : null;
            var partes = venda.Dados.TryGetProperty("pagamentos", out var pg) && pg.ValueKind == JsonValueKind.Array
                ? pg.EnumerateArray().Select(x => (Forma: x.TryGetProperty("forma", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null,
                    Valor: x.TryGetProperty("valor", out var v) && v.TryGetDecimal(out var d) ? d : 0m)).ToList()
                : new List<(string? Forma, decimal Valor)>();
            return (forma, partes);
        }
        string FormaDigital(string destino, string? principal, List<(string? Forma, decimal Valor)> partes, decimal valor, string descricao)
        {
            var f = CaixaRegras.FormaDaLinha(destino, principal, partes, valor);
            if (f == FormaCaixa.Outro) { logger?.LogWarning("Caixa {Loja}: linha digital sem forma conhecida ({Descricao}); fica fora da conferência.", loja, descricao); }
            return f;
        }
        // Fechamento, recolhimento e ajuste não entram na fita; o estorno deles (caixa reaberto) também não.
        var doFechamento = acontecimentos.Where(a => a.Tipo is TipoFechamento or TipoRecolhimento or TipoAjusteFechamento).Select(a => a.Id).ToHashSet();
        var fita = new List<LinhaFita>();
        foreach (var a in acontecimentos.OrderBy(a => a.DataFato).ThenBy(a => a.RegistradoEm))
        {
            if (a.CorrigeId is { } corrigido && doFechamento.Contains(corrigido)) continue;
            var hora = TimeZoneInfo.ConvertTime(a.DataFato, fuso).ToString("HH:mm");
            if (a.Tipo == TipoAbertura)
            {
                fita.Add(new LinhaFita(a.Id.ToString(), hora, "abre", "Abertura · fundo de troco", FormaCaixa.Dinheiro,
                    a.Dados.TryGetProperty("fundo", out var fundo) ? fundo.GetDecimal() : 0));
                continue;
            }
            if (a.Tipo is TipoFechamento or TipoRecolhimento or TipoAjusteFechamento) continue;
            // A abertura fica como foi; a correção do fundo entra como linha própria, só com a diferença que a gaveta recebeu ou devolveu.
            if (a.Tipo == TipoCorrecaoFundo)
            {
                var quem = lido.QuemCorrigiuOFundo.GetValueOrDefault(a.Id);
                var motivo = a.Dados.GetProperty("motivo").GetString();
                var texto = $"Correção do fundo · R$ {a.Dados.GetProperty("fundoAnterior").GetDecimal():N2} → R$ {a.Dados.GetProperty("fundoNovo").GetDecimal():N2}"
                    + (string.IsNullOrWhiteSpace(quem) ? "" : $" · por {quem}") + $" · {motivo}";
                foreach (var l in a.Lancamentos.Where(l => l.ContaId == gaveta))
                    fita.Add(new LinhaFita($"{a.Id}:{l.Linha}", hora, "corr", texto, FormaCaixa.Dinheiro,
                        l.Sentido == Sentido.Entrada ? l.Valor : -l.Valor, Destino: FormaDestino.Gaveta, DoFundo: true));
                continue;
            }
            if (a.Tipo == "venda")
            {
                var (forma, partes) = FormaEPartes(a);
                var canal = CanalDa(a.Dados);
                // Dinheiro com o motoboy (6C5) ou sem conta ainda não passou pelo caixa: entra na fita quando for recebido (liquidação).
                foreach (var l in a.Lancamentos.Where(l => l.Natureza == Natureza.Receita && l.ContaId is { } k && !motoboys.Contains(k)))
                {
                    var destino = DestinoDe(l.ContaId);
                    var digital = destino == FormaDestino.Maquininha;
                    var formaDaLinha = digital ? FormaDigital(destino, forma, partes, l.Valor, a.Descricao) : CaixaRegras.FormaDaLinha(destino, forma, partes, l.Valor);
                    fita.Add(Digital(new LinhaFita($"{a.Id}:{l.Linha}", hora, "venda", a.Descricao, formaDaLinha, l.Valor, PedidoId: PedidoDaOrigem(a),
                        Destino: destino, Canal: digital ? canal : null, ComMotoboy: digital && ComMotoboy(a, l),
                        Pendencia: formaDaLinha == FormaCaixa.Outro ? "forma_desconhecida" : null), a));
                }
                continue;
            }
            // Pago antes da entrega: o dinheiro entrou, mas não é venda. A venda aparece na conclusão, com o destino "adiantamento".
            if (a.Tipo == APIBack.GestaoLogica.Vendas.VendaDoPedido.TipoAdiantamento)
            {
                foreach (var l in a.Lancamentos.Where(l => l.Sentido == Sentido.Entrada))
                    fita.Add(Digital(Marca(new LinhaFita($"{a.Id}:{l.Linha}", hora, "adiant", a.Descricao, doAdiantamento[a.Id].Forma, l.Valor,
                        PedidoId: doAdiantamento[a.Id].Pedido, Destino: DestinoDe(l.ContaId)), a), a));
                continue;
            }
            if (a.Correcao == Correcao.Estorno && a.CorrigeId is { } adiantado && doAdiantamento.TryGetValue(adiantado, out var origem))
            {
                foreach (var l in a.Lancamentos.Where(l => l.Sentido == Sentido.Entrada))
                    fita.Add(Marca(new LinhaFita($"{a.Id}:{l.Linha}", hora, "canc", a.Descricao,
                        FormaTrocada(LinhaDoLancamento(porId[adiantado], l), origem.Forma), l.Valor,
                        PedidoId: origem.Pedido, Destino: DestinoDe(l.ContaId)), a));
                continue;
            }
            // Recebimento no caixa (6C5) em Pix ou cartão: vai para a maquininha; a forma está no fim da descrição.
            if (a.Tipo == "pagamento" && FormaDoRecebimento(a) is { } formaRecebida && a.Descricao.Contains(" recebido no caixa · ") && a.Liquidacoes.All(q => q.ContaId != gaveta))
            {
                if (FormaCaixa.Maquininha.Contains(formaRecebida))
                    foreach (var q in a.Liquidacoes.Where(q => q.CorrigeLiquidacaoId is null))
                    {
                        var linha = Digital(new LinhaFita($"{a.Id}:q:{q.Id}", hora, "venda", a.Descricao, formaRecebida, q.Valor,
                            PedidoId: pedidoDoLancamento.TryGetValue(q.LancamentoId, out var pm) ? pm : null, Destino: DestinoDe(q.ContaId),
                            Canal: CanalDaLinha.Maquininha), a);
                        fita.Add(Marca(linha, a) with { PodeTrocarForma = linha.PodeTrocarForma && pendentes?.ContainsKey(a.Id) != true });
                    }
                continue;
            }
            // Estorno/ajuste de venda ou de recebimento que caiu na maquininha: linha negativa na mesma forma, para o esperado descontar.
            if ((a.Correcao is Correcao.Estorno or Correcao.Ajuste) && a.CorrigeId is { } alvoId && porId.TryGetValue(alvoId, out var alvoOriginal))
            {
                var tipoCorr = a.Correcao == Correcao.Estorno ? "canc" : "corr";
                if (alvoOriginal.Tipo == "venda")
                {
                    var (formaV, partesV) = FormaEPartes(alvoOriginal);
                    var canalV = CanalDa(alvoOriginal.Dados);
                    foreach (var l in a.Lancamentos.Where(l => l.Natureza == Natureza.Receita && l.ContaId is { } k && DestinoDe(k) == FormaDestino.Maquininha))
                    {
                        var fv = FormaTrocada(LinhaDoLancamento(alvoOriginal, l),
                            FormaDigital(FormaDestino.Maquininha, formaV, partesV, Math.Abs(l.Valor), a.Descricao));
                        fita.Add(new LinhaFita($"{a.Id}:{l.Linha}", hora, tipoCorr, a.Descricao, fv, l.Valor, PedidoId: PedidoDaOrigem(alvoOriginal),
                            Destino: FormaDestino.Maquininha, Canal: canalV, Pendencia: fv == FormaCaixa.Outro ? "forma_desconhecida" : null,
                            CorrigeVendaId: LinhaDoLancamento(alvoOriginal, l)));
                    }
                }
                else if (alvoOriginal.Tipo == "pagamento" && FormaDoRecebimento(alvoOriginal) is { } formaP && FormaCaixa.Maquininha.Contains(formaP))
                {
                    foreach (var q in a.Liquidacoes.Where(q => q.CorrigeLiquidacaoId is not null && DestinoDe(q.ContaId) == FormaDestino.Maquininha))
                        fita.Add(new LinhaFita($"{a.Id}:q:{q.Id}", hora, tipoCorr, a.Descricao,
                            FormaTrocada($"{alvoOriginal.Id}:q:{q.CorrigeLiquidacaoId}", formaP), q.Valor,
                            PedidoId: pedidoDoLancamento.TryGetValue(q.LancamentoId, out var pc) ? pc : null, Destino: FormaDestino.Maquininha,
                            Canal: CanalDaLinha.Maquininha,
                            CorrigeVendaId: $"{alvoOriginal.Id}:q:{q.CorrigeLiquidacaoId}"));
                }
            }
            var tipo = a.Tipo switch
            {
                TipoSuprimento => "sup",
                TipoSangria => "sang",
                TipoPagamento => "pag",
                TipoDevolucao => "canc",
                _ when a.Correcao == Correcao.Estorno => "canc",
                _ => a.Lancamentos.Any(l => l.Sentido == Sentido.Entrada) ? "sup" : "pag",
            };
            // Estorno de sangria, suprimento, pagamento ou devolução não é devolução de venda: anula a linha original e sai da conta junto
            // com ela (a gaveta continua somando as duas). Estorno de venda continua sendo devolução.
            var anula = a.Correcao == Correcao.Estorno && a.CorrigeId is { } anulado && porId.TryGetValue(anulado, out var doAnulado)
                ? doAnulado.Tipo switch { TipoSuprimento => "sup", TipoSangria => "sang", TipoPagamento => "pag", TipoDevolucao => "canc", _ => null }
                : null;
            // Estorno/ajuste de uma venda em dinheiro: aponta a venda corrigida (o "Vendido" desconta). Devolução não aponta: o Vendido não muda.
            var vendaCorrigida = a.Correcao is Correcao.Estorno or Correcao.Ajuste && a.CorrigeId is { } corrigida
                && porId.TryGetValue(corrigida, out var daVenda) && daVenda.Tipo == "venda"
                && a.Motivo?.StartsWith(PrefixoDaDevolucao, StringComparison.Ordinal) != true ? daVenda : null;
            foreach (var l in a.Lancamentos.Where(l => l.ContaId == gaveta))
                fita.Add(Marca(new LinhaFita($"{a.Id}:{l.Linha}", hora, tipo, a.Descricao, FormaCaixa.Dinheiro,
                    l.Sentido == Sentido.Entrada ? l.Valor : -l.Valor,
                    // Estorno de venda: o pedido é o da venda estornada. Devolução ligada a um pedido: o pedido vem de dados.referencia (#89).
                    PedidoId: a.Correcao == Correcao.Estorno && a.CorrigeId is { } orig && pedidoDaVenda.TryGetValue(orig, out var pe) ? pe
                        : a.Tipo == TipoDevolucao ? PedidoInformado(a.Dados) : null,
                    Destino: FormaDestino.Gaveta, Anula: anula, AnulaId: anula is null ? null : LinhaDoLancamento(porId[a.CorrigeId!.Value], l),
                    CorrigeVendaId: vendaCorrigida is null ? null : LinhaDoLancamento(vendaCorrigida, l)), a));
            // Algo que estava a pagar (diária, compra) quitado com dinheiro da gaveta: o esperado já conta, a fita mostra.
            foreach (var q in a.Liquidacoes.Where(q => q.ContaId == gaveta))
            {
                var entra = lido.SentidoDoLancamento.GetValueOrDefault(q.LancamentoId) == Sentido.Entrada;
                var valor = entra ? q.Valor : -q.Valor;
                // Receita recebida em dinheiro (acerto do motoboy, venda que estava a receber) é venda na fita, não suprimento.
                // Desfazer a quitação de uma conta paga pela gaveta anula aquele pagamento; desfazer um recebimento continua sendo devolução.
                var anulaPagamento = !entra && q.CorrigeLiquidacaoId is not null;
                fita.Add(Marca(new LinhaFita($"{a.Id}:q:{q.Id}", hora, q.CorrigeLiquidacaoId is null ? (entra ? "venda" : "pag") : "canc", a.Descricao,
                    FormaCaixa.Dinheiro, valor, PedidoId: pedidoDoLancamento.TryGetValue(q.LancamentoId, out var pq) ? pq : null,
                    Destino: FormaDestino.Gaveta, Anula: anulaPagamento ? "pag" : null,
                    AnulaId: anulaPagamento && a.CorrigeId is { } pago ? $"{pago}:q:{q.CorrigeLiquidacaoId}" : null,
                    // Desfazer um recebimento em dinheiro: aponta a linha de venda que ele desfaz.
                    CorrigeVendaId: entra && q.CorrigeLiquidacaoId is not null && a.CorrigeId is { } recebido ? $"{recebido}:q:{q.CorrigeLiquidacaoId}" : null), a));
            }
        }
        return fita;
    }

    /// <summary>Motivo do estorno que a janela de Devolução grava ao devolver o pedido inteiro: distingue a devolução (o Vendido não muda)
    /// de desfazer um recebimento lançado errado (sai do Vendido).</summary>
    internal const string PrefixoDaDevolucao = "Devolução: ";

    /// <summary>A venda do pedido, em dinheiro na gaveta, com o mesmo valor: devolver tudo = estornar a venda.</summary>
    private async Task<Guid?> VendaParaEstornar(Guid loja, DateOnly dia, string? referencia, decimal valor, Guid gaveta, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(referencia)) return null;
        var vendas = await livro.LinhaDoTempo(loja, new PeriodoFiltro { Mes = new DateOnly(dia.Year, dia.Month, 1), Tipo = "venda",
            OrigemTipo = "pedido", OrigemId = referencia.Trim(), Limite = 5 }, ct);
        var venda = vendas.FirstOrDefault(v => v.CorrigeId is null && v.CorrigidoPor.Count == 0);
        if (venda is null) return null;
        var naGaveta = venda.Lancamentos.Where(l => l.Natureza == Natureza.Receita && l.ContaId == gaveta).Sum(l => l.Valor);
        return naGaveta == valor ? venda.Id : null;
    }

    /// <summary>
    /// Quanto de um pedido ainda pode ser devolvido: o valor das vendas ainda válidas (não estornadas por inteiro) do pedido, menos o que
    /// já foi devolvido. Usa a receita da venda (não a conta de destino, que para a venda recebida no caixa fica numa liquidação). Nulo
    /// quando a referência não é um pedido com venda conhecida (não limita, como antes). Usado para recusar devolução acima do pedido (#88).
    /// </summary>
    private async Task<decimal?> DevolvivelDoPedido(Guid loja, DateOnly dia, string referencia, CancellationToken ct)
    {
        if (!int.TryParse(referencia.Trim().TrimStart('#'), out var pedido) || pedido <= 0) return null;
        var vendas = (await livro.LinhaDoTempo(loja, new PeriodoFiltro
        {
            Mes = new DateOnly(dia.Year, dia.Month, 1), OrigemTipo = "pedido", OrigemId = pedido.ToString(), Tipo = "venda", Limite = 50,
        }, ct)).Where(v => v.CorrigeId is null && v.CorrigidoPor.Count == 0).ToList();
        if (vendas.Count == 0) return null;
        var vendido = CaixaRegras.R2(vendas.Sum(v => v.Lancamentos.Where(l => l.Natureza == Natureza.Receita).Sum(l => l.Valor)));
        // Devoluções parciais já lançadas para este pedido, fora as desfeitas. A referência não vira origem no livro (a venda já a ocupa),
        // então soma-se pelos movimentos de devolução cujo dados.referencia aponta o pedido.
        await using var c = await dataSource.OpenConnectionAsync(ct);
        var devolvido = await c.ExecuteScalarAsync<decimal>(@"
SELECT coalesce(sum(abs(l.valor)), 0) FROM gestao_acontecimentos a
  JOIN gestao_lancamentos l ON l.estabelecimento_id = a.estabelecimento_id AND l.acontecimento_id = a.id
 WHERE a.estabelecimento_id = @loja AND a.tipo = @tipo AND a.corrige_id IS NULL
   AND replace(a.dados->>'referencia', '#', '') = @ref
   AND NOT EXISTS (SELECT 1 FROM gestao_acontecimentos e WHERE e.estabelecimento_id = a.estabelecimento_id AND e.corrige_id = a.id AND e.correcao = 'estorno')",
            new { loja, tipo = TipoDevolucao, @ref = pedido.ToString() });
        return CaixaRegras.R2(Math.Max(0m, vendido - CaixaRegras.R2(devolvido)));
    }

    private async Task<FechamentoDto> Fechamento(NpgsqlConnection c, Guid loja, DiaRow d) =>
        Fechamento(d, await LerDetalhes(c, loja, d, null, null));

    private static FechamentoDto Fechamento(DiaRow d, DetalhesDoDia detalhes)
    {
        var dia = DateOnly.FromDateTime(d.Dia);
        var vazio = new Dictionary<string, decimal>();
        return new FechamentoDto(dia.ToString("yyyy-MM-dd"), dia, d.FechadoPor!.Value, Utc(d.AbertoEm), Utc(d.FechadoEm!.Value), d.Esperado!.Value,
            d.Contado!.Value, d.Maquininha is null ? vazio : JsonSerializer.Deserialize<Dictionary<string, decimal>>(d.Maquininha)!,
            d.MaquininhaEsperado is null ? vazio : JsonSerializer.Deserialize<Dictionary<string, decimal>>(d.MaquininhaEsperado)!,
            d.Justificativa, d.Fica ?? 0, d.Cofre ?? 0, detalhes.Ajustes, d.FechadoPorNome, d.Turno,
            ConferenciaDigital: LerConferenciaDigital(d.ConferenciaDigital), Contagens: ContagensDoCiclo(d, detalhes), Desfeitos: detalhes.Desfeitos,
            AbertoPor: d.AbertoPor, AbertoPorNome: d.AbertoPorNome, AprovadoPorNome: d.AprovadoPorNome, CorrecoesFundo: detalhes.CorrecoesFundo);
    }

    /// <summary>O que cerca o dia além da fita, numa ida só.</summary>
    private sealed record DetalhesDoDia(IReadOnlyList<CorrecaoFundoDto> CorrecoesFundo, IReadOnlyDictionary<Guid, Guid> PendentesPorMovimento,
        IReadOnlyDictionary<string, Guid> PendentesPorLinha, int Pendentes, IReadOnlyList<FechamentoAnterior> Anteriores,
        IReadOnlyList<AjusteFechamento> Ajustes, IReadOnlyList<ContagemResumo> Contagens, IReadOnlyList<FechamentoDesfeito> Desfeitos,
        IReadOnlyList<string?> VendasSemConta);

    /// <param name="inicio">Janela do caixa para as vendas sem conta de maquininha; nula, essa parte vem vazia.</param>
    private async Task<DetalhesDoDia> LerDetalhes(NpgsqlConnection c, Guid loja, DiaRow d, DateTimeOffset? inicio, DateTimeOffset? fim)
    {
        var dia = DateOnly.FromDateTime(d.Dia);
        await using var r = await c.QueryMultipleAsync(SqlCorrecoesDoFundo + SqlPendentesPorMovimento + SqlAnteriores + SqlContagensDoDia + SqlDesfeitos + @"
SELECT a.id, a.em, a.por, a.contado_anterior, a.contado_novo, a.motivo, u.nome::text AS por_nome
  FROM gestao_caixa_ajustes a
  LEFT JOIN usuario u ON u.id = a.por
 WHERE a.estabelecimento_id = @loja AND a.dia = @dia AND (CAST(@cicloDesde AS timestamptz) IS NULL OR a.em >= @cicloDesde) ORDER BY a.em, a.id;"
            + (inicio is null ? "" : SqlVendasSemConta),
            new { loja, dia = d.Dia, cicloDesde = d.CicloDesde, turno = d.Turno, destino = DestinoReaberto, inicio, fim = fim ?? _relogio.GetUtcNow() });
        var correcoes = await LerCorrecoesDoFundo(r, dia);
        var pendentes = await LerPendentesPorMovimento(r);
        var anteriores = await LerAnteriores(r);
        var contagens = await LerContagens(r);
        var desfeitos = await LerDesfeitos(r, contagens);
        var ajustes = (await r.ReadAsync<(Guid Id, DateTime Em, int Por, decimal Anterior, decimal Novo, string Motivo, string? PorNome)>())
            .Select(a => new AjusteFechamento(a.Id, Utc(a.Em), a.Por, a.Anterior, a.Novo, a.Motivo, a.PorNome)).ToList();
        var semConta = inicio is null ? new List<string?>() : (await r.ReadAsync<string?>()).ToList();
        return new DetalhesDoDia(correcoes, pendentes.Movimentos, pendentes.Linhas, pendentes.Total, anteriores, ajustes, contagens, desfeitos, semConta);
    }

    /// <summary>Gaveta e cofre da loja, criados na primeira abertura (contas "caixa" do livro, idempotentes pela chave).</summary>
    // As contas da gaveta e do cofre não mudam depois de criadas: uma leitura por requisição (o serviço é por requisição).
    private readonly Dictionary<Guid, Contas> _contas = new();

    private async Task<Contas> ContasDoCaixa(NpgsqlConnection c, Guid loja, int? criarComo, CancellationToken ct)
    {
        lock (_contas) if (_contas.TryGetValue(loja, out var lidas)) return lidas;
        var achadas = await ContasDoCaixaNoBanco(c, loja, criarComo, ct);
        lock (_contas) _contas[loja] = achadas;
        return achadas;
    }

    private async Task<Contas> ContasDoCaixaNoBanco(NpgsqlConnection c, Guid loja, int? criarComo, CancellationToken ct)
    {
        var atual = await c.QuerySingleOrDefaultAsync<(Guid Gaveta, Guid Cofre)>(
            "SELECT conta_gaveta_id, conta_cofre_id FROM gestao_caixas WHERE estabelecimento_id = @loja", new { loja });
        if (atual.Gaveta != Guid.Empty) return new Contas(atual.Gaveta, atual.Cofre);
        if (criarComo is null) throw new GestaoException("SEM_CAIXA", "O caixa desta loja ainda não foi aberto.", 409);
        var gaveta = await livro.CriarConta(loja, criarComo, new ContaRequest { ChaveIdempotencia = "caixa:gaveta", Tipo = TipoConta.Caixa, Nome = "Gaveta do caixa" }, ct);
        var cofre = await livro.CriarConta(loja, criarComo, new ContaRequest { ChaveIdempotencia = "caixa:cofre", Tipo = TipoConta.Caixa, Nome = "Cofre" }, ct);
        await c.ExecuteAsync(@"
INSERT INTO gestao_caixas (estabelecimento_id, conta_gaveta_id, conta_cofre_id) VALUES (@loja, @gaveta, @cofre) ON CONFLICT DO NOTHING",
            new { loja, gaveta = gaveta.Id, cofre = cofre.Id });
        return await ContasDoCaixaNoBanco(c, loja, null, ct);
    }

    private async Task<decimal> Saldo(Guid loja, Guid conta, CancellationToken ct) =>
        (await livro.Contas(loja, ct)).First(x => x.Id == conta).Saldo;

    /// <summary>
    /// De quando até quando o caixa vale: do início do dia (ou do fechamento do caixa anterior, se ele passou da meia-noite) até o
    /// fechamento; no 2º turno em diante, da abertura do turno. Aberto, vale até agora (inclusive depois da meia-noite).
    /// </summary>
    private static (DateTimeOffset Inicio, DateTimeOffset? Fim) JanelaDoCaixa(DiaRow row, TimeZoneInfo fuso, bool diaTodo = false)
    {
        DateTimeOffset? fim = row.FechadoEm is { } f ? Utc(f) : null;
        if (row.Turno > 1 && !diaTodo) return (Utc(row.AbertoEm), fim);
        var meiaNoite = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(row.Dia.Date, DateTimeKind.Unspecified), fuso), TimeSpan.Zero);
        return (row.FechadoAntes is { } a && Utc(a) > meiaNoite ? Utc(a).AddTicks(1) : meiaNoite, fim);
    }

    private static async Task<DiaRow?> Dia(NpgsqlConnection c, Guid loja, DateOnly dia) =>
        await c.QuerySingleOrDefaultAsync<DiaRow>($"SELECT {ColunasDia} FROM gestao_caixa_dias WHERE estabelecimento_id = @loja AND dia = @dia",
            new { loja, dia = dia.ToDateTime(TimeOnly.MinValue) });

    private static async Task DiaAberto(NpgsqlConnection c, Guid loja, DateOnly dia) => ExigirAberto(await Dia(c, loja, dia));

    private static List<LancamentoRequest> Transferencia(Guid de, Guid para, decimal valor, DateOnly dia, string descricao) => new()
    {
        new LancamentoRequest { Natureza = Natureza.Transferencia, Sentido = Sentido.Saida, Valor = valor, ContaId = de, DataPagamento = dia, Descricao = descricao },
        new LancamentoRequest { Natureza = Natureza.Transferencia, Sentido = Sentido.Entrada, Valor = valor, ContaId = para, DataPagamento = dia, Descricao = descricao },
    };

    private static LancamentoRequest Recontagem(LancamentoRequest l)
    {
        l.MesReferencia = AcontecimentoRegras.Mes(l.DataPagamento!.Value);
        return l;
    }

    private static LancamentoRequest Saida(string natureza, decimal valor, Guid conta, DateOnly dia, string categoria, string descricao) =>
        new() { Natureza = natureza, Valor = valor, ContaId = conta, DataPagamento = dia, Categoria = categoria, Descricao = descricao };

    private static DateTimeOffset Utc(DateTime d) => new(DateTime.SpecifyKind(d, DateTimeKind.Utc));

    private static string Cortar(string s, int max) => s.Length <= max ? s : s[..max];

    private static GestaoException Invalido(string m) => new("CAMPO_INVALIDO", m, 422);
}
