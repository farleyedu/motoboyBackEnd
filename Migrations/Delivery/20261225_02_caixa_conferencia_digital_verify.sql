-- Verificacao (somente leitura) de 20261225_01_caixa_conferencia_digital.sql. Cada linha deve dar ok = true.
SELECT 'gestao_caixa_dias.conferencia_digital' AS item, EXISTS (SELECT 1 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'gestao_caixa_dias' AND column_name = 'conferencia_digital') AS ok
UNION ALL SELECT 'gestao_caixa_turnos.conferencia_digital', EXISTS (SELECT 1 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'gestao_caixa_turnos' AND column_name = 'conferencia_digital')
UNION ALL SELECT 'gestao_caixa_contagens: sequencia, cega, substituida_em, digital', (SELECT count(*) = 4 FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'gestao_caixa_contagens'
          AND column_name IN ('sequencia', 'cega', 'substituida_em', 'digital'))
UNION ALL SELECT 'gatilho de contagens usa a guarda nova', EXISTS (SELECT 1 FROM pg_trigger t JOIN pg_proc p ON p.oid = t.tgfoid
        WHERE t.tgrelid = 'gestao_caixa_contagens'::regclass AND t.tgname = 'gestao_caixa_contagens_imutavel'
          AND p.proname = 'gestao_caixa_contagens_guarda');
