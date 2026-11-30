-- Registro único de liberação (plano, módulo, função ou extra): quanto, até quando e quando libera. Os extras continuam em
-- compra_extra e as dívidas em comercial_cobranca; aqui fica a condição que a Gestão deu. Aditiva e idempotente.
-- Rollback em rollback/20261217_01_liberacoes.down.sql.
BEGIN;

DO $$
BEGIN
    IF to_regclass('compra_extra') IS NULL OR to_regclass('comercial_cobranca') IS NULL THEN
        RAISE EXCEPTION 'liberacoes requer 20261101_40_assinaturas';
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS comercial_liberacao (
    id                  UUID PRIMARY KEY,
    id_estabelecimento  UUID NOT NULL REFERENCES estabelecimentos (id) ON DELETE CASCADE,
    tipo                TEXT NOT NULL CHECK (tipo IN ('plano', 'modulo', 'funcao', 'extra')),
    -- plano: chave do pacote | modulo: nome do painel | funcao: Area.acao | extra: id do produto avulso.
    chave               TEXT NOT NULL,
    nome                TEXT NOT NULL,
    lista               TEXT NOT NULL DEFAULT 'plano' CHECK (lista IN ('teste', 'plano')),
    preco_normal        NUMERIC(10, 2) NOT NULL CHECK (preco_normal >= 0),
    preco_cobrado       NUMERIC(10, 2) NOT NULL CHECK (preco_cobrado >= 0),
    condicao            TEXT NOT NULL CHECK (condicao IN ('normal', 'desconto', 'cortesia')),
    valido_ate          TIMESTAMPTZ NULL,
    mensalidades        INTEGER NULL CHECK (mensalidades BETWEEN 1 AND 120),
    recorrente          BOOLEAN NOT NULL DEFAULT FALSE,
    libera              TEXT NOT NULL CHECK (libera IN ('agora', 'apos_pagamento')),
    id_cobranca         UUID NULL REFERENCES comercial_cobranca (id) ON DELETE SET NULL,
    id_compra           UUID NULL REFERENCES compra_extra (id) ON DELETE CASCADE,
    situacao            TEXT NOT NULL CHECK (situacao IN ('aguardando_pagamento', 'ativa', 'vencida', 'removida')),
    motivo              TEXT NULL,
    autor_id            INTEGER NULL,
    historico           JSONB NOT NULL DEFAULT '[]'::jsonb,
    ativada_em          TIMESTAMPTZ NULL,
    encerrada_em        TIMESTAMPTZ NULL,
    criada_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    atualizada_em       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_comercial_liberacao_loja ON comercial_liberacao (id_estabelecimento, criada_em DESC);
CREATE INDEX IF NOT EXISTS ix_comercial_liberacao_vivas ON comercial_liberacao (situacao) WHERE situacao IN ('aguardando_pagamento', 'ativa');
CREATE INDEX IF NOT EXISTS ix_comercial_liberacao_cobranca ON comercial_liberacao (id_cobranca) WHERE id_cobranca IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ux_comercial_liberacao_compra ON comercial_liberacao (id_compra) WHERE id_compra IS NOT NULL;

-- Em quais mensalidades a liberação entrou, e quanto somou (zero no plano e na cortesia). É o que conta as "X mensalidades".
CREATE TABLE IF NOT EXISTS comercial_liberacao_ciclo (
    id_liberacao  UUID NOT NULL REFERENCES comercial_liberacao (id) ON DELETE CASCADE,
    id_ciclo      UUID NOT NULL REFERENCES assinatura_ciclo (id) ON DELETE CASCADE,
    valor         NUMERIC(12, 2) NOT NULL DEFAULT 0 CHECK (valor >= 0),
    PRIMARY KEY (id_liberacao, id_ciclo)
);
CREATE INDEX IF NOT EXISTS ix_comercial_liberacao_ciclo ON comercial_liberacao_ciclo (id_ciclo);

-- Parte do valor da mensalidade que vem dos itens mensais.
ALTER TABLE comercial_cobranca ADD COLUMN IF NOT EXISTS itens_valor NUMERIC(12, 2) NOT NULL DEFAULT 0;

-- Cobrança avulsa de módulo ou função liberados.
ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS comercial_cobranca_tipo_check;
ALTER TABLE comercial_cobranca ADD CONSTRAINT comercial_cobranca_tipo_check CHECK (tipo IN ('ciclo', 'upgrade', 'compra_extra', 'liberacao'));
ALTER TABLE comercial_cobranca DROP CONSTRAINT IF EXISTS ck_comercial_cobranca_ref;
ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_ref CHECK (
    (tipo = 'ciclo' AND id_ciclo IS NOT NULL AND id_assinatura IS NOT NULL) OR
    (tipo = 'upgrade' AND id_assinatura IS NOT NULL) OR
    (tipo = 'compra_extra' AND id_compra IS NOT NULL) OR
    tipo = 'liberacao');

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261217_01_liberacoes')
ON CONFLICT (version) DO NOTHING;

COMMIT;
