-- Mesas, P14 (CONTRATO-API §1.6): conta, divisão, pagamentos manuais, estorno e a ponte para o Caixa.
-- mesa_pagamento é novo (não estende pagamento_intent, que é do gateway online — P18); pagamento_intent_id fica NULL aqui.
-- A modalidade 'salao' entra no CHECK do pedido (ponte) e já existe em gestao_baixas_pedido. Aditiva e idempotente.
-- Requer 20261206_01_mesas_sessao.sql (mesa_sessao, mesa_comanda) e 20261207_01_mesas_pedidos.sql (mesa_item). Faixa livre: 20270105.
BEGIN;

DO $$
BEGIN
    IF to_regclass('mesa_sessao') IS NULL OR to_regclass('mesa_comanda') IS NULL OR to_regclass('mesa_item') IS NULL THEN
        RAISE EXCEPTION 'mesas_conta requer 20261206_01_mesas_sessao e 20261207_01_mesas_pedidos';
    END IF;
END $$;

-- Pagamento manual (dinheiro, maquininha, Pix, VR). Imutável: estorno é uma linha nova apontando a original (estorna_id).
-- recebimento_id agrupa o que entrou de uma vez (pagamentos + crédito que abateu outras contas). garcom_id = dinheiro em mãos.
CREATE TABLE IF NOT EXISTS mesa_pagamento (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    sessao_id           UUID NOT NULL REFERENCES mesa_sessao (id),
    comanda_id          UUID NULL REFERENCES mesa_comanda (id),
    pessoa_id           UUID NULL REFERENCES mesa_pessoa (id),
    parte_id            UUID NULL,
    forma               TEXT NOT NULL CHECK (forma IN ('pix', 'cartao', 'dinheiro', 'vr')),
    valor               NUMERIC(12,2) NOT NULL CHECK (valor > 0),
    troco               NUMERIC(12,2) NOT NULL DEFAULT 0 CHECK (troco >= 0),
    recebimento_id      UUID NOT NULL,
    recebido_por        TEXT NULL CHECK (recebido_por IS NULL OR length(recebido_por) <= 80),
    garcom_id           UUID NULL REFERENCES gestao_pessoas (id),
    origem              TEXT NOT NULL DEFAULT 'manual' CHECK (origem IN ('manual', 'maquininha', 'online')),
    pagamento_intent_id UUID NULL,
    maquininha          TEXT NULL,
    estorna_id          UUID NULL REFERENCES mesa_pagamento (id),
    motivo              TEXT NULL CHECK (motivo IS NULL OR length(motivo) <= 280),
    acontecimento_id    UUID NULL,
    quando              TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_mesa_pagamento_sessao ON mesa_pagamento (sessao_id);
CREATE INDEX IF NOT EXISTS ix_mesa_pagamento_comanda ON mesa_pagamento (comanda_id) WHERE comanda_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_mesa_pagamento_recebimento ON mesa_pagamento (recebimento_id);
-- Um pagamento só pode ser estornado uma vez.
CREATE UNIQUE INDEX IF NOT EXISTS ux_mesa_pagamento_estorna ON mesa_pagamento (estorna_id) WHERE estorna_id IS NOT NULL;

-- Divisão da conta escolhida na tela (por pessoas, itens, valor ou coletivo). Uma ativa por sessão.
CREATE TABLE IF NOT EXISTS mesa_divisao (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    sessao_id           UUID NOT NULL REFERENCES mesa_sessao (id),
    modo                TEXT NOT NULL CHECK (modo IN ('pessoas', 'itens', 'valor', 'coletivo')),
    partes              JSONB NOT NULL DEFAULT '[]'::jsonb,
    ativa               BOOLEAN NOT NULL DEFAULT TRUE,
    por                 TEXT NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_mesa_divisao_ativa ON mesa_divisao (sessao_id) WHERE ativa;

-- Crédito: o que uma comanda pagou a mais abateu as outras abertas (distribuicao = [{comandaId, valor}]).
CREATE TABLE IF NOT EXISTS mesa_credito (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    sessao_id           UUID NOT NULL REFERENCES mesa_sessao (id),
    de_comanda_id       UUID NULL REFERENCES mesa_comanda (id),
    recebimento_id      UUID NOT NULL,
    valor               NUMERIC(12,2) NOT NULL CHECK (valor > 0),
    distribuicao        JSONB NOT NULL DEFAULT '[]'::jsonb,
    estornado           BOOLEAN NOT NULL DEFAULT FALSE,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_mesa_credito_sessao ON mesa_credito (sessao_id);

-- Desconto da mesa ou de uma comanda (percentual 0–1 OU valor em R$; exatamente um).
CREATE TABLE IF NOT EXISTS mesa_desconto (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    sessao_id           UUID NOT NULL REFERENCES mesa_sessao (id),
    comanda_id          UUID NULL REFERENCES mesa_comanda (id),
    percentual          NUMERIC(6,5) NULL CHECK (percentual IS NULL OR (percentual > 0 AND percentual <= 1)),
    valor               NUMERIC(12,2) NULL CHECK (valor IS NULL OR valor > 0),
    por                 TEXT NULL,
    motivo              TEXT NOT NULL CHECK (length(motivo) BETWEEN 1 AND 280),
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CHECK (num_nonnulls(percentual, valor) = 1)
);
CREATE INDEX IF NOT EXISTS ix_mesa_desconto_sessao ON mesa_desconto (sessao_id);

-- Isenção de taxa (serviço, couvert, rolha, mínima) da mesa toda ou de uma comanda.
CREATE TABLE IF NOT EXISTS mesa_isencao (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    sessao_id           UUID NOT NULL REFERENCES mesa_sessao (id),
    comanda_id          UUID NULL REFERENCES mesa_comanda (id),
    taxa_id             TEXT NOT NULL CHECK (length(taxa_id) BETWEEN 1 AND 40),
    rotulo              TEXT NULL,
    motivo              TEXT NOT NULL CHECK (length(motivo) BETWEEN 1 AND 280),
    por                 TEXT NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_mesa_isencao_taxa
    ON mesa_isencao (sessao_id, COALESCE(comanda_id, '00000000-0000-0000-0000-000000000000'::uuid), taxa_id);

-- Cobrança enviada à maquininha de verdade: fica aguardando o garçom marcar que passou (pode fechar a janela).
CREATE TABLE IF NOT EXISTS mesa_cobranca_maquininha (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    sessao_id           UUID NOT NULL REFERENCES mesa_sessao (id),
    comanda_id          UUID NULL REFERENCES mesa_comanda (id),
    valor               NUMERIC(12,2) NOT NULL CHECK (valor > 0),
    provedor            TEXT NOT NULL CHECK (provedor IN ('infinitepay', 'mercadopago')),
    estado              TEXT NOT NULL DEFAULT 'aguardando_maquininha'
        CHECK (estado IN ('aguardando_maquininha', 'paga', 'cancelada')),
    excedente           TEXT NULL CHECK (excedente IS NULL OR excedente IN ('gorjeta', 'troco')),
    pagamento_id        UUID NULL REFERENCES mesa_pagamento (id),
    por                 TEXT NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    atualizado_em       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_mesa_cobranca_maquininha_sessao ON mesa_cobranca_maquininha (sessao_id, estado);

-- Entrega do dinheiro do garçom ao Caixa (padrão do acerto do motoboy): o garçom passou X em espécie ao caixa.
CREATE TABLE IF NOT EXISTS mesa_entrega_caixa (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    garcom_id           UUID NOT NULL REFERENCES gestao_pessoas (id),
    valor               NUMERIC(12,2) NOT NULL CHECK (valor > 0),
    por                 TEXT NULL,
    conferida           BOOLEAN NOT NULL DEFAULT FALSE,
    caixa_ref           TEXT NULL,
    acontecimento_id    UUID NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_mesa_entrega_caixa_garcom ON mesa_entrega_caixa (estabelecimento_id, garcom_id, conferida);

-- Ponte para o Caixa: o pedido encerrado da mesa é 'salao'. Estende os dois CHECK legados (eram só retirada/delivery e as 5 origens).
ALTER TABLE pedido DROP CONSTRAINT IF EXISTS ck_pedido_modalidade;
ALTER TABLE pedido ADD CONSTRAINT ck_pedido_modalidade
    CHECK (modalidade IS NULL OR modalidade IN ('retirada', 'delivery', 'salao'));
ALTER TABLE pedido DROP CONSTRAINT IF EXISTS ck_pedido_origem;
ALTER TABLE pedido ADD CONSTRAINT ck_pedido_origem
    CHECK (origem IN ('atendente', 'cardapio_web', 'ifood', 'ia_whatsapp', 'simulador', 'salao'));

-- O pedido da ponte fica em mesa_sessao.pedido_id. O P07 criou a coluna como UUID, mas pedido.id é INTEGER. Ninguém gravava nela
-- antes do P14; se houver valor, para em vez de perder o dado.
DO $$
BEGIN
    IF (SELECT atttypid FROM pg_attribute WHERE attrelid = 'mesa_sessao'::regclass AND attname = 'pedido_id' AND NOT attisdropped) = 'uuid'::regtype THEN
        IF EXISTS (SELECT 1 FROM mesa_sessao WHERE pedido_id IS NOT NULL) THEN
            RAISE EXCEPTION 'mesa_sessao.pedido_id já tem valores UUID: confira antes de trocar para INTEGER';
        END IF;
        ALTER TABLE mesa_sessao ALTER COLUMN pedido_id TYPE INTEGER USING NULL::integer;
    END IF;
END $$;

-- Imutabilidade: pagamento e crédito não somem (estorno é linha nova / flag). Divisão pode ser trocada.
DROP TRIGGER IF EXISTS mesa_pagamento_sem_delete ON mesa_pagamento;
CREATE TRIGGER mesa_pagamento_sem_delete BEFORE UPDATE OR DELETE ON mesa_pagamento
    FOR EACH ROW EXECUTE FUNCTION gestao_bloqueia_alteracao();
DROP TRIGGER IF EXISTS mesa_credito_sem_delete ON mesa_credito;
CREATE TRIGGER mesa_credito_sem_delete BEFORE DELETE ON mesa_credito FOR EACH ROW EXECUTE FUNCTION gestao_bloqueia_exclusao();
DROP TRIGGER IF EXISTS mesa_entrega_caixa_sem_delete ON mesa_entrega_caixa;
CREATE TRIGGER mesa_entrega_caixa_sem_delete BEFORE DELETE ON mesa_entrega_caixa FOR EACH ROW EXECUTE FUNCTION gestao_bloqueia_exclusao();

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20270105_01_mesas_conta')
ON CONFLICT (version) DO NOTHING;

COMMIT;
