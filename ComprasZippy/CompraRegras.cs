using System;
using System.Text.RegularExpressions;
using APIBack.Payments.Assinaturas;
using APIBack.Payments.MercadoPago;

namespace APIBack.ComprasZippy
{
    /// <summary>O que a situação da compra precisa saber, lido de uma vez do banco.</summary>
    public sealed class FatosDaCompra
    {
        public CompraRowZippy C { get; set; } = new();
        public string? LojaNome { get; set; }
        public string? SituacaoLoja { get; set; }
        public bool SenhaPendente { get; set; }
        public string? AssinaturaStatus { get; set; }
        public DateTimeOffset? PeriodoFim { get; set; }
        public DateTimeOffset? CancelamentoEm { get; set; }
        public string? CartaoFinal { get; set; }
        /// <summary>Mensalidade mais antiga em aberto.</summary>
        public Guid? CobrancaAberta { get; set; }
        public DateTimeOffset? CobrancaVence { get; set; }
        public string? CobrancaMeio { get; set; }
        public string? PixCopiaECola { get; set; }
        public string? PixQr { get; set; }
        public DateTimeOffset? PixExpiraEm { get; set; }
    }

    /// <summary>Regras puras da compra: sem banco e sem relógio próprio.</summary>
    public static class CompraRegras
    {
        public const int DiasDeTolerancia = 3;
        public const int DiasDeAviso = 5;
        public const int DiasParaDevolver = 7;
        public static readonly TimeSpan PrazoDaReserva = TimeSpan.FromHours(24);
        public static readonly TimeSpan PrazoDaAnalise = TimeSpan.FromDays(3);
        public static readonly TimeSpan EsperaSemResposta = TimeSpan.FromMinutes(20);
        public static readonly TimeSpan PrazoParaPreparar = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan EsperaPedidosAbertos = TimeSpan.FromHours(6);

        private static readonly Regex Telefone = new(@"^[1-9]\d(9\d{8}|[2-5]\d{7})\z", RegexOptions.CultureInvariant);
        private static readonly Regex EmailOk = new(@"^[^@\s,;<>()""]{1,64}@[^@\s,;<>()""]+\.[^@\s,;<>()""]{2,}\z", RegexOptions.CultureInvariant);

        /// <summary>O relógio único: o dia da compra em São Paulo + os dias de teste, à meia-noite.</summary>
        public static DateTimeOffset FimDoTeste(DateTimeOffset compra, int dias) => FusoComercial.InicioDoDia(FusoComercial.Data(compra).AddDays(dias));

        /// <summary>Último dia para pagar antes de pausar.</summary>
        public static DateOnly UltimoDia(DateTimeOffset vencimento) => FusoComercial.Data(vencimento).AddDays(DiasDeTolerancia);

        public static bool PassouDaTolerancia(DateTimeOffset vencimento, DateTimeOffset agora) => FusoComercial.Data(agora) > UltimoDia(vencimento);

        /// <summary>Dias que faltam para o fim do teste, ou nulo fora dos últimos 5 dias.</summary>
        public static int? DiasParaAvisar(DateTimeOffset testeAte, DateTimeOffset agora)
        {
            var dias = FusoComercial.Data(testeAte).DayNumber - FusoComercial.Data(agora).DayNumber;
            return dias is >= 1 and <= DiasDeAviso ? dias : null;
        }

        public static string Whatsapp(string? v)
        {
            var d = Regex.Replace(v ?? string.Empty, @"\D", string.Empty);
            if (d.Length is 12 or 13 && d.StartsWith("55", StringComparison.Ordinal)) d = d[2..];
            // Celular antigo, sem o nono dígito: o mesmo número não vira duas pessoas.
            if (d.Length == 10 && d[2] is '6' or '7' or '8' or '9') d = d[..2] + "9" + d[2..];
            return Telefone.IsMatch(d) ? d : throw PagamentoException.Invalida("Confira o WhatsApp, com DDD.", "whatsapp");
        }

        public static string Email(string? v)
        {
            var e = (v ?? string.Empty).Trim().ToLowerInvariant();
            return e.Length <= 254 && EmailOk.IsMatch(e) ? e : throw PagamentoException.Invalida("Confira o e-mail.", "email");
        }

        public static string Nome(string? v)
        {
            var n = Regex.Replace(v ?? string.Empty, @"[\s\p{C}]+", " ").Trim();
            return n.Length is >= 2 and <= 120 ? n : throw PagamentoException.Invalida("Informe o nome.", "nome");
        }

        public static string NomeDaLoja(string nome) => $"Loja de {nome.Split(' ')[0]}";

        public static bool JaEntrou(FatosDaCompra f) => f.C.UsuarioExistente ? f.C.ConfirmadaEm != null : !f.SenhaPendente;

