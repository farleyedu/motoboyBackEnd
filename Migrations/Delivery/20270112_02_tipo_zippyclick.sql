-- Tipo de estabelecimento ZippyClick. De proposito sem linha em tipo_servico: os servicos de restaurante (cardapio web, mesas,
-- entrega) nao nascem ligados nele. Nenhuma loja existente muda de tipo. Idempotente.
-- Rollback em rollback/20270112_02_tipo_zippyclick.down.sql.
BEGIN;

INSERT INTO tipo_estabelecimento (nome, slug, ativo)
SELECT 'ZippyClick', 'zippyclick', TRUE
 WHERE NOT EXISTS (SELECT 1 FROM tipo_estabelecimento WHERE slug = 'zippyclick');

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20270112_02_tipo_zippyclick')
ON CONFLICT (version) DO NOTHING;

COMMIT;
