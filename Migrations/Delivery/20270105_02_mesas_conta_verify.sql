-- Verificação da 20270105_01_mesas_conta: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela mesa_pagamento' AS item, to_regclass('mesa_pagamento') IS NOT NULL AS ok
UNION ALL SELECT 'tabela mesa_divisao', to_regclass('mesa_divisao') IS NOT NULL
UNION ALL SELECT 'tabela mesa_credito', to_regclass('mesa_credito') IS NOT NULL
UNION ALL SELECT 'tabela mesa_desconto', to_regclass('mesa_desconto') IS NOT NULL
UNION ALL SELECT 'tabela mesa_isencao', to_regclass('mesa_isencao') IS NOT NULL
UNION ALL SELECT 'tabela mesa_cobranca_maquininha', to_regclass('mesa_cobranca_maquininha') IS NOT NULL
UNION ALL SELECT 'tabela mesa_entrega_caixa', to_regclass('mesa_entrega_caixa') IS NOT NULL
UNION ALL SELECT 'estorno único', EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = 'ux_mesa_pagamento_estorna')
UNION ALL SELECT 'uma divisão ativa', EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = 'ux_mesa_divisao_ativa')
UNION ALL SELECT 'modalidade salao no pedido',
    EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_pedido_modalidade'
            AND pg_get_constraintdef(oid) LIKE '%salao%')
UNION ALL SELECT 'origem salao no pedido',
    EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_pedido_origem'
            AND pg_get_constraintdef(oid) LIKE '%salao%')
UNION ALL SELECT 'pedido da sessão é INTEGER',
    EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid = to_regclass('mesa_sessao') AND attname = 'pedido_id' AND atttypid = 'integer'::regtype)
UNION ALL SELECT 'versão registrada',
    EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270105_01_mesas_conta');
