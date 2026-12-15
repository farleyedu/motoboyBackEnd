-- Caixa: quem pediu uma correcao ve a resposta do gerente ate ler, em qualquer dia e aparelho. A solicitacao decidida e imutavel
-- (gatilho gestao_caixa_solicitacao_guarda), por isso a leitura fica em tabela propria. Sem linha aqui = ainda nao leu.
-- Requer 20261118_01_gestao_caixa_correcoes.sql. Aditiva e idempotente.
BEGIN;

CREATE TABLE IF NOT EXISTS gestao_caixa_respostas_lidas (
    solicitacao_id uuid PRIMARY KEY REFERENCES gestao_caixa_solicitacoes(id),
    estabelecimento_id uuid NOT NULL,
    usuario_id integer NOT NULL,
    lida_em timestamptz NOT NULL DEFAULT now()
);
-- Respostas de uma pessoa, da mais nova para a mais antiga.
CREATE INDEX IF NOT EXISTS ix_caixa_solic_resposta ON gestao_caixa_solicitacoes (estabelecimento_id, solicitado_por, decidido_em DESC)
    WHERE status <> 'pendente';

DO $$
BEGIN
    IF to_regclass('delivery_tracking_schema_versions') IS NOT NULL THEN
        INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270101_01_caixa_respostas_lidas') ON CONFLICT (version) DO NOTHING;
    END IF;
END $$;

COMMIT;
