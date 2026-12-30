-- Com loja usando o tipo, ele so fica inativo (apagar deixaria a loja sem tipo). Sem loja, a linha sai.
BEGIN;
DELETE FROM tipo_estabelecimento t
 WHERE t.slug = 'zippyclick' AND NOT EXISTS (SELECT 1 FROM estabelecimentos e WHERE e.id_tipo_estabelecimento = t.id);
UPDATE tipo_estabelecimento SET ativo = FALSE WHERE slug = 'zippyclick';
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270112_02_tipo_zippyclick';
COMMIT;
