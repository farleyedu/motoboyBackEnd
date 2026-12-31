BEGIN;

-- Publique antes o codigo anterior. As conversas das outras lojas sao apagadas: o codigo anterior mostraria todas na Gestao da Zippy.
DELETE FROM atendimento_zippy_conversa WHERE id_estabelecimento IS NOT NULL;
DROP TABLE IF EXISTS atendimento_zippyclick_config;
DROP INDEX IF EXISTS ix_atendimento_zippy_loja;
DROP INDEX IF EXISTS ix_atendimento_zippy_paradas;
ALTER TABLE atendimento_zippy_conversa
    DROP COLUMN IF EXISTS id_estabelecimento, DROP COLUMN IF EXISTS vende, DROP COLUMN IF EXISTS email, DROP COLUMN IF EXISTS demonstracao_codigo,
    DROP COLUMN IF EXISTS encerrada_sozinha, DROP COLUMN IF EXISTS espera_avisada_em, DROP COLUMN IF EXISTS ultima_do_cliente_em;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270203_01_interessados_por_loja';

COMMIT;
