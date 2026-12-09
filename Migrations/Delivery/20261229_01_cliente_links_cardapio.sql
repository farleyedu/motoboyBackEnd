-- Link do cardápio que já identifica o cliente (P36). O robô manda /cardapio/{loja}?c=<código>; aqui fica só o hash
-- do código, de quem é e até quando vale. O site troca o código por uma sessão (cliente_sessoes) sem o cliente digitar nada.
-- Os pedidos de link feitos pelo site (cliente digitou o telefone) ficam registrados para limitar envios por número
-- e para o robô mandar o link quando a pessoa escrever para a loja.
BEGIN;

CREATE TABLE IF NOT EXISTS cliente_links_cardapio (
    token_hash          TEXT        PRIMARY KEY,
    id_estabelecimento  UUID        NOT NULL,
    id_cliente          UUID        NOT NULL REFERENCES clientes(id) ON DELETE CASCADE,
    id_conversa         UUID,
    origem              TEXT        NOT NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    expira_em           TIMESTAMPTZ NOT NULL,
    CONSTRAINT ck_cliente_links_cardapio_origem CHECK (origem IN ('robo', 'site'))
);
CREATE INDEX IF NOT EXISTS ix_cliente_links_cardapio_expira ON cliente_links_cardapio (expira_em);

CREATE TABLE IF NOT EXISTS cliente_pedidos_link_cardapio (
    id                  BIGSERIAL   PRIMARY KEY,
    id_estabelecimento  UUID        NOT NULL,
    telefone_digitos    TEXT        NOT NULL,
    pedido_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    atendido_em         TIMESTAMPTZ
);
CREATE INDEX IF NOT EXISTS ix_cliente_pedidos_link_cardapio_telefone
    ON cliente_pedidos_link_cardapio (id_estabelecimento, telefone_digitos, pedido_em DESC);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261229_01_cliente_links_cardapio')
ON CONFLICT (version) DO NOTHING;

COMMIT;
