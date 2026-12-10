-- Gestão > Testes: resultado enviado sem login pelo teste no navegador (POST api/testes/recado) grava origem 'recado'.
-- Ele aparece como "enviado sem login" e só entra em Melhorias depois que o dono salvar o caminho pela tela.
BEGIN;

ALTER TABLE teste_resultado DROP CONSTRAINT IF EXISTS ck_teste_resultado_origem;
ALTER TABLE teste_resultado ADD CONSTRAINT ck_teste_resultado_origem CHECK (origem IN ('ia', 'dono', 'recado'));

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261231_02_testes_recado')
ON CONFLICT (version) DO NOTHING;

COMMIT;
