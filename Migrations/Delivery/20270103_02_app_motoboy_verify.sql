-- Verificação da 20270103_01_app_motoboy: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela app_motoboy_manual' AS item, to_regclass('app_motoboy_manual') IS NOT NULL AS ok
UNION ALL SELECT 'tabela app_motoboy_historico', to_regclass('app_motoboy_historico') IS NOT NULL
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270103_01_app_motoboy');
