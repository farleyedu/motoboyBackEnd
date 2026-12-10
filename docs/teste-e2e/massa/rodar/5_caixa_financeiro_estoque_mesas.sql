-- =============================================================================
-- 5) CAIXA, FINANCEIRO, ESTOQUE, EQUIPE E MESAS.
-- Rode depois do 4 gravado. Grava direto (termina em COMMIT).
-- Caixa e financeiro entram nas lojas com o módulo Financeiro; mesas no Bistrô.
-- Situações de propósito: Espetinho com o caixa de anteontem aberto; Adega com diferença de R$ 12,50 ontem;
-- contas vencidas; estoque abaixo do mínimo; mês retrasado fechado nas cantinas (se já houver lançamento nele).
-- Loja que já tem caixa é pulada. O livro não permite apagar depois.
-- =============================================================================
ROLLBACK;
BEGIN;

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pedido WHERE origem_ref LIKE 'massa:%') THEN
    RAISE EXCEPTION 'Os pedidos não existem: grave o 4_motoboys_e_pedidos.sql antes';
  END IF;
END $$;

CREATE TEMP TABLE loja ON COMMIT DROP AS
SELECT c.codigo, e.id, coalesce(
         (SELECT x.id FROM usuario x WHERE lower(x.email) = 'gerente.' || CASE WHEN c.codigo LIKE 'cantina%' THEN 'cantina' ELSE c.codigo END || '@grupotriangulo.test'),
         (SELECT x.id FROM usuario x WHERE lower(x.email) = 'dono@grupotriangulo.test')) AS resp
  FROM unnest(ARRAY['pizzaria','burger','bistro','japones','padaria','adega','cantina1','cantina2','fornomineiro','cerrado','espetinho','marmitaria','vovo']) c(codigo)
  JOIN estabelecimentos e ON e.id = md5('zippy-massa:loja:' || c.codigo)::uuid
 WHERE 'FINANCEIRO' = ANY (e.modulos_ativos::text[])
   AND NOT EXISTS (SELECT 1 FROM gestao_caixas g WHERE g.estabelecimento_id = e.id);

CREATE OR REPLACE FUNCTION pg_temp.mid(p text) RETURNS uuid LANGUAGE sql IMMUTABLE AS $$ SELECT md5('zippy-massa:' || p)::uuid $$;

-- contas
INSERT INTO gestao_contas (id, estabelecimento_id, tipo, subtipo, nome, chave_idempotencia, criado_por)
SELECT pg_temp.mid(l.codigo || ':conta:' || c.k), l.id, c.tipo, c.subtipo, c.nome, c.chave, l.resp
  FROM loja l CROSS JOIN (VALUES
    ('gaveta','caixa',NULL,'Gaveta do caixa','caixa:gaveta'), ('cofre','caixa',NULL,'Cofre','caixa:cofre'),
    ('banco','banco',NULL,'Banco da loja','massa:banco'),
    ('maq','recebivel','maquininha_pendente','Maquininha a conciliar','caixa:maquininha-a-conciliar')) c(k, tipo, subtipo, nome, chave)
ON CONFLICT DO NOTHING;

INSERT INTO gestao_caixas (estabelecimento_id, conta_gaveta_id, conta_cofre_id)
SELECT id, pg_temp.mid(codigo || ':conta:gaveta'), pg_temp.mid(codigo || ':conta:cofre') FROM loja
ON CONFLICT DO NOTHING;

-- Fila de tudo o que vai para o livro: um acontecimento por linha de "ev", seus lançamentos em "la".
CREATE TEMP TABLE ev (chave text, loja uuid, codigo text, resp int, tipo text, modulo text, quando timestamptz, dia date,
                      origem_tipo text, origem_id text, descricao text, dados jsonb) ON COMMIT DROP;
