-- Verificação da 20270102_01_testes_bateria: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela teste_bateria' AS item, to_regclass('public.teste_bateria') IS NOT NULL AS ok
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270102_01_testes_bateria');
