-- Verificação da 20261223_01_ficha_da_loja: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela de contatos' AS item, to_regclass('gestao_contatos_loja') IS NOT NULL AS ok
UNION ALL SELECT 'indice unico do telefone', to_regclass('ux_gestao_contatos_loja_telefone') IS NOT NULL
UNION ALL SELECT 'colunas da cobranca', (SELECT count(*) FROM information_schema.columns
    WHERE table_schema = current_schema() AND table_name = 'comercial_cobranca'
      AND column_name IN ('valor_original', 'isenta_motivo', 'isenta_por', 'isenta_em', 'baixa_forma', 'baixa_observacao')) = 6
UNION ALL SELECT 'cobranca aceita isenta', EXISTS (SELECT 1 FROM pg_constraint
    WHERE conname = 'ck_comercial_cobranca_status' AND conrelid = to_regclass('comercial_cobranca') AND pg_get_constraintdef(oid) LIKE '%isenta%')
UNION ALL SELECT 'motivo de modulo desligado', EXISTS (SELECT 1 FROM information_schema.columns
    WHERE table_schema = current_schema() AND table_name = 'estabelecimentos' AND column_name = 'modulos_desligados_motivo')
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261223_01_ficha_da_loja');
