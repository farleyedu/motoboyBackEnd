-- =============================================================================
-- 6) CONVERSAS, COMPRAS, FICHAS TÉCNICAS, TURNOS E PAGAMENTO DE MOTOBOY.
-- Rode depois do 5. Grava direto (termina em COMMIT). Pode rodar de novo sem duplicar.
-- Nada é enviado: as conversas entram já como histórico. Mesas e reservas ficam de fora (ainda não prontas).
-- =============================================================================
ROLLBACK;
BEGIN;

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM gestao_caixas WHERE estabelecimento_id = md5('zippy-massa:loja:burger')::uuid) THEN
    RAISE EXCEPTION 'Rode o 5_caixa_financeiro_estoque_mesas.sql antes';
  END IF;
END $$;

CREATE OR REPLACE FUNCTION pg_temp.mid(p text) RETURNS uuid LANGUAGE sql IMMUTABLE AS $$ SELECT md5('zippy-massa:' || p)::uuid $$;
CREATE TEMP TABLE loja ON COMMIT DROP AS
SELECT c.codigo, e.id, coalesce(
         (SELECT x.id FROM usuario x WHERE lower(x.email) = 'gerente.' || CASE WHEN c.codigo LIKE 'cantina%' THEN 'cantina' ELSE c.codigo END || '@grupotriangulo.test'),
         (SELECT x.id FROM usuario x WHERE lower(x.email) = 'dono@grupotriangulo.test')) AS resp
  FROM unnest(ARRAY['pizzaria','burger','adega','bistro','cantina1','cantina2']) c(codigo)
  JOIN estabelecimentos e ON e.id = md5('zippy-massa:loja:' || c.codigo)::uuid;

-- ------------------------------------------------------------------ conversas (Pizzaria 60, Burger 45, Cantina Centro 15)
CREATE TEMP TABLE conv ON COMMIT DROP AS
SELECT x.codigo, l.id AS loja, l.resp, x.n, pg_temp.mid(x.codigo || ':conv:' || x.n) AS id, c.id AS cliente,
       (ARRAY['com_bot','em_andamento','aguardando_cliente','aguardando_interno','encerrada_manual','arquivada'])
         [CASE WHEN x.n <= 12 THEN 1 + (x.n - 1) % 4 ELSE CASE WHEN x.n % 7 = 0 THEN 6 ELSE 5 END END] AS sit,
       now() - CASE WHEN x.n <= 12 THEN make_interval(mins => x.n * 9) ELSE make_interval(hours => x.n * 7) END AS fim
  FROM (SELECT v.codigo, g AS n FROM (VALUES ('pizzaria',60), ('burger',45), ('cantina1',15)) v(codigo, qtd), generate_series(1, v.qtd) g) x
  JOIN loja l ON l.codigo = x.codigo
  JOIN (SELECT id_estabelecimento, id, row_number() OVER (PARTITION BY id_estabelecimento ORDER BY telefone_e164) AS n FROM clientes) c
    ON c.id_estabelecimento = l.id AND c.n = x.n;

INSERT INTO conversas (id, id_conversa_grupo, id_estabelecimento, id_cliente, canal, estado, status_atendimento, id_agente_atribuido, qtd_nao_lidas,
  data_primeira_mensagem, data_ultima_mensagem, data_ultima_entrada, data_ultima_saida, janela_24h_inicio, janela_24h_fim, data_fechamento, data_criacao, data_atualizacao)
SELECT id, id, loja, cliente, 'whatsapp'::canal_chat_enum,
       (CASE sit WHEN 'com_bot' THEN 'aberto' WHEN 'em_andamento' THEN 'em_atendimento' WHEN 'aguardando_interno' THEN 'em_atendimento'
                 WHEN 'aguardando_cliente' THEN 'em_atendimento' WHEN 'arquivada' THEN 'arquivada' ELSE 'fechado_agente' END)::estado_conversa_enum,
       sit, CASE WHEN sit IN ('em_andamento','aguardando_cliente') THEN resp END,
       CASE WHEN sit = 'aguardando_interno' THEN 2 ELSE 0 END,
       fim - interval '8 min', fim, fim - interval '1 min', fim, fim - interval '8 min', fim + interval '24 hours',
       CASE WHEN sit IN ('encerrada_manual','arquivada') THEN fim END, fim - interval '8 min', fim
  FROM conv
