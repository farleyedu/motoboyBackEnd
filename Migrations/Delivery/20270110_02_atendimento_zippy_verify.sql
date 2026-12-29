-- Verificacao somente leitura do atendimento da Zippy.
DO $$
BEGIN
    IF to_regclass('atendimento_zippy_config') IS NULL OR to_regclass('atendimento_zippy_conversa') IS NULL THEN
        RAISE EXCEPTION 'Tabelas do atendimento da Zippy ausentes';
    END IF;
    IF (SELECT COUNT(*) FROM atendimento_zippy_config) <> 1 THEN
        RAISE EXCEPTION 'atendimento_zippy_config deveria ter uma linha';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_wa_evento_rota' AND pg_get_constraintdef(oid) LIKE '%zippy%') THEN
        RAISE EXCEPTION 'wa_evento ainda nao aceita a rota zippy';
    END IF;
END $$;