CREATE TEMP TABLE la (chave text, loja uuid, linha int, conta text, natureza text, sentido text, valor numeric(15,2), status text,
                      vencimento date, pagamento date, categoria text, descricao text) ON COMMIT DROP;

-- dias com pedido concluído nos últimos 30 dias
CREATE TEMP TABLE venda ON COMMIT DROP AS
SELECT l.codigo, l.id AS loja, l.resp, p.id AS pedido, p.dia_operacional AS dia, (p.dia_operacional + coalesce(substring(p.horario_pedido::text from '\d\d:\d\d'), '12:00')::time) AT TIME ZONE 'America/Sao_Paulo' AS quando, p.value::numeric(15,2) AS total,
       p.modalidade, p.origem, p.motoboy_responsavel AS motoboy,
       CASE p.tipo_pagamento WHEN 'Dinheiro' THEN 'din' WHEN 'Pix' THEN 'pix' WHEN 'Cartão de débito' THEN 'deb' ELSE 'cre' END AS forma
  FROM loja l JOIN pedido p ON p.id_estabelecimento = l.id
 WHERE p.status_pedido = 3 AND p.origem_ref LIKE 'massa:%' AND p.dia_operacional >= current_date - 30;

-- dias de caixa: do mais antigo ao de hoje. Espetinho para no de anteontem (que fica aberto).
CREATE TEMP TABLE dias ON COMMIT DROP AS
SELECT l.codigo, l.id AS loja, l.resp, current_date - n AS dia, n,
       NOT (n = 0 OR (l.codigo = 'espetinho' AND n = 2)) AS fechado,
       coalesce((SELECT sum(v.total) FROM venda v WHERE v.loja = l.id AND v.dia = current_date - n AND v.forma = 'din'), 0) AS dinheiro,
       CASE WHEN l.codigo = 'adega' AND n = 1 THEN -12.50 ELSE 0 END AS diferenca
  FROM loja l CROSS JOIN generate_series(0, 30) n
 WHERE EXISTS (SELECT 1 FROM venda v WHERE v.loja = l.id AND v.dia <= current_date - n)
   AND NOT (l.codigo = 'espetinho' AND n < 2);

-- aporte inicial no cofre
INSERT INTO ev SELECT 'massa:aporte', id, codigo, resp, 'aporte', 'financeiro', (current_date - 31) + time '09:00', current_date - 31,
       NULL, NULL, 'Aporte do dono para o troco', '{}' FROM loja;
INSERT INTO la SELECT 'massa:aporte', id, 1, 'cofre', 'aporte', 'entrada', 2000, 'recebido', NULL, current_date - 31, NULL, 'Troco inicial' FROM loja;

INSERT INTO ev SELECT 'caixa:abertura:' || dia, loja, codigo, resp, 'abertura_caixa', 'caixa', dia + time '10:00', dia, 'caixa', dia::text,
       'Abertura do caixa · fundo R$ 150,00', '{"fundo":150}' FROM dias;
-- primeiro dia aberto de cada loja põe o fundo na gaveta
INSERT INTO la SELECT 'caixa:abertura:' || d.dia, d.loja, x.linha, x.conta, 'transferencia', x.sentido, 150, x.status, NULL, d.dia, NULL, 'Acerto do fundo de troco'
  FROM dias d CROSS JOIN (VALUES (1,'cofre','saida','pago'), (2,'gaveta','entrada','recebido')) x(linha, conta, sentido, status)
 WHERE d.n = (SELECT max(n) FROM dias y WHERE y.loja = d.loja);

-- vendas
INSERT INTO ev SELECT 'venda:pedido:' || pedido, loja, codigo, resp, 'venda', 'pedidos', quando, dia, 'pedido', pedido::text,
       'Pedido #' || pedido || ' · ' || CASE modalidade WHEN 'delivery' THEN 'Delivery' ELSE 'Retirada' END,
       jsonb_strip_nulls(jsonb_build_object('modalidade', modalidade, 'origemPedido', origem, 'total', total, 'forma', forma, 'motoboyId', motoboy,
         'pagamentos', jsonb_build_array(jsonb_build_object('forma', forma, 'valor', total,
             'situacao', CASE WHEN forma = 'din' THEN 'recebido' ELSE 'a_receber' END, 'formaConfirmada', true))))
  FROM venda;
