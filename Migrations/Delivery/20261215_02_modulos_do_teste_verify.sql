-- Verificação da 20261215_01_modulos_do_teste: só leitura. Cada linha deve ter ok = true.
SELECT 'coluna da lista do teste' AS item, EXISTS (SELECT 1 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'estabelecimentos' AND column_name = 'modulos_teste') AS ok
UNION ALL SELECT 'extra pago liga o modulo no teste', EXISTS (SELECT 1 FROM pg_proc
        WHERE proname = 'fn_modulos_da_extra' AND prosrc LIKE '%modulos_teste%')
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261215_01_modulos_do_teste');
