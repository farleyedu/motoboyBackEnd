-- CRM: ciclo de execucao do proximo passo. Aditiva e idempotente.
--   * estado: alem de aberto/substituido, feito (com resultado), sem_sucesso e cancelado.
--   * resultado/nota_resultado: o que aconteceu; origem_id: o passo cuja conclusao originou este (cadeia preservada).
BEGIN;

DO $$
DECLARE c TEXT;
BEGIN
    FOR c IN SELECT conname FROM pg_constraint
              WHERE conrelid = 'acompanhamento_proximo_passo'::regclass AND contype = 'c' AND pg_get_constraintdef(oid) LIKE '%substituido%'
    LOOP
        EXECUTE format('ALTER TABLE acompanhamento_proximo_passo DROP CONSTRAINT %I', c);
    END LOOP;
    ALTER TABLE acompanhamento_proximo_passo ADD CONSTRAINT ck_acompanhamento_proximo_passo_estado
        CHECK (estado IN ('aberto', 'substituido', 'feito', 'sem_sucesso', 'cancelado'));
END $$;

ALTER TABLE acompanhamento_proximo_passo ADD COLUMN IF NOT EXISTS resultado TEXT NULL;
ALTER TABLE acompanhamento_proximo_passo ADD COLUMN IF NOT EXISTS nota_resultado TEXT NULL;
ALTER TABLE acompanhamento_proximo_passo ADD COLUMN IF NOT EXISTS origem_id UUID NULL REFERENCES acompanhamento_proximo_passo (id) ON DELETE SET NULL;

COMMIT;