ON CONFLICT DO NOTHING;

INSERT INTO mensagens (id, id_conversa, direcao, tipo, status, conteudo, autor_tipo, criada_por, data_envio, data_criacao)
SELECT pg_temp.mid(c.codigo || ':msg:' || c.n || ':' || m.k), c.id, m.dir::direcao_mensagem_enum, 'texto'::tipo_mensagem_enum,
       (CASE WHEN m.dir = 'entrada' THEN 'lida' ELSE 'entregue' END)::status_mensagem_enum, m.texto, m.autor, m.autor,
       c.fim - make_interval(mins => 5 - m.k), c.fim - make_interval(mins => 5 - m.k)
  FROM conv c CROSS JOIN (VALUES
    (1,'entrada','cliente','Oi, boa noite! Vocês estão entregando?'), (2,'saida','robo','Olá! Estamos sim. Quer ver o cardápio?'),
    (3,'entrada','cliente','Quero. Quanto fica a entrega para o Centro?'), (4,'saida','humano','Fica R$ 6,00 e chega em uns 40 minutos.'),
    (5,'entrada','cliente','Fechado, pode anotar.')) m(k, dir, autor, texto)
ON CONFLICT DO NOTHING;

-- ------------------------------------------------------------------ compras: 4 por loja (paga, a pagar, vencida) e conferência parcial
CREATE TEMP TABLE compra ON COMMIT DROP AS
SELECT l.codigo, l.id AS loja, l.resp, v.k, pg_temp.mid(l.codigo || ':doc:' || v.k) AS doc, v.fornecedor, v.cnpj, v.dias, v.vence, v.paga,
       i.id AS insumo, i.nome AS insumo_nome, i.unidade, ic.custo_base, (3000 * v.k)::numeric(18,4) AS qtd_base
  FROM loja l
 CROSS JOIN (VALUES (1,'Atacado Triângulo','00000000000101',18,-8,TRUE), (2,'Distribuidora Cerrado','00000000000102',9,6,FALSE),
                    (3,'Atacado Triângulo','00000000000101',5,-2,FALSE), (4,'Mercado do Produtor','00000000000103',1,14,FALSE))
       v(k, fornecedor, cnpj, dias, vence, paga)
  JOIN LATERAL (SELECT x.*, row_number() OVER (ORDER BY x.nome) AS n, count(*) OVER () AS total FROM insumo x WHERE x.estabelecimento_id = l.id) i
    ON i.n = 1 + (v.k - 1) % i.total
  JOIN LATERAL (SELECT y.custo_base FROM insumo_custo y WHERE y.insumo_id = i.id ORDER BY y.vigencia_inicio DESC LIMIT 1) ic ON TRUE;
UPDATE compra SET qtd_base = 20 * k WHERE unidade = 'un';
ALTER TABLE compra ADD COLUMN total numeric(15,2), ADD COLUMN quando timestamptz;
UPDATE compra SET total = round(qtd_base * custo_base, 2), quando = now() - make_interval(days => dias);

INSERT INTO gestao_documentos (id, estabelecimento_id, origem, impressao, fornecedor_cnpj, fornecedor_nome, data_emissao, numero, total, leitura, criado_por, criado_em)
SELECT doc, loja, 'manual', 'massa:' || codigo || ':' || k, cnpj, fornecedor, quando, (1000 + k)::text, total,
       jsonb_build_object('origem','manual','fornecedor', jsonb_build_object('cnpj', cnpj, 'nome', fornecedor), 'dataEmissao', quando, 'numero', (1000 + k)::text,
         'serie', NULL, 'chaveAcesso', NULL, 'desconto', 0, 'total', total, 'avisos', '[]'::jsonb,
         'itens', jsonb_build_array(jsonb_build_object('linha',1,'descricao', upper(insumo_nome),'quantidade', qtd_base,'unidade', unidade,
             'valorUnitario', custo_base, 'desconto', 0, 'valorTotal', total, 'ilegivel', false))),
       resp, quando
  FROM compra
