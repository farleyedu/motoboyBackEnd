-- Configuração do Worker mantida por máquina. Aditiva e idempotente.
BEGIN;

ALTER TABLE social_maquinas
    ADD COLUMN IF NOT EXISTS vigia_downloads boolean NOT NULL DEFAULT false,
    ADD COLUMN IF NOT EXISTS pastas jsonb NOT NULL DEFAULT '[]'::jsonb,
    ADD COLUMN IF NOT EXISTS local_token text,
    ADD COLUMN IF NOT EXISTS local_token_expira_em timestamptz;

INSERT INTO delivery_tracking_schema_versions(version) VALUES ('20261208_08_social_worker_config') ON CONFLICT DO NOTHING;
COMMIT;
