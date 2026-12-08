-- Verificação da 20261227_01_mesas_item_adicionais: só leitura. Cada linha deve ter ok = true.
SELECT 'coluna de adicionais' AS item,
       EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'mesa_item' AND column_name = 'adicionais') AS ok
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261227_01_mesas_item_adicionais');
