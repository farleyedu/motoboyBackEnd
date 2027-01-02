BEGIN;

-- Publique antes o codigo anterior, que le ComprasZippy:Ligado. Apaga tambem o registro de quem ligou e desligou.
DROP TABLE IF EXISTS compra_zippy_chave;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270204_01_chave_das_vendas';

COMMIT;
