-- Mesas P12: aparelhos que recebem os avisos do garçom (prato pronto, chamado, pedido, conta). Aditiva e idempotente.
-- Um aparelho tem um dono por vez: entrar com outra conta no mesmo celular troca o dono da linha.
-- Rollback em rollback/20261218_01_mesas_push_garcom.down.sql.
BEGIN;

DO $$
BEGIN
    IF to_regclass('mesa_sessao') IS NULL OR to_regclass('gestao_ponto') IS NULL THEN
        RAISE EXCEPTION 'mesas_push_garcom requer 20261204_01_gestao_ponto e 20261206_01_mesas_sessao';
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS mesa_push_aparelho (
    -- Expo: o próprio token. Web: 'web:' + SHA-256 do endereço da inscrição.
    token              TEXT PRIMARY KEY CHECK (length(token) BETWEEN 10 AND 300),
    estabelecimento_id UUID NOT NULL REFERENCES estabelecimentos (id),
    pessoa_id          UUID NOT NULL REFERENCES gestao_pessoas (id),
    usuario_id         INTEGER NOT NULL,
    endpoint           TEXT NULL,
    p256dh             TEXT NULL,
    auth               TEXT NULL,
    -- Tipos que a pessoa desligou em Eu (pronto, chamado, pedido).
    sem_vibrar         TEXT[] NOT NULL DEFAULT '{}',
    criado_em          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    atualizado_em      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT ck_mesa_push_aparelho_web CHECK ((endpoint IS NULL) = (p256dh IS NULL) AND (endpoint IS NULL) = (auth IS NULL))
);
CREATE INDEX IF NOT EXISTS ix_mesa_push_aparelho_pessoa ON mesa_push_aparelho (estabelecimento_id, pessoa_id);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261218_01_mesas_push_garcom')
ON CONFLICT (version) DO NOTHING;

COMMIT;
