BEGIN;
-- Perde so a configuracao e o historico do aviso; nenhuma venda depende destas tabelas.
DROP TABLE IF EXISTS aviso_compra_envio;
DROP TABLE IF EXISTS aviso_compra_loja_parada;
DROP TABLE IF EXISTS aviso_compra_config;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270109_01_aviso_compra';
COMMIT;
