-- Verificação da 20261217_01_liberacoes: só leitura. Cada linha deve ter ok = true.
SELECT 'tabelas de liberacao' AS item, to_regclass('comercial_liberacao') IS NOT NULL AND to_regclass('comercial_liberacao_ciclo') IS NOT NULL AS ok
UNION ALL SELECT 'itens_valor na cobranca', EXISTS (SELECT 1 FROM information_schema.columns
    WHERE table_schema = current_schema() AND table_name = 'comercial_cobranca' AND column_name = 'itens_valor')
UNION ALL SELECT 'cobranca aceita liberacao', EXISTS (SELECT 1 FROM pg_constraint
    WHERE conname = 'comercial_cobranca_tipo_check' AND conrelid = to_regclass('comercial_cobranca') AND pg_get_constraintdef(oid) LIKE '%liberacao%')
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261217_01_liberacoes');
