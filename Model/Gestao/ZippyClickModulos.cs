using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace APIBack.Model.Gestao
{
    /// <summary>
    /// Os modulos da loja ZippyClick (venda pela internet), no formato do banco. O front espelha em organizationUtils.ts
    /// (ZIPPYCLICK_MODULE_OPTIONS). Loja antiga que ja vende sem nenhum deles continua valendo por IProdutosDigitaisService.Vende.
    /// </summary>
    public static class ZippyClickModulos
    {
        public const string TipoSlug = "zippyclick";
        public const string Checkout = "ZC_CHECKOUT";
        public const string Pagina = "ZC_PAGINA";
        public const string Assinaturas = "ZC_ASSINATURAS";
        public const string MensagemMinimo = "Uma loja ZippyClick precisa de Checkout ou Página de vendas ligado.";

        public static readonly IReadOnlyList<string> Todos = new[]
        {
            Checkout, Pagina, "ZC_OFERTAS", "ZC_DIVULGAR", "ZC_ENTREGA", Assinaturas, "ZC_CHAT"
        };

        /// <summary>Modulos que fazem a loja vender no balcao, na mesa ou por entrega: com um deles valem as regras de restaurante.</summary>
        private static readonly string[] DeOperacao = { "PEDIDOS", "DELIVERY", "MESAS", "CARDAPIO", "CARDAPIOWEB", "IFOOD" };

        public static bool EhTipo(string? slug) => string.Equals(slug?.Trim(), TipoSlug, StringComparison.OrdinalIgnoreCase);

        public static bool Eh(string? modulo) => modulo != null && Todos.Contains(modulo, StringComparer.OrdinalIgnoreCase);

        public static bool Tem(IEnumerable<string>? modulos) => modulos?.Any(Eh) == true;

        public static string[] So(IEnumerable<string>? modulos) => modulos?.Where(Eh).ToArray() ?? Array.Empty<string>();

        /// <summary>Tem Checkout ou Pagina: o minimo para uma loja ZippyClick existir.</summary>
        public static bool TemMinimo(IEnumerable<string>? modulos) => modulos?.Any(m =>
            string.Equals(m, Checkout, StringComparison.OrdinalIgnoreCase) || string.Equals(m, Pagina, StringComparison.OrdinalIgnoreCase)) == true;

        public static bool TemOperacao(IEnumerable<string>? modulos) => modulos?.Any(m => DeOperacao.Contains(m, StringComparer.OrdinalIgnoreCase)) == true;

        /// <summary>So vende pela internet: tem modulo ZippyClick e nenhum de restaurante ou entrega.</summary>
        public static bool SoZippyClick(IEnumerable<string>? modulos)
        {
            var lista = modulos?.ToList();
            return Tem(lista) && !TemOperacao(lista);
        }

        /// <summary>
        /// Lista do teste para uma loja com estes modulos do plano: so ZippyClick recebe exatamente os dela; com entrega ou restaurante
        /// junto, o plano de teste padrao mais os do ZippyClick; sem ZippyClick, o padrao de sempre.
        /// </summary>
        public static string[] ListaDoTeste(IEnumerable<string> padrao, IEnumerable<string>? modulosDaLoja)
        {
            var daLoja = modulosDaLoja?.ToArray() ?? Array.Empty<string>();
            return SoZippyClick(daLoja) ? daLoja : padrao.Union(So(daLoja), StringComparer.OrdinalIgnoreCase).ToArray();
        }

        /// <summary>
        /// Liga estes modulos na loja como ajuste dela (modulos_ligados_gestao): trocar de plano ou editar um pacote nao os apaga, porque
        /// o gatilho trg_modulos_da_gestao os recoloca. Entram tambem na lista do teste, quando a loja ja tem uma.
        /// </summary>
        public static async Task FixarAsync(NpgsqlConnection cx, NpgsqlTransaction tx, Guid loja, IEnumerable<string> modulos, CancellationToken ct = default)
        {
            var zc = So(modulos);
            if (zc.Length == 0) return;
            await cx.ExecuteAsync(new CommandDefinition(@"
UPDATE estabelecimentos
   SET modulos_ligados_gestao = ARRAY(SELECT DISTINCT unnest(modulos_ligados_gestao || @Zc::text[])),
       modulos_desligados_gestao = ARRAY(SELECT d FROM unnest(modulos_desligados_gestao) d WHERE NOT (d = ANY (@Zc::text[]))),
       modulos_ativos = ARRAY(SELECT DISTINCT unnest(modulos_ativos || @Zc::text[]::modulo_enum[])),
       modulos_teste = CASE WHEN modulos_teste IS NULL THEN NULL
                            ELSE ARRAY(SELECT DISTINCT unnest(modulos_teste || @Zc::text[]::modulo_enum[])) END
 WHERE id = @Loja", new { Loja = loja, Zc = zc }, tx, cancellationToken: ct));
        }
    }
}
