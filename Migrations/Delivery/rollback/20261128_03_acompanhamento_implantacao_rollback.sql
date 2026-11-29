-- Desfaz 20261128_03_acompanhamento_implantacao.sql. Apaga o checklist, os eventos, os pedidos de teste registrados e os descontos
-- anotados (os pedidos em si ficam na tabela pedido, com origem 'simulador').
BEGIN;

DROP TABLE IF EXISTS acompanhamento_desconto;
DROP TABLE IF EXISTS acompanhamento_pedido_teste;
DROP TABLE IF EXISTS acompanhamento_evento;
DROP TABLE IF EXISTS acompanhamento_implantacao_item;
ALTER TABLE acompanhamento DROP CONSTRAINT IF EXISTS ck_acompanhamento_caminho;
ALTER TABLE acompanhamento DROP COLUMN IF EXISTS caminho;
ALTER TABLE acompanhamento DROP COLUMN IF EXISTS implantacao_pausa_ate;
ALTER TABLE acompanhamento DROP COLUMN IF EXISTS implantacao_pausa_motivo;

COMMIT;
