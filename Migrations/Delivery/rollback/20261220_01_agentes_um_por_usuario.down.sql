-- Desfaz a 20261220_01: so tira o indice; nenhum dado muda.
BEGIN;
DROP INDEX IF EXISTS ux_agentes_usuarioid;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261220_01_agentes_um_por_usuario';
COMMIT;