INSERT INTO la SELECT 'venda:pedido:' || pedido, loja, 1, CASE WHEN forma = 'din' THEN 'gaveta' ELSE 'maq' END, 'receita', 'entrada', total,
       CASE WHEN forma = 'din' THEN 'recebido' ELSE 'a_receber' END, NULL, CASE WHEN forma = 'din' THEN dia END, 'Vendas', 'Pagamento: ' || forma
  FROM venda;

-- fechamento: o dinheiro do dia sai da gaveta para o cofre
INSERT INTO ev SELECT 'massa:fechamento:' || dia, loja, codigo, resp, 'fechamento_caixa', 'caixa', dia + time '23:50', dia, 'caixa', dia::text,
       'Fechamento do caixa', jsonb_build_object('esperado', 150 + dinheiro, 'contado', 150 + dinheiro + diferenca, 'fica', 150)
  FROM dias WHERE fechado;
INSERT INTO la SELECT 'massa:fechamento:' || d.dia, d.loja, x.linha, x.conta, 'transferencia', x.sentido, d.dinheiro + d.diferenca, x.status, NULL, d.dia, NULL, 'Recolhimento para o cofre'
  FROM dias d CROSS JOIN (VALUES (1,'gaveta','saida','pago'), (2,'cofre','entrada','recebido')) x(linha, conta, sentido, status)
 WHERE d.fechado AND d.dinheiro + d.diferenca > 0;

-- despesas: pagas, vencidas e a vencer
CREATE TEMP TABLE desp (k int, descricao text, categoria text, valor numeric, vence int, paga boolean) ON COMMIT DROP;
INSERT INTO desp VALUES (1,'Aluguel','Aluguel',3200,-20,TRUE), (2,'Energia elétrica','Contas',840,-12,TRUE), (3,'Fornecedor de carnes','Insumos',1260,-6,TRUE),
  (4,'Gás','Insumos',380,-3,FALSE), (5,'Internet','Contas',149.90,-1,FALSE), (6,'Embalagens','Insumos',420,5,FALSE), (7,'Contador','Serviços',650,12,FALSE);
INSERT INTO ev SELECT 'massa:despesa:' || d.k, l.id, l.codigo, l.resp, 'despesa', 'despesas', current_date + d.vence - 5, current_date + d.vence - 5,
       NULL, NULL, d.descricao, '{}' FROM loja l CROSS JOIN desp d;
INSERT INTO la SELECT 'massa:despesa:' || d.k, l.id, 1, CASE WHEN d.paga THEN 'banco' END, 'despesa', 'saida', d.valor,
       CASE WHEN d.paga THEN 'pago' ELSE 'a_pagar' END, current_date + d.vence, CASE WHEN d.paga THEN current_date + d.vence END, d.categoria, d.descricao
  FROM loja l CROSS JOIN desp d;

-- grava o livro
INSERT INTO gestao_acontecimentos (id, estabelecimento_id, tipo, modulo, data_fato, registrado_em, mes_referencia, responsavel_id,
                                   origem_tipo, origem_id, descricao, dados, chave_idempotencia, hash_conteudo)
SELECT pg_temp.mid(codigo || ':ev:' || chave), loja, tipo, modulo, quando, quando, date_trunc('month', dia)::date, resp,
       origem_tipo, origem_id, descricao, dados, chave, encode(sha256(convert_to(codigo || chave, 'UTF8')), 'hex')
  FROM ev ORDER BY quando
ON CONFLICT DO NOTHING;

