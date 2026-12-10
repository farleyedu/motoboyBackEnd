-- =============================================================================
-- 4) MOTOBOYS, PEDIDOS E ENTREGAS: 45 dias de histórico + pedidos de hoje em andamento.
-- Rode depois do 3 gravado. Grava direto (termina em COMMIT).
-- Loja que já tem pedido da massa é pulada (rodar de novo não duplica).
-- Pedidos de iFood não são criados: a conta de teste do iFood é quem gera esses.
-- =============================================================================
ROLLBACK;
BEGIN;

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM cardapio_produto WHERE id_estabelecimento = md5('zippy-massa:loja:burger')::uuid) THEN
    RAISE EXCEPTION 'Os cardápios não existem: grave o 3_cardapios_e_clientes.sql antes';
  END IF;
END $$;

-- loja, pedidos por dia, dias desde o último pedido (loja parada), dias de histórico, motoboys
CREATE TEMP TABLE l (codigo text, por_dia int, parou int, dias int, motoboys int) ON COMMIT DROP;
INSERT INTO l VALUES
 ('pizzaria',14,0,45,6), ('burger',11,0,45,3), ('marmitaria',9,0,45,2), ('acai',6,0,45,1), ('bistro',4,0,45,2),
 ('japones',5,0,45,2), ('padaria',8,0,45,0), ('adega',6,0,45,2), ('cantina1',7,0,45,2), ('cantina2',5,0,45,2),
 ('fornomineiro',7,0,45,3), ('cerrado',2,0,20,1), ('vovo',5,0,45,1), ('tropical',3,0,45,0), ('hanami',3,20,25,2),
 ('trevo',1,9,16,1), ('frango',6,0,45,5), ('pastelaria',2,0,13,0), ('espetinho',4,0,45,1), ('tapiocaria',4,32,15,1),
 ('doceria',0,0,0,0);

-- horário em que cada loja recebe pedido: abre (minutos depois da meia-noite) e quanto tempo fica aberta
CREATE TEMP TABLE hor (codigo text, abre int, dura int) ON COMMIT DROP;
INSERT INTO hor VALUES ('marmitaria',630,240), ('vovo',630,240), ('padaria',360,780), ('acai',660,660), ('tropical',660,660), ('adega',1080,540);

CREATE TEMP TABLE loja ON COMMIT DROP AS
SELECT l.*, coalesce(h.abre, 1080) AS abre, coalesce(h.dura, 330) AS dura, e.id, e.latitude, e.longitude, ('DELIVERY' = ANY (e.modulos_ativos::text[])) AS entrega
  FROM l LEFT JOIN hor h ON h.codigo = l.codigo JOIN estabelecimentos e ON e.id = md5('zippy-massa:loja:' || l.codigo)::uuid
 WHERE NOT EXISTS (SELECT 1 FROM pedido p WHERE p.id_estabelecimento = e.id AND p.origem_ref LIKE 'massa:%');

-- motoboys
INSERT INTO motoboy (nome, telefone, placa_moto, status, is_simulated, id_estabelecimento)
SELECT (ARRAY['Carlos','Diego','Rafael','Wesley','Jonas','Tiago','Marcelo','Bruno'])[1 + (n + abs(hashtext(l.codigo))) % 8] || ' ' ||
       (ARRAY['Souza','Lima','Prado','Reis','Moura'])[1 + (n * 2 + abs(hashtext(l.codigo))) % 5],
       '+5534900' || lpad((abs(hashtext(l.codigo)) % 90 + 10)::text, 2, '0') || (9000 + n)::text,
       'TST' || n || 'A' || lpad((abs(hashtext(l.codigo)) % 100)::text, 2, '0'), 1, FALSE, l.id
  FROM loja l CROSS JOIN LATERAL generate_series(1, l.motoboys) n
 WHERE l.entrega AND NOT EXISTS (SELECT 1 FROM motoboy m WHERE m.telefone = '+5534900' || lpad((abs(hashtext(l.codigo)) % 90 + 10)::text, 2, '0') || (9000 + n)::text);

CREATE TEMP TABLE mb ON COMMIT DROP AS
SELECT m.id, l.id AS loja, row_number() OVER (PARTITION BY l.id ORDER BY m.id) AS n, count(*) OVER (PARTITION BY l.id) AS total
  FROM loja l JOIN motoboy m ON m.id_estabelecimento = l.id;

