-- Desfaz a 20261215_01_modulos_do_teste: o teste volta a liberar todos os módulos.
-- Com listas de teste gravadas, para: apague-as à mão se for isso mesmo.
BEGIN;
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM estabelecimentos WHERE modulos_teste IS NOT NULL) THEN
        RAISE EXCEPTION 'ha listas de modulos do teste gravadas; o rollback nao apaga';
    END IF;
END $$;

CREATE OR REPLACE FUNCTION fn_modulos_da_extra() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'ativa' AND OLD.status IS DISTINCT FROM 'ativa' THEN
        UPDATE estabelecimentos
           SET modulos_desligados_gestao = ARRAY(
                   SELECT d FROM unnest(modulos_desligados_gestao) AS t(d) WHERE NOT (d = ANY (NEW.modulos_ativos::text[])))
         WHERE id = NEW.id_estabelecimento AND modulos_desligados_gestao && NEW.modulos_ativos::text[];
    END IF;
    RETURN NEW;
END
$$ LANGUAGE plpgsql;

ALTER TABLE estabelecimentos DROP COLUMN IF EXISTS modulos_teste;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261215_01_modulos_do_teste';
COMMIT;
