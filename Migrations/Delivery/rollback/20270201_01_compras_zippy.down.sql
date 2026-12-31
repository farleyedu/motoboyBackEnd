-- Apaga so as tabelas da compra. Lojas, donos, assinaturas e cobrancas que nasceram dela CONTINUAM. Rode com ComprasZippy:Ligado = false
-- e so depois de conferir que nao ha compra liberada: SELECT COUNT(*) FROM compra_zippy WHERE fase = 'liberada';
BEGIN;
DROP TABLE IF EXISTS compra_zippy_mensagem;
DROP TABLE IF EXISTS compra_zippy_alerta;
DROP TABLE IF EXISTS compra_zippy;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270201_01_compras_zippy';
COMMIT;