INSERT INTO motoboy_estabelecimento (motoboy_id, estabelecimento_id, ativo)
SELECT id, loja, TRUE FROM mb ON CONFLICT DO NOTHING;

-- produtos e clientes numerados por loja
CREATE TEMP TABLE prod ON COMMIT DROP AS
SELECT id_estabelecimento AS loja, id, nome, preco_base AS preco, row_number() OVER (PARTITION BY id_estabelecimento ORDER BY ordem) AS n,
       count(*) OVER (PARTITION BY id_estabelecimento) AS total
  FROM cardapio_produto WHERE id_estabelecimento IN (SELECT id FROM loja) AND disponivel;
CREATE TEMP TABLE cli ON COMMIT DROP AS
SELECT id_estabelecimento AS loja, id, nome, telefone_e164 AS tel, row_number() OVER (PARTITION BY id_estabelecimento ORDER BY telefone_e164) AS n,
       count(*) OVER (PARTITION BY id_estabelecimento) AS total
  FROM clientes WHERE id_estabelecimento IN (SELECT id FROM loja);

-- o plano de cada pedido (h = número "aleatório" estável)
CREATE TEMP TABLE plano ON COMMIT DROP AS
WITH base AS (
  SELECT l.*, d, i, abs(hashtext(l.codigo || ':' || d || ':' || i)) AS h,
         (now() AT TIME ZONE 'America/Sao_Paulo') AS agora
    FROM loja l
   CROSS JOIN LATERAL generate_series(l.parou, l.parou + l.dias - 1) d
   CROSS JOIN LATERAL generate_series(1, greatest(0, l.por_dia + (abs(hashtext(l.codigo || d)) % 5) - 2)) i
)
SELECT b.*, current_date - d AS dia,
       -- dentro do horário da loja (a Adega passa da meia-noite e o pedido continua no dia em que ela abriu)
       date_trunc('day', agora) - make_interval(days => d) + make_interval(mins => abre + h % dura) AS quando,
       (entrega AND h % 10 < 7) AS delivery
  FROM base b;
-- hoje: parte vira pedido em andamento agora (mesmo fora do horário, para ter o que testar); o que ainda não aconteceu sai
UPDATE plano SET quando = agora - make_interval(mins => 3 + h % 90) WHERE d = 0 AND h % 240 < 75;
DELETE FROM plano WHERE quando > agora;

ALTER TABLE plano ADD COLUMN status int, ADD COLUMN ref text;
UPDATE plano SET ref = 'massa:' || codigo || ':' || d || ':' || i;
-- histórico: concluído (3) ou cancelado (4). Hoje: parte pendente (1), em rota (2) ou atribuído (5).
UPDATE plano SET status = CASE
  WHEN d > 0 THEN CASE WHEN h % 17 = 0 THEN 4 ELSE 3 END
  WHEN h % 240 < 45 THEN CASE WHEN delivery AND h % 3 = 0 THEN 5 ELSE 1 END
  WHEN delivery AND h % 240 < 75 THEN 2
  ELSE CASE WHEN h % 17 = 0 THEN 4 ELSE 3 END END;

-- motoboy leva uma entrega por vez: a segunda "em rota" do mesmo fica só atribuída; sem motoboy, pendente
UPDATE plano p SET status = 5
  FROM (SELECT ref, row_number() OVER (PARTITION BY id, h % motoboys ORDER BY quando) AS k FROM plano WHERE status = 2 AND motoboys > 0) x
 WHERE p.ref = x.ref AND x.k > 1;
UPDATE plano SET status = 1 WHERE status IN (2,5) AND motoboys = 0;

CREATE TEMP TABLE item ON COMMIT DROP AS
SELECT pl.ref, pl.id AS loja, k, pr.id AS produto, pr.nome, pr.preco, 1 + (pl.h / (k * 7)) % 2 AS qtd
  FROM plano pl CROSS JOIN LATERAL generate_series(1, 1 + pl.h % 3) k
  JOIN prod pr ON pr.loja = pl.id AND pr.n = 1 + (pl.h / k + k * 5) % pr.total;

