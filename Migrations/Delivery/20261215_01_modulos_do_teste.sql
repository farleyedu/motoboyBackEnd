-- Lista de módulos do teste, separada da lista do plano (modulos_ativos). Vale na implantação e no teste; vazia
-- (NULL) libera todos, que é o comportamento de antes. Aditiva e idempotente.
-- Rollback em rollback/20261215_01_modulos_do_teste.down.sql.
BEGIN;

ALTER TABLE estabelecimentos
    ADD COLUMN IF NOT EXISTS modulos_teste modulo_enum[];

-- Extra que passa a valer (pago pela loja ou dado pela Gestão) liga o módulo dele também na lista do teste,
-- além de tirar o desligamento da Gestão no plano.
CREATE OR REPLACE FUNCTION fn_modulos_da_extra() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'ativa' AND OLD.status IS DISTINCT FROM 'ativa' THEN
        UPDATE estabelecimentos
           SET modulos_desligados_gestao = ARRAY(
                   SELECT d FROM unnest(modulos_desligados_gestao) AS t(d) WHERE NOT (d = ANY (NEW.modulos_ativos::text[])))
         WHERE id = NEW.id_estabelecimento AND modulos_desligados_gestao && NEW.modulos_ativos::text[];

        UPDATE estabelecimentos
           SET modulos_teste = ARRAY(
                   SELECT DISTINCT t.m FROM unnest(modulos_teste || NEW.modulos_ativos::text[]::modulo_enum[]) AS t(m))
         WHERE id = NEW.id_estabelecimento AND modulos_teste IS NOT NULL
           AND NOT (modulos_teste @> NEW.modulos_ativos::text[]::modulo_enum[]);
    END IF;
    RETURN NEW;
END
$$ LANGUAGE plpgsql;

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261215_01_modulos_do_teste')
ON CONFLICT (version) DO NOTHING;

COMMIT;
