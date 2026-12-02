-- A identidade do agente e o usuario; Telegram e funcao especializada (Suporte) sao opcionais.
-- Preserva registros, defaults, indices, FKs e valores do enum.
BEGIN;
DO $$
BEGIN
    IF to_regclass('agentes') IS NULL THEN
        RETURN;
    END IF;

    ALTER TABLE agentes
        ALTER COLUMN telegramchatid DROP NOT NULL,
        ALTER COLUMN funcao DROP NOT NULL;

    INSERT INTO delivery_tracking_schema_versions (version)
    VALUES ('20261221_01_agentes_integracoes_opcionais')
    ON CONFLICT (version) DO NOTHING;
END $$;
COMMIT;