ON CONFLICT DO NOTHING;

INSERT INTO gestao_acontecimentos (id, estabelecimento_id, tipo, modulo, data_fato, mes_referencia, responsavel_id, origem_tipo, origem_id, descricao, dados, chave_idempotencia, hash_conteudo)
SELECT pg_temp.mid(codigo || ':compra:' || k), loja, 'compra', 'compras', quando, date_trunc('month', quando)::date, resp, 'compra', doc::text,
       fornecedor || ' — documento ' || (1000 + k), jsonb_build_object('documentoId', doc, 'forma', CASE WHEN paga THEN 'pago' ELSE 'a_pagar' END, 'itens', 1),
       'compras:compra:' || doc, encode(sha256(convert_to('compra' || doc::text, 'UTF8')), 'hex')
  FROM compra c WHERE NOT EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid(c.codigo || ':compra:' || c.k))
    AND NOT EXISTS (SELECT 1 FROM gestao_meses_fechados f WHERE f.estabelecimento_id = c.loja AND f.mes = date_trunc('month', c.quando)::date);
INSERT INTO gestao_lancamentos (id, estabelecimento_id, acontecimento_id, linha, conta_id, natureza, sentido, valor, status, mes_referencia, data_vencimento, data_pagamento, categoria, descricao)
SELECT pg_temp.mid(codigo || ':compra:la:' || k), loja, pg_temp.mid(codigo || ':compra:' || k), 1,
       CASE WHEN paga THEN pg_temp.mid(codigo || ':conta:banco') END, 'despesa', 'saida', total, CASE WHEN paga THEN 'pago' ELSE 'a_pagar' END,
       date_trunc('month', quando)::date, current_date + vence, CASE WHEN paga THEN quando::date END, 'insumos', 'Compra ' || fornecedor
  FROM compra c WHERE EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid(c.codigo || ':compra:' || c.k))
    AND NOT EXISTS (SELECT 1 FROM gestao_lancamentos x WHERE x.id = pg_temp.mid(c.codigo || ':compra:la:' || c.k));

-- vínculo do nome do cupom com o insumo (a compra 4 fica sem vínculo, para testar "sem vínculo")
INSERT INTO gestao_vinculos (id, estabelecimento_id, fornecedor_cnpj, nome_chave, descricao, unidade_cupom, insumo_id, unidade_base, fator, estado, documento_id, confirmado_por, confirmado_em)
SELECT pg_temp.mid(codigo || ':vinc:' || k), loja, cnpj, lower(insumo_nome), upper(insumo_nome), unidade, insumo, unidade, 1, 'confirmado', doc, resp, quando
  FROM compra WHERE k < 3
ON CONFLICT DO NOTHING;
-- só as duas primeiras compras foram conferidas (entram no estoque); as outras ficam pendentes
INSERT INTO gestao_acontecimentos (id, estabelecimento_id, tipo, modulo, data_fato, mes_referencia, responsavel_id, origem_tipo, origem_id, descricao, dados, chave_idempotencia, hash_conteudo)
SELECT pg_temp.mid(codigo || ':conf:' || k), loja, 'conferencia_item', 'compras', quando, date_trunc('month', quando)::date, resp, 'compra_item', doc || ':1',
       'Conferência: ' || insumo_nome, jsonb_build_object('documentoId', doc, 'linha', 1, 'destino', 'estoque', 'quantidadeCupom', qtd_base, 'quantidadeRecebida', qtd_base),
       'compras:conferencia:' || doc || ':1', encode(sha256(convert_to('conf' || doc::text, 'UTF8')), 'hex')
  FROM compra c WHERE k < 3 AND EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid(c.codigo || ':compra:' || c.k))
    AND NOT EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid(c.codigo || ':conf:' || c.k));
