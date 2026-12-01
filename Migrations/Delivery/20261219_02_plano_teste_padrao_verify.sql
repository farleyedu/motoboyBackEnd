-- Verificação da 20261219_01_plano_teste_padrao: só leitura. Cada linha deve ter ok = true.
SELECT 'plano de teste padrão gravado' AS item, (SELECT count(*) FROM plano_teste_padrao) = 1 AS ok
UNION ALL SELECT 'coluna da escolha da loja', EXISTS (SELECT 1 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'estabelecimentos' AND column_name = 'plano_teste_uso')
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261219_01_plano_teste_padrao');
