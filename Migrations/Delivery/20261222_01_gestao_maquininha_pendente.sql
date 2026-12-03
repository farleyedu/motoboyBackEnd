-- Gestao, Caixa: Pix/cartao pago na maquininha propria da loja, sem conta "maquininha" cadastrada, nao pode voltar a cobrar o cliente.
-- Conta recebivel "Maquininha a conciliar" (subtipo novo): recebe o que o cliente pagou ate a loja vincular a maquininha/adquirente.
-- Nao exige banco nem adquirente. Criada pelo servico na primeira vez que precisa. Requer 20261130_01_gestao_adiantamentos.sql.
-- Aditiva e idempotente.
BEGIN;

ALTER TABLE gestao_contas DROP CONSTRAINT IF EXISTS gestao_contas_subtipo_check;
ALTER TABLE gestao_contas ADD CONSTRAINT gestao_contas_subtipo_check
    CHECK (subtipo IN ('ifood', 'maquininha', 'motoboys', 'adiantamentos', 'maquininha_pendente', 'outro'));

COMMIT;
