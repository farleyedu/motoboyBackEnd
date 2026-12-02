-- Chat novo (zippy-admin/docs/chat-prototipo/prompts/CONTRATO.md §4): espera da fila, mídia recebida e enviada, citação, reações,
-- envio sem duplicar, pedido pronto e histórico do pedido. Só acrescenta; nenhum status ou fluxo existente muda. Idempotente.
-- A API funciona antes dela (os campos novos somem) e depois dela. Rollback em rollback/20261221_01_chat_novo.down.sql.
BEGIN;

DO $$
BEGIN
    IF to_regclass('conversas') IS NULL OR to_regclass('mensagens') IS NULL OR to_regclass('conversa_eventos') IS NULL OR to_regclass('pedido') IS NULL THEN
        RAISE EXCEPTION 'chat_novo requer conversas, mensagens, conversa_eventos e pedido';
    END IF;
END $$;

-- Quem falou: cliente, humano, robo, sistema ou motoboy. Nulo = mensagem antiga, deduzida de criada_por (chat_autor).
ALTER TABLE mensagens ADD COLUMN IF NOT EXISTS autor_tipo TEXT NULL;
-- Citação: a mensagem original daqui (resposta_a) e o id dela no WhatsApp, quando o cliente cita algo que não temos.
ALTER TABLE mensagens ADD COLUMN IF NOT EXISTS resposta_a UUID NULL;
ALTER TABLE mensagens ADD COLUMN IF NOT EXISTS resposta_provedor TEXT NULL;

-- Desde quando a conversa está com gente, e se chegou por transferência (sem dono) ou porque alguém assumiu.
ALTER TABLE conversas ADD COLUMN IF NOT EXISTS humano_desde TIMESTAMPTZ NULL;
ALTER TABLE conversas ADD COLUMN IF NOT EXISTS humano_origem TEXT NULL;

CREATE OR REPLACE FUNCTION chat_status_humano(p_status TEXT, p_estado TEXT, p_tem_agente BOOLEAN) RETURNS BOOLEAN
LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE
        WHEN lower(btrim(COALESCE(p_estado, ''))) IN ('fechado_agente', 'fechado_automaticamente', 'fechado_bot', 'arquivada', 'arquivado') THEN FALSE
        WHEN btrim(COALESCE(p_status, '')) <> '' THEN
            lower(btrim(p_status)) IN ('em_andamento', 'aguardando_cliente', 'aguardando_interno', 'em_atendimento', 'em_atendimento_humano')
        ELSE lower(btrim(COALESCE(p_estado, ''))) IN ('em_atendimento', 'aguardando_atendimento') OR COALESCE(p_tem_agente, FALSE)
    END
$$;

CREATE OR REPLACE FUNCTION chat_autor(p_autor TEXT, p_direcao TEXT, p_criada_por TEXT) RETURNS TEXT
LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE
        WHEN p_autor IS NOT NULL THEN p_autor
        WHEN p_direcao = 'entrada' THEN 'cliente'
        WHEN lower(btrim(COALESCE(p_criada_por, ''))) IN ('bot', 'robo', 'robô', 'ia', 'assistente')
             OR left(lower(btrim(COALESCE(p_criada_por, ''))), 3) IN ('ia:', 'ia_') THEN 'robo'
        WHEN lower(btrim(COALESCE(p_criada_por, ''))) IN ('', 'sistema', 'system') THEN 'sistema'
        WHEN lower(btrim(p_criada_por)) = 'motoboy' OR lower(btrim(p_criada_por)) LIKE 'motoboy %' THEN 'motoboy'
        ELSE 'humano'
    END
$$;

-- Busca sem acento e sem caixa, sem depender da extensão unaccent.
CREATE OR REPLACE FUNCTION chat_normalizar(p_texto TEXT) RETURNS TEXT
LANGUAGE sql IMMUTABLE AS $$
    SELECT translate(lower(translate(COALESCE(p_texto, ''), 'ÁÀÂÃÄÅÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇÑ', 'aaaaaaeeeeiiiiooooouuuucn')),
                     'áàâãäåéèêëíìîïóòôõöúùûüçñ', 'aaaaaaeeeeiiiiooooouuuucn')