-- Colunas curtas do pedido: uma varchar(5) de horário só guarda "HH:MI"; nas demais o texto é cortado no limite.
CREATE OR REPLACE FUNCTION pg_temp.massa_cabe(p jsonb) RETURNS jsonb LANGUAGE sql AS $f$
  SELECT p || coalesce(jsonb_object_agg(c.column_name,
           CASE WHEN c.character_maximum_length <= 5 AND p->>c.column_name ~ '^\d{4}-\d\d-\d\d ' THEN substr(p->>c.column_name, 12, 5)
                ELSE left(p->>c.column_name, c.character_maximum_length) END), '{}'::jsonb)
    FROM information_schema.columns c
   WHERE c.table_schema = 'public' AND c.table_name = 'pedido' AND c.character_maximum_length IS NOT NULL AND p->>c.column_name IS NOT NULL
$f$;

-- A tabela pedido é anterior às migrations e o tipo das colunas de horário, valor e coordenada varia de banco para banco:
-- jsonb_populate_record converte cada valor para o tipo real da coluna.
INSERT INTO pedido (id_estabelecimento, status_pedido, motoboy_responsavel, nome_cliente, telefone_cliente, endereco_entrega, entrega_rua, entrega_numero,
  entrega_bairro, region, entrega_cidade, entrega_estado, entrega_cep, latitude, longitude, value,
  subtotal, taxa_entrega, desconto, tipo_pagamento, status_pagamento, observacoes, codigo_entrega, data_pedido,
  horario_pedido, previsao_entrega, horario_saida, horario_entrega, origem, origem_ref, cliente_id, modalidade,
  dia_operacional)
SELECT r.id_estabelecimento, r.status_pedido, r.motoboy_responsavel, r.nome_cliente, r.telefone_cliente, r.endereco_entrega, r.entrega_rua, r.entrega_numero,
  r.entrega_bairro, r.region, r.entrega_cidade, r.entrega_estado, r.entrega_cep, r.latitude, r.longitude, r.value,
  r.subtotal, r.taxa_entrega, r.desconto, r.tipo_pagamento, r.status_pagamento, r.observacoes, r.codigo_entrega, r.data_pedido,
  r.horario_pedido, r.previsao_entrega, r.horario_saida, r.horario_entrega, r.origem, r.origem_ref, r.cliente_id, r.modalidade,
  r.dia_operacional
  FROM plano pl
  JOIN (SELECT ref, sum(preco * qtd) AS sub FROM item GROUP BY ref) s ON s.ref = pl.ref
  JOIN cli c ON c.loja = pl.id AND c.n = 1 + (pl.h / 3) % c.total
  CROSS JOIN LATERAL jsonb_populate_record(NULL::pedido, pg_temp.massa_cabe(
    jsonb_build_object(
      'id_estabelecimento', pl.id,
      'status_pedido', pl.status,
      'motoboy_responsavel', CASE WHEN pl.delivery AND pl.status IN (2,3,5) THEN (SELECT mb.id FROM mb WHERE mb.loja = pl.id AND mb.n = 1 + pl.h % mb.total) END,
      'nome_cliente', c.nome,
      'telefone_cliente', c.tel,
      'endereco_entrega', CASE WHEN pl.delivery THEN 'Rua das Palmeiras, ' || (10 + pl.h % 900) || ' - Centro, Uberlândia' END,
      'entrega_rua', CASE WHEN pl.delivery THEN 'Rua das Palmeiras' END,
      'entrega_numero', CASE WHEN pl.delivery THEN (10 + pl.h % 900)::text END,
      'entrega_bairro', CASE WHEN pl.delivery THEN 'Centro' END,
      'region', CASE WHEN pl.delivery THEN 'Centro' END,
      'entrega_cidade', CASE WHEN pl.delivery THEN 'Uberlândia' END,
      'entrega_estado', CASE WHEN pl.delivery THEN 'MG' END) ||
    jsonb_build_object(
      'entrega_cep', CASE WHEN pl.delivery THEN '38400000' END,
      'latitude', CASE WHEN pl.delivery THEN (pl.latitude + (pl.h % 41 - 20) * 0.001)::numeric(10,6)::text END,
      'longitude', CASE WHEN pl.delivery THEN (pl.longitude + (pl.h / 41 % 41 - 20) * 0.001)::numeric(10,6)::text END,
      'value', (s.sub + CASE WHEN pl.delivery THEN 6 ELSE 0 END)::numeric(12,2)::text,
      'subtotal', s.sub,
      'taxa_entrega', CASE WHEN pl.delivery THEN 6 ELSE 0 END,
      'desconto', 0,
      'tipo_pagamento', (ARRAY['Dinheiro','Pix','Cartão de débito','Cartão de crédito'])[1 + pl.h % 4],
      'status_pagamento', CASE WHEN pl.status = 3 THEN 'pago' ELSE 'pendente' END,
      'observacoes', CASE WHEN pl.h % 13 = 0 THEN 'Sem cebola, por favor.' END,
      'codigo_entrega', lpad((pl.h % 10000)::text, 4, '0'),
      'data_pedido', to_char(pl.quando, 'YYYY-MM-DD HH24:MI:SS')) ||
    jsonb_build_object(
      'horario_pedido', to_char(pl.quando, 'YYYY-MM-DD HH24:MI:SS'),
      'previsao_entrega', to_char(pl.quando + interval '45 min', 'YYYY-MM-DD HH24:MI:SS'),
      'horario_saida', CASE WHEN pl.status IN (2,3) AND pl.delivery THEN to_char(pl.quando + interval '20 min', 'YYYY-MM-DD HH24:MI:SS') END,
      'horario_entrega', CASE WHEN pl.status = 3 THEN to_char(pl.quando + make_interval(mins => 30 + pl.h % 40), 'YYYY-MM-DD HH24:MI:SS') END,
      'origem', CASE WHEN pl.h % 4 = 0 THEN 'cardapio_web' ELSE 'atendente' END,
      'origem_ref', pl.ref,
      'cliente_id', c.id,
      'modalidade', CASE WHEN pl.delivery THEN 'delivery' ELSE 'retirada' END,
      'dia_operacional', CASE WHEN pl.h % 240 < 75 AND pl.d = 0 THEN pl.quando::date ELSE pl.dia END))) r;