INSERT INTO gestao_lancamentos (id, estabelecimento_id, acontecimento_id, linha, conta_id, natureza, sentido, valor, status,
                                mes_referencia, data_vencimento, data_pagamento, categoria, descricao)
SELECT pg_temp.mid(e.codigo || ':la:' || a.chave || ':' || a.linha), a.loja, pg_temp.mid(e.codigo || ':ev:' || a.chave), a.linha,
       CASE WHEN a.conta IS NOT NULL THEN pg_temp.mid(e.codigo || ':conta:' || a.conta) END, a.natureza, a.sentido, a.valor, a.status,
       date_trunc('month', e.dia)::date, a.vencimento, a.pagamento, a.categoria, a.descricao
  FROM la a JOIN ev e ON e.loja = a.loja AND e.chave = a.chave
ON CONFLICT DO NOTHING;

INSERT INTO gestao_contas_fixas (id, estabelecimento_id, nome, finalidade, valor_previsto, dia_vencimento, valor_varia, criado_por, atualizado_por, ativa_desde)
SELECT pg_temp.mid(l.codigo || ':fixa:' || f.k), l.id, f.nome, f.nome, f.valor, f.dia, f.varia, l.resp, l.resp, current_date - 90
  FROM loja l CROSS JOIN (VALUES (1,'Aluguel',3200.00,5,FALSE), (2,'Energia',850.00,12,TRUE), (3,'Internet',149.90,20,FALSE)) f(k, nome, valor, dia, varia)
ON CONFLICT DO NOTHING;

INSERT INTO gestao_caixa_dias (estabelecimento_id, dia, fundo, aberto_por, aberto_em, abertura_id, fechado_por, fechado_em, fechamento_id,
                               esperado, contado, justificativa, fica, cofre, aprovado_por, aprovado_em)
SELECT loja, dia, 150, resp, dia + time '10:00', pg_temp.mid(codigo || ':ev:caixa:abertura:' || dia),
       CASE WHEN fechado THEN resp END, CASE WHEN fechado THEN dia + time '23:50' END,
       CASE WHEN fechado THEN pg_temp.mid(codigo || ':ev:massa:fechamento:' || dia) END,
       CASE WHEN fechado THEN 150 + dinheiro END, CASE WHEN fechado THEN 150 + dinheiro + diferenca END,
       CASE WHEN diferenca <> 0 THEN 'Faltou troco na contagem' END, CASE WHEN fechado THEN 150 END,
       CASE WHEN fechado THEN greatest(dinheiro + diferenca, 0) END,
       CASE WHEN fechado AND diferenca = 0 THEN resp END, CASE WHEN fechado AND diferenca = 0 THEN dia + time '23:55' END
  FROM dias
ON CONFLICT DO NOTHING;

-- cantinas: fecha o mês retrasado (depois de todos os lançamentos)
INSERT INTO gestao_meses_fechados (estabelecimento_id, mes, acontecimento_id, fechado_por)
SELECT DISTINCT ON (l.id) l.id, a.mes_referencia, a.id, l.resp
  FROM loja l JOIN gestao_acontecimentos a ON a.estabelecimento_id = l.id
 WHERE l.codigo LIKE 'cantina%' AND a.mes_referencia <= date_trunc('month', current_date - interval '1 month')::date
 ORDER BY l.id, a.mes_referencia
ON CONFLICT DO NOTHING;

-- estoque: insumos, custo, entrada, consumo e mínimo (o primeiro item fica abaixo do mínimo)
CREATE TEMP TABLE ins (codigo text, k int, nome text, unidade text, entrada numeric, saida numeric, minimo numeric, custo numeric) ON COMMIT DROP;
INSERT INTO ins VALUES
 ('adega',1,'Pilsen lata','un',480,450,60,2.90), ('adega',2,'Gin 750 ml','un',24,9,6,52), ('adega',3,'Gelo 5 kg','un',80,62,10,5.50), ('adega',4,'Carvão 4 kg','un',40,12,8,13),
 ('pizzaria',1,'Mussarela','g',40000,37000,8000,0.038), ('pizzaria',2,'Calabresa','g',20000,9000,4000,0.029), ('pizzaria',3,'Farinha','g',100000,61000,20000,0.005),
 ('burger',1,'Pão brioche','un',400,385,50,1.60), ('burger',2,'Carne moída','g',60000,41000,10000,0.034), ('burger',3,'Queijo prato','g',15000,8000,3000,0.042);
