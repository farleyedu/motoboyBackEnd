-- Mesas, P15 (CONTRATO-API §1.7): gorjeta, repasse configurável (D14) e avaliação.
-- mesa_gorjeta grava a regra de repasse vigente no momento (diretoPct + fundo); mesa_repasse quebra o valor por pessoa
--   (direto ao garçom da mesa + fundo dividido entre as funções marcadas, só quem tem ponto batido por padrão), ligado ao ponto.
-- mesa_avaliacao: anônima entra só como total (sem autor nem mesa). mesa_aviso_gestor (P08) já aceita tipo 'avaliacao'.
-- Requer 20261206_01_mesas_sessao.sql (mesa_sessao/comanda/pessoa) e 20261109_01_gestao_equipe.sql (gestao_pessoas, gestao_bloqueia_exclusao).
-- Aditiva e idempotente. Faixa livre: 20270106 (a 20261209 reservada no contrato já era de outros módulos).
BEGIN;

DO $$
BEGIN
    IF to_regclass('mesa_sessao') IS NULL OR to_regclass('mesa_comanda') IS NULL OR to_regclass('gestao_pessoas') IS NULL THEN
        RAISE EXCEPTION 'mesas_gorjeta requer 20261206_01_mesas_sessao e 20261109_01_gestao_equipe';
    END IF;
END $$;

-- Gorjeta (do cliente pelo celular, do excedente do pagamento ou registrada pelo garçom). Imutável salvo a flag 'estornada'
-- (bloqueia só DELETE). A regra vigente fica congelada em 'regra' (JSONB {diretoPct, fundo}): mudar a configuração não reescreve o passado.
-- 'direto' vai ao garçom da mesa; 'fundo' é repartido (mesa_repasse). dinheiro_mao='ficou' = 100% do garçom, já pago.
CREATE TABLE IF NOT EXISTS mesa_gorjeta (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    sessao_id           UUID NULL REFERENCES mesa_sessao (id),
    comanda_id          UUID NULL REFERENCES mesa_comanda (id),
    garcom_id           UUID NOT NULL REFERENCES gestao_pessoas (id),
    valor               NUMERIC(12,2) NOT NULL CHECK (valor > 0),
    forma               TEXT NOT NULL CHECK (forma IN ('pix', 'cartao', 'dinheiro', 'vr', 'dinheiro_mao')),
    recebimento_id      UUID NOT NULL,
    regra               JSONB NOT NULL DEFAULT '{}'::jsonb,
    direto              NUMERIC(12,2) NOT NULL DEFAULT 0 CHECK (direto >= 0),
    fundo               NUMERIC(12,2) NOT NULL DEFAULT 0 CHECK (fundo >= 0),
    estornada           BOOLEAN NOT NULL DEFAULT FALSE,
    acontecimento_id    UUID NULL,
    dinheiro_mao        TEXT NULL CHECK (dinheiro_mao IS NULL OR dinheiro_mao IN ('ficou', 'devolveu')),
    quando              TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CHECK (direto + fundo = valor),
    CHECK ((dinheiro_mao IS NULL) = (forma <> 'dinheiro_mao'))
);
CREATE INDEX IF NOT EXISTS ix_mesa_gorjeta_garcom ON mesa_gorjeta (estabelecimento_id, garcom_id, quando);
CREATE INDEX IF NOT EXISTS ix_mesa_gorjeta_sessao ON mesa_gorjeta (sessao_id) WHERE sessao_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_mesa_gorjeta_recebimento ON mesa_gorjeta (recebimento_id);

-- Repasse por pessoa (direto ou fundo). ponto_id liga ao ponto de quem estava no turno; pago = já na mão (dinheiro 'ficou').
-- acontecimento_id = a linha no livro / em Equipe e remuneração (uma por pessoa, tipo saldo_remuneracao). Soma por gorjeta = valor.
CREATE TABLE IF NOT EXISTS mesa_repasse (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    gorjeta_id          UUID NOT NULL REFERENCES mesa_gorjeta (id),
    pessoa_id           UUID NOT NULL REFERENCES gestao_pessoas (id),
    valor               NUMERIC(12,2) NOT NULL CHECK (valor > 0),
    tipo                TEXT NOT NULL CHECK (tipo IN ('direto', 'fundo')),
    ponto_id            UUID NULL,
    pago                BOOLEAN NOT NULL DEFAULT FALSE,
    acontecimento_id    UUID NULL,
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_mesa_repasse_gorjeta ON mesa_repasse (gorjeta_id);
CREATE INDEX IF NOT EXISTS ix_mesa_repasse_pessoa ON mesa_repasse (estabelecimento_id, pessoa_id);

-- Avaliação do atendimento. Anônima: sem autor, sem mesa, sem comanda, sem nome (entra só no total). Uma por comanda.
CREATE TABLE IF NOT EXISTS mesa_avaliacao (
    id                  UUID PRIMARY KEY,
    estabelecimento_id  UUID NOT NULL REFERENCES estabelecimentos (id),
    garcom_id           UUID NOT NULL REFERENCES gestao_pessoas (id),
    estrelas            SMALLINT NOT NULL CHECK (estrelas BETWEEN 1 AND 5),
    elogios             TEXT[] NOT NULL DEFAULT '{}',
    texto               TEXT NULL CHECK (texto IS NULL OR length(texto) <= 280),
    anonima             BOOLEAN NOT NULL DEFAULT FALSE,
    sessao_id           UUID NULL REFERENCES mesa_sessao (id),
    comanda_id          UUID NULL REFERENCES mesa_comanda (id),
    pessoa_id           UUID NULL REFERENCES mesa_pessoa (id),
    nome                TEXT NULL CHECK (nome IS NULL OR length(nome) <= 80),
    gorjeta_id          UUID NULL REFERENCES mesa_gorjeta (id),
    criado_em           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CHECK (NOT anonima OR (sessao_id IS NULL AND comanda_id IS NULL AND pessoa_id IS NULL AND nome IS NULL))
);
CREATE INDEX IF NOT EXISTS ix_mesa_avaliacao_garcom ON mesa_avaliacao (estabelecimento_id, garcom_id);
CREATE UNIQUE INDEX IF NOT EXISTS ux_mesa_avaliacao_comanda ON mesa_avaliacao (comanda_id) WHERE comanda_id IS NOT NULL;

-- Imutabilidade: nada é apagado. Gorjeta e repasse ainda aceitam UPDATE (estornada / pago / acontecimento_id); só o DELETE é barrado.
DROP TRIGGER IF EXISTS mesa_gorjeta_sem_delete ON mesa_gorjeta;
CREATE TRIGGER mesa_gorjeta_sem_delete BEFORE DELETE ON mesa_gorjeta FOR EACH ROW EXECUTE FUNCTION gestao_bloqueia_exclusao();
DROP TRIGGER IF EXISTS mesa_repasse_sem_delete ON mesa_repasse;
CREATE TRIGGER mesa_repasse_sem_delete BEFORE DELETE ON mesa_repasse FOR EACH ROW EXECUTE FUNCTION gestao_bloqueia_exclusao();
DROP TRIGGER IF EXISTS mesa_avaliacao_sem_delete ON mesa_avaliacao;
CREATE TRIGGER mesa_avaliacao_sem_delete BEFORE DELETE ON mesa_avaliacao FOR EACH ROW EXECUTE FUNCTION gestao_bloqueia_exclusao();

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20270106_01_mesas_gorjeta')
ON CONFLICT (version) DO NOTHING;

COMMIT;
