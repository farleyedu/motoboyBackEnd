BEGIN;

-- Direct e comentarios do Instagram no atendimento da Zippy. Nasce DESLIGADO.
ALTER TABLE atendimento_zippy_config ADD COLUMN IF NOT EXISTS instagram_ligado boolean NOT NULL DEFAULT FALSE;

-- Conversa do Instagram: id_canal vazio, telefone_e164 vazio e telefone_chave = id da pessoa no Instagram.
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS meio varchar(10) NOT NULL DEFAULT 'whatsapp';
ALTER TABLE atendimento_zippy_conversa ALTER COLUMN telefone_chave TYPE varchar(40);

CREATE TABLE IF NOT EXISTS atendimento_zippy_ig_mensagem (
    id uuid PRIMARY KEY,
    conversa_id uuid NOT NULL REFERENCES atendimento_zippy_conversa (id) ON DELETE CASCADE,
    direcao varchar(8) NOT NULL CHECK (direcao IN ('entrada', 'saida')),
    texto text NOT NULL,
    estado varchar(12) NOT NULL,
    autor_usuario_id integer NULL,
    referencia text NULL UNIQUE,
    comentario boolean NOT NULL DEFAULT FALSE,
    criado_em timestamptz NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_atendimento_zippy_ig_conversa ON atendimento_zippy_ig_mensagem (conversa_id, criado_em);

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270110_03_atendimento_zippy_instagram') ON CONFLICT (version) DO NOTHING;

COMMIT;
