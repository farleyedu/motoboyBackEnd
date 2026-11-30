-- Desfaz a 20261216_01: perde as confirmações e as funções desligadas. Publique antes o código anterior.
BEGIN;

ALTER TABLE estabelecimentos
    DROP COLUMN IF EXISTS modulos_teste_confirmado_em,
    DROP COLUMN IF EXISTS modulos_teste_conjunto,
    DROP COLUMN IF EXISTS funcoes_desligadas_teste,
    DROP COLUMN IF EXISTS funcoes_desligadas_plano;

DELETE FROM delivery_tracking_schema_versions WHERE version = '20261216_01_fases_e_funcoes';

COMMIT;
