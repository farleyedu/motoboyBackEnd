using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Dapper;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>
    /// Um fato da Gestao sobre a loja (contato salvo, cobranca isenta, modulo desligado, bloqueio...) vira uma linha do Historico da ficha:
    /// o que GET /api/acompanhamento/lojas/{id}/jornada devolve, com o autor. Mesmo caminho que ja era usado pelo valor de cobranca alterado
    /// (acompanhamento_evento, grupo "marco"). Sem acompanhamento da loja ou sem a tabela, nao grava nada e nao quebra a acao principal.
    /// </summary>
    public static class JornadaDaLoja
    {
        public const int LimiteTitulo = 200;

        public static async Task RegistrarAsync(IDbConnection cx, IDbTransaction? tx, Guid lojaId, int? usuarioId, string titulo, string? detalhe, CancellationToken ct)
        {
            if (!await cx.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT to_regclass('acompanhamento_evento') IS NOT NULL", transaction: tx, cancellationToken: ct)))
                return;
            await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO acompanhamento_evento (acompanhamento_id, grupo, titulo, detalhe, usuario_id)
SELECT id, 'marco', @Titulo, @Detalhe, @U FROM acompanhamento WHERE estabelecimento_id = @Loja",
                new { Loja = lojaId, U = usuarioId, Titulo = Cortar(titulo, LimiteTitulo)!, Detalhe = Cortar(detalhe, 500) }, tx, cancellationToken: ct));
        }

        /// <summary>"Isenta: Novembro · motivo": junta as partes que existem.</summary>
        public static string? Juntar(params string?[] partes)
        {
            var uteis = Array.FindAll(partes, p => !string.IsNullOrWhiteSpace(p));
            return uteis.Length == 0 ? null : string.Join(" · ", uteis);
        }

        private static string? Cortar(string? texto, int max)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            texto = texto.Trim();
            return texto.Length <= max ? texto : texto[..(max - 1)] + "…";
        }
    }
}
