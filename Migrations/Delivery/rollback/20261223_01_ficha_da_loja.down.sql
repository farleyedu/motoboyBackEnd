-- Desfaz a 20261223_01: some o cadastro de contatos salvos e o motivo de modulo desligado.
-- Publique antes o codigo anterior. Cobranca isenta (valor 0) impede voltar a regra "valor > 0": vire cancelada antes (ou restaure o valor).
BEGIN;

DROP TABLE IF EXISTS gestao_contatos_loja;
ALTER TABLE estabelecimentos DROP COLUMN IF EXISTS modulos_desligados_motivo;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM comercial_cobranca WHERE status = 'isenta') THEN
        ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS ck_comercial_cobranca_isenta;
        ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS ck_comercial_cobranca_valor;
        ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS ck_comercial_cobranca_status;
        ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_status CHECK (status IN ('aberta', 'processando', 'paga', 'cancelada'));
        ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_valor CHECK (valor > 0);
    END IF;
END $$;
ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS ck_comercial_cobranca_baixa_forma;
ALTER TABLE comercial_cobranca DROP COLUMN IF EXISTS valor_original;
ALTER TABLE comercial_cobranca DROP COLUMN IF EXISTS isenta_motivo;
ALTER TABLE comercial_cobranca DROP COLUMN IF EXISTS isenta_por;
ALTER TABLE comercial_cobranca DROP COLUMN IF EXISTS isenta_em;
ALTER TABLE comercial_cobranca DROP COLUMN IF EXISTS baixa_forma;
ALTER TABLE comercial_cobranca DROP COLUMN IF EXISTS baixa_observacao;

DELETE FROM delivery_tracking_schema_versions WHERE version = '20261223_01_ficha_da_loja';

COMMIT;
