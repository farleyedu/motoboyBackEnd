-- Gestão > App do motoboy (docs/app-motoboy em zippy-admin). Duas tabelas novas, só do dono da plataforma:
--   app_motoboy_manual: o que o Google e o Expo não entregam (ou ainda não são lidos). Um campo por linha, com a data e
--   quem anotou, para a tela mostrar "conferido em".
--   app_motoboy_historico: o que aconteceu com o app (versão gerada, publicada, mudança de fase, anotação).
-- Começa com o levantamento de 17/12/2026. Só cria; não altera nada que já existe.
BEGIN;

CREATE TABLE IF NOT EXISTS app_motoboy_manual (
    chave          TEXT        PRIMARY KEY,
    valor          JSONB       NOT NULL,
    atualizado_em  TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    atualizado_por INTEGER,
    quem           TEXT
);

CREATE TABLE IF NOT EXISTS app_motoboy_historico (
    id         BIGSERIAL   PRIMARY KEY,
    data       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    titulo     TEXT        NOT NULL,
    detalhe    TEXT,
    tipo       TEXT        NOT NULL,
    quem       TEXT,
    usuario_id INTEGER,
    CONSTRAINT ck_app_motoboy_historico_tipo CHECK (tipo IN ('gerada', 'publicada', 'codigo', 'fase', 'manual'))
);

CREATE INDEX IF NOT EXISTS ix_app_motoboy_historico_data ON app_motoboy_historico (data DESC, id DESC);

INSERT INTO app_motoboy_manual (chave, valor, atualizado_em, quem) VALUES
    ('fase',            '3',                                                   '2026-12-17 12:00-03', 'Levantamento de 17/12'),
    ('testadores',      '2',                                                   '2026-12-17 12:00-03', 'Levantamento de 17/12'),
    ('versao:expo',     '{"versao":"9","data":"2026-10-28","commit":"38792b5"}', '2026-12-17 12:00-03', 'Levantamento de 17/12'),
    ('versao:interno',  '{"versao":"9","data":"2026-10-28"}',                   '2026-12-17 12:00-03', 'Levantamento de 17/12'),
    ('versao:fechado',  '{"versao":"8?","data":"2026-10-15"}',                  '2026-12-17 12:00-03', 'Levantamento de 17/12'),
    ('envioDestino',    '"internal"',                                           '2026-12-17 12:00-03', 'Levantamento de 17/12')
ON CONFLICT (chave) DO NOTHING;

INSERT INTO app_motoboy_historico (data, titulo, detalhe, tipo)
SELECT v.data::timestamptz, v.titulo, v.detalhe, v.tipo
  FROM (VALUES
    ('2026-10-15 12:00-03', 'Versão 8 gerada e enviada ao teste interno como rascunho', 'Pelo Expo. Commit 29b9131.', 'gerada'),
    ('2026-10-15 13:00-03', 'Teste fechado publicado', 'Provavelmente com a versão 8.', 'publicada'),
    ('2026-10-28 12:00-03', 'Versão 9 gerada', 'Commit 38792b5.', 'gerada'),
    ('2026-10-28 13:00-03', 'Versão 9 no teste interno', 'Envio feito à mão, fora do Expo.', 'publicada'),
    ('2026-11-01 12:00-03', '3 mudanças no código', 'Prévia do trajeto e conferência da loja.', 'codigo'),
    ('2026-11-26 12:00-03', '1 mudança no código', 'Aviso de falta de crédito.', 'codigo'),
    ('2026-12-08 12:00-03', '3 mudanças no código', 'App do garçom, adicionais pagos e junção com o GitHub.', 'codigo')
  ) AS v(data, titulo, detalhe, tipo)
 WHERE NOT EXISTS (SELECT 1 FROM app_motoboy_historico);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20270103_01_app_motoboy')
ON CONFLICT (version) DO NOTHING;

COMMIT;
