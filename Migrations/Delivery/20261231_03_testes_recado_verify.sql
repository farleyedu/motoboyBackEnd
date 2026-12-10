-- Verificação da 20261231_02_testes_recado: só leitura. Cada linha deve ter ok = true.
SELECT 'origem aceita recado' AS item, EXISTS (
    SELECT 1 FROM pg_constraint
     WHERE conname = 'ck_teste_resultado_origem' AND pg_get_constraintdef(oid) LIKE '%recado%') AS ok
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261231_02_testes_recado');
