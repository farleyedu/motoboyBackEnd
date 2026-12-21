-- Desfaz a 20270103_01: apaga o que foi anotado e o histórico da tela "App do motoboy". Não mexe em mais nada.
BEGIN;
DROP TABLE IF EXISTS app_motoboy_historico;
DROP TABLE IF EXISTS app_motoboy_manual;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270103_01_app_motoboy';
COMMIT;
