-- "Módulos do teste" confirmados na implantação (sem situação nova) e funções desligadas em cada lista (teste e plano).
-- Sem confirmação, a loja em implantação tem só o básico; lojas em teste ou operando não mudam. Aditiva e idempotente.
-- Rollback em rollback/20261216_01_fases_e_funcoes.down.sql.
BEGIN;

ALTER TABLE estabelecimentos
    ADD COLUMN IF NOT EXISTS modulos_teste_confirmado_em timestamptz,
    ADD COLUMN IF NOT EXISTS modulos_teste_conjunto text,
    ADD COLUMN IF NOT EXISTS funcoes_desligadas_teste text[] NOT NULL DEFAULT '{}',
    ADD COLUMN IF NOT EXISTS funcoes_desligadas_plano text[] NOT NULL DEFAULT '{}';

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261216_01_fases_e_funcoes')
ON CONFLICT (version) DO NOTHING;

COMMIT;
