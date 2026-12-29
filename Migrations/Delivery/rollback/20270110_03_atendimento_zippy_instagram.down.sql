BEGIN;

-- Publique antes o codigo anterior. O historico do Direct e apagado.
DROP TABLE IF EXISTS atendimento_zippy_ig_mensagem;
DELETE FROM atendimento_zippy_conversa WHERE meio = 'instagram';
ALTER TABLE atendimento_zippy_conversa DROP COLUMN IF EXISTS meio;
ALTER TABLE atendimento_zippy_config DROP COLUMN IF EXISTS instagram_ligado;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270110_03_atendimento_zippy_instagram';

COMMIT;
