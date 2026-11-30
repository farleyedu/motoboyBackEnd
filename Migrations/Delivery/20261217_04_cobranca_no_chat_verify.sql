-- Verificação da 20261217_03_cobranca_no_chat: só leitura. Cada linha deve ter ok = true.
SELECT 'colunas do chamado' AS item, (SELECT count(*) FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = 'chamado' AND column_name IN
        ('tipo', 'id_cobranca', 'encerrado_por', 'encerrado_em', 'loja_lida_ate')) = 5 AS ok
UNION ALL SELECT 'uma conversa por cobranca', to_regclass('ux_chamado_cobranca') IS NOT NULL
UNION ALL SELECT 'tabela de envios', to_regclass('comercial_envio') IS NOT NULL
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261217_03_cobranca_no_chat');
