-- Verificação da 20270104_01_mascarar_codigo_link_cliente: só leitura. Cada linha deve ter ok = true.
SELECT 'nenhum código de cliente gravado' AS item,
       NOT EXISTS (SELECT 1 FROM mensagens WHERE conteudo ~ '[?&]c=[A-Za-z0-9_-]{20,}') AS ok
UNION ALL
SELECT 'versão registrada',
       EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270104_01_mascarar_codigo_link_cliente');
