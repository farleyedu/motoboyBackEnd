-- Ficha da loja, fase 1: primeira abertura de cada loja em cada dia de operacao. Aditiva e idempotente.
--   * Uma linha por loja e dia (data local do turno, no fuso da loja). A primeira abertura vence (ON CONFLICT DO NOTHING).
--   * origem: 'abrir_loja' (clicou em Abrir a loja) ou 'pedido' (um colaborador mexeu num pedido). Abrir pelo horario nao grava.
--   * inicio_previsto: inicio do horario do dia ANTES da abertura (abrir-hoje reescreve a excecao do dia), usado para o atraso.
-- Rollback: rollback/20261128_02_loja_abertura_rollback.sql
BEGIN;

CREATE TABLE IF NOT EXISTS loja_abertura (
    estabelecimento_id UUID        NOT NULL REFERENCES estabelecimentos (id) ON DELETE CASCADE,
    data_local         DATE        NOT NULL,
    aberta_em          TIMESTAMPTZ NOT NULL,
    usuario_id         INTEGER     NULL,
    origem             TEXT        NOT NULL CHECK (origem IN ('abrir_loja', 'pedido')),
    inicio_previsto    TIME        NULL,
    criado_em          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (estabelecimento_id, data_local)
);

COMMIT;
