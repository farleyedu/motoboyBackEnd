-- Ficha da loja (Gestao > Acompanhamento): o que o servidor precisa guardar para as novas acoes da Gestao. Aditiva e idempotente.
--   * gestao_contatos_loja: numeros salvos pela ficha como contato da loja (nome, papel, telefone). Exclusao logica.
--   * comercial_cobranca: situacao "isenta" (valor 0, valor original e motivo guardados) e a forma/observacao da baixa manual.
--   * estabelecimentos.modulos_desligados_motivo: por que a Gestao desligou um modulo que e do plano (modulo -> motivo, quem, quando).
-- Requer 20261101_40_assinaturas (cobranca) e 20261213_01_modulos_da_gestao. Rollback em rollback/20261223_01_ficha_da_loja.down.sql.
BEGIN;

CREATE TABLE IF NOT EXISTS gestao_contatos_loja (
    id                 UUID PRIMARY KEY,
    estabelecimento_id UUID NOT NULL REFERENCES estabelecimentos (id) ON DELETE CASCADE,
    nome               TEXT NOT NULL CHECK (char_length(btrim(nome)) BETWEEN 2 AND 60),
    papel              TEXT NOT NULL CHECK (papel IN ('dono', 'gerente', 'caixa', 'financeiro', 'outro')),
    telefone_e164      TEXT NOT NULL CHECK (telefone_e164 ~ '^\+[1-9][0-9]{7,14}$'),
    -- Mesma chave das mensagens (so digitos, DDI 55, sem o nono digito antigo): o celular com e sem o 9 e o mesmo numero.
    telefone_chave     TEXT NOT NULL,
    criado_por         INTEGER NULL,
    criado_em          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    removido_em        TIMESTAMPTZ NULL,
    removido_por       INTEGER NULL
);
-- Um numero so uma vez entre os contatos ativos da mesma loja.
CREATE UNIQUE INDEX IF NOT EXISTS ux_gestao_contatos_loja_telefone ON gestao_contatos_loja (estabelecimento_id, telefone_chave) WHERE removido_em IS NULL;
CREATE INDEX IF NOT EXISTS ix_gestao_contatos_loja ON gestao_contatos_loja (estabelecimento_id) WHERE removido_em IS NULL;

DO $$
BEGIN
    IF to_regclass('comercial_cobranca') IS NULL THEN
        RAISE EXCEPTION 'ficha_da_loja requer 20261101_40_assinaturas';
    END IF;
END $$;

ALTER TABLE comercial_cobranca ADD COLUMN IF NOT EXISTS valor_original      NUMERIC(12, 2) NULL;
ALTER TABLE comercial_cobranca ADD COLUMN IF NOT EXISTS isenta_motivo       TEXT NULL;
ALTER TABLE comercial_cobranca ADD COLUMN IF NOT EXISTS isenta_por          INTEGER NULL;
ALTER TABLE comercial_cobranca ADD COLUMN IF NOT EXISTS isenta_em           TIMESTAMPTZ NULL;
ALTER TABLE comercial_cobranca ADD COLUMN IF NOT EXISTS baixa_forma         TEXT NULL;
ALTER TABLE comercial_cobranca ADD COLUMN IF NOT EXISTS baixa_observacao    TEXT NULL;

-- Troca as conferencias de situacao e de valor (a isenta tem valor 0). As antigas tem nome gerado: acha pelo conteudo.
DO $$
DECLARE r RECORD;
BEGIN
    FOR r IN SELECT conname FROM pg_constraint
              WHERE conrelid = 'comercial_cobranca'::regclass AND contype = 'c'
                AND (pg_get_constraintdef(oid) LIKE '%''aberta''%' OR pg_get_constraintdef(oid) ~ '^CHECK \(\(?valor > ')
    LOOP
        EXECUTE format('ALTER TABLE comercial_cobranca DROP CONSTRAINT %I', r.conname);
    END LOOP;
END $$;

ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_status
    CHECK (status IN ('aberta', 'processando', 'paga', 'cancelada', 'isenta'));
ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_valor
    CHECK (valor > 0 OR status = 'isenta');
ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_isenta
    CHECK (status <> 'isenta' OR (valor = 0 AND valor_original > 0 AND isenta_motivo IS NOT NULL));
ALTER TABLE comercial_cobranca ADD CONSTRAINT ck_comercial_cobranca_baixa_forma
    CHECK (baixa_forma IS NULL OR baixa_forma IN ('pix_direto', 'dinheiro', 'transferencia', 'outro'));

ALTER TABLE estabelecimentos ADD COLUMN IF NOT EXISTS modulos_desligados_motivo JSONB NOT NULL DEFAULT '{}'::jsonb;

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261223_01_ficha_da_loja')
ON CONFLICT (version) DO NOTHING;

COMMIT;
