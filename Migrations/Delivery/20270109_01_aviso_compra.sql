BEGIN;

-- Aviso da compra pelo WhatsApp (Payments/Apps/AvisoCompra.cs). So acrescenta tabelas novas; nasce DESLIGADO e sem numero escolhido.
CREATE TABLE IF NOT EXISTS aviso_compra_config (
    id smallint PRIMARY KEY DEFAULT 1 CHECK (id = 1),
    ligado boolean NOT NULL DEFAULT FALSE,
    id_canal uuid NULL,
    atualizado_por integer NULL,
    atualizado_em timestamptz NOT NULL DEFAULT NOW()
);
INSERT INTO aviso_compra_config (id) VALUES (1) ON CONFLICT (id) DO NOTHING;

-- Loja com os avisos parados pela Zippy. Voltar a mandar = apagar a linha.
CREATE TABLE IF NOT EXISTS aviso_compra_loja_parada (
    id_estabelecimento uuid PRIMARY KEY,
    parada_por integer NULL,
    parada_em timestamptz NOT NULL DEFAULT NOW()
);

-- Uma linha por tentativa de envio. Sem telefone, sem nome e sem o codigo do link: so o que liga o recibo da Meta a compra.
CREATE TABLE IF NOT EXISTS aviso_compra_envio (
    id uuid PRIMARY KEY,
    id_estabelecimento uuid NOT NULL,
    referencia uuid NOT NULL,
    compra uuid NOT NULL,
    teste boolean NOT NULL DEFAULT FALSE,
    estado varchar(12) NOT NULL DEFAULT 'enviando' CHECK (estado IN ('enviando', 'enviado', 'entregue', 'falhou', 'incerto')),
    motivo varchar(20) NULL,
    wamid text NULL,
    criado_em timestamptz NOT NULL DEFAULT NOW(),
    atualizado_em timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_aviso_compra_envio_referencia ON aviso_compra_envio (id_estabelecimento, referencia);
CREATE UNIQUE INDEX IF NOT EXISTS ux_aviso_compra_envio_wamid ON aviso_compra_envio (wamid) WHERE wamid IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_aviso_compra_envio_mudancas ON aviso_compra_envio (id_estabelecimento, atualizado_em);
CREATE INDEX IF NOT EXISTS ix_aviso_compra_envio_mes ON aviso_compra_envio (criado_em);

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270109_01_aviso_compra') ON CONFLICT (version) DO NOTHING;

COMMIT;
