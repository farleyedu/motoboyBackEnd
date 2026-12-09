using System;
using Npgsql;

namespace APIBack.Service
{
    /// <summary>
    /// Falha ao criar empresa ou loja pela Gestao, com a etapa em que parou (inserir_empresa, inserir_loja, plano_de_teste,
    /// servicos_padrao, gerente, whatsapp). Assim o 500 diz o que falhou em vez de so "Erro ao criar empresa.".
    /// </summary>
    public sealed class GestaoCriacaoException : Exception
    {
        public GestaoCriacaoException(string etapa, Exception inner)
            : base($"Falha na etapa '{etapa}': {inner.Message}", inner)
        {
            Etapa = etapa;
        }

        public string Etapa { get; }

        public PostgresException? Postgres => InnerException as PostgresException;

        /// <summary>Registro repetido (CNPJ, e-mail do gerente, identificador): vira 409 com codigo proprio, nunca 500.</summary>
        public bool Duplicado => Postgres?.SqlState == PostgresErrorCodes.UniqueViolation;

        /// <summary>O que a Gestao le no 500: etapa + codigo do PostgreSQL (sem dados do cadastro).</summary>
        public object Detalhes => new
        {
            etapa = Etapa,
            sqlState = Postgres?.SqlState,
            tabela = Postgres?.TableName,
            coluna = Postgres?.ColumnName,
            restricao = Postgres?.ConstraintName,
            erro = Postgres?.MessageText ?? InnerException?.Message
        };

        /// <summary>Texto do 409 de duplicado, pela tabela/restricao que recusou.</summary>
        public string MensagemDuplicado()
        {
            var alvo = $"{Postgres?.TableName} {Postgres?.ConstraintName}".ToLowerInvariant();
            if (alvo.Contains("usuario")) return "Já existe um usuário com este e-mail. Use outro e-mail para o responsável.";
            if (alvo.Contains("cnpj") && alvo.Contains("empresa")) return "Já existe uma empresa com este CNPJ. Escolha \"Empresa que já existe\".";
            if (alvo.Contains("cnpj")) return "Já existe uma loja com este CNPJ.";
            if (alvo.Contains("slug")) return "Já existe uma loja com este identificador. Tente de novo.";
            if (alvo.Contains("empresa")) return "Já existe uma empresa com estes dados (CNPJ ou nome).";
            return "Já existe um cadastro com estes dados (CNPJ, e-mail ou identificador).";
        }
    }
}
