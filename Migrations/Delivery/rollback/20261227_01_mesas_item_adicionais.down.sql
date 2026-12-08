-- Desfaz a 20261227_01: perde o detalhe dos adicionais (o preço do item continua com eles somados).
BEGIN;
ALTER TABLE mesa_item DROP COLUMN IF EXISTS adicionais;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261227_01_mesas_item_adicionais';
COMMIT;
