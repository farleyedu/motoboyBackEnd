-- Ficha da loja, fase 2: fluxo da implantacao. Aditiva e idempotente. Exige 20261127_01_acompanhamento_fases.
--   * caminho: com teste ou direto para operar. Nulo = vale o que a proposta previa (dados->>'comTeste').
--   * acompanhamento_implantacao_item: desde quando cada item do checklist espera, quando e por quem foi feito.
--   * acompanhamento_evento: um fato da implantacao = uma linha (chave unica por acompanhamento evita repetir).
--   * acompanhamento_pedido_teste: no maximo um pedido de teste em andamento por acompanhamento.
--   * acompanhamento_desconto: so registro do combinado; nao altera cobranca.
-- Rollback: rollback/20261128_03_acompanhamento_implantacao_rollback.sql
BEGIN;

ALTER TABLE acompanhamento ADD COLUMN IF NOT EXISTS caminho TEXT NULL;
ALTER TABLE acompanhamento ADD COLUMN IF NOT EXISTS implantacao_pausa_ate DATE NULL;
ALTER TABLE acompanhamento ADD COLUMN IF NOT EXISTS implantacao_pausa_motivo TEXT NULL;
ALTER TABLE acompanhamento DROP CONSTRAINT IF EXISTS ck_acompanhamento_caminho;
ALTER TABLE acompanhamento ADD CONSTRAINT ck_acompanhamento_caminho CHECK (caminho IN ('teste', 'direto'));

CREATE TABLE IF NOT EXISTS acompanhamento_implantacao_item (
    acompanhamento_id UUID        NOT NULL REFERENCES acompanhamento (id) ON DELETE CASCADE,
    chave             TEXT        NOT NULL,
    esperando_desde   TIMESTAMPTZ NULL,
    feito_em          TIMESTAMPTZ NULL,
    feito_por         INTEGER     NULL,
    PRIMARY KEY (acompanhamento_id, chave)
);

CREATE TABLE IF NOT EXISTS acompanhamento_evento (
    id                BIGSERIAL   PRIMARY KEY,
    acompanhamento_id UUID        NOT NULL REFERENCES acompanhamento (id) ON DELETE CASCADE,
    grupo             TEXT        NOT NULL CHECK (grupo IN ('marco', 'contato', 'implantacao')),
    titulo            TEXT        NOT NULL,
    detalhe           TEXT        NULL,
    usuario_id        INTEGER     NULL,
    em                TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    chave             TEXT        NULL
);
CREATE INDEX IF NOT EXISTS ix_acompanhamento_evento ON acompanhamento_evento (acompanhamento_id, em DESC);
CREATE UNIQUE INDEX IF NOT EXISTS ux_acompanhamento_evento_chave ON acompanhamento_evento (acompanhamento_id, chave) WHERE chave IS NOT NULL;

CREATE TABLE IF NOT EXISTS acompanhamento_pedido_teste (
    id                UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    acompanhamento_id UUID        NOT NULL REFERENCES acompanhamento (id) ON DELETE CASCADE,
    estabelecimento_id UUID       NOT NULL REFERENCES estabelecimentos (id) ON DELETE CASCADE,
    pedido_id         INTEGER     NULL,
    criado_por        INTEGER     NULL,
    criado_em         TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    aceito_em         TIMESTAMPTZ NULL,
    avisado_em        TIMESTAMPTZ NULL,
    saiu_em           TIMESTAMPTZ NULL,
    entregue_em       TIMESTAMPTZ NULL,
    cancelado_em      TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_acompanhamento_pedido_teste_aberto
    ON acompanhamento_pedido_teste (acompanhamento_id) WHERE entregue_em IS NULL AND cancelado_em IS NULL;

CREATE TABLE IF NOT EXISTS acompanhamento_desconto (
    id                BIGSERIAL   PRIMARY KEY,
    acompanhamento_id UUID        NOT NULL REFERENCES acompanhamento (id) ON DELETE CASCADE,
    valor             NUMERIC(10,2) NOT NULL CHECK (valor > 0),
    meses             INTEGER     NOT NULL CHECK (meses BETWEEN 1 AND 12),
    motivo            TEXT        NOT NULL,
    chave_idempotencia TEXT       NOT NULL,
    criado_por        INTEGER     NULL,
    criado_em         TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (acompanhamento_id, chave_idempotencia)
);

COMMIT;
