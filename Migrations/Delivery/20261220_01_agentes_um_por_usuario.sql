-- Um agente por usuario. Se ja houver usuario com dois agentes, nada muda: o indice fica para o proximo boot, depois da limpeza
-- manual (as conversas apontam para os dois). O codigo nao depende do indice. Aditiva e idempotente.
-- Rollback em rollback/20261220_01_agentes_um_por_usuario.down.sql.
BEGIN;

DO $$
BEGIN
    IF to_regclass('agentes') IS NULL THEN
        RETURN;
    END IF;

    IF EXISTS (SELECT 1 FROM agentes WHERE usuarioid IS NOT NULL GROUP BY usuarioid HAVING COUNT(*) > 1) THEN
        RAISE NOTICE 'agentes: ha usuarios com mais de um agente; indice unico nao criado.';
        RETURN;
    END IF;

    CREATE UNIQUE INDEX IF NOT EXISTS ux_agentes_usuarioid ON agentes (usuarioid) WHERE usuarioid IS NOT NULL;

    INSERT INTO delivery_tracking_schema_versions (version)
    VALUES ('20261220_01_agentes_um_por_usuario')
    ON CONFLICT (version) DO NOTHING;
END $$;

COMMIT;
