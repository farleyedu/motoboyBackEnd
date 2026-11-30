using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using APIBack.Acompanhamento.Dias;

namespace APIBack.Acompanhamento.Resumo
{
    public sealed record DiaVendaDto(DateOnly Data, string Estado, int Pedidos, decimal Vendas, string? Problema);

    /// <summary>Totais do periodo. Variacoes em % (inteiro); nulas quando nao ha base para comparar.</summary>
    public sealed record TotaisResumoDto(int Pedidos, decimal Vendas, decimal? TicketMedio, int PedidosSemana, int? VariacaoSemanaPct, int? VariacaoPeriodoPct);

    /// <summary>DiaSemana: 0 = domingo. Hora local da loja. So vem celula com pedido.</summary>
    public sealed record CelulaMapaDto(int DiaSemana, int Hora, int Pedidos);

    public sealed record ProdutoVendidoDto(Guid? ProdutoId, string Nome, string? Foto, string? Emoji, int Quantidade);

    /// <summary>UltimaVenda nula = nenhuma venda registrada pelo cardapio.</summary>
    public sealed record ProdutoParadoDto(Guid ProdutoId, string Nome, string? Foto, string? Emoji, DateOnly? UltimaVenda);

    /// <summary>Chave: cardapio | whatsapp | horario | mensalidade. Ok nulo = sem dado.</summary>
    public sealed record SinalVitalDto(string Chave, string Rotulo, bool? Ok, string Detalhe);

    /// <summary>Motivo: falha_zippy | nao_abriu | atrasou | sem_motivo_claro. Titulo diz o que se viu; Evidencia, em que dias.</summary>
    public sealed record AlertaResumoDto(string Titulo, string Motivo, string MotivoTexto, string Evidencia);

    public sealed record ContatoLojaDto(string? Nome, string? Telefone);

    /// <summary>Listas nulas = sem fonte neste banco. Nota nula = ainda nao ha avaliacao de cliente gravada.</summary>
    public sealed record ResumoLojaDto(Guid LojaId, int Dias, DateOnly De, DateOnly Ate, IReadOnlyList<DiaVendaDto> PorDia, TotaisResumoDto Totais, decimal? Nota,
        IReadOnlyList<CelulaMapaDto> Mapa, IReadOnlyList<int> Folgas, IReadOnlyList<ProdutoVendidoDto>? MaisVendidos, IReadOnlyList<ProdutoParadoDto>? SemVenda,
        int? SemVendaTotal, IReadOnlyList<SinalVitalDto> Sinais, AlertaResumoDto? Alerta, ContatoLojaDto? Contato);

    /// <summary>Contas puras do resumo da loja operando. Nada aqui inventa: sem base, devolve nulo ou "sem motivo claro".</summary>
    public static class ResumoLojaRegras
    {
        /// <summary>Queda que vira alerta: a ultima semana completa 30% (ou mais) abaixo da media das 3 anteriores.</summary>
        public const int QuedaPct = 30;
        /// <summary>Abaixo disso por semana, a variacao e ruido.</summary>
        public const int MediaMinimaSemana = 5;

        private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
        private static readonly string[] Semana = { "dom", "seg", "ter", "qua", "qui", "sex", "sáb" };

        public static decimal? Ticket(decimal vendas, int pedidos) => pedidos > 0 ? decimal.Round(vendas / pedidos, 2) : null;

        public static int? Variacao(decimal atual, decimal antes) => antes > 0 ? (int)Math.Round((atual - antes) / antes * 100m, MidpointRounding.AwayFromZero) : null;

        /// <summary>
        /// Ultimos 7 dias completos (sem hoje) contra a media semanal dos 21 anteriores. <paramref name="dias"/> cobre ate 28 dias terminando em hoje.
        /// Nulo quando nao ha as tres semanas anteriores com volume.
        /// </summary>
        public static (int Semana, int? VariacaoPct) SemanaContraMedia(IReadOnlyList<DiaOperacaoDto> dias, DateOnly hoje)
        {
            var semana = dias.Where(d => d.Data < hoje && d.Data >= hoje.AddDays(-7)).Sum(d => d.Pedidos);
            var anteriores = dias.Where(d => d.Data < hoje.AddDays(-7) && d.Data >= hoje.AddDays(-28)).ToList();
            var media = anteriores.Sum(d => d.Pedidos) / 3m;
            // 27 dias na consulta padrao (hoje incluso): 20 dos 21 anteriores ja bastam.
            return (semana, anteriores.Count >= 20 && media >= MediaMinimaSemana ? Variacao(semana, media) : null);
        }

        /// <summary>Texto curto do dia-problema, para o grafico. Dia estimado pelos pedidos nao e prova de que a loja nao abriu.</summary>
        public static string? Problema(DiaOperacaoDto d) => d.Estado switch
        {
            EstadosDia.FalhaZippy => "falha nossa no horário",
            EstadosDia.Atrasou => d.MinutosAtraso is { } m ? $"abriu {Duracao(m)} atrasada" : "abriu atrasada",
            EstadosDia.NaoAbriu when !d.Estimado => "não abriu",
            _ => null
        };

