BEGIN;

-- Liga/desliga das vendas da Zippy (antes ComprasZippy:Ligado no Render). Uma linha por mudanca: a ultima vale, as anteriores sao o registro.
-- Sem linha nenhuma = DESLIGADO.
CREATE TABLE IF NOT EXISTS compra_zippy_chave (
    id bigserial PRIMARY KEY,
    ligado boolean NOT NULL,
    usuario_id integer NOT NULL,
    em timestamptz NOT NULL DEFAULT NOW()
);

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270204_01_chave_das_vendas') ON CONFLICT (version) DO NOTHING;

COMMIT;
