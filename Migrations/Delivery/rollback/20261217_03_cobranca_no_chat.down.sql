-- Desfaz a 20261217_03: perde o registro dos envios e o vínculo das conversas com as cobranças. As mensagens ficam.
-- Publique antes o código anterior.
BEGIN;

DROP TABLE IF EXISTS comercial_envio;
DROP INDEX IF EXISTS ux_chamado_cobranca;
DROP INDEX IF EXISTS ix_chamado_atualizado;
ALTER TABLE chamado
    DROP COLUMN IF EXISTS tipo,
    DROP COLUMN IF EXISTS id_cobranca,
    DROP COLUMN IF EXISTS encerrado_por,
    DROP COLUMN IF EXISTS encerrado_em,
    DROP COLUMN IF EXISTS loja_lida_ate;

DELETE FROM delivery_tracking_schema_versions WHERE version = '20261217_03_cobranca_no_chat';

COMMIT;