INSERT INTO pedido_item (pedido_id, produto_id, nome, quantidade, preco_unitario, adicionais, ordem)
SELECT p.id, i.produto, i.nome, i.qtd, i.preco, '[]'::jsonb, i.k
  FROM item i JOIN pedido p ON p.id_estabelecimento = i.loja AND p.origem_ref = i.ref;

INSERT INTO delivery_route_stops (estabelecimento_id, motoboy_id, pedido_id, position, stop_status, assigned_at_utc, started_at_utc,
                                  picked_up_at_utc, arrived_at_utc, completed_at_utc, completed_by, updated_at_utc)
SELECT p.id_estabelecimento, p.motoboy_responsavel, p.id, row_number() OVER (PARTITION BY p.motoboy_responsavel, p.status_pedido <> 3 ORDER BY p.id),
       CASE p.status_pedido WHEN 3 THEN 'completed' WHEN 2 THEN 'en_route' ELSE 'assigned' END,
       (pl.quando AT TIME ZONE 'America/Sao_Paulo') + interval '5 min',
       CASE WHEN p.status_pedido IN (2,3) THEN (pl.quando AT TIME ZONE 'America/Sao_Paulo') + interval '20 min' END,
       CASE WHEN p.status_pedido IN (2,3) THEN (pl.quando AT TIME ZONE 'America/Sao_Paulo') + interval '20 min' END,
       CASE WHEN p.status_pedido = 3 THEN (pl.quando AT TIME ZONE 'America/Sao_Paulo') + interval '38 min' END,
       CASE WHEN p.status_pedido = 3 THEN (pl.quando AT TIME ZONE 'America/Sao_Paulo') + interval '40 min' END,
       CASE WHEN p.status_pedido = 3 THEN 'motoboy' END, now()
  FROM pedido p JOIN plano pl ON pl.id = p.id_estabelecimento AND pl.ref = p.origem_ref
 WHERE p.motoboy_responsavel IS NOT NULL AND p.status_pedido IN (2,3,5);

SELECT l.codigo AS loja, count(p.id) AS pedidos, count(*) FILTER (WHERE p.status_pedido IN (1,2,5)) AS abertos_hoje,
       count(*) FILTER (WHERE p.status_pedido = 4) AS cancelados, coalesce(sum(p.value::numeric) FILTER (WHERE p.status_pedido = 3), 0) AS vendido,
       (SELECT count(*) FROM mb WHERE mb.loja = l.id) AS motoboys
  FROM loja l LEFT JOIN pedido p ON p.id_estabelecimento = l.id AND p.origem_ref LIKE 'massa:%'
 GROUP BY l.codigo, l.id ORDER BY 1;

COMMIT;
