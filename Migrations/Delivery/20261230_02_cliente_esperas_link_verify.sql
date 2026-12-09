-- Verificação da 20261230_01_cliente_esperas_link: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela cliente_esperas_link_cardapio' AS item, to_regclass('cliente_esperas_link_cardapio') IS NOT NULL AS ok
UNION ALL SELECT 'índice por telefone', to_regclass('ix_cliente_esperas_link_cardapio_telefone') IS NOT NULL
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261230_01_cliente_esperas_link');