        public static SituacaoCompraDto Situacao(FatosDaCompra f, DateTimeOffset agora)
        {
            var c = f.C;
            var cancelada = c.CanceladaEm != null || f.CancelamentoEm != null || f.AssinaturaStatus == StatusAssinatura.Encerrada;
            string estado;
            string? motivo = null;
            DateTimeOffset? validaAte = null;
            PixCompraDto? pix = null;

            switch (c.Fase)
            {
                case FaseCompra.Devolvida:
                    estado = EstadoCompra.Devolvida;
                    break;
                case FaseCompra.Desistida:
                    estado = EstadoCompra.Recusada;
                    motivo = c.Motivo ?? "O prazo desta compra terminou. Escolha a forma de pagamento de novo.";
                    break;
                case FaseCompra.Aceita:
                    estado = agora - (c.AceitaEm ?? agora) < PrazoParaPreparar ? EstadoCompra.Preparando : EstadoCompra.Atencao;
                    break;
                case FaseCompra.Reservada when c.Forma == FormasCompra.Pix:
                    estado = EstadoCompra.AguardandoPix;
                    if (f.PixExpiraEm > agora) pix = new PixCompraDto(f.PixCopiaECola, f.PixQr, f.PixExpiraEm);
                    validaAte = pix?.ExpiraEm;
                    break;
                case FaseCompra.Reservada:
                    var analisando = c.Tentativa == TentativaCartao.EmAnalise && agora - (c.TentativaEm ?? agora) < PrazoDaAnalise
                        || c.Tentativa == TentativaCartao.Incerta && agora - (c.TentativaEm ?? agora) < EsperaSemResposta;
                    estado = analisando ? EstadoCompra.EmAnalise : EstadoCompra.Recusada;
                    if (!analisando) motivo = c.Motivo ?? "Não conseguimos confirmar o cartão. Informe o cartão de novo.";
                    break;
                default:
                    if (c.PausadaEm != null)
                    {
                        estado = EstadoCompra.Pausada;
                        motivo = c.DevolucaoPedidaEm != null ? "A devolução está em andamento." : TextoDaPausa(c.PausaMotivo);
                    }
                    else if (cancelada)
                    {
                        estado = EstadoCompra.CanceladaValendo;
                        validaAte = f.AssinaturaStatus == StatusAssinatura.Ativa ? f.PeriodoFim : c.TesteAte ?? f.PeriodoFim;
                    }
                    else if (Falhou(f, agora))
                    {
                        estado = EstadoCompra.CobrancaFalhou;
                        motivo = "O pagamento não passou. Troque o cartão ou pague com Pix.";
                        validaAte = FusoComercial.InicioDoDia(UltimoDia(f.CobrancaVence!.Value));
                    }
                    else if (!JaEntrou(f)) estado = EstadoCompra.AcessoPronto;
                    else estado = f.AssinaturaStatus == StatusAssinatura.Ativa ? EstadoCompra.Paga : EstadoCompra.EmTeste;
                    break;
            }

            var liberada = c.Fase is FaseCompra.Liberada or FaseCompra.Devolvida;
            // A reserva não mostra a loja: para quem compra ela ainda não existe.
            DateTimeOffset? proxima = !liberada || cancelada || c.Fase == FaseCompra.Devolvida ? null
                : f.CobrancaVence ?? (f.AssinaturaStatus == StatusAssinatura.Ativa ? f.PeriodoFim : null);
            return new SituacaoCompraDto(c.Compra, estado, liberada ? c.EstabelecimentoId : null, liberada ? f.LojaNome : null,
                liberada && JaEntrou(f), c.AcessoEnviadoEm != null, c.TesteAte, proxima, c.Valor, validaAte, f.CartaoFinal, motivo, pix, c.Versao);
        }

        /// <summary>A cobrança venceu sem pagamento, ou o cartão recusou no próprio dia.</summary>
        public static bool Falhou(FatosDaCompra f, DateTimeOffset agora) => f.CobrancaVence is { } v
            && (FusoComercial.Data(agora) > FusoComercial.Data(v)
                || (FusoComercial.Data(agora) == FusoComercial.Data(v) && (f.C.FalhaCobranca == f.CobrancaAberta || f.CobrancaMeio != "cartao_recorrente")));

        public static string TextoDaPausa(string? motivo) => motivo switch
        {
            PausaMotivo.SemPagamento => "Loja pausada por falta de pagamento. Pague a mensalidade e ela volta na hora.",
            PausaMotivo.FimDaAssinatura => "A assinatura terminou. Nada foi apagado: assine de novo para voltar.",
            PausaMotivo.Devolucao => "O valor foi devolvido e a assinatura terminou.",
            PausaMotivo.Contestacao => "O pagamento foi contestado no banco. Fale com a Zippy.",
            PausaMotivo.DemonstracaoVencida => "A demonstração terminou. Nada foi apagado: assine para continuar.",
            _ => "Loja pausada."
        };
    }

    public static class FormasCompra
    {
        public const string Cartao = "cartao";
        public const string Pix = "pix";
    }
}
