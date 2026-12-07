-- Desfaz 20261225_01_caixa_conferencia_digital.sql. ATENCAO: apaga a conferencia digital gravada nos fechamentos e a numeracao das
-- recontagens. Se algum fechamento ja usou a conferencia digital em producao, exporte as colunas antes.
BEGIN;
DROP TRIGGER IF EXISTS gestao_caixa_contagens_imutavel ON gestao_caixa_contagens;
CREATE TRIGGER gestao_caixa_contagens_imutavel BEFORE UPDATE OR DELETE ON gestao_caixa_contagens
    FOR EACH ROW EXECUTE FUNCTION gestao_bloqueia_alteracao();
DROP FUNCTION IF EXISTS gestao_caixa_contagens_guarda();
DROP INDEX IF EXISTS ix_gestao_caixa_contagens_ciclo;
-- Com o gatilho antigo de volta nao ha como mexer nas linhas: as colunas ficam (inofensivas) e podem ser apagadas depois com
-- ALTER TABLE ... DROP COLUMN, que nao dispara o gatilho de linha.
ALTER TABLE gestao_caixa_contagens DROP COLUMN IF EXISTS digital, DROP COLUMN IF EXISTS substituida_em,
    DROP COLUMN IF EXISTS cega, DROP COLUMN IF EXISTS sequencia;
ALTER TABLE gestao_caixa_turnos DROP COLUMN IF EXISTS conferencia_digital;
ALTER TABLE gestao_caixa_dias DROP COLUMN IF EXISTS conferencia_digital;
COMMIT;
