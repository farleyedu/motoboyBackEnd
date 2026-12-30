-- Verificacao das 20270112_01 e 20270112_02: so leitura. Cada linha deve ter ok = true.
SELECT 'enum: sete modulos ZC_' AS item, (
    SELECT COUNT(*) FROM pg_enum e JOIN pg_type t ON t.oid = e.enumtypid
     WHERE t.typname = 'modulo_enum'
       AND e.enumlabel IN ('ZC_CHECKOUT', 'ZC_PAGINA', 'ZC_OFERTAS', 'ZC_DIVULGAR', 'ZC_ENTREGA', 'ZC_ASSINATURAS', 'ZC_CHAT')) = 7 AS ok
UNION ALL SELECT 'tipo zippyclick, um so', (SELECT COUNT(*) FROM tipo_estabelecimento WHERE slug = 'zippyclick') = 1
UNION ALL SELECT 'tipo zippyclick sem servico de restaurante', NOT EXISTS (
    SELECT 1 FROM tipo_servico ts JOIN tipo_estabelecimento te ON te.id = ts.id_tipo_estabelecimento WHERE te.slug = 'zippyclick')
UNION ALL SELECT 'versoes registradas', (SELECT COUNT(*) FROM delivery_tracking_schema_versions
    WHERE version IN ('20270112_01_modulos_zippyclick', '20270112_02_tipo_zippyclick')) = 2;