INSERT INTO gestao_movimentos_estoque (id, estabelecimento_id, acontecimento_id, linha, item_id, item_nome, quantidade, unidade, tipo, mes_referencia, confirmado_por, confirmado_em)
SELECT pg_temp.mid(codigo || ':conf:mov:' || k), loja, pg_temp.mid(codigo || ':conf:' || k), 1, insumo, insumo_nome, qtd_base, unidade, 'entrada',
       date_trunc('month', quando)::date, resp, quando
  FROM compra c WHERE EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid(c.codigo || ':conf:' || c.k))
ON CONFLICT DO NOTHING;

-- ------------------------------------------------------------------ fichas técnicas (os 4 primeiros pratos usam os 3 insumos da loja)
INSERT INTO gestao_ficha_componente (id, estabelecimento_id, produto_id, insumo_id, quantidade, unidade, ordem, atualizado_por)
SELECT pg_temp.mid(l.codigo || ':ficha:' || p.n || ':' || i.n), l.id, p.id, i.id,
       CASE i.unidade WHEN 'un' THEN 1 ELSE 60 + 20 * i.n + 10 * p.n END, i.unidade, i.n, l.resp
  FROM loja l
  JOIN LATERAL (SELECT id, row_number() OVER (ORDER BY ordem) AS n FROM cardapio_produto WHERE id_estabelecimento = l.id) p ON p.n <= 4
  JOIN LATERAL (SELECT id, unidade, row_number() OVER (ORDER BY nome) AS n FROM insumo WHERE estabelecimento_id = l.id) i ON TRUE
 WHERE l.codigo IN ('pizzaria','burger')
ON CONFLICT DO NOTHING;

-- ------------------------------------------------------------------ escala: 7 dias para trás (com uma falta) e 7 para a frente
INSERT INTO gestao_pessoas (id, estabelecimento_id, nome, funcao, vinculo, regra, paga_com, desde, criado_por, atualizado_por)
SELECT pg_temp.mid('pizzaria:pessoa:3'), id, 'Beto Entregas', 'Entregador', 'motoboy', '{"porTurno":40,"porEntrega":6}', 'dinheiro', current_date - 90, resp, resp
  FROM loja WHERE codigo = 'pizzaria'
ON CONFLICT DO NOTHING;

CREATE TEMP TABLE turno ON COMMIT DROP AS
SELECT p.id AS pessoa, p.nome, p.regra, p.estabelecimento_id AS loja, l.resp, l.codigo, current_date + g AS dia, g,
       CASE WHEN g >= 0 THEN 'previsto' WHEN (abs(hashtext(p.nome)) + g) % 6 = 0 THEN 'falta' ELSE 'realizado' END AS status,
       round(coalesce((p.regra->>'diaria')::numeric, (p.regra->>'porTurno')::numeric, (p.regra->>'porHora')::numeric * 6,
                      (p.regra->>'salarioMensal')::numeric / 30, 0), 2) AS valor,
       pg_temp.mid('turno:' || p.id || ':' || (current_date + g)) AS id
  FROM gestao_pessoas p JOIN loja l ON l.id = p.estabelecimento_id CROSS JOIN generate_series(-7, 7) g
 WHERE (abs(hashtext(p.nome)) + g + 14) % 7 <> 0;

