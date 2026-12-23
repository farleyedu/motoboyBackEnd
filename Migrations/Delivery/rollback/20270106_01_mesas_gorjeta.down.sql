-- Rollback da 20270106_01_mesas_gorjeta. Remove na ordem das dependências (repasse e avaliação apontam a gorjeta).
BEGIN;

DROP TABLE IF EXISTS mesa_repasse;
DROP TABLE IF EXISTS mesa_avaliacao;
DROP TABLE IF EXISTS mesa_gorjeta;

DELETE FROM delivery_tracking_schema_versions WHERE version = '20270106_01_mesas_gorjeta';

COMMIT;
