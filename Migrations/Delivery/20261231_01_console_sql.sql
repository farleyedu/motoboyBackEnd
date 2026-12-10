BEGIN;

-- Gestão > Banco: número que autoriza alterações, códigos, autorizações de 2 h e histórico.
-- As assinaturas usam a chave ConsoleSql__ChaveSeguranca, que NÃO está no banco: linha mexida direto aqui não vale.

CREATE TABLE IF NOT EXISTS console_sql_telefone (
    id                 SMALLINT PRIMARY KEY CHECK (id = 1),
    telefone           TEXT        NOT NULL,
    recuperacao_hash   TEXT        NOT NULL,
    versao             INTEGER     NOT NULL,
    atualizado_em      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    assinatura         TEXT        NOT NULL,
    ultima_mensagem_em TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS console_sql_desafio (
    id               UUID PRIMARY KEY,
    usuario_id       INTEGER     NOT NULL,
    finalidade       TEXT        NOT NULL CHECK (finalidade IN ('autorizar', 'cadastrar', 'trocar')),
    telefone         TEXT        NOT NULL,
    codigo_hash      TEXT        NOT NULL,
    token_hash       TEXT        NOT NULL,
    recuperacao_hash TEXT        NOT NULL DEFAULT '',
    expira_em        TIMESTAMPTZ NOT NULL,
    confirmado_em    TIMESTAMPTZ NULL,
    assinatura       TEXT        NOT NULL
);

CREATE TABLE IF NOT EXISTS console_sql_autorizacao (
    id           UUID PRIMARY KEY,
    usuario_id   INTEGER     NOT NULL,
    token_hash   TEXT        NOT NULL,
    versao       INTEGER     NOT NULL,
    criada_em    TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    expira_em    TIMESTAMPTZ NOT NULL,
    encerrada_em TIMESTAMPTZ NULL,
    assinatura   TEXT        NOT NULL
);

CREATE TABLE IF NOT EXISTS console_sql_execucao (
    id           UUID PRIMARY KEY,
    usuario_id   INTEGER     NOT NULL,
    usuario_nome TEXT        NOT NULL DEFAULT '',
    quando       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    modo         TEXT        NOT NULL CHECK (modo IN ('leitura', 'completo')),
    script       TEXT        NOT NULL,
    estado       TEXT        NOT NULL DEFAULT 'executando',
    duracao_ms   INTEGER     NULL,
    linhas       BIGINT      NULL,
    erro         TEXT        NULL
);
CREATE INDEX IF NOT EXISTS ix_console_sql_execucao_quando ON console_sql_execucao (quando DESC);

-- O número só troca pela API, que marca a transação antes. É um freio, não uma barreira: a barreira é a assinatura.
CREATE OR REPLACE FUNCTION console_sql_protege_telefone() RETURNS trigger LANGUAGE plpgsql AS $f$
BEGIN
    IF COALESCE(current_setting('console_sql.troca', true), '') <> '1' THEN
        IF TG_OP <> 'UPDATE' THEN
            RAISE EXCEPTION 'console_sql_telefone: troque o numero pela tela Gestao > Banco';
        END IF;
        IF (NEW.id, NEW.telefone, NEW.recuperacao_hash, NEW.versao, NEW.assinatura)
           IS DISTINCT FROM (OLD.id, OLD.telefone, OLD.recuperacao_hash, OLD.versao, OLD.assinatura) THEN
            RAISE EXCEPTION 'console_sql_telefone: troque o numero pela tela Gestao > Banco';
        END IF;
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END $f$;

DROP TRIGGER IF EXISTS console_sql_telefone_protegido ON console_sql_telefone;
CREATE TRIGGER console_sql_telefone_protegido BEFORE UPDATE OR DELETE ON console_sql_telefone
    FOR EACH ROW EXECUTE FUNCTION console_sql_protege_telefone();

CREATE OR REPLACE FUNCTION console_sql_protege_historico() RETURNS trigger LANGUAGE plpgsql AS $f$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.estado = 'executando' THEN RETURN NEW; END IF;
    END IF;
    RAISE EXCEPTION 'console_sql_execucao: o historico nao pode ser alterado';
END $f$;

DROP TRIGGER IF EXISTS console_sql_execucao_protegida ON console_sql_execucao;
CREATE TRIGGER console_sql_execucao_protegida BEFORE UPDATE OR DELETE ON console_sql_execucao
    FOR EACH ROW EXECUTE FUNCTION console_sql_protege_historico();

DROP TRIGGER IF EXISTS console_sql_execucao_sem_truncate ON console_sql_execucao;
CREATE TRIGGER console_sql_execucao_sem_truncate BEFORE TRUNCATE ON console_sql_execucao
    FOR EACH STATEMENT EXECUTE FUNCTION console_sql_protege_historico();

CREATE OR REPLACE FUNCTION console_sql_sem_truncate_telefone() RETURNS trigger LANGUAGE plpgsql AS $f$
BEGIN
    RAISE EXCEPTION 'console_sql_telefone: troque o numero pela tela Gestao > Banco';
END $f$;

DROP TRIGGER IF EXISTS console_sql_telefone_sem_truncate ON console_sql_telefone;
CREATE TRIGGER console_sql_telefone_sem_truncate BEFORE TRUNCATE ON console_sql_telefone
    FOR EACH STATEMENT EXECUTE FUNCTION console_sql_sem_truncate_telefone();

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20261231_01_console_sql')
ON CONFLICT (version) DO NOTHING;

COMMIT;
