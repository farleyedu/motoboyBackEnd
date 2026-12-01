-- Desfaz a 20261219_01_plano_teste_padrao. Com lojas marcadas ('sem' ou 'fixo'), para: apague as marcas à mão se for isso mesmo.
BEGIN;
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM estabelecimentos WHERE plano_teste_uso IS NOT NULL) THEN
        RAISE EXCEPTION 'ha lojas com escolha de modulos gravada; o rollback nao apaga';
    END IF;
END $$;

ALTER TABLE estabelecimentos DROP COLUMN IF EXISTS plano_teste_uso;
DROP TABLE IF EXISTS plano_teste_padrao;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261219_01_plano_teste_padrao';
COMMIT;
