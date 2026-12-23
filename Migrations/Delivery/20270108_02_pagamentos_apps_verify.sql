-- Verificacao somente leitura da origem 'apps'.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_pagamento_intent_conta' AND conrelid = 'pagamento_intent'::regclass
                    AND pg_get_constraintdef(oid) LIKE '%apps%') THEN
        RAISE EXCEPTION 'ck_pagamento_intent_conta sem a origem apps';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_pagamento_intent_conta' AND conrelid = 'pagamento_intent'::regclass
                    AND pg_get_constraintdef(oid) LIKE '%id_infinitepay_zippy_versao IS NOT NULL%') THEN
        RAISE EXCEPTION 'ck_pagamento_intent_conta perdeu a regra da InfinitePay da Zippy (20261202)';
    END IF;
    IF EXISTS (SELECT 1 FROM pagamento_intent WHERE origem = 'apps' AND (conta_tipo <> 'loja' OR id_conta_loja IS NULL)) THEN
        RAISE EXCEPTION 'Venda dos apps fora da conta conectada';
    END IF;
END $$;
