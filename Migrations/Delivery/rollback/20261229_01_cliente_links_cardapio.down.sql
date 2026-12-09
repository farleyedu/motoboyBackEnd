-- Desfaz a 20261229_01: apaga os códigos dos links do cardápio e os pedidos de link. As sessões já abertas continuam.
BEGIN;
DROP TABLE IF EXISTS cliente_pedidos_link_cardapio;
DROP TABLE IF EXISTS cliente_links_cardapio;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261229_01_cliente_links_cardapio';
COMMIT;
