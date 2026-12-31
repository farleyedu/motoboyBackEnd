BEGIN;

-- Conversas de venda por loja, loja de demonstracao pelo robo e fim em 24 h (AtendimentoZippy/).
-- id_estabelecimento NULO = a loja da Zippy: as conversas que ja existem ficam nela, e nenhuma outra loja as enxerga.
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS id_estabelecimento uuid NULL;
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS vende text NULL;
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS email text NULL;
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS demonstracao_codigo text NULL;
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS encerrada_sozinha boolean NOT NULL DEFAULT FALSE;
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS espera_avisada_em timestamptz NULL;
-- As 24 h contam do cliente; ultima_mensagem_em tambem muda quando a equipe responde.
ALTER TABLE atendimento_zippy_conversa ADD COLUMN IF NOT EXISTS ultima_do_cliente_em timestamptz NULL;
UPDATE atendimento_zippy_conversa SET ultima_do_cliente_em = ultima_mensagem_em WHERE ultima_do_cliente_em IS NULL;
ALTER TABLE atendimento_zippy_conversa ALTER COLUMN ultima_do_cliente_em SET DEFAULT NOW();
ALTER TABLE atendimento_zippy_conversa ALTER COLUMN ultima_do_cliente_em SET NOT NULL;
CREATE INDEX IF NOT EXISTS ix_atendimento_zippy_loja ON atendimento_zippy_conversa (id_estabelecimento, ultima_mensagem_em DESC);
CREATE INDEX IF NOT EXISTS ix_atendimento_zippy_paradas ON atendimento_zippy_conversa (ultima_do_cliente_em) WHERE encerrada_em IS NULL;

-- Atendimento das outras lojas do ZippyClick. A da Zippy segue em atendimento_zippy_config. Nasce DESLIGADO.
CREATE TABLE IF NOT EXISTS atendimento_zippyclick_config (
    id_estabelecimento uuid PRIMARY KEY,
    ligado boolean NOT NULL DEFAULT FALSE,
    id_canal uuid NULL UNIQUE,
    textos jsonb NOT NULL DEFAULT '{}'::jsonb,
    atualizado_por integer NULL,
    atualizado_em timestamptz NOT NULL DEFAULT NOW()
);

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270203_01_interessados_por_loja') ON CONFLICT (version) DO NOTHING;

COMMIT;