CREATE TEMP TABLE ins2 ON COMMIT DROP AS
SELECT i.*, l.id AS loja, l.resp, pg_temp.mid(i.codigo || ':insumo:' || i.k) AS item FROM ins i JOIN loja l ON l.codigo = i.codigo;

INSERT INTO insumo (id, estabelecimento_id, nome, unidade, categoria, criado_por)
SELECT item, loja, nome, unidade, 'Insumos', resp FROM ins2 ON CONFLICT DO NOTHING;
INSERT INTO insumo_custo (id, estabelecimento_id, insumo_id, quantidade_compra, unidade_compra, valor_compra, custo_base, origem, vigencia_inicio, criado_por, chave_idempotencia)
SELECT pg_temp.mid(codigo || ':custo:' || k), loja, item, entrada, unidade, round(entrada * custo, 4), custo, 'informado', now() - interval '25 days', resp, 'massa:custo:' || k
  FROM ins2 ON CONFLICT DO NOTHING;

INSERT INTO gestao_acontecimentos (id, estabelecimento_id, tipo, modulo, data_fato, mes_referencia, responsavel_id, descricao, dados, chave_idempotencia, hash_conteudo)
SELECT pg_temp.mid(codigo || ':est:' || k || ':' || t.tipo), loja, 'movimento_estoque', 'estoque', now() - make_interval(days => t.dias),
       date_trunc('month', now() - make_interval(days => t.dias))::date, resp, t.tipo || ' · ' || nome, '{}',
       'massa:estoque:' || k || ':' || t.tipo, encode(sha256(convert_to(codigo || k || t.tipo, 'UTF8')), 'hex')
  FROM ins2 CROSS JOIN (VALUES ('entrada',20), ('saida',2)) t(tipo, dias)
 WHERE NOT EXISTS (SELECT 1 FROM gestao_acontecimentos a WHERE a.id = pg_temp.mid(codigo || ':est:' || k || ':' || t.tipo));

INSERT INTO gestao_movimentos_estoque (id, estabelecimento_id, acontecimento_id, linha, item_id, item_nome, quantidade, unidade, tipo, mes_referencia, confirmado_por, confirmado_em)
SELECT pg_temp.mid(codigo || ':mov:' || k || ':' || t.tipo), loja, pg_temp.mid(codigo || ':est:' || k || ':' || t.tipo), 1, item, nome,
       CASE t.tipo WHEN 'entrada' THEN entrada ELSE -saida END, unidade, t.tipo,
       date_trunc('month', now() - make_interval(days => t.dias))::date, resp, now() - make_interval(days => t.dias)
  FROM ins2 CROSS JOIN (VALUES ('entrada',20), ('saida',2)) t(tipo, dias)
ON CONFLICT DO NOTHING;
INSERT INTO gestao_estoque_minimos (estabelecimento_id, item_id, minimo, atualizado_por)
SELECT loja, item, minimo, resp FROM ins2 ON CONFLICT DO NOTHING;

