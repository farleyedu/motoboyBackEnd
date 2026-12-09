-- Desfaz a 20261230_01: apaga as esperas do checkout em outro aparelho. Telas esperando voltam a pedir o link.
BEGIN;
DROP TABLE IF EXISTS cliente_esperas_link_cardapio;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261230_01_cliente_esperas_link';
COMMIT;
