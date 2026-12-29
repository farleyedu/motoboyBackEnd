BEGIN;

-- Publique antes o codigo anterior. Os eventos da rota zippy saem (nao tem loja e nao passam na regra antiga); o historico em gestao_mensagem fica.
DELETE FROM wa_evento WHERE rota = 'zippy';
ALTER TABLE wa_evento DROP CONSTRAINT IF EXISTS ck_wa_evento_rota;
ALTER TABLE wa_evento ADD CONSTRAINT ck_wa_evento_rota CHECK (rota IS NULL OR rota IN ('operacional', 'gestao', 'sem_canal'));
ALTER TABLE wa_evento DROP CONSTRAINT IF EXISTS ck_wa_evento_destino;
ALTER TABLE wa_evento ADD CONSTRAINT ck_wa_evento_destino CHECK (
    rota IS NULL OR rota = 'sem_canal'
    OR (id_canal_destino IS NOT NULL AND id_estabelecimento_destino IS NOT NULL AND rota_capturada_em IS NOT NULL));
DROP TABLE IF EXISTS atendimento_zippy_conversa;
DROP TABLE IF EXISTS atendimento_zippy_config;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270110_01_atendimento_zippy';

COMMIT;
