namespace APIBack.DTOs.Gestao;

// Contrato da tela "App do motoboy": zippy-admin/docs/app-motoboy/CONTRATO-API.md. Mudou aqui, muda lá.
// Dado ausente é sempre null: nunca 0, false ou "ok".

public sealed record Bloco<T>(
    string Situacao, string? Motivo, DateTimeOffset? AtualizadoEm, string Fonte, string? ConferidoPor, T? Dados);

public sealed record AppMotoboyResposta(
    Bloco<ResumoApp> Resumo,
    Bloco<FaseApp> Fase,
    Bloco<VersoesApp> Versoes,
    Bloco<ProximaVersaoApp> ProximaVersao,
    Bloco<IReadOnlyList<EventoApp>> Historico,
    Bloco<LojaApp> Loja,
    Bloco<IReadOnlyList<LinkDoApp>> Links,
    Bloco<MotoboysApp> Motoboys,
    Bloco<SaudeApp> Saude,
    Bloco<IReadOnlyList<ServicoApp>> Servicos,
    Bloco<AvisosApp> Avisos,
    Bloco<IReadOnlyList<TravaApp>> Travas);

public sealed record ItemPrecisa(string Id, string Titulo, string Detalhe, string Nivel, string Aba, string? Subaba);
public sealed record Contagem(string Valor, string Nivel);
public sealed record ResumoApp(
    string Estado, string Motivo, IReadOnlyList<ItemPrecisa> PrecisaDeVoce, IReadOnlyDictionary<string, Contagem> ContagemPorAba);

public sealed record FaseApp(int Atual, string ProximoPasso, IReadOnlyDictionary<int, string> DetalhePorPasso);

public sealed record LugarDaVersao(
    string Lugar, string? Versao, DateTimeOffset? Data, string? Commit, string Situacao, string Nivel, string? Risco, string Fonte);
public sealed record MotoboysNaVersao(string Versao, int Quantidade);
public sealed record VersoesApp(
    IReadOnlyList<LugarDaVersao> Lugares, string? VersaoMinima, IReadOnlyList<MotoboysNaVersao>? MotoboysPorVersao);

public sealed record MudancaNoCodigo(DateTimeOffset Data, string Titulo, string Commit, string Tipo);
public sealed record PassoComTexto(string Titulo, string Detalhe, bool Feito);
public sealed record ProximaVersaoApp(
    IReadOnlyList<MudancaNoCodigo> Mudancas, int? ArquivosNaoSalvos, IReadOnlyList<PassoComTexto> AntesDeGerar, string TextoNovidades);

public sealed record EventoApp(DateTimeOffset Data, string Titulo, string? Detalhe, string Tipo, string? Quem);

public sealed record MetaDeTestadores(int Minimo, int[] Ideal);
public sealed record PedidoDeAcesso(string Id, string Nome, string Gmail, DateTimeOffset PedidoEm, string Situacao);
public sealed record LojaApp(
    int? Testadores, MetaDeTestadores Meta, int? DiasSeguidos, DateTimeOffset? DataDoDecimoSegundo, DateTimeOffset? PedidoPossivelEm,
    IReadOnlyList<PassoComTexto> PassosDoDono, IReadOnlyList<PedidoDeAcesso>? Fila, bool ProducaoLiberada);

public sealed record LinkDoApp(string Id, string Titulo, string? Url, bool Disponivel, string? Observacao);

public sealed record ContagensDeMotoboys(int Online, int EmEntrega, int SemSinal, int Parados);
public sealed record MotoboyDoApp(
    string Id, string Nome, string? FotoUrl, string? Loja, string Situacao, DateTimeOffset? UltimoContato, string? Onde,
    string? Versao, string? Aparelho);
public sealed record MotoboysApp(ContagensDeMotoboys Contagens, IReadOnlyList<MotoboyDoApp> Lista);

public sealed record AmostraApp(int Motoboys, int Turnos);
public sealed record TurnoCaido(DateTimeOffset Data, string Motoboy, string Loja, string Detalhe, string? Onde);
public sealed record TurnosCaidos(int Quantidade, IReadOnlyList<TurnoCaido> Ultimos);
public sealed record NotificacoesApp(int Enviadas, int Falharam);
public sealed record GpsAtrasado(int Quantidade, int NaWeb);
public sealed record FalhasDaVersao(string Versao, int? Aparelhos, int? Falhas, int? Turnos);
public sealed record AvaliacoesApp(double Media, int Total);
public sealed record SaudeApp(
    int PeriodoDias, AmostraApp Amostra, bool AmostraPequena, TurnosCaidos TurnosCaidosComPedido, NotificacoesApp Notificacoes,
    GpsAtrasado GpsAtrasado, int? Travamentos, IReadOnlyList<FalhasDaVersao>? FalhasPorVersao, AvaliacoesApp? Avaliacoes);

/// <summary>Só diz se a chave existe. O valor nunca sai do servidor.</summary>
public sealed record AcessoDoServico(string Nome, bool? Existe);
public sealed record ServicoApp(
    string Id, string Nome, string Detalhe, string Nivel, string Situacao, IReadOnlyList<AcessoDoServico> Acesso,
    string? Limite, DateTimeOffset? ConferidoEm);

public sealed record RegraDeAviso(string Id, string Titulo, string Quando, bool Ligado);
public sealed record AvisoEnviado(DateTimeOffset Data, string Titulo, string Detalhe, string Canal, bool Lido);
public sealed record AvisosApp(
    IReadOnlyList<RegraDeAviso> Regras, string Canal, bool WhatsappDisponivel, string? MotivoWhatsapp, IReadOnlyList<AvisoEnviado> Ultimos);

public sealed record LinkDaTrava(string Rotulo, string Url);
public sealed record TravaApp(
    string Id, string Titulo, string Nivel, string Esperado, string Encontrado, string ComoResolver, LinkDaTrava? Link);
