-- Verificação da 20261221_01_chat_novo: só leitura. Cada linha deve ter ok = true.
SELECT 'colunas de mensagens' AS item,
       (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'mensagens'
           AND column_name IN ('autor_tipo', 'resposta_a', 'resposta_provedor')) = 3 AS ok
UNION ALL SELECT 'colunas de conversas',
       (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'conversas'
           AND column_name IN ('humano_desde', 'humano_origem')) = 2
UNION ALL SELECT 'colunas de pedido',
       (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'pedido'
           AND column_name IN ('pronto_em', 'pronto_por')) = 2
UNION ALL SELECT 'tabelas novas',
       to_regclass('chat_arquivo') IS NOT NULL AND to_regclass('mensagem_midia') IS NOT NULL AND to_regclass('mensagem_reacao') IS NOT NULL
       AND to_regclass('mensagem_envio') IS NOT NULL AND to_regclass('pedido_evento') IS NOT NULL
UNION ALL SELECT 'gatilho da conversa humana',
       EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = 'tr_chat_conversa_humana' AND tgrelid = to_regclass('conversas'))
UNION ALL SELECT 'funcoes',
       chat_autor(NULL, 'saida', 'bot') = 'robo' AND chat_autor(NULL, 'saida', 'Iara') = 'humano' AND chat_autor(NULL, 'saida', 'Motoboy Léo') = 'motoboy'
       AND chat_autor(NULL, 'saida', 'sistema') = 'sistema' AND chat_normalizar('Ação É') = 'acao e'
UNION ALL SELECT 'nenhuma conversa fora do atendimento humano com espera',
       NOT EXISTS (SELECT 1 FROM conversas WHERE humano_desde IS NOT NULL AND NOT chat_status_humano(status_atendimento, estado::text, id_agente_atribuido IS NOT NULL))
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261221_01_chat_novo');