-- equipe (as três pessoas do salão do Bistrô têm login) e pessoas nas demais lojas
CREATE TEMP TABLE eq (codigo text, k int, nome text, funcao text, funcao_codigo text, vinculo text, regra jsonb, email text) ON COMMIT DROP;
INSERT INTO eq VALUES
 ('bistro',1,'João Garçom','Garçom','garcom','fixo','{"salarioMensal":1900}','garcom.bistro'),
 ('bistro',2,'Clara Cozinha','Cozinheira','cozinha','fixo','{"salarioMensal":2400}','cozinha.bistro'),
 ('bistro',3,'Téo Bar','Barman','bar','hora','{"porHora":18}','bar.bistro'),
 ('bistro',4,'Duda Extra','Garçom','garcom','diarista','{"diaria":110}',NULL),
 ('bistro',5,'Nando Turno','Auxiliar',NULL,'freelancer','{"porTurno":90}',NULL),
 ('pizzaria',1,'Zé Forneiro','Pizzaiolo','cozinha','fixo','{"salarioMensal":2600}',NULL),
 ('pizzaria',2,'Lia Balcão','Atendente','caixa','diarista','{"diaria":100}',NULL),
 ('burger',1,'Chapa do Gil','Chapeiro','cozinha','fixo','{"salarioMensal":2200}',NULL),
 ('burger',2,'Motoca Extra','Entregador',NULL,'motoboy','{"porEntrega":7}',NULL);

INSERT INTO gestao_pessoas (id, estabelecimento_id, nome, funcao, funcao_codigo, vinculo, regra, paga_com, usuario_id, desde, criado_por, atualizado_por)
SELECT pg_temp.mid(eq.codigo || ':pessoa:' || eq.k), l.id, eq.nome, eq.funcao, eq.funcao_codigo, eq.vinculo, eq.regra, 'pix',
       (SELECT x.id FROM usuario x WHERE lower(x.email) = eq.email || '@grupotriangulo.test'), current_date - 200, l.resp, l.resp
  FROM eq JOIN loja l ON l.codigo = eq.codigo
ON CONFLICT DO NOTHING;

-- mesas do Bistrô: térreo (10 mesas, salão e balcão) e mezanino (4 mesas)
CREATE TEMP TABLE bis ON COMMIT DROP AS
SELECT e.id, (SELECT x.id FROM usuario x WHERE lower(x.email) = 'gerente.bistro@grupotriangulo.test') AS resp
  FROM estabelecimentos e
 WHERE e.id = pg_temp.mid('loja:bistro') AND 'MESAS' = ANY (e.modulos_ativos::text[])
   AND NOT EXISTS (SELECT 1 FROM mesa x WHERE x.estabelecimento_id = e.id);

CREATE TEMP TABLE ms ON COMMIT DROP AS
SELECT n, CASE WHEN n <= 10 THEN 'p-terreo' ELSE 'p-mezanino' END AS piso,
       CASE WHEN n <= 8 THEN 's-salao' WHEN n <= 10 THEN 's-balcao' ELSE 's-mezanino' END AS setor,
       CASE WHEN n IN (9,10) THEN 2 WHEN n IN (4,8) THEN 6 ELSE 4 END AS lugares,
       CASE WHEN n % 3 = 0 THEN 'redonda' ELSE 'quadrada' END AS forma,
       140 + ((n - 1) % 4) * 260 AS x, 140 + (((n - 1) % 10) / 4) * 220 AS y
  FROM generate_series(1, 14) n;

INSERT INTO mesas_config (estabelecimento_id, ativo, dados, versao, atualizado_por)
SELECT id, TRUE, '{}', 1, resp FROM bis ON CONFLICT DO NOTHING;

