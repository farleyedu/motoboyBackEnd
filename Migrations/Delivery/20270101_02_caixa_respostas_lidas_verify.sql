-- Verificacao (somente leitura) de 20270101_01_caixa_respostas_lidas.sql. Cada linha deve dar ok = true.
SELECT 'tabela gestao_caixa_respostas_lidas' AS item, to_regclass('gestao_caixa_respostas_lidas') IS NOT NULL AS ok
UNION ALL SELECT 'indice das respostas', to_regclass('ix_caixa_solic_resposta') IS NOT NULL;
