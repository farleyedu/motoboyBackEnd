-- Rollback da 20270105_01_mesas_conta. Volta os CHECK do pedido ao estado anterior (sem 'salao').
BEGIN;

DROP TABLE IF EXISTS mesa_entrega_caixa;
DROP TABLE IF EXISTS mesa_cobranca_maquininha;
DROP TABLE IF EXISTS mesa_isencao;
DROP TABLE IF EXISTS mesa_desconto;
DROP TABLE IF EXISTS mesa_credito;
DROP TABLE IF EXISTS mesa_divisao;
DROP TABLE IF EXISTS mesa_pagamento;

ALTER TABLE pedido DROP CONSTRAINT IF EXISTS ck_pedido_modalidade;
ALTER TABLE pedido ADD CONSTRAINT ck_pedido_modalidade
    CHECK (modalidade IS NULL OR modalidade IN ('retirada', 'delivery'));
ALTER TABLE pedido DROP CONSTRAINT IF EXISTS ck_pedido_origem;
ALTER TABLE pedido ADD CONSTRAINT ck_pedido_origem
    CHECK (origem IN ('atendente', 'cardapio_web', 'ifood', 'ia_whatsapp', 'simulador'));

-- Volta ao tipo do P07 (sem a ponte, o vínculo com o pedido salão deixa de existir).
ALTER TABLE mesa_sessao ALTER COLUMN pedido_id TYPE UUID USING NULL::uuid;

DELETE FROM delivery_tracking_schema_versions WHERE version = '20270105_01_mesas_conta';

COMMIT;
