using APIBack.Payments.MercadoPago;

namespace APIBack.Payments.Assinaturas
{
    /// <summary>
    /// Mudar o valor de UMA cobrança (só a Gestão): o preço do plano e as próximas cobranças não mudam.
    /// Regras puras, sem banco.
    /// </summary>
    public static class MudancaDeValor
    {
        public const decimal Maximo = 1_000_000m;

        public static decimal Validar(decimal? valor)
        {
            if (valor is not { } v || v <= 0)
                throw PagamentoException.Invalida("Informe um valor maior que zero. Para zerar, cancele a cobrança.", "valor");
            if (v > Maximo || decimal.Round(v, 2) != v)
                throw PagamentoException.Invalida("Informe um valor com até 2 casas decimais.", "valor");
            return v;
        }

        /// <summary>Por que esta cobrança não pode mudar de valor agora; null quando pode.</summary>
        public static PagamentoException? Impedimento(string status, string? meio, bool cartaoAutomatico, bool linkAberto, bool emAnalise)
        {
            if (status == StatusCobrancaComercial.Paga) return new PagamentoException(PagamentoCodigos.JaPago, 409, "Esta cobrança já foi paga.");
            if (status == StatusCobrancaComercial.Cancelada) return PagamentoException.Estado("Esta cobrança foi cancelada.", status);
            // O Mercado Pago cobraria o valor antigo sozinho.
            if (cartaoAutomatico || meio == "cartao_recorrente")
                return PagamentoException.Estado("Esta mensalidade está no cartão automático da loja. Para mudar o valor, a loja precisa desligar o cartão automático.", status);
            if (status != StatusCobrancaComercial.Aberta || emAnalise)
                return PagamentoException.Estado("Há um pagamento em análise nesta cobrança. Espere a resposta.", status);
            // A InfinitePay não deixa cancelar um link já criado.
            if (linkAberto)
                return PagamentoException.Estado("Esta cobrança tem um link de pagamento aberto, que a InfinitePay não deixa cancelar. O valor não muda enquanto o link valer.", status);
            return null;
        }
    }
}
