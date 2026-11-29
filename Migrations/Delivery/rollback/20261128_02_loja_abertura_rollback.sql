-- Desfaz 20261128_02_loja_abertura. Apaga o registro de aberturas (os dias voltam a ser estimados por "teve pedido").
BEGIN;
DROP TABLE IF EXISTS loja_abertura;
COMMIT;
