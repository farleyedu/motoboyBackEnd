// ================= ZIPPYGO AUTOMATION SECTION (BEGIN) =================
using System.Linq;

namespace APIBack.Automation.Helpers
{
    public static class TelefoneHelper
    {
        // Celular brasileiro antigo chega do WhatsApp sem o 9o digito (553491480112) e o cadastro costuma ter com ele
        // (5534991480112): e a MESMA pessoa. Esta e a regra unica: numero nacional de 10 digitos (DDD + 8) cujo primeiro
        // digito depois do DDD e 6, 7, 8 ou 9 e celular antigo e ganha o 9. Comecando em 2 a 5 e fixo e fica como esta.
        public static string AdicionarNonoDigito(string nacional)
        {
            if (nacional.Length == 10 && nacional[0] is >= '1' and <= '9' && nacional[2] is >= '6' and <= '9')
            {
                return nacional.Insert(2, "9");
            }

            return nacional;
        }

        // Converte um telefone bruto para o formato E.164 canonico do Brasil (+55 DDD 9 ...), com ou sem 55 e com ou sem o 9o digito.
        public static string ToE164(string telefoneBruto)
        {
            var bruto = telefoneBruto ?? string.Empty;

            // 1) Mantém apenas dígitos
            var digits = new string(bruto.Where(char.IsDigit).ToArray());

            // 2) Numero brasileiro reconhecivel: tira o 55 (se veio) e aplica o 9o digito
            string? nacional = null;
            if ((digits.Length == 12 || digits.Length == 13) && digits.StartsWith("55", System.StringComparison.Ordinal))
            {
                nacional = digits.Substring(2);
            }
            else if (digits.Length == 10 || digits.Length == 11)
            {
                nacional = digits;
            }

            if (nacional != null)
            {
                return "+55" + AdicionarNonoDigito(nacional);
            }

            // 3) Fora do padrao (nao e DDD + 8/9 digitos): so garante o prefixo do Brasil, como sempre fez
            if (!digits.StartsWith("55", System.StringComparison.Ordinal))
            {
                digits = "55" + digits;
            }

            return "+" + digits;
        }

        // Todas as formas em que o MESMO telefone pode estar gravado: a canonica (com o 9) e a antiga (sem o 9).
        // Use em consulta (`telefone_e164 = ANY(@Telefones)`) para achar o cliente seja qual for a forma gravada.
        // A primeira posicao e sempre a canonica; use-a para gravar.
        public static string[] Variantes(string? telefoneBruto)
        {
            var canonico = ToE164(telefoneBruto ?? string.Empty);
            // "+55" + DDD + 9 + 8 digitos = 14 caracteres
            if (canonico.Length == 14 && canonico.StartsWith("+55", System.StringComparison.Ordinal) && canonico[5] == '9')
            {
                return new[] { canonico, canonico.Remove(5, 1) };
            }

            return new[] { canonico };
        }

        // Telefone de pessoa (usuario da equipe, contato): E.164 ou nulo. Aceita "(34) 99148-0112", "34991480112", "+55 34 99148-0112".
        // Vazio vira nulo; numero que nao parece brasileiro (DDD + 8 ou 9 digitos, com ou sem 55) e invalido (devolve false).
        public static bool TryNormalizarE164(string? bruto, out string? e164)
        {
            e164 = null;
            if (string.IsNullOrWhiteSpace(bruto))
            {
                return true;
            }

            var digits = new string(bruto.Where(char.IsDigit).ToArray());
            if (digits.StartsWith("55") && (digits.Length == 12 || digits.Length == 13))
            {
                digits = digits.Substring(2);
            }

            // Celular antigo sem o 9o digito (34 9148-0112) vira o mesmo numero com o 9.
            digits = AdicionarNonoDigito(digits);

            if (digits.Length is not (10 or 11))
            {
                return false;
            }

            var ddd = int.Parse(digits.Substring(0, 2));
            if (ddd < 11 || (digits.Length == 11 && digits[2] != '9'))
            {
                return false;
            }

            e164 = "+55" + digits;
            return true;
        }

        // Normaliza número brasileiro para uso no campo "to" da API do WhatsApp (sem '+').
        // Regra solicitada: se começar com "55" e tiver 12 dígitos, inserir '9' após o DDD (posição 4).
        // Ex.: 553491480112 -> 5534991480112
        public static string NormalizeBrazilianForWhatsappTo(string rawNumber)
        {
            var input = rawNumber ?? string.Empty;

            // Mantém apenas dígitos
            var digits = new string(input.Where(char.IsDigit).ToArray());

            // Insere o nono dígito quando vier no formato antigo (8 dígitos após DDD)
            if (digits.StartsWith("55") && digits.Length == 12)
            {
                // Índice 4: depois de "55" (2) + DDD (2)
                digits = digits.Insert(4, "9");
            }

            return digits;
        }
    }
}
// ================= ZIPPYGO AUTOMATION SECTION (END) ===================
