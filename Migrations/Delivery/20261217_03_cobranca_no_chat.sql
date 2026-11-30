-- Cobrança e cadastro de cartão conversados no chamado, e o registro de cada envio (chat, WhatsApp da Zippy ou pessoal).
-- Aditiva e idempotente. Rollback em rollback/20261217_03_cobranca_no_chat.down.sql.
BEGIN;

DO $$
BEGIN
    IF to_regclass('chamado') IS NULL OR to_regclass('comercial_cobranca') IS NULL THEN
        RAISE EXCEPTION 'cobranca_no_chat requer 20261028_03_chamados e 20261101_40_assinaturas';
    END IF;
END $$;

ALTER TABLE chamado ADD COLUMN IF NOT EXISTS tipo TEXT NOT NULL DEFAULT 'comum';
ALTER TABLE chamado DROP CONSTRAINT IF EXISTS ck_chamado_tipo;
ALTER TABLE chamado ADD CONSTRAINT ck_chamado_tipo CHECK (tipo IN ('comum', 'cobranca', 'cartao'));
ALTER TABLE chamado ADD COLUMN IF NOT EXISTS id_cobranca UUID NULL REFERENCES comercial_cobranca (id) ON DELETE SET NULL;
ALTER TABLE chamado ADD COLUMN IF NOT EXISTS encerrado_por TEXT NULL;
ALTER TABLE chamado DROP CONSTRAINT IF EXISTS ck_chamado_encerrado_por;
ALTER TABLE chamado ADD CONSTRAINT ck_chamado_encerrado_por CHECK (encerrado_por IN ('gestao', 'loja', 'pagamento', 'cartao'));
ALTER TABLE chamado ADD COLUMN IF NOT EXISTS encerrado_em TIMESTAMPTZ NULL;

-- Última mensagem que a loja leu. As conversas que já existem entram como lidas (só na primeira execução).
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns
                    WHERE table_schema = current_schema() AND table_name = 'chamado' AND column_name = 'loja_lida_ate') THEN
        ALTER TABLE chamado ADD COLUMN loja_lida_ate BIGINT NOT NULL DEFAULT 0;
        UPDATE chamado c SET loja_lida_ate = COALESCE((SELECT MAX(m.id) FROM chamado_mensagem m WHERE m.chamado_id = c.id), 0);
    END IF;
END $$;

-- Uma conversa por cobrança.
CREATE UNIQUE INDEX IF NOT EXISTS ux_chamado_cobranca ON chamado (id_cobranca) WHERE id_cobranca IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_chamado_atualizado ON chamado (atualizado_em);

CREATE TABLE IF NOT EXISTS comercial_envio (
    id                  UUID PRIMARY KEY,
    id_estabelecimento  UUID NOT NULL REFERENCES estabelecimentos (id) ON DELETE CASCADE,
    tipo                TEXT NOT NULL CHECK (tipo IN ('comum', 'cobranca', 'cartao')),
    id_cobranca         UUID NULL REFERENCES comercial_cobranca (id) ON DELETE SET NULL,
    chamado_id          BIGINT NULL REFERENCES chamado (id) ON DELETE SET NULL,
    canal               TEXT NOT NULL CHECK (canal IN ('chat', 'whatsapp_zippy', 'meu_whatsapp')),
    texto               TEXT NOT NULL,
    link                TEXT NULL,
    id_mensagem         UUID NULL,
    link_whatsapp       TEXT NULL,
    situacao            TEXT NOT NULL CHECK (situacao IN ('enviado', 'aguardando_confirmacao', 'enviado_por_fora')),
    autor_id            INTEGER NOT NULL,
    chave               TEXT NOT NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    confirmado_em       TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_comercial_envio_chave ON comercial_envio (autor_id, chave);
CREATE INDEX IF NOT EXISTS ix_comercial_envio_loja ON comercial_envio (id_estabelecimento, criado_em DESC);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261217_03_cobranca_no_chat')
ON CONFLICT (version) DO NOTHING;

COMMIT;
