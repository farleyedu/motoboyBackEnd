-- Link de senha pelo WhatsApp ("Esqueci minha senha" e "Receber um novo"). Uma linha por envio: e o limite por pessoa e a trava contra envio repetido.
-- Nao guarda telefone nem token. Idempotente.
BEGIN;

CREATE TABLE IF NOT EXISTS usuario_link_envio (
    id bigserial PRIMARY KEY,
    id_usuario integer NOT NULL REFERENCES usuario(id) ON DELETE CASCADE,
    estado text NOT NULL DEFAULT 'enviando' CHECK (estado IN ('enviando', 'enviada', 'incerta', 'falhou')),
    motivo text NULL,
    criado_em timestamptz NOT NULL DEFAULT NOW(),
    concluido_em timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_usuario_link_envio_usuario ON usuario_link_envio (id_usuario, criado_em DESC);

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270202_01_link_de_senha') ON CONFLICT (version) DO NOTHING;

COMMIT;