-- turno realizado vira conta a pagar da equipe, como na tela
INSERT INTO gestao_acontecimentos (id, estabelecimento_id, tipo, modulo, data_fato, mes_referencia, responsavel_id, origem_tipo, origem_id, descricao, dados, chave_idempotencia, hash_conteudo)
SELECT pg_temp.mid('turno:ev:' || t.id), loja, 'turno', 'equipe', dia + time '18:00', date_trunc('month', dia)::date, resp, 'turno', pessoa || ':' || dia,
       'Turno · ' || nome || ' · ' || to_char(dia, 'DD/MM') || ' · 18:00–23:30',
       jsonb_build_object('pessoaId', pessoa, 'pessoaNome', nome, 'turnoId', pessoa || ':' || dia, 'data', dia, 'entrada', '18:00', 'saida', '23:30', 'status', status),
       'equipe:turno:' || pessoa || ':' || dia, encode(sha256(convert_to('turno' || t.id::text, 'UTF8')), 'hex')
  FROM turno t WHERE status = 'realizado' AND valor > 0
    AND NOT EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid('turno:ev:' || t.id))
    AND NOT EXISTS (SELECT 1 FROM gestao_meses_fechados f WHERE f.estabelecimento_id = t.loja AND f.mes = date_trunc('month', t.dia)::date);
INSERT INTO gestao_lancamentos (id, estabelecimento_id, acontecimento_id, linha, natureza, sentido, valor, status, mes_referencia, categoria, finalidade, descricao)
SELECT pg_temp.mid('turno:la:' || t.id), loja, pg_temp.mid('turno:ev:' || t.id), 1, 'despesa', 'saida', valor, 'a_pagar', date_trunc('month', dia)::date,
       'equipe', 'remuneracao', 'Turno · ' || nome || ' · ' || to_char(dia, 'DD/MM')
  FROM turno t WHERE EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid('turno:ev:' || t.id))
    AND NOT EXISTS (SELECT 1 FROM gestao_lancamentos x WHERE x.id = pg_temp.mid('turno:la:' || t.id));

INSERT INTO gestao_turnos (id, estabelecimento_id, pessoa_id, data, entrada, saida, status, avulso, justificada, entregas, adicionais, base_comissao,
                           valor, previsto, itens, revisao, acontecimento_id, lancamento_id, criado_em, atualizado_em)
SELECT t.id, loja, pessoa, dia, '18:00', '23:30', status, FALSE, FALSE, 0, '[]', 0,
       CASE WHEN status = 'realizado' THEN valor ELSE 0 END, valor,
       CASE WHEN status = 'realizado' THEN jsonb_build_array(jsonb_build_object('rotulo','Turno','valor',valor)) ELSE '[]'::jsonb END, 0,
       (SELECT a.id FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid('turno:ev:' || t.id)),
       (SELECT x.id FROM gestao_lancamentos x WHERE x.id = pg_temp.mid('turno:la:' || t.id)), now(), now()
  FROM turno t
 WHERE NOT EXISTS (SELECT 1 FROM gestao_turnos g WHERE g.estabelecimento_id = t.loja AND g.pessoa_id = t.pessoa AND g.data = t.dia);

-- ------------------------------------------------------------------ regra de pagamento do motoboy (padrão da loja)
INSERT INTO delivery_rider_pay_plans (id, estabelecimento_id, motoboy_id, mode, rate, created_by)
SELECT pg_temp.mid(l.codigo || ':pay'), l.id, NULL, v.mode, v.rate, l.resp
  FROM loja l JOIN (VALUES ('pizzaria','delivery',6.00), ('burger','distance',1.80), ('adega','day',90.00), ('bistro','shift',70.00),
                           ('cantina1','delivery',7.00), ('cantina2','delivery',7.00)) v(codigo, mode, rate) ON v.codigo = l.codigo
ON CONFLICT DO NOTHING;

SELECT l.codigo AS loja,
       (SELECT count(*) FROM conversas x WHERE x.id_estabelecimento = l.id) AS conversas,
       (SELECT count(*) FROM gestao_documentos x WHERE x.estabelecimento_id = l.id) AS compras,
       (SELECT count(*) FROM gestao_ficha_componente x WHERE x.estabelecimento_id = l.id) AS fichas,
       (SELECT count(*) FROM gestao_turnos x WHERE x.estabelecimento_id = l.id) AS turnos,
       (SELECT count(*) FROM delivery_rider_pay_plans x WHERE x.estabelecimento_id = l.id) AS regra_motoboy
  FROM loja l ORDER BY 1;

COMMIT;
