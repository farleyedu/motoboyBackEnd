using System.Text;

namespace APIBack.ConsoleSql;

/// <param name="Texto">O comando, sem o ponto e vírgula, a partir do primeiro caractere que não é espaço nem comentário.</param>
/// <param name="Linha">Linha (1 = primeira) do script onde o comando começa.</param>
/// <param name="Palavras">As primeiras palavras em maiúsculas, para reconhecer BEGIN/COMMIT/ROLLBACK.</param>
public sealed record ComandoSql(string Texto, int Linha, IReadOnlyList<string> Palavras);

/// <summary>
/// Separa um script em comandos como o DBeaver: ponto e vírgula fora de texto, identificador entre aspas, bloco $tag$ e comentário.
/// Serve para mostrar o resultado e a linha de cada um; a segurança do modo de leitura NÃO depende disto (é do banco).
/// </summary>
public static class SeparadorSql
{
    public static IReadOnlyList<ComandoSql> Separar(string script)
    {
        var comandos = new List<ComandoSql>();
        var inicio = -1;                // primeiro caractere de código do comando atual
        var linha = 1;
        var linhaInicio = 1;
        var palavras = new List<string>();
        var palavra = new StringBuilder();
        var atomico = 0;                // CREATE FUNCTION ... BEGIN ATOMIC ... END
        var i = 0;
        var n = script.Length;

        void FimDaPalavra()
        {
            if (palavra.Length == 0) return;
            var p = palavra.ToString().ToUpperInvariant();
            palavra.Clear();
            if (p == "ATOMIC" && palavras.LastOrDefault() == "BEGIN") atomico++;
            else if (atomico > 0 && p == "CASE") atomico++;
            else if (atomico > 0 && p == "END") atomico--;
            palavras.Add(p);
        }

        void Codigo()
        {
            if (inicio >= 0) return;
            inicio = i;
            linhaInicio = linha;
        }

        void Fechar(int fim)
        {
            FimDaPalavra();
            if (inicio >= 0)
                comandos.Add(new ComandoSql(script[inicio..fim].TrimEnd(), linhaInicio, palavras.ToArray()));
            inicio = -1;
            palavras.Clear();
            atomico = 0;
        }

        void Avancar(int ate)
        {
            while (i < ate && i < n)
            {
                if (script[i] == '\n') linha++;
                i++;
            }
        }

        while (i < n)
        {
            var c = script[i];
            var prox = i + 1 < n ? script[i + 1] : '\0';

            if (c == '-' && prox == '-')
            {
                FimDaPalavra();
                var f = script.IndexOf('\n', i);
                Avancar(f < 0 ? n : f);
                continue;
            }
            if (c == '/' && prox == '*')
            {
                FimDaPalavra();
                var nivel = 1;
                var j = i + 2;
                while (j < n && nivel > 0)
                {
                    if (script[j] == '/' && j + 1 < n && script[j + 1] == '*') { nivel++; j += 2; }
                    else if (script[j] == '*' && j + 1 < n && script[j + 1] == '/') { nivel--; j += 2; }
                    else j++;
                }
                Avancar(j);
                continue;
            }
            if (c is '\'' or '"')
            {
                // E'...' aceita barra invertida; o E já foi lido como palavra de uma letra.
                var comBarra = c == '\'' && palavra.Length == 1 && char.ToUpperInvariant(palavra[0]) == 'E';
                FimDaPalavra();
                Codigo();
                var j = i + 1;
                while (j < n)
                {
                    if (comBarra && script[j] == '\\') { j += 2; continue; }
                    if (script[j] == c)
                    {
                        if (j + 1 < n && script[j + 1] == c) { j += 2; continue; }
                        break;
                    }
                    j++;
                }
                Avancar(j + 1);
                continue;
            }
            if (c == '$' && palavra.Length == 0)
            {
                var j = i + 1;
                while (j < n && (char.IsLetter(script[j]) || script[j] == '_' || (j > i + 1 && char.IsDigit(script[j])))) j++;
                if (j < n && script[j] == '$')
                {
                    Codigo();
                    var marca = script[i..(j + 1)];
                    var f = script.IndexOf(marca, j + 1, StringComparison.Ordinal);
                    Avancar(f < 0 ? n : f + marca.Length);
                    continue;
                }
            }
            if (c == '\\' && inicio < 0)
                throw new ConsoleSqlException("NAO_SUPORTADO", $"Linha {linha}: comandos do psql que começam com \\ não rodam aqui (não são SQL).");

            if (char.IsLetterOrDigit(c) || c == '_' || (c == '$' && palavra.Length > 0))
            {
                Codigo();
                palavra.Append(c);
                i++;
                continue;
            }

            FimDaPalavra();
            if (c == ';' && atomico == 0)
            {
                Fechar(i);
                i++;
                continue;
            }
            if (!char.IsWhiteSpace(c)) Codigo();
            Avancar(i + 1);
        }

        Fechar(n);
        return comandos;
    }
}
