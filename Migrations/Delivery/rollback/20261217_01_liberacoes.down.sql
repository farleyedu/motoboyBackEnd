-- Desfaz a 20261217_01: perde o registro das liberações (extras, cobranças e módulos ficam como estão).
-- Publique antes o código anterior. Com cobrança do tipo 'liberacao' gravada, as regras antigas da cobrança não voltam.
BEGIN;

DROP TABLE IF EXISTS comercial_liberacao_ciclo;
DROP TABLE IF EXISTS comercial_liberacao;
ALTER TABLE comercial_cobranca DROP COLUMN IF EXISTS itens_valor;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM comercial_cobranca WHERE tipo = 'liberacao') THEN
        ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS comercial_cobranca_tipo_check;
        ALTER TABLE comercial_cobranca ADD CONSTRAINT comercial_cobranca_tipo_check CHECK (tipo IN ('ciclo', 'upgrade', 'compra_extra'));
        ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS ck_comercial_cobranca_ref;
        ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_ref CHECK (
            (tipo = 'ciclo' AND id_ciclo IS NOT NULL AND id_assinatura IS NOT NULL) OR
            (tipo = 'upgrade' AND id_assinatura IS NOT NULL) OR
            (tipo = 'compra_extra' AND id_compra IS NOT NULL));
    END IF;
END $$;

DELETE FROM delivery_tracking_schema_versions WHERE version = '20261217_01_liberacoes';

COMMIT;
