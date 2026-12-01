-- Desfaz a 20261218_01: os celulares dos garçons param de receber avisos até entrarem de novo.
BEGIN;
DROP TABLE IF EXISTS mesa_push_aparelho;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261218_01_mesas_push_garcom';
COMMIT;
