-- Verificação da 20270106_01_mesas_gorjeta: só leitura. Cada linha deve ter ok = true.
SELECT 'tabela mesa_gorjeta' AS item, to_regclass('mesa_gorjeta') IS NOT NULL AS ok
UNION ALL SELECT 'tabela mesa_repasse', to_regclass('mesa_repasse') IS NOT NULL
UNION ALL SELECT 'tabela mesa_avaliacao', to_regclass('mesa_avaliacao') IS NOT NULL
UNION ALL SELECT 'gorjeta direto+fundo=valor',
    EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'mesa_gorjeta'::regclass
            AND pg_get_constraintdef(oid) LIKE '%direto + fundo%')
UNION ALL SELECT 'gorjeta dinheiro_mao casa com a forma',
    EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'mesa_gorjeta'::regclass
            AND pg_get_constraintdef(oid) LIKE '%dinheiro_mao%')
UNION ALL SELECT 'repasse direto|fundo',
    EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'mesa_repasse'::regclass
            AND pg_get_constraintdef(oid) LIKE '%direto%fundo%')
UNION ALL SELECT 'avaliação anônima sem autor',
    EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'mesa_avaliacao'::regclass
            AND pg_get_constraintdef(oid) LIKE '%anonima%')
UNION ALL SELECT 'uma avaliação por comanda', EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = 'ux_mesa_avaliacao_comanda')
UNION ALL SELECT 'gorjeta sem delete', EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = 'mesa_gorjeta_sem_delete')
UNION ALL SELECT 'repasse sem delete', EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = 'mesa_repasse_sem_delete')
UNION ALL SELECT 'versão registrada',
    EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270106_01_mesas_gorjeta');