INSERT INTO mesa_planta (id, estabelecimento_id, versao, revisao, estado, documento, salvo_por, publicado_em, publicado_por)
SELECT pg_temp.mid('bistro:planta'), b.id, 1, 1, 'publicada', jsonb_build_object(
  'pisos', jsonb_build_array(
    jsonb_build_object('id','p-terreo','nome','Térreo','nivel',0,'largura',1200,'altura',800,'paredeEsp',20,
      'contorno','[[0,0],[1200,0],[1200,800],[0,800]]'::jsonb,
      'setores','[{"id":"s-salao","nome":"Salão","cor":"#3b82f6"},{"id":"s-balcao","nome":"Balcão","cor":"#0ea5b7"}]'::jsonb,
      'elementos','[{"id":"porta","tipo":"porta","x":1060,"y":800,"larg":140,"principal":true}]'::jsonb),
    jsonb_build_object('id','p-mezanino','nome','Mezanino','nivel',1,'largura',1200,'altura',600,'paredeEsp',20,
      'contorno','[[0,0],[1200,0],[1200,600],[0,600]]'::jsonb,
      'setores','[{"id":"s-mezanino","nome":"Mezanino","cor":"#a855f7"}]'::jsonb, 'elementos','[]'::jsonb)),
  'mesas', (SELECT jsonb_agg(jsonb_build_object('id','m-' || n,'numero',n,'pisoId',piso,'setorId',setor,'forma',forma,'x',x,'y',y,'capacidade',lugares) ORDER BY n) FROM ms)),
  b.resp, now(), b.resp
  FROM bis b
ON CONFLICT DO NOTHING;

INSERT INTO mesa_andar (id, estabelecimento_id, chave_planta, nome, nivel, ativa, planta_versao)
SELECT pg_temp.mid('bistro:andar:' || a.k), b.id, a.k, a.nome, a.nivel, TRUE, 1
  FROM bis b CROSS JOIN (VALUES ('p-terreo','Térreo',0), ('p-mezanino','Mezanino',1)) a(k, nome, nivel)
ON CONFLICT DO NOTHING;
INSERT INTO mesa_area (id, estabelecimento_id, chave_planta, piso_id, nome, cor, ativa, planta_versao)
SELECT pg_temp.mid('bistro:area:' || a.k), b.id, a.k, a.piso, a.nome, a.cor, TRUE, 1
  FROM bis b CROSS JOIN (VALUES ('s-salao','p-terreo','Salão','#3b82f6'), ('s-balcao','p-terreo','Balcão','#0ea5b7'), ('s-mezanino','p-mezanino','Mezanino','#a855f7')) a(k, piso, nome, cor)
ON CONFLICT DO NOTHING;

INSERT INTO mesa (id, estabelecimento_id, numero, piso_id, setor_id, capacidade, forma, reservavel, ativa, planta_versao, chave_planta)
SELECT pg_temp.mid('bistro:mesa:' || n), b.id, n::text, piso, setor, lugares, forma, n <= 8, TRUE, 1, 'm-' || n
  FROM bis b CROSS JOIN ms
ON CONFLICT DO NOTHING;
INSERT INTO mesa_estado (mesa_id, estabelecimento_id, status, versao, motivo_bloqueio)
SELECT pg_temp.mid('bistro:mesa:' || n), b.id, CASE WHEN n = 14 THEN 'indisponivel' WHEN n = 7 THEN 'aguardando_limpeza' ELSE 'livre' END, 1,
       CASE WHEN n = 14 THEN 'Cadeira quebrada' END
  FROM bis b CROSS JOIN ms
ON CONFLICT DO NOTHING;

SELECT l.codigo AS loja,
       (SELECT count(*) FROM gestao_caixa_dias x WHERE x.estabelecimento_id = l.id) AS dias_de_caixa,
       (SELECT count(*) FROM gestao_caixa_dias x WHERE x.estabelecimento_id = l.id AND x.fechado_em IS NULL) AS abertos,
       (SELECT count(*) FROM gestao_lancamentos x WHERE x.estabelecimento_id = l.id) AS lancamentos,
       (SELECT count(*) FROM insumo x WHERE x.estabelecimento_id = l.id) AS insumos,
       (SELECT count(*) FROM gestao_pessoas x WHERE x.estabelecimento_id = l.id) AS equipe,
       (SELECT count(*) FROM mesa x WHERE x.estabelecimento_id = l.id) AS mesas
  FROM loja l ORDER BY 1;

COMMIT;
