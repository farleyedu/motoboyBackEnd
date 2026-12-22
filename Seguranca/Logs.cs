using System;
using System.Linq;

namespace APIBack.Seguranca
{
    /// <summary>
    /// Mascaramento de dados pessoais (LGPD) para quando precisarem aparecer em log. Mantem o minimo util para
    /// depurar (primeira letra do e-mail + dominio; ultimos 4 digitos do telefone) e esconde o resto. Nunca logar
    /// e-mail, telefone ou idWa crus: passar sempre por aqui.
    /// </summary>
    public static class Logs
    {
        private const string Vazio = "(vazio)";

        /// <summary>"joao@dominio.com" -> "j***@dominio.com". Sem @, mascara como texto generico. Nulo/vazio -> "(vazio)".</summary>
        public static string MascararEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return Vazio;
            var valor = email.Trim();
            var arroba = valor.IndexOf('@');
            if (arroba <= 0) return MascararTexto(valor);
            return $"{valor[0]}***{valor[arroba..]}";
        }

        /// <summary>Mantem so os ultimos 4 digitos: "+5534999887766" -> "*********7766". Serve para telefone e idWa.</summary>
        public static string MascararTelefone(string? telefone)
        {
            if (string.IsNullOrWhiteSpace(telefone)) return Vazio;
            var digitos = new string(telefone.Where(char.IsDigit).ToArray());
            if (digitos.Length == 0) return MascararTexto(telefone.Trim());
            if (digitos.Length <= 4) return new string('*', digitos.Length);
            return new string('*', digitos.Length - 4) + digitos[^4..];
        }

        private static string MascararTexto(string valor)
        {
            if (valor.Length <= 2) return new string('*', valor.Length);
            return valor[0] + new string('*', Math.Min(valor.Length - 2, 6)) + valor[^1];
        }
    }
}
