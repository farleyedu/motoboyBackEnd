-- Verificação da 20261218_01_mesas_push_garcom: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela de aparelhos' AS item, to_regclass('mesa_push_aparelho') IS NOT NULL AS ok
UNION ALL SELECT 'indice por pessoa', to_regclass('ix_mesa_push_aparelho_pessoa') IS NOT NULL
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261218_01_mesas_push_garcom');
