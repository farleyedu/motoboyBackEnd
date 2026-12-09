-- Desfaz a 20261228_01: apaga os resultados dos testes no navegador e as anotações do dono (o plano continua no repositório do painel).
BEGIN;
DROP TABLE IF EXISTS teste_resultado;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20261228_01_testes_resultados';
COMMIT;
