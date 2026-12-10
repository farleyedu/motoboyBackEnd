-- Desfaz a 20261231_02: os recados passam a contar como 'ia' e a constraint volta a aceitar só ia e dono.
BEGIN;
UPDATE teste_resultado SET origem = 'ia' WHERE origem = 'recado';
ALTER TABLE teste_resultado DROP CONSTRAINT IF EXISTS ck_teste_resultado_origem;
ALTER TABLE teste_resultado ADD CONSTRAINT ck_teste_resultado_origem CHECK (origem IN ('ia', 'dono'));
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261231_02_testes_recado';
COMMIT;
