using System;
using APIBack.Repository;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit
{
    public sealed class CardapioRepositoryContractTests
    {
        [Fact]
        public void ModuloAtivoSql_CastsUnnestedValueInsteadOfTableFunction()
        {
            var sql = CardapioRepository.EstabelecimentoTemModuloAtivoSql;

            // Vale a lista vigente na fase da loja (ModulosVigentes), ainda desdobrada como tabela de um so valor.
            Assert.Contains(
                "unnest(" + ModulosVigentes.Sql("e") + ") AS modulo_linha(modulo_ativo)",
                sql,
                StringComparison.Ordinal);
            Assert.Contains("lower(modulo_ativo::text)", sql, StringComparison.Ordinal);
        }
    }
}