$$;

CREATE OR REPLACE FUNCTION chat_conversa_humana() RETURNS TRIGGER LANGUAGE plpgsql AS $$
DECLARE
    v_agora BOOLEAN := chat_status_humano(NEW.status_atendimento, NEW.estado::text, NEW.id_agente_atribuido IS NOT NULL);
    v_antes BOOLEAN := FALSE;
BEGIN
    IF TG_OP = 'UPDATE' THEN
        v_antes := chat_status_humano(OLD.status_atendimento, OLD.estado::text, OLD.id_agente_atribuido IS NOT NULL);
    END IF;
    IF v_agora AND NOT v_antes THEN
        NEW.humano_desde := clock_timestamp();
        NEW.humano_origem := CASE WHEN NEW.id_agente_atribuido IS NULL THEN 'transferida' ELSE 'assumida' END;
    ELSIF NOT v_agora THEN
        NEW.humano_desde := NULL;
        NEW.humano_origem := NULL;
    END IF;
    RETURN NEW;
END $$;

DROP TRIGGER IF EXISTS tr_chat_conversa_humana ON conversas;
CREATE TRIGGER tr_chat_conversa_humana BEFORE INSERT OR UPDATE OF status_atendimento, estado, id_agente_atribuido ON conversas
    FOR EACH ROW EXECUTE FUNCTION chat_conversa_humana();

-- Conversas que já estão com gente: vale a última passagem registrada.
UPDATE conversas c
   SET humano_desde = e.em, humano_origem = CASE WHEN e.sem_dono THEN 'transferida' ELSE 'assumida' END
  FROM (SELECT DISTINCT ON (id_conversa) id_conversa, data_criacao AS em, (tipo <> 'assigned' AND status_novo = 'aguardando_interno') AS sem_dono
          FROM conversa_eventos
         WHERE status_novo IN ('em_andamento', 'aguardando_cliente', 'aguardando_interno')
           AND COALESCE(status_anterior, '') NOT IN ('em_andamento', 'aguardando_cliente', 'aguardando_interno')
         ORDER BY id_conversa, data_criacao DESC) e
 WHERE e.id_conversa = c.id AND c.humano_desde IS NULL
   AND chat_status_humano(c.status_atendimento, c.estado::text, c.id_agente_atribuido IS NOT NULL);

