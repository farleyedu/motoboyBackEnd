-- Verificacao (somente leitura) de 20261224_01_expediente_caixa_atrasado.sql. Cada linha deve dar ok = true.
SELECT 'pedido.dia_operacional' AS item, EXISTS (SELECT 1 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'pedido' AND column_name = 'dia_operacional') AS ok
UNION ALL SELECT 'gestao_caixa_prorrogacoes', to_regclass('gestao_caixa_prorrogacoes') IS NOT NULL
UNION ALL SELECT 'gestao_caixa_dias.atrasado_*', (SELECT count(*) = 4 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'gestao_caixa_dias' AND column_name LIKE 'atrasado\_%')
UNION ALL SELECT 'ux_gestao_caixa_dias_um_aberto (precisa de zero lojas duplicadas)',
        EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = current_schema() AND indexname = 'ux_gestao_caixa_dias_um_aberto');

-- Lojas com mais de um Caixa aberto (impedem a criacao do indice unico). Esperado: nenhuma linha.
SELECT estabelecimento_id, count(*) AS abertos, min(dia) AS mais_antigo
  FROM gestao_caixa_dias WHERE fechado_em IS NULL GROUP BY estabelecimento_id HAVING count(*) > 1;
