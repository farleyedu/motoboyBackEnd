-- Verificacao (somente leitura) de 20261226_01_caixa_trocar_forma.sql. Cada linha deve dar ok = true.
SELECT 'gestao_caixa_solicitacoes: linha, forma_anterior, forma_nova' AS item, (SELECT count(*) = 3 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'gestao_caixa_solicitacoes'
          AND column_name IN ('linha', 'forma_anterior', 'forma_nova')) AS ok
UNION ALL SELECT 'tipo aceita trocar_forma', EXISTS (SELECT 1 FROM pg_constraint
        WHERE conrelid = 'gestao_caixa_solicitacoes'::regclass AND conname = 'ck_caixa_solic_tipo'
          AND pg_get_constraintdef(oid) LIKE '%trocar_forma%')
UNION ALL SELECT 'um pedido de troca pendente por linha', to_regclass('ux_caixa_solic_forma_pendente') IS NOT NULL;
