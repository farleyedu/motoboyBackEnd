-- Verificação da 20261228_01_testes_resultados: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela teste_resultado' AS item, to_regclass('teste_resultado') IS NOT NULL AS ok
UNION ALL SELECT 'coluna observacao', EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'teste_resultado' AND column_name = 'observacao')
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261228_01_testes_resultados');
