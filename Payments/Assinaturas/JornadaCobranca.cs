using System;
using System.Globalization;
using APIBack.Acompanhamento.Implantacao;

namespace APIBack.Payments.Assinaturas
{
    /// <summary>Como uma cobranca aparece no Historico da ficha: "Novembro" para mensalidade, a descricao para as demais; "R$ 279" sem centavos inuteis.</summary>
    public static class JornadaCobranca
    {
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public static string Nome(string tipo, string descricao, DateTimeOffset vencimento)
        {
            if (tipo != TiposCobranca.Ciclo) return descricao;
            var mes = FusoComercial.Data(vencimento).ToDateTime(TimeOnly.MinValue).ToString("MMMM", PtBr);
            return char.ToUpper(mes[0], PtBr) + mes[1..];
        }

        public static string Nome(CobrancaRow c) => Nome(c.Tipo, c.Descricao, c.Vencimento);

        public static string Reais(decimal valor) =>
            "R$ " + (valor == decimal.Truncate(valor) ? valor.ToString("N0", PtBr) : valor.ToString("N2", PtBr));

        public static string? Juntar(params string?[] partes) => JornadaDaLoja.Juntar(partes);
    }
}
