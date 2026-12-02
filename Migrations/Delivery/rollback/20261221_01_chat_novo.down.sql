-- Desfaz a 20261221_01. APAGA: reações, metadado de mídia, chaves de envio, carimbo de pronto e eventos de pedido desta migração.
-- As mensagens, conversas e pedidos ficam. Volte antes a API para a versão anterior. Os arquivos no R2 não são apagados.
-- ix_mensagens_conversa_criacao já existia antes (criado pela API) e fica.
BEGIN;
DROP TRIGGER IF EXISTS tr_chat_conversa_humana ON conversas;
DROP FUNCTION IF EXISTS chat_conversa_humana();
DROP TABLE IF EXISTS mensagem_envio;
DROP TABLE IF EXISTS mensagem_reacao;
DROP TABLE IF EXISTS mensagem_midia;
DROP TABLE IF EXISTS chat_arquivo;
DROP TABLE IF EXISTS pedido_evento;
DROP INDEX IF EXISTS ix_conversas_loja_atualizacao;
DROP INDEX IF EXISTS ix_pedido_loja_cliente;
ALTER TABLE pedido DROP COLUMN IF EXISTS pronto_em;
ALTER TABLE pedido DROP COLUMN IF EXISTS pronto_por;
ALTER TABLE conversas DROP COLUMN IF EXISTS humano_desde;
ALTER TABLE conversas DROP COLUMN IF EXISTS humano_origem;
ALTER TABLE mensagens DROP COLUMN IF EXISTS autor_tipo;
ALTER TABLE mensagens DROP COLUMN IF EXISTS resposta_a;
ALTER TABLE mensagens DROP COLUMN IF EXISTS resposta_provedor;
DROP FUNCTION IF EXISTS chat_autor(TEXT, TEXT, TEXT);
DROP FUNCTION IF EXISTS chat_normalizar(TEXT);
DROP FUNCTION IF EXISTS chat_status_humano(TEXT, TEXT, BOOLEAN);
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261221_01_chat_novo';
COMMIT;
