-- Desfaz 20270101_01_caixa_respostas_lidas.sql: as respostas dos ultimos 30 dias voltam a aparecer como nao lidas.
BEGIN;
DROP INDEX IF EXISTS ix_caixa_solic_resposta;
DROP TABLE IF EXISTS gestao_caixa_respostas_lidas;
DO $$
BEGIN
    IF to_regclass('delivery_tracking_schema_versions') IS NOT NULL THEN
        DELETE FROM delivery_tracking_schema_versions WHERE version = '20270101_01_caixa_respostas_lidas';
    END IF;
END $$;
COMMIT;
