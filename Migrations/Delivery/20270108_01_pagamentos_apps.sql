BEGIN;

-- Origem 'apps': venda de outro sistema do dono (Payments/Apps), sempre na conta Mercado Pago conectada pela loja dele.
-- Aditivo: as origens que ja existiam ficam exatamente como estavam.
ALTER TABLE pagamento_intent DROP CONSTRAINT IF EXISTS pagamento_intent_origem_check;
ALTER TABLE pagamento_intent ADD CONSTRAINT pagamento_intent_origem_check
    CHECK (origem IN ('cardapio', 'chat', 'assinatura', 'compra_extra', 'apps'));

ALTER TABLE pagamento_intent DROP CONSTRAINT IF EXISTS ck_pagamento_intent_conta;
ALTER TABLE pagamento_intent ADD CONSTRAINT ck_pagamento_intent_conta CHECK (
    (provedor = 'mercadopago' AND origem IN ('cardapio', 'chat', 'apps') AND conta_tipo = 'loja'
        AND id_conta_loja IS NOT NULL AND id_conta_zippy IS NULL AND id_infinitepay_conta_versao IS NULL AND id_infinitepay_zippy_versao IS NULL)
    OR (provedor = 'mercadopago' AND origem IN ('assinatura', 'compra_extra') AND conta_tipo = 'zippy'
        AND id_conta_zippy IS NOT NULL AND id_conta_loja IS NULL AND id_infinitepay_conta_versao IS NULL AND id_infinitepay_zippy_versao IS NULL)
    OR (provedor = 'infinitepay' AND origem IN ('cardapio', 'chat') AND conta_tipo = 'loja'
        AND id_conta_loja IS NULL AND id_conta_zippy IS NULL AND id_infinitepay_conta_versao IS NOT NULL AND id_infinitepay_zippy_versao IS NULL)
    OR (provedor = 'infinitepay' AND origem IN ('assinatura', 'compra_extra') AND conta_tipo = 'zippy'
        AND id_conta_loja IS NULL AND id_conta_zippy IS NULL AND id_infinitepay_conta_versao IS NULL AND id_infinitepay_zippy_versao IS NOT NULL)
);

-- O que o sistema vendeu (cartinhas, manancial...). Vazio nas vendas da propria Zippy.
ALTER TABLE pagamento_intent ADD COLUMN IF NOT EXISTS produto varchar(40);

-- O sistema dos apps pergunta de minuto em minuto o que mudou.
CREATE INDEX IF NOT EXISTS ix_pagamento_intent_apps ON pagamento_intent (id_estabelecimento, updated_at) WHERE origem = 'apps';

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270108_01_pagamentos_apps') ON CONFLICT (version) DO NOTHING;

COMMIT;
