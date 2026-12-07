-- Gestao, Caixa: troca da forma entre Pix, debito e credito de uma linha da fita. O dinheiro continua na mesma conta da maquininha,
-- entao o livro nao muda: o pedido aprovado em gestao_caixa_solicitacoes e o registro da correcao (de -> para, quem, por que).
-- Requer 20261118_01_gestao_caixa_correcoes.sql. Aditiva e idempotente.
BEGIN;

ALTER TABLE gestao_caixa_solicitacoes
    ADD COLUMN IF NOT EXISTS linha varchar(120),
    ADD COLUMN IF NOT EXISTS forma_anterior varchar(8),
    ADD COLUMN IF NOT EXISTS forma_nova varchar(3);

-- As duas conferencias que citam o tipo (lista de tipos e movimento obrigatorio) passam a aceitar 'trocar_forma'.
DO $$
DECLARE r record;
BEGIN
    FOR r IN SELECT conname FROM pg_constraint
              WHERE conrelid = 'gestao_caixa_solicitacoes'::regclass AND contype = 'c'
                AND pg_get_constraintdef(oid) LIKE '%estorno_movimento%' LOOP
        EXECUTE format('ALTER TABLE gestao_caixa_solicitacoes DROP CONSTRAINT %I', r.conname);
    END LOOP;
END $$;

ALTER TABLE gestao_caixa_solicitacoes
    ADD CONSTRAINT ck_caixa_solic_tipo CHECK (tipo IN ('estorno_movimento', 'corrigir_fundo', 'trocar_forma')),
    ADD CONSTRAINT ck_caixa_solic_movimento CHECK ((tipo IN ('estorno_movimento', 'trocar_forma')) = (acontecimento_id IS NOT NULL));

ALTER TABLE gestao_caixa_solicitacoes DROP CONSTRAINT IF EXISTS ck_caixa_solic_forma;
ALTER TABLE gestao_caixa_solicitacoes ADD CONSTRAINT ck_caixa_solic_forma CHECK (
    (tipo = 'trocar_forma') = (linha IS NOT NULL AND forma_anterior IS NOT NULL AND forma_nova IS NOT NULL)
    AND (forma_nova IS NULL OR forma_nova IN ('pix', 'deb', 'cre')));

CREATE UNIQUE INDEX IF NOT EXISTS ux_caixa_solic_forma_pendente ON gestao_caixa_solicitacoes (estabelecimento_id, linha)
    WHERE status = 'pendente' AND tipo = 'trocar_forma';

CREATE OR REPLACE FUNCTION gestao_caixa_solicitacao_guarda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' OR OLD.status <> 'pendente'
       OR NEW.id <> OLD.id OR NEW.estabelecimento_id <> OLD.estabelecimento_id OR NEW.chave <> OLD.chave OR NEW.dia <> OLD.dia
       OR NEW.tipo <> OLD.tipo OR NEW.acontecimento_id IS DISTINCT FROM OLD.acontecimento_id
       OR NEW.fundo_anterior IS DISTINCT FROM OLD.fundo_anterior OR NEW.fundo_novo IS DISTINCT FROM OLD.fundo_novo
       OR NEW.linha IS DISTINCT FROM OLD.linha OR NEW.forma_anterior IS DISTINCT FROM OLD.forma_anterior
       OR NEW.forma_nova IS DISTINCT FROM OLD.forma_nova
       OR NEW.motivo <> OLD.motivo OR NEW.solicitado_por <> OLD.solicitado_por OR NEW.solicitado_em <> OLD.solicitado_em THEN
        RAISE EXCEPTION 'gestao: % em % nao e permitido; a solicitacao so e decidida uma vez', TG_OP, TG_TABLE_NAME USING ERRCODE = 'P0001';
    END IF;
    RETURN NEW;
END $$;

COMMIT;
