-- Gestao, Caixa (P2 do fechamento): conferencia digital no fechamento e recontagem auditavel.
--  * gestao_caixa_dias.conferencia_digital (e a copia em gestao_caixa_turnos): por forma digital (deb, cre, pix) o esperado, o informado,
--    se o operador marcou "sem movimento", a diferenca, a situacao (bate | sem_movimento | divergente), a justificativa e os pedidos.
--  * gestao_caixa_contagens: sequencia (1 = primeira, 2+ = recontagem), cega (o esperado ainda nao tinha sido mostrado no ciclo),
--    substituida_em (a contagem anterior nunca e apagada) e digital (esperado digital no momento da contagem, para o 409 ESPERADO_MUDOU).
-- A tabela de contagens continua imutavel: so a coluna substituida_em pode passar de nula para uma data (nenhum outro campo muda, nada se apaga).
-- Aditiva e idempotente. Requer 20261110_01_gestao_caixa.sql e 20261125_01_gestao_caixa_turnos.sql.
BEGIN;

ALTER TABLE gestao_caixa_dias ADD COLUMN IF NOT EXISTS conferencia_digital jsonb;
ALTER TABLE gestao_caixa_turnos ADD COLUMN IF NOT EXISTS conferencia_digital jsonb;

ALTER TABLE gestao_caixa_contagens
    ADD COLUMN IF NOT EXISTS sequencia integer NOT NULL DEFAULT 1,
    ADD COLUMN IF NOT EXISTS cega boolean NOT NULL DEFAULT true,
    ADD COLUMN IF NOT EXISTS substituida_em timestamptz,
    ADD COLUMN IF NOT EXISTS digital jsonb;

CREATE OR REPLACE FUNCTION gestao_caixa_contagens_guarda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'UPDATE'
       AND OLD.substituida_em IS NULL AND NEW.substituida_em IS NOT NULL
       AND (NEW.id, NEW.estabelecimento_id, NEW.dia, NEW.por, NEW.em, NEW.notas, NEW.moedas, NEW.contado, NEW.esperado, NEW.etapa,
            NEW.sequencia, NEW.cega, NEW.digital)
           IS NOT DISTINCT FROM
           (OLD.id, OLD.estabelecimento_id, OLD.dia, OLD.por, OLD.em, OLD.notas, OLD.moedas, OLD.contado, OLD.esperado, OLD.etapa,
            OLD.sequencia, OLD.cega, OLD.digital) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'gestao: % em % nao e permitido (so substituida_em pode ser preenchida, uma vez)', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'P0001';
END $$;

DROP TRIGGER IF EXISTS gestao_caixa_contagens_imutavel ON gestao_caixa_contagens;
CREATE TRIGGER gestao_caixa_contagens_imutavel BEFORE UPDATE OR DELETE ON gestao_caixa_contagens
    FOR EACH ROW EXECUTE FUNCTION gestao_caixa_contagens_guarda();

CREATE INDEX IF NOT EXISTS ix_gestao_caixa_contagens_ciclo ON gestao_caixa_contagens (estabelecimento_id, dia, em DESC) WHERE substituida_em IS NULL;

COMMIT;
