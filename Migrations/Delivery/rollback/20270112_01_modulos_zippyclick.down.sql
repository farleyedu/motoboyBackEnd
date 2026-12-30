-- O Postgres nao remove valor de enum. Rollback seguro: tirar os modulos das lojas e dos pacotes; os valores ZC_ ficam sem uso.
BEGIN;
UPDATE estabelecimentos
   SET modulos_ligados_gestao    = ARRAY(SELECT m FROM unnest(modulos_ligados_gestao) m WHERE left(m, 3) <> 'ZC_'),
       modulos_desligados_gestao = ARRAY(SELECT m FROM unnest(modulos_desligados_gestao) m WHERE left(m, 3) <> 'ZC_'),
       modulos_ativos            = ARRAY(SELECT m FROM unnest(modulos_ativos) m WHERE left(m::text, 3) <> 'ZC_'),
       modulos_teste             = CASE WHEN modulos_teste IS NULL THEN NULL
                                        ELSE ARRAY(SELECT m FROM unnest(modulos_teste) m WHERE left(m::text, 3) <> 'ZC_') END
 WHERE EXISTS (SELECT 1 FROM unnest(modulos_ativos::text[] || COALESCE(modulos_teste::text[], '{}') || modulos_ligados_gestao || modulos_desligados_gestao) m
                WHERE left(m, 3) = 'ZC_');
UPDATE pacotes_comerciais
   SET modulos_ativos = ARRAY(SELECT m FROM unnest(modulos_ativos) m WHERE left(m::text, 3) <> 'ZC_')
 WHERE EXISTS (SELECT 1 FROM unnest(modulos_ativos) m WHERE left(m::text, 3) = 'ZC_');
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270112_01_modulos_zippyclick';
COMMIT;
