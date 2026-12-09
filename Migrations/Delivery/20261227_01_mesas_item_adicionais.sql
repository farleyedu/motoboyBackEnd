-- Adicional pago na mesa: o preço do item passa a incluir os adicionais e aqui fica o que foi cobrado (para a conta e o comprovante).
BEGIN;

DO $$
BEGIN
    IF to_regclass('mesa_item') IS NULL THEN
        RAISE EXCEPTION 'mesas_item_adicionais requer 20261207_01_mesas_pedidos';
    END IF;
END $$;

ALTER TABLE mesa_item ADD COLUMN IF NOT EXISTS adicionais JSONB NOT NULL DEFAULT '[]'::jsonb;

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261227_01_mesas_item_adicionais')
ON CONFLICT (version) DO NOTHING;

COMMIT;
