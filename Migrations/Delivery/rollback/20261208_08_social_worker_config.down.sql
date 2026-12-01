BEGIN;
ALTER TABLE social_maquinas
    DROP COLUMN IF EXISTS vigia_downloads,
    DROP COLUMN IF EXISTS pastas,
    DROP COLUMN IF EXISTS local_token,
    DROP COLUMN IF EXISTS local_token_expira_em;

DELETE FROM delivery_tracking_schema_versions WHERE version = '20261208_08_social_worker_config';
COMMIT;
