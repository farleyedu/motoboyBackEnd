-- Rode com ComprasZippy:Mensagens = false. Os links ja enviados continuam valendo (ficam em usuario_convites).
BEGIN;
DROP TABLE IF EXISTS usuario_link_envio;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270202_01_link_de_senha';
COMMIT;
