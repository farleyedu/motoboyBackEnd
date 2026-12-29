-- Expediente e Caixa atrasado (unificar operacao, prompt 1). Aditiva e idempotente; NAO altera nem apaga linha existente.
--   pedido.dia_operacional: o dia operacional (expediente efetivo) a que o pedido pertence, gravado na criacao. Pedido criado depois da
--       meia-noite de um expediente que virou a noite fica no dia do expediente, nao na data do calendario. Pedido antigo fica NULL
--       (nada e reescrito): quem consulta usa COALESCE(dia_operacional, data_pedido).
--   gestao_caixa_prorrogacoes: prorrogacao autorizada do expediente de um Caixa ainda aberto (lida por HorarioOperacaoRepository).
--       Uma linha por autorizacao; revogar preenche revogada_em (nada se apaga).
--   gestao_caixa_dias.atrasado_*: auditoria de um Caixa que passou do dia operacional e foi regularizado (fechado com conferencia).
--   ux_gestao_caixa_dias_um_aberto: no maximo um Caixa aberto por loja. So e criado se nao houver duplicidade hoje (senao fica o
--       aviso e a trava continua so no servico; a duplicidade existente nao e tocada, ver a verificacao 20261224_02).
-- Requer 20261110_01_gestao_caixa.sql e 20261123_01_gestao_caixa_aprovacao.sql.
BEGIN;

ALTER TABLE pedido ADD COLUMN IF NOT EXISTS dia_operacional date;
CREATE INDEX IF NOT EXISTS ix_pedido_dia_operacional ON pedido (id_estabelecimento, dia_operacional) WHERE dia_operacional IS NOT NULL;

CREATE TABLE IF NOT EXISTS gestao_caixa_prorrogacoes (
    id uuid PRIMARY KEY,
    estabelecimento_id uuid NOT NULL,
    dia date NOT NULL,
    ate timestamptz NOT NULL,
    motivo varchar(300) NOT NULL CHECK (length(trim(motivo)) >= 5),
    autorizado_por integer NOT NULL REFERENCES usuario(id),
    autorizado_em timestamptz NOT NULL,
    fim_previsto timestamptz,
    revogada_em timestamptz,
    revogada_por integer REFERENCES usuario(id),
    revogada_motivo varchar(300),
    FOREIGN KEY (estabelecimento_id, dia) REFERENCES gestao_caixa_dias (estabelecimento_id, dia),
    CHECK (ate > autorizado_em)
);
CREATE INDEX IF NOT EXISTS ix_gestao_caixa_prorrogacoes_dia ON gestao_caixa_prorrogacoes (estabelecimento_id, dia) WHERE revogada_em IS NULL;

ALTER TABLE gestao_caixa_dias
    ADD COLUMN IF NOT EXISTS atrasado_desde timestamptz,
    ADD COLUMN IF NOT EXISTS atrasado_motivo varchar(300),
    ADD COLUMN IF NOT EXISTS atrasado_regularizado_por integer REFERENCES usuario(id),
    ADD COLUMN IF NOT EXISTS atrasado_regularizado_em timestamptz;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = current_schema() AND indexname = 'ux_gestao_caixa_dias_um_aberto') THEN
        RETURN;
    END IF;
    IF EXISTS (SELECT 1 FROM gestao_caixa_dias WHERE fechado_em IS NULL GROUP BY estabelecimento_id HAVING count(*) > 1) THEN
        RAISE NOTICE 'ux_gestao_caixa_dias_um_aberto NAO criado: ha loja com mais de um Caixa aberto. Regularize pelo painel e rode de novo.';
    ELSE
        CREATE UNIQUE INDEX ux_gestao_caixa_dias_um_aberto ON gestao_caixa_dias (estabelecimento_id) WHERE fechado_em IS NULL;
    END IF;
END $$;

-- So marca como aplicada com a trava criada: enquanto houver loja com dois Caixas abertos, tenta de novo no proximo inicio.
DO $$
BEGIN
    IF to_regclass('public.delivery_tracking_schema_versions') IS NOT NULL
       AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = current_schema() AND indexname = 'ux_gestao_caixa_dias_um_aberto') THEN
        INSERT INTO delivery_tracking_schema_versions (version)
        VALUES ('20261224_01_expediente_caixa_atrasado')
        ON CONFLICT (version) DO NOTHING;
    END IF;
END $$;

COMMIT;
