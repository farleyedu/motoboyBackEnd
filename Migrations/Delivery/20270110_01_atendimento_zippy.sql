BEGIN;

-- Atendimento automatico de quem quer comprar a Zippy (AtendimentoZippy/). Nasce DESLIGADO e sem numero escolhido: nada muda ate
-- a Gestao escolher o numero e ligar. As mensagens ficam em gestao_mensagem, ligadas ao lead do CRM.
CREATE TABLE IF NOT EXISTS atendimento_zippy_config (
    id smallint PRIMARY KEY DEFAULT 1 CHECK (id = 1),
    ligado boolean NOT NULL DEFAULT FALSE,
    id_canal uuid NULL,
    responsavel_usuario_id integer NULL,
    oferta_ligada boolean NOT NULL DEFAULT TRUE,
    vagas integer NOT NULL DEFAULT 50 CHECK (vagas >= 0),
    textos jsonb NOT NULL DEFAULT '{}'::jsonb,
    atualizado_por integer NULL,
    atualizado_em timestamptz NOT NULL DEFAULT NOW()
);
INSERT INTO atendimento_zippy_config (id) VALUES (1) ON CONFLICT (id) DO NOTHING;

CREATE TABLE IF NOT EXISTS atendimento_zippy_conversa (
    id uuid PRIMARY KEY,
    id_canal uuid NOT NULL,
    telefone_chave varchar(20) NOT NULL,
    telefone_e164 varchar(16) NOT NULL,
    nome_perfil text NULL,
    origem text NOT NULL,
    anuncio_id text NULL,
    estado varchar(10) NOT NULL DEFAULT 'robo' CHECK (estado IN ('robo', 'humano', 'encerrada')),
    etapa varchar(20) NOT NULL DEFAULT 'novo',
    negocio text NULL,
    bairro text NULL,
    oportunidade_id uuid NULL,
    atencao text NULL,
    ultima_mensagem_em timestamptz NOT NULL DEFAULT NOW(),
    criado_em timestamptz NOT NULL DEFAULT NOW(),
    encerrada_em timestamptz NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_atendimento_zippy_aberta ON atendimento_zippy_conversa (id_canal, telefone_chave) WHERE encerrada_em IS NULL;
CREATE INDEX IF NOT EXISTS ix_atendimento_zippy_recentes ON atendimento_zippy_conversa (ultima_mensagem_em DESC);

-- A rota 'zippy' e decidida no ingresso, ANTES da loja: tem canal e nao tem loja. So troca as regras uma vez (roda a cada boot).
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_wa_evento_rota' AND conrelid = 'wa_evento'::regclass AND pg_get_constraintdef(oid) LIKE '%zippy%') THEN
        ALTER TABLE wa_evento DROP CONSTRAINT IF EXISTS ck_wa_evento_rota;
        ALTER TABLE wa_evento ADD CONSTRAINT ck_wa_evento_rota CHECK (rota IS NULL OR rota IN ('operacional', 'gestao', 'sem_canal', 'zippy'));
        ALTER TABLE wa_evento DROP CONSTRAINT IF EXISTS ck_wa_evento_destino;
        ALTER TABLE wa_evento ADD CONSTRAINT ck_wa_evento_destino CHECK (
            rota IS NULL OR rota = 'sem_canal'
            OR (rota = 'zippy' AND id_canal_destino IS NOT NULL AND id_estabelecimento_destino IS NULL AND rota_capturada_em IS NOT NULL)
            OR (id_canal_destino IS NOT NULL AND id_estabelecimento_destino IS NOT NULL AND rota_capturada_em IS NOT NULL));
    END IF;
END $$;

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270110_01_atendimento_zippy') ON CONFLICT (version) DO NOTHING;

COMMIT;
