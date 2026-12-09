-- Checkout em outro aparelho (P47). A tela que pediu o link (computador) recebe um token de espera; aqui fica só o hash
-- dele, para qual telefone foi e um código de conferência curto. Quem tem o WhatsApp abre o link no celular e toca
-- "Liberar" (conferindo o código): só então a espera é liberada para aquele cliente, e a tela de origem recebe uma
-- sessão uma única vez. Abrir o link sem liberar, ou digitar o número de outra pessoa, não entrega nada.
BEGIN;

CREATE TABLE IF NOT EXISTS cliente_esperas_link_cardapio (
    token_hash          TEXT        PRIMARY KEY,
    id_estabelecimento  UUID        NOT NULL,
    telefone_digitos    TEXT        NOT NULL,
    conferencia         TEXT        NOT NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    expira_em           TIMESTAMPTZ NOT NULL,
    id_cliente          UUID        REFERENCES clientes(id) ON DELETE CASCADE,
    liberado_em         TIMESTAMPTZ,
    recusado_em         TIMESTAMPTZ,
    entregue_em         TIMESTAMPTZ
);
CREATE INDEX IF NOT EXISTS ix_cliente_esperas_link_cardapio_telefone
    ON cliente_esperas_link_cardapio (id_estabelecimento, telefone_digitos, criado_em DESC);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261230_01_cliente_esperas_link')
ON CONFLICT (version) DO NOTHING;

COMMIT;
