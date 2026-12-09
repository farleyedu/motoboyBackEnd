-- Resultados dos testes no navegador (tela Gestão > Testes). O plano de cada módulo fica no repositório do painel
-- (testes/<modulo>/plano.json); aqui fica só o que aconteceu com cada caminho e o que o dono anotou ou aprovou.
BEGIN;

CREATE TABLE IF NOT EXISTS teste_resultado (
    modulo          TEXT        NOT NULL,
    caminho         TEXT        NOT NULL,
    situacao        TEXT        NOT NULL,
    quando          TIMESTAMPTZ,
    versao          TEXT,
    loja            TEXT,
    passos          JSONB       NOT NULL DEFAULT '[]'::jsonb,
    defeito         TEXT,
    observacao      TEXT,
    ok_do_dono_em   TIMESTAMPTZ,
    ok_do_dono_por  INTEGER,
    origem          TEXT        NOT NULL DEFAULT 'dono',
    atualizado_em   TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    atualizado_por  INTEGER,
    PRIMARY KEY (modulo, caminho),
    CONSTRAINT ck_teste_resultado_situacao CHECK (situacao IN ('passou', 'defeito', 'testando', 'bloqueado')),
    CONSTRAINT ck_teste_resultado_origem CHECK (origem IN ('ia', 'dono')),
    CONSTRAINT ck_teste_resultado_ok CHECK (ok_do_dono_em IS NULL OR situacao = 'passou'),
    CONSTRAINT ck_teste_resultado_passos CHECK (jsonb_typeof(passos) = 'array')
);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261228_01_testes_resultados')
ON CONFLICT (version) DO NOTHING;

COMMIT;
