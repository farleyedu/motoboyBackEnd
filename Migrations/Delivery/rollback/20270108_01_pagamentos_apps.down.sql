BEGIN;
-- So volta se nao houver venda dos apps: historico de dinheiro nunca e apagado aqui.
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM pagamento_intent WHERE origem = 'apps') THEN RAISE EXCEPTION 'Ha vendas dos apps; rollback recusado'; END IF;
END $$;
DROP INDEX IF EXISTS ix_pagamento_intent_apps;
ALTER TABLE pagamento_intent DROP COLUMN IF EXISTS produto;
ALTER TABLE pagamento_intent DROP CONSTRAINT IF EXISTS pagamento_intent_origem_check;
ALTER TABLE pagamento_intent ADD CONSTRAINT pagamento_intent_origem_check CHECK (origem IN ('cardapio', 'chat', 'assinatura', 'compra_extra'));
ALTER TABLE pagamento_intent DROP CONSTRAINT IF EXISTS ck_pagamento_intent_conta;
ALTER TABLE pagamento_intent ADD CONSTRAINT ck_pagamento_intent_conta CHECK (
    (provedor = 'mercadopago' AND origem IN ('cardapio', 'chat') AND conta_tipo = 'loja'
        AND id_conta_loja IS NOT NULL AND id_conta_zippy IS NULL AND id_infinitepay_conta_versao IS NULL AND id_infinitepay_zippy_versao IS NULL)
    OR (provedor = 'mercadopago' AND origem IN ('assinatura', 'compra_extra') AND conta_tipo = 'zippy'
        AND id_conta_zippy IS NOT NULL AND id_conta_loja IS NULL AND id_infinitepay_conta_versao IS NULL AND id_infinitepay_zippy_versao IS NULL)
    OR (provedor = 'infinitepay' AND origem IN ('cardapio', 'chat') AND conta_tipo = 'loja'
        AND id_conta_loja IS NULL AND id_conta_zippy IS NULL AND id_infinitepay_conta_versao IS NOT NULL AND id_infinitepay_zippy_versao IS NULL)
    OR (provedor = 'infinitepay' AND origem IN ('assinatura', 'compra_extra') AND conta_tipo = 'zippy'
        AND id_conta_loja IS NULL AND id_conta_zippy IS NULL AND id_infinitepay_conta_versao IS NULL AND id_infinitepay_zippy_versao IS NOT NULL)
);
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270108_01_pagamentos_apps';
COMMIT;
