-- Desfaz 20261224_01_expediente_caixa_atrasado.sql. ATENCAO: apaga dia_operacional dos pedidos, as prorrogacoes e a auditoria de atraso.
-- Se alguma prorrogacao ou regularizacao ja foi usada em producao, exporte as tabelas/colunas antes.
BEGIN;
DROP INDEX IF EXISTS ux_gestao_caixa_dias_um_aberto;
ALTER TABLE gestao_caixa_dias
    DROP COLUMN IF EXISTS atrasado_regularizado_em, DROP COLUMN IF EXISTS atrasado_regularizado_por,
    DROP COLUMN IF EXISTS atrasado_motivo, DROP COLUMN IF EXISTS atrasado_desde;
DROP TABLE IF EXISTS gestao_caixa_prorrogacoes;
DROP INDEX IF EXISTS ix_pedido_dia_operacional;
ALTER TABLE pedido DROP COLUMN IF EXISTS dia_operacional;
COMMIT;
