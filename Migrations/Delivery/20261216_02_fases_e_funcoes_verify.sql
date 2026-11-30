-- Verificação da 20261216_01_fases_e_funcoes: só leitura. Cada linha deve ter ok = true.
SELECT 'colunas de fase e funcoes' AS item, (SELECT count(*) FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'estabelecimentos' AND column_name IN
        ('modulos_teste_confirmado_em', 'modulos_teste_conjunto', 'funcoes_desligadas_teste', 'funcoes_desligadas_plano')) = 4 AS ok
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261216_01_fases_e_funcoes');