-- Arquivos que a loja envia. armazenamento: r2 (chave) ou disco (caminho, como sempre foi).
CREATE TABLE IF NOT EXISTS chat_arquivo (
    id                 UUID PRIMARY KEY,
    id_estabelecimento UUID NOT NULL,
    id_conversa        UUID NOT NULL,
    armazenamento      TEXT NOT NULL CHECK (armazenamento IN ('r2', 'disco')),
    chave              TEXT NOT NULL,
    nome               TEXT NOT NULL,
    mime               TEXT NOT NULL,
    bytes              BIGINT NOT NULL,
    criado_por         INTEGER NULL,
    criado_em          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_chat_arquivo_conversa ON chat_arquivo (id_estabelecimento, id_conversa, criado_em DESC);

-- Mídia, localização ou contato de uma mensagem (recebida ou enviada). situacao: pendente (copiar da Meta), guardada,
-- remota (só na Meta, sem armazenamento configurado), perdida (o link venceu) ou grande (acima do limite).
CREATE TABLE IF NOT EXISTS mensagem_midia (
    id_mensagem        UUID PRIMARY KEY REFERENCES mensagens (id) ON DELETE CASCADE,
    id_estabelecimento UUID NOT NULL,
    tipo               TEXT NOT NULL CHECK (tipo IN ('imagem', 'audio', 'video', 'arquivo', 'figurinha', 'local', 'contato')),
    mime               TEXT NULL,
    nome               TEXT NULL,
    bytes              BIGINT NULL,
    duracao_segundos   INTEGER NULL,
    legenda            TEXT NULL,
    provedor_midia_id  TEXT NULL,
    phone_number_id    TEXT NULL,
    dados              JSONB NULL,
    id_arquivo         UUID NULL REFERENCES chat_arquivo (id) ON DELETE SET NULL,
    chave              TEXT NULL,
    situacao           TEXT NOT NULL DEFAULT 'guardada' CHECK (situacao IN ('pendente', 'guardada', 'remota', 'perdida', 'grande')),
    tentativas         INTEGER NOT NULL DEFAULT 0,
    proxima_em         TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    erro               TEXT NULL,
    criada_em          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_mensagem_midia_fila ON mensagem_midia (proxima_em) WHERE situacao = 'pendente';

-- Uma reação por pessoa em cada mensagem: autor_chave = 'cliente' ou 'u:<usuario>'.
CREATE TABLE IF NOT EXISTS mensagem_reacao (
    id_mensagem        UUID NOT NULL REFERENCES mensagens (id) ON DELETE CASCADE,
    id_estabelecimento UUID NOT NULL,
    autor_chave        TEXT NOT NULL,
    autor_nome         TEXT NULL,
    emoji              TEXT NOT NULL,
    em                 TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (id_mensagem, autor_chave)
);

-- Idempotency-Key do envio: a mesma chave devolve a mesma mensagem.
CREATE TABLE IF NOT EXISTS mensagem_envio (
    id_conversa        UUID NOT NULL,
    chave              TEXT NOT NULL,
    id_estabelecimento UUID NOT NULL,
    impressao          TEXT NOT NULL,
    id_mensagem        UUID NOT NULL,
    situacao           TEXT NOT NULL CHECK (situacao IN ('enviando', 'enviada', 'falhou', 'incerta')),
    iniciado_em        TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (id_conversa, chave)
);
CREATE INDEX IF NOT EXISTS ix_mensagem_envio_data ON mensagem_envio (iniciado_em);

-- Pronto em pedido próprio: um carimbo, não um status.
ALTER TABLE pedido ADD COLUMN IF NOT EXISTS pronto_em TIMESTAMPTZ NULL;
ALTER TABLE pedido ADD COLUMN IF NOT EXISTS pronto_por INTEGER NULL;

-- O que o histórico não tinha onde guardar (pronto, pronto desfeito, endereço trocado, cancelado sem motoboy).
CREATE TABLE IF NOT EXISTS pedido_evento (
    id                 UUID PRIMARY KEY,
    id_estabelecimento UUID NOT NULL,
    pedido_id          INTEGER NOT NULL,
    tipo               TEXT NOT NULL CHECK (tipo IN ('pronto', 'pronto_desfeito', 'endereco_trocado', 'cancelado')),
    ator_usuario_id    INTEGER NULL,
    motivo             TEXT NULL,
    detalhe            TEXT NULL,
    em                 TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_pedido_evento_pedido ON pedido_evento (id_estabelecimento, pedido_id, em);

-- Fila do chat: a última mensagem e a espera saem daqui (a API já cria este índice em produção; aqui é só garantia).
CREATE INDEX IF NOT EXISTS ix_mensagens_conversa_criacao ON mensagens (id_conversa, (COALESCE(data_criacao, data_envio)) DESC);
-- Pedidos do cliente (marcos da conversa e resumo do cliente).
CREATE INDEX IF NOT EXISTS ix_pedido_loja_cliente ON pedido (id_estabelecimento, cliente_id, id DESC) WHERE cliente_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_conversas_loja_atualizacao ON conversas (id_estabelecimento, data_atualizacao DESC);

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261221_01_chat_novo')
ON CONFLICT (version) DO NOTHING;

COMMIT;
