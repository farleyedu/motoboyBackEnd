BEGIN;

-- Cada loja ZippyClick com os seus produtos e o seu Mercado Pago (Payments/Apps/LojasZippyClick.cs). So acrescenta tabelas novas.
-- Nasce VAZIA: a loja que ja vende vem da configuracao (Payments:Apps:Sistemas) e nao precisa de linha aqui. As outras, quem libera e a Gestao.
CREATE TABLE IF NOT EXISTS zippyclick_loja (
    id_estabelecimento uuid PRIMARY KEY,
    -- FALSE = parada: nao cria nem vende; o que ja foi vendido continua (consultar, devolver, avisar).
    ligada boolean NOT NULL DEFAULT TRUE,
    -- Taxa da Zippy por venda. Lugar guardado: em zero nada e cobrado, e mesmo acima de zero so vale com a divisao ligada no servidor.
    taxa_percentual numeric(5, 2) NOT NULL DEFAULT 0 CHECK (taxa_percentual BETWEEN 0 AND 30),
    liberada_por integer NULL,
    liberada_em timestamptz NOT NULL DEFAULT NOW(),
    alterada_por integer NULL,
    alterada_em timestamptz NOT NULL DEFAULT NOW()
);

-- A conta do Mercado Pago em que cada assinatura nasceu. Se a loja trocar de conta, e por ela que se consulta e cancela.
-- Assinatura antiga nao tem linha: vale a conta atual, como sempre foi.
CREATE TABLE IF NOT EXISTS apps_assinatura_conta (
    id_estabelecimento uuid NOT NULL,
    referencia uuid NOT NULL,
    id_conta_loja uuid NOT NULL,
    criada_em timestamptz NOT NULL DEFAULT NOW(),
    PRIMARY KEY (id_estabelecimento, referencia)
);
CREATE INDEX IF NOT EXISTS ix_apps_assinatura_conta_conta ON apps_assinatura_conta (id_conta_loja);

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270111_01_lojas_zippyclick') ON CONFLICT (version) DO NOTHING;

COMMIT;
