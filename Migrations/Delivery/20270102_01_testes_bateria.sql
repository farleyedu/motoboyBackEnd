-- Gestão > Testes: "nova bateria". Quando todos os caminhos de um módulo passam, o dono abre uma rodada nova (testar o
-- módulo cabo a rabo de novo). A rodada que acabou fica aqui, com uma cópia dos resultados dela; os resultados vivos do
-- módulo (teste_resultado) voltam para "falta testar".
BEGIN;

CREATE TABLE IF NOT EXISTS teste_bateria (
    modulo        TEXT        NOT NULL,
    numero        INTEGER     NOT NULL,
    iniciada_em   TIMESTAMPTZ,
    encerrada_em  TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    encerrada_por INTEGER,
    total         INTEGER     NOT NULL,
    com_ok        INTEGER     NOT NULL DEFAULT 0,
    resultados    JSONB       NOT NULL DEFAULT '[]'::jsonb,
    PRIMARY KEY (modulo, numero),
    CONSTRAINT ck_teste_bateria_numero CHECK (numero >= 1),
    CONSTRAINT ck_teste_bateria_total CHECK (total >= 1 AND com_ok >= 0 AND com_ok <= total),
    CONSTRAINT ck_teste_bateria_resultados CHECK (jsonb_typeof(resultados) = 'array')
);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20270102_01_testes_bateria')
ON CONFLICT (version) DO NOTHING;

COMMIT;
