-- Desfaz 20261226_01_caixa_trocar_forma.sql. As solicitacoes nao se apagam: se alguma troca ja foi registrada, este script falha de
-- proposito na conferencia de tipo, e o caminho e voltar so o codigo (as colunas sao inofensivas).
BEGIN;
DROP INDEX IF EXISTS ux_caixa_solic_forma_pendente;
ALTER TABLE gestao_caixa_solicitacoes
    DROP CONSTRAINT IF EXISTS ck_caixa_solic_forma,
    DROP CONSTRAINT IF EXISTS ck_caixa_solic_movimento,
    DROP CONSTRAINT IF EXISTS ck_caixa_solic_tipo;
ALTER TABLE gestao_caixa_solicitacoes
    ADD CONSTRAINT ck_caixa_solic_tipo CHECK (tipo IN ('estorno_movimento', 'corrigir_fundo')),
    ADD CONSTRAINT ck_caixa_solic_movimento CHECK ((tipo = 'estorno_movimento') = (acontecimento_id IS NOT NULL));
CREATE OR REPLACE FUNCTION gestao_caixa_solicitacao_guarda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' OR OLD.status <> 'pendente'
       OR NEW.id <> OLD.id OR NEW.estabelecimento_id <> OLD.estabelecimento_id OR NEW.chave <> OLD.chave OR NEW.dia <> OLD.dia
       OR NEW.tipo <> OLD.tipo OR NEW.acontecimento_id IS DISTINCT FROM OLD.acontecimento_id
       OR NEW.fundo_anterior IS DISTINCT FROM OLD.fundo_anterior OR NEW.fundo_novo IS DISTINCT FROM OLD.fundo_novo
       OR NEW.motivo <> OLD.motivo OR NEW.solicitado_por <> OLD.solicitado_por OR NEW.solicitado_em <> OLD.solicitado_em THEN
        RAISE EXCEPTION 'gestao: % em % nao e permitido; a solicitacao so e decidida uma vez', TG_OP, TG_TABLE_NAME USING ERRCODE = 'P0001';
    END IF;
    RETURN NEW;
END $$;
ALTER TABLE gestao_caixa_solicitacoes DROP COLUMN IF EXISTS linha, DROP COLUMN IF EXISTS forma_anterior, DROP COLUMN IF EXISTS forma_nova;
COMMIT;