        /// <summary>Ha alerta com queda de pedidos, um dia sem abrir, dois atrasos ou falha nossa nos ultimos 7 dias.</summary>
        public static AlertaResumoDto? Alerta(IReadOnlyList<DiaOperacaoDto> dias, DateOnly hoje)
        {
            var recentes = dias.Where(d => d.Data <= hoje && d.Data > hoje.AddDays(-7)).OrderBy(d => d.Data).ToList();
            var falhas = recentes.Where(d => d.Estado == EstadosDia.FalhaZippy).ToList();
            var fechados = recentes.Where(d => d.Estado == EstadosDia.NaoAbriu && !d.Estimado).ToList();
            var atrasos = recentes.Where(d => d.Estado == EstadosDia.Atrasou).ToList();
            var (semana, variacao) = SemanaContraMedia(dias, hoje);
            var caiu = variacao is { } v && v <= -QuedaPct;
            if (!caiu && falhas.Count == 0 && fechados.Count == 0 && atrasos.Count < 2) return null;

            var titulo = caiu ? $"Pedidos caíram {-variacao!.Value}% na semana"
                : falhas.Count > 0 ? "Falha nossa nesta semana"
                : fechados.Count > 0 ? $"Não abriu em {fechados.Count} {(fechados.Count == 1 ? "dia" : "dias")}"
                : $"Abriu atrasada {atrasos.Count} vezes";
            var queda = caiu ? $"{semana} pedidos nos últimos 7 dias. " : "";

            if (falhas.Count > 0)
                return new AlertaResumoDto(titulo, EstadosDia.FalhaZippy, "Falha nossa", $"{queda}Falha da Zippy no horário de {Lista(falhas)}.");
            if (fechados.Count > 0)
            {
                var tambem = atrasos.Count > 0 ? $" E abriu atrasada em {Lista(atrasos)}." : "";
                return new AlertaResumoDto(titulo, EstadosDia.NaoAbriu, "A loja não abriu",
                    $"{queda}Tinha horário e ninguém abriu em {Lista(fechados)}.{tambem} Sem falha nossa registrada.");
            }
            if (atrasos.Count > 0)
            {
                var quando = string.Join(", ", atrasos.Select(d => d.PrimeiraAbertura is { } a ? $"{Nome(d.Data)} às {a:HH'h'mm}" : Nome(d.Data)));
                return new AlertaResumoDto(titulo, EstadosDia.Atrasou, "A loja abriu atrasada", $"{queda}Abriu atrasada em {quando}. Sem falha nossa registrada.");
            }
            return new AlertaResumoDto(titulo, "sem_motivo_claro", "Sem motivo claro",
                $"{queda}Nos últimos 7 dias não há falha nossa nem dia sem abrir registrado.");
        }

        public static SinalVitalDto Cardapio(int itens, int semFoto, DateTimeOffset? mexidoEm, DateTimeOffset agora)
        {
            if (itens == 0) return new("cardapio", "Cardápio vazio", false, "Nenhum item à venda.");
            var partes = new List<string> { $"{itens} {(itens == 1 ? "item" : "itens")} à venda", semFoto == 0 ? "todos com foto" : $"{semFoto} sem foto" };
            if (mexidoEm is { } m)
            {
                var d = Math.Max(0, (int)(agora - m).TotalDays);
                partes.Add(d == 0 ? "mexido hoje" : $"mexido há {d} {(d == 1 ? "dia" : "dias")}");
            }
            return new("cardapio", "Cardápio", true, string.Join(" · ", partes));
        }

        public static SinalVitalDto Horario(IReadOnlyList<DiaOperacaoDto> dias, DateOnly hoje)
        {
            // So dias registrados: o estimado nao sabe a hora em que a loja abriu.
            var contam = dias.Where(d => !d.Estimado && d.Estado is EstadosDia.Operou or EstadosDia.Atrasou or EstadosDia.NaoAbriu).ToList();
            if (contam.Count == 0) return new("horario", "Horário", null, "Sem dias registrados com horário.");
            var naHora = contam.Count(d => d.Estado == EstadosDia.Operou);
            var semana = contam.Where(d => d.Data > hoje.AddDays(-7)).ToList();
            var atrasos = semana.Count(d => d.Estado == EstadosDia.Atrasou);
            var fechados = semana.Count(d => d.Estado == EstadosDia.NaoAbriu);
            var rotulo = fechados > 0 ? $"Não abriu {fechados}×" : atrasos > 0 ? $"Abriu atrasada {atrasos}×" : "Abre no horário";
            return new("horario", rotulo, fechados + atrasos == 0, $"Abriu na hora em {naHora} de {contam.Count} {(contam.Count == 1 ? "dia" : "dias")} com horário (últimos 28 dias).");
        }

        public static SinalVitalDto Mensalidade(string? plano, decimal atrasado, DateOnly? atrasadoDesde, DateOnly? proximo)
        {
            if (atrasado > 0)
                return new("mensalidade", "Mensalidade atrasada", false,
                    $"{atrasado.ToString("C", Pt)} em atraso{(atrasadoDesde is { } d ? $" desde {d:dd/MM}" : "")}.");
            if (proximo is { } p) return new("mensalidade", "Mensalidade em dia", true, $"Próxima cobrança em {p:dd/MM}.");
            return new("mensalidade", "Mensalidade", null, plano == null ? "Sem plano escolhido." : "Sem cobrança marcada.");
        }

        private static string Nome(DateOnly d) => $"{Semana[(int)d.DayOfWeek]} {d:dd/MM}";

        private static string Lista(IReadOnlyList<DiaOperacaoDto> dias)
        {
            var nomes = dias.Select(d => Nome(d.Data)).ToList();
            return nomes.Count == 1 ? nomes[0] : $"{string.Join(", ", nomes.Take(nomes.Count - 1))} e {nomes[^1]}";
        }

        private static string Duracao(int minutos) => minutos >= 60 ? $"{minutos / 60}h{minutos % 60:00}" : $"{minutos} min";
    }
}
