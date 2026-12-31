BEGIN;

-- Compra do produto da Zippy (ComprasZippy/). A compra cria ficha, loja, dono e assinatura na Gestao. So acrescenta tabelas novas:
-- nenhuma loja, assinatura ou cobranca que ja existe e alterada. Desligado por configuracao (ComprasZippy:Ligado).
CREATE TABLE IF NOT EXISTS compra_zippy (
    compra uuid PRIMARY KEY,
    origem text NOT NULL DEFAULT 'compra' CHECK (origem IN ('compra', 'demonstracao')),
    -- reservada: tudo criado, escondido e sem acesso | aceita: pagamento certo, falta liberar | liberada | desistida: venceu sem pagar | devolvida
    fase text NOT NULL DEFAULT 'reservada' CHECK (fase IN ('reservada', 'aceita', 'liberada', 'desistida', 'devolvida')),
    forma text NULL CHECK (forma IN ('cartao', 'pix')),
    nome text NOT NULL,
    whatsapp text NOT NULL,
    email text NOT NULL,
    oportunidade_id uuid NULL,
    empresa_id uuid NOT NULL,
    estabelecimento_id uuid NOT NULL,
    id_usuario integer NOT NULL,
    -- O e-mail ja tinha dono: a loja espera a pessoa entrar com a senha dela e confirmar.
    usuario_existente boolean NOT NULL DEFAULT FALSE,
    confirmada_em timestamptz NULL,
    id_assinatura uuid NULL,
    -- TRUE enquanto a loja for so uma reserva: fora das listas da Gestao.
    escondida boolean NOT NULL DEFAULT TRUE,
    plano text NOT NULL,
    valor numeric(12, 2) NOT NULL CHECK (valor >= 0),
    promocao_ate date NULL,
    gratis boolean NOT NULL DEFAULT FALSE,
    -- O relogio da compra. teste_ate = fim do teste = primeira cobranca. Nulo = sem teste.
    comprada_em timestamptz NOT NULL DEFAULT NOW(),
    teste_ate timestamptz NULL,
    autorizada_em timestamptz NULL,
    -- Tentativa de cartao: nulo | incerta (sem resposta) | em_analise | recusada | aceita.
    tentativa text NULL CHECK (tentativa IN ('incerta', 'em_analise', 'recusada', 'aceita')),
    tentativa_em timestamptz NULL,
    motivo text NULL,
    aceita_em timestamptz NULL,
    liberada_em timestamptz NULL,
    acesso_enviado_em timestamptz NULL,
    -- Cobranca que falhou depois de liberada.
    falha_em timestamptz NULL,
    falha_cobranca uuid NULL,
    pausada_em timestamptz NULL,
    pausa_motivo text NULL CHECK (pausa_motivo IN ('sem_pagamento', 'fim_da_assinatura', 'devolucao', 'contestacao', 'demonstracao_vencida')),
    -- A Gestao desbloqueou a mao: a mesma fatura (ou contestacao) nao pausa de novo.
    pausa_dispensada text NULL,
    cancelada_em timestamptz NULL,
    devolucao_pedida_em timestamptz NULL,
    devolvida_em timestamptz NULL,
    contestada_em timestamptz NULL,
    pagamento_conferido_em timestamptz NULL,
    -- Demonstracao: o codigo do link de compra e a compra que a tornou definitiva.
    demonstracao_codigo text NULL,
    demonstracao_ate timestamptz NULL,
    demonstracao_compra uuid NULL,
    veio_da_demonstracao uuid NULL,
    -- O que foi mostrado por ultimo: a versao so cresce, e so quando isto muda.
    retrato text NULL,
    versao integer NOT NULL DEFAULT 1,
    criada_em timestamptz NOT NULL DEFAULT NOW(),
    atualizada_em timestamptz NOT NULL DEFAULT NOW()
);

-- Uma loja por compra. A demonstracao e a compra que a tornou definitiva dividem a mesma loja, por isso o indice e por origem.
CREATE UNIQUE INDEX IF NOT EXISTS ux_compra_zippy_loja ON compra_zippy (estabelecimento_id, origem) WHERE fase <> 'desistida';
CREATE UNIQUE INDEX IF NOT EXISTS ux_compra_zippy_demo_numero ON compra_zippy (whatsapp) WHERE origem = 'demonstracao';
CREATE UNIQUE INDEX IF NOT EXISTS ux_compra_zippy_demo_codigo ON compra_zippy (demonstracao_codigo) WHERE demonstracao_codigo IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_compra_zippy_mudou ON compra_zippy (atualizada_em, compra);
CREATE INDEX IF NOT EXISTS ix_compra_zippy_whatsapp ON compra_zippy (whatsapp);
CREATE INDEX IF NOT EXISTS ix_compra_zippy_email ON compra_zippy (lower(email));
CREATE INDEX IF NOT EXISTS ix_compra_zippy_escondida ON compra_zippy (estabelecimento_id) WHERE escondida;

-- O que a conferencia automatica achou. Um aberto por compra e tipo.
CREATE TABLE IF NOT EXISTS compra_zippy_alerta (
    id bigserial PRIMARY KEY,
    compra uuid NOT NULL,
    estabelecimento_id uuid NULL,
    tipo text NOT NULL,
    texto text NOT NULL,
    desde timestamptz NOT NULL DEFAULT NOW(),
    resolvido_em timestamptz NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_compra_zippy_alerta_aberto ON compra_zippy_alerta (compra, tipo) WHERE resolvido_em IS NULL;

-- Mensagens ao cliente. A referencia e unica: gravada antes de enviar, para nunca mandar duas vezes.
CREATE TABLE IF NOT EXISTS compra_zippy_mensagem (
    id bigserial PRIMARY KEY,
    compra uuid NOT NULL,
    referencia text NOT NULL UNIQUE,
    tipo text NOT NULL,
    parametros text[] NOT NULL DEFAULT '{}',
    estado text NOT NULL DEFAULT 'pendente' CHECK (estado IN ('pendente', 'enviando', 'enviada', 'incerta', 'falhou', 'vencida')),
    tentativas integer NOT NULL DEFAULT 0,
    proxima_em timestamptz NOT NULL DEFAULT NOW(),
    valida_ate timestamptz NOT NULL,
    motivo text NULL,
    criada_em timestamptz NOT NULL DEFAULT NOW(),
    enviada_em timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_compra_zippy_mensagem_fila ON compra_zippy_mensagem (proxima_em) WHERE estado = 'pendente';

INSERT INTO delivery_tracking_schema_versions (version) VALUES ('20270201_01_compras_zippy') ON CONFLICT (version) DO NOTHING;

COMMIT;
