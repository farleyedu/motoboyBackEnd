-- Verificação da 20261229_01_cliente_links_cardapio: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela cliente_links_cardapio' AS item, to_regclass('cliente_links_cardapio') IS NOT NULL AS ok
UNION ALL SELECT 'tabela cliente_pedidos_link_cardapio', to_regclass('cliente_pedidos_link_cardapio') IS NOT NULL
UNION ALL SELECT 'índice por telefone', to_regclass('ix_cliente_pedidos_link_cardapio_telefone') IS NOT NULL
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261229_01_cliente_links_cardapio');
