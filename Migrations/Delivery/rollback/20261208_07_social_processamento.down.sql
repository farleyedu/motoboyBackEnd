BEGIN;
DROP TABLE IF EXISTS social_config_processamento;
DROP TABLE IF EXISTS social_marcadores;
DROP TABLE IF EXISTS social_eventos;
DROP TABLE IF EXISTS social_transcricao_segmentos;
DROP TABLE IF EXISTS social_transcricoes;
ALTER TABLE social_trabalhos DROP CONSTRAINT IF EXISTS social_trabalhos_tipo_check;
DELETE FROM social_trabalhos WHERE tipo <> 'renderizar';
ALTER TABLE social_trabalhos DROP COLUMN IF EXISTS video_id;
ALTER TABLE social_trabalhos ALTER COLUMN alvo_id SET NOT NULL;
ALTER TABLE social_trabalhos ADD CONSTRAINT social_trabalhos_tipo_check CHECK (tipo IN ('renderizar'));
DROP INDEX IF EXISTS ux_social_videos_hash;
ALTER TABLE social_videos DROP CONSTRAINT IF EXISTS ck_social_videos_origem;
ALTER TABLE social_videos DROP CONSTRAINT IF EXISTS ck_social_videos_etapa;
ALTER TABLE social_videos DROP COLUMN IF EXISTS erro, DROP COLUMN IF EXISTS etapa, DROP COLUMN IF EXISTS trilhas_audio,
    DROP COLUMN IF EXISTS fps, DROP COLUMN IF EXISTS tamanho, DROP COLUMN IF EXISTS hash_parcial,
    DROP COLUMN IF EXISTS origem_url, DROP COLUMN IF EXISTS origem;
DELETE FROM delivery_tracking_schema_versions WHERE version='20261208_07_social_processamento';
COMMIT;
