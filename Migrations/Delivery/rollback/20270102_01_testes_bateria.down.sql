-- Desfaz a 20270102_01: apaga o histórico das baterias (os resultados vivos em teste_resultado não mudam).
BEGIN;
DROP TABLE IF EXISTS teste_bateria;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270102_01_testes_bateria';
COMMIT;
