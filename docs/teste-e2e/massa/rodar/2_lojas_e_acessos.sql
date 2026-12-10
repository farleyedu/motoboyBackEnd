-- =============================================================================
-- 2) EMPRESA, LOJAS, USUÁRIOS, ASSINATURAS E FUNCIONAMENTO.
-- Rode depois do 1 gravado. Termina em ROLLBACK; para gravar, troque por COMMIT.
--   * NÃO cria nem altera plano: só lê pacotes_comerciais.
--   * A empresa atual vira "Zippy Teste" e nasce a "Grupo Triângulo", dona das 23 lojas.
--   * Nenhuma loja tem telefone ou WhatsApp (nada é enviado). E-mails @grupotriangulo.test.
-- Senha de teste (opcional): preencha massa.senha abaixo. Vazia = usuários ficam com senha pendente e
-- você gera o link de acesso pela Gestão. Não salve o arquivo com a senha preenchida.
-- =============================================================================
ROLLBACK;
BEGIN;
SET LOCAL massa.senha = '';

-- empresas
-- Empresa que vira "Zippy Teste": a dona da ZippyGo Centro, achada pelo id da loja (não pelo nome).
CREATE TEMP TABLE massa_empresa_teste ON COMMIT DROP AS
SELECT e.id_empresa AS id
  FROM estabelecimentos e
 WHERE e.id = 'c8e5e622-ae35-43af-b196-653d48b3bc05';   -- ZippyGo Centro

DO $$
BEGIN
  IF (SELECT count(*) FROM massa_empresa_teste) <> 1 THEN
    RAISE EXCEPTION 'ZippyGo Centro (c8e5e622...) não encontrada ou sem empresa';
  END IF;
  IF (SELECT e.id_empresa FROM estabelecimentos e WHERE e.id = '97c5d396-a42c-47de-8f21-a38c3f79d118')
     IS DISTINCT FROM (SELECT id FROM massa_empresa_teste) THEN
    RAISE EXCEPTION 'ZippyGo Restaurante não está na mesma empresa da ZippyGo Centro: pare e confira';
  END IF;
END $$;

-- 1) Renomeia a empresa de teste (só nome; lojas, usuários e integrações não são tocados)
UPDATE empresas emp
   SET nome_fantasia    = 'Zippy Teste',
       razao_social     = 'Zippy Teste (ambiente de testes)',
       data_atualizacao = now()
 WHERE emp.id = (SELECT id FROM massa_empresa_teste)
   AND emp.nome_fantasia IS DISTINCT FROM 'Zippy Teste';

-- 2) Cria a empresa "real e operando"
INSERT INTO empresas (nome_fantasia, razao_social, cnpj, telefone, email, site, timezone_iana)
SELECT 'Grupo Triângulo',
       'Triângulo Gastronomia e Serviços Ltda',
       '47158326000105',
       NULL,                                   -- telefone: sem número para não haver envio
       'contato@grupotriangulo.test',
       NULL,
       'America/Sao_Paulo'
 WHERE NOT EXISTS (SELECT 1 FROM empresas WHERE regexp_replace(coalesce(cnpj, ''), '\D', '', 'g') = '47158326000105');

-- Existe desde março de 2023 (a Zippy "já opera há anos")
UPDATE empresas
   SET data_criacao = timestamp '2023-03-14 10:20:00'
 WHERE regexp_replace(coalesce(cnpj, ''), '\D', '', 'g') = '47158326000105'
   AND data_criacao > timestamp '2023-03-14 10:20:00';

CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TEMP TABLE massa_loja (
  ord int, codigo text, nome text, bairro text, desde date, plano text, situacao text,
  assinatura text,          -- em_dia | em_atraso | pendente | encerrada | nenhuma
  periodicidade text, atraso_dias int, tirar text[], por text[]
) ON COMMIT DROP;

INSERT INTO massa_loja VALUES
 ( 1,'pizzaria',    'Forno da Serra Pizzaria',        'Santa Mônica',         '2023-05-08','turbo',  'ativo',      'em_dia',   'mensal', 0,'{MESAS}',                           '{FINANCEIRO}'),
 ( 2,'burger',      'Brasa Burger Artesanal',         'Saraiva',              '2023-09-12','turbo',  'ativo',      'em_dia',   'mensal', 0,'{MESAS}',                           '{FINANCEIRO}'),
 ( 3,'marmitaria',  'Panela Mineira Marmitaria',      'Centro',               '2024-02-05','rota',   'ativo',      'em_dia',   'mensal', 0,'{MAPA,MESAS}',                      '{}'),
 ( 4,'acai',        'Açaí do Parque',                 'Tibery',               '2024-11-04','plano 1','ativo',      'em_dia',   'mensal', 0,'{FINANCEIRO,MESAS}',                '{}'),
 ( 5,'bistro',      'Casa Umuarama Bistrô & Bar',     'Umuarama',             '2024-03-18','frota',  'ativo',      'em_dia',   'anual',  0,'{}',                                '{MESAS,FINANCEIRO}'),
 ( 6,'japones',     'Kaigan Sushi',                   'Morada da Colina',     '2025-07-14','turbo',  'ativo',      'em_dia',   'mensal', 0,'{MESAS}',                           '{}'),
 ( 7,'padaria',     'Pão da Praça Padaria e Café',    'Martins',              '2024-01-22','partida','ativo',      'em_dia',   'mensal', 0,'{DELIVERY,CARDAPIOWEB,MAPA,MESAS}', '{FINANCEIRO}'),
 ( 8,'adega',       'Adega Esquina 24',               'Lagoinha',             '2024-06-10','turbo',  'ativo',      'em_dia',   'mensal', 0,'{WHATSAPP,MESAS}',                  '{FINANCEIRO}'),
 ( 9,'cantina1',    'Cantina Nonna Lúcia — Centro',   'Centro',               '2023-04-03','turbo',  'ativo',      'em_dia',   'anual',  0,'{MESAS}',                           '{FINANCEIRO}'),
 (10,'cantina2',    'Cantina Nonna Lúcia — Santa Mônica','Santa Mônica',      '2025-10-06','turbo',  'ativo',      'em_dia',   'mensal', 0,'{MESAS}',                           '{FINANCEIRO}'),
 (11,'emporio',     'Empório Vila Nova',              'Jardim Karaíba',       current_date - 2,  NULL,     'implantacao','nenhuma',  NULL,     0,'{}',                          '{}'),
 (12,'pastelaria',  'Pastel da Feira',                'Brasil',               current_date - 13, NULL,     'teste',      'nenhuma',  NULL,     0,'{MESAS}',                     '{}'),
 (13,'espetinho',   'Espetinho do Gaúcho',            'Roosevelt',            '2023-08-14','turbo',  'ativo',      'em_atraso','mensal',12,'{MESAS}',                           '{FINANCEIRO}'),
 (14,'tapiocaria',  'Tapiocaria Mandacaru',           'Presidente Roosevelt', '2023-10-09','turbo',  'bloqueado',  'em_atraso','mensal',47,'{}',                                '{}'),
 (15,'churrascaria','Pampa Grill',                    'Tubalina',             '2023-02-06','turbo',  'ativo',      'encerrada','mensal', 0,'{}',                                '{}'),
 (16,'fornomineiro','Forno Mineiro Pizzaria',         'Tabajaras',            current_date - 400,'turbo',  'ativo',      'em_dia',   'mensal', 0,'{IFOOD,MESAS}',               '{}'),
 (17,'cerrado',     'Burger do Cerrado',              'Santa Maria',          current_date - 45, 'turbo',  'ativo',      'pendente', 'mensal', 0,'{MESAS}',                     '{}'),
 (18,'vovo',        'Marmita da Vovó',                'Osvaldo Rezende',      current_date - 250,'rota',   'ativo',      'em_atraso','mensal', 3,'{MESAS}',                     '{}'),
 (19,'tropical',    'Açaí Tropical',                  'Jardim Patrícia',      current_date - 90, 'plano 1','ativo',      'em_dia',   'mensal', 0,'{IFOOD,REMUNERACAO}',         '{}'),
 (20,'hanami',      'Sushi Hanami',                   'Lídice',               current_date - 500,'turbo',  'ativo',      'encerrada','mensal', 0,'{}',                          '{}'),
 (21,'trevo',       'Lanche do Trevo',                'Luizote de Freitas',   current_date - 25, NULL,     'teste',      'nenhuma',  NULL,     0,'{}',                          '{}'),
 (22,'frango',      'Frango na Brasa do Zé',          'Planalto',             current_date - 600,'frota',  'ativo',      'em_dia',   'mensal', 0,'{CARDAPIOWEB,MESAS}',         '{}'),
 (23,'doceria',     'Doceria Jardim',                 'Jardim Finotti',       current_date - 20, 'partida','implantacao','pendente', 'mensal', 0,'{MAPA,MESAS}',                '{}');

DO $$
DECLARE faltam text;
BEGIN
  IF (SELECT count(*) FROM empresas WHERE regexp_replace(coalesce(cnpj,''),'\D','','g') = '47158326000105') <> 1 THEN
    RAISE EXCEPTION 'Grupo Triângulo não existe: grave o 10_empresas.sql antes';
  END IF;
  SELECT string_agg(DISTINCT l.plano, ', ') INTO faltam FROM massa_loja l
   WHERE l.plano IS NOT NULL
     AND NOT EXISTS (SELECT 1 FROM pacotes_comerciais p WHERE p.chave = l.plano OR lower(p.nome) = l.plano);
  IF faltam IS NOT NULL THEN RAISE EXCEPTION 'Plano(s) não encontrado(s) no catálogo: %', faltam; END IF;
END $$;

CREATE TEMP TABLE massa_alvo ON COMMIT DROP AS
SELECT l.*,
       md5('zippy-massa:loja:' || l.codigo)::uuid AS id,
       (SELECT id FROM empresas WHERE regexp_replace(coalesce(cnpj,''),'\D','','g') = '47158326000105') AS empresa,
       p.chave AS plano_chave, p.preco, coalesce(p.preco_anual, p.preco * 10) AS preco_anual,
       coalesce(p.motoboys_base, 0) AS motoboys,
       -- módulos do plano (sem plano: os do Turbo), menos "tirar", mais "por"; Social nunca
       (SELECT array_agg(DISTINCT m ORDER BY m)
          FROM unnest(coalesce(p.modulos_ativos, (SELECT modulos_ativos FROM pacotes_comerciais WHERE chave = 'turbo'))::text[]
                      || l.por || '{GERAL,USUARIOS}'::text[]) m
         WHERE m <> 'SOCIAL' AND NOT m = ANY (l.tirar)) AS modulos
  FROM massa_loja l
  LEFT JOIN LATERAL (SELECT * FROM pacotes_comerciais p WHERE p.chave = l.plano OR lower(p.nome) = l.plano LIMIT 1) p ON TRUE;

-- 1) lojas
INSERT INTO estabelecimentos (
  id, id_empresa, tipo_unidade, nome_fantasia, slug, logradouro, numero, bairro, cidade, uf, cep, latitude, longitude,
  ativo, aceita_pedidos, timezone_iana, raio_entrega_km, pedido_minimo, taxa_entrega_fixa, taxa_entrega_por_km,
  tempo_preparo_min, modulos_ativos, plano_comercial, motoboys_base, id_tipo_estabelecimento, status,
  situacao_comercial, operacao_iniciada_em, teste_termina_em, bloqueado_em, bloqueado_motivo, data_criacao)
SELECT a.id, a.empresa, (CASE WHEN a.codigo = 'cantina1' THEN 'matriz' ELSE 'filial' END)::tipo_unidade_enum,
       a.nome, 'gt-' || a.codigo,
       CASE WHEN a.codigo <> 'emporio' THEN 'Rua Teste ' || a.ord END, CASE WHEN a.codigo <> 'emporio' THEN (100 + a.ord)::text END,
       a.bairro, 'Uberlândia', 'MG', '38400000',
       CASE WHEN a.codigo <> 'emporio' THEN -18.9186 + (a.ord % 5 - 2) * 0.011 END,
       CASE WHEN a.codigo <> 'emporio' THEN -48.2772 + (a.ord % 7 - 3) * 0.009 END,
       a.codigo <> 'churrascaria', a.codigo NOT IN ('churrascaria','emporio','tapiocaria'), 'America/Sao_Paulo',
       CASE WHEN a.codigo = 'japones' THEN 4 ELSE 7 END, CASE WHEN a.codigo = 'marmitaria' THEN 25 ELSE 0 END, 6, 0,
       CASE WHEN a.codigo = 'padaria' THEN 10 ELSE 30 END,
       a.modulos::modulo_enum[], a.plano_chave, a.motoboys,
       (SELECT id FROM tipo_estabelecimento ORDER BY (slug = 'restaurante') DESC LIMIT 1), 'ativo',
       a.situacao,
       CASE WHEN a.situacao <> 'implantacao' THEN a.desde + time '11:00' END,
       CASE WHEN a.situacao = 'teste' THEN CASE WHEN a.codigo = 'trevo' THEN now() - interval '10 days' ELSE now() + interval '2 days' END END,
       CASE WHEN a.situacao = 'bloqueado' THEN now() - interval '32 days' END,
       CASE WHEN a.situacao = 'bloqueado' THEN 'Falta de pagamento (massa de teste)' END,
       a.desde + time '09:00'
  FROM massa_alvo a
ON CONFLICT (id) DO NOTHING;

-- 2) usuários: um dono (todas as lojas), um gerente por loja (as duas cantinas dividem um) e dois atendentes
CREATE TEMP TABLE massa_usuario (email text, nome text, papel_empresa text, papel_loja text, lojas text[]) ON COMMIT DROP;
INSERT INTO massa_usuario
SELECT 'dono@grupotriangulo.test', 'Marcos Triângulo', 'dono', 'gerente_estabelecimento', array_agg(codigo ORDER BY ord) FROM massa_loja;
INSERT INTO massa_usuario
SELECT 'gerente.' || codigo || '@grupotriangulo.test', 'Gerente ' || nome, 'colaborador', 'gerente_estabelecimento', ARRAY[codigo]
  FROM massa_loja WHERE codigo NOT LIKE 'cantina%' AND codigo <> 'churrascaria';
INSERT INTO massa_usuario VALUES
 ('gerente.cantina@grupotriangulo.test','Lúcia Ferraz','colaborador','gerente_estabelecimento','{cantina1,cantina2}'),
 ('atendente.pizzaria@grupotriangulo.test','Bia Nunes','colaborador','atendente','{pizzaria}'),
 ('atendente.burger@grupotriangulo.test','Rafa Lima','colaborador','atendente','{burger}');

INSERT INTO usuario (nome, email, senha, senha_pendente, is_super_admin, ultimo_estabelecimento_acessado, provider, created_at, updated_at)
SELECT u.nome, u.email,
       CASE WHEN current_setting('massa.senha') <> '' THEN crypt(current_setting('massa.senha'), gen_salt('bf', 11)) END,
       current_setting('massa.senha') = '', FALSE, md5('zippy-massa:loja:' || u.lojas[1])::uuid, 'local', now(), now()
  FROM massa_usuario u
 WHERE NOT EXISTS (SELECT 1 FROM usuario x WHERE lower(x.email) = lower(u.email));

INSERT INTO usuario_empresas (id, id_usuario, id_empresa, tipo_acesso, status, data_convite, data_aprovacao, ativo, created_at, updated_at)
SELECT md5('zippy-massa:ue:' || u.email)::uuid, x.id, (SELECT empresa FROM massa_alvo LIMIT 1), u.papel_empresa, 'ativo', now(), now(), TRUE, now(), now()
  FROM massa_usuario u JOIN usuario x ON lower(x.email) = lower(u.email)
ON CONFLICT DO NOTHING;

INSERT INTO usuario_estabelecimentos (id, id_usuario, id_estabelecimento, tipo_acesso, status, data_convite, data_aprovacao, ativo, created_at, updated_at)
SELECT md5('zippy-massa:ul:' || u.email || ':' || c)::uuid, x.id, md5('zippy-massa:loja:' || c)::uuid, u.papel_loja, 'ativo', now(), now(), TRUE, now(), now()
  FROM massa_usuario u JOIN usuario x ON lower(x.email) = lower(u.email) CROSS JOIN LATERAL unnest(u.lojas) c
ON CONFLICT DO NOTHING;

-- 3) assinaturas, ciclos e cobranças (n = 0 é o ciclo atual; conta para trás até a entrada da loja)
CREATE TEMP TABLE massa_ass ON COMMIT DROP AS
SELECT a.*, md5('zippy-massa:ass:' || a.codigo)::uuid AS ass,
       CASE a.periodicidade WHEN 'anual' THEN interval '1 year' ELSE interval '1 month' END AS passo,
       CASE a.periodicidade WHEN 'anual' THEN a.preco_anual ELSE a.preco END AS valor,
       CASE WHEN a.codigo = 'churrascaria' THEN timestamptz '2024-08-06 12:00-03'
            WHEN a.codigo = 'hanami'       THEN now() - interval '20 days'
            WHEN a.assinatura = 'em_atraso' THEN now() - make_interval(days => a.atraso_dias)
            WHEN a.assinatura = 'pendente'  THEN now() - interval '1 day'
            ELSE now() - make_interval(days => 2 + a.ord % 20) END AS inicio_atual
  FROM massa_alvo a
 WHERE a.assinatura <> 'nenhuma';

CREATE TEMP TABLE massa_ciclo ON COMMIT DROP AS
SELECT s.ass, s.id AS loja, s.codigo, s.plano_chave, s.periodicidade, s.valor, s.assinatura, n,
       s.inicio_atual - n * s.passo AS inicio, s.inicio_atual - n * s.passo + s.passo AS fim
  FROM massa_ass s CROSS JOIN generate_series(0, 60) n
 WHERE n = 0 OR (s.assinatura <> 'pendente' AND s.inicio_atual - n * s.passo >= s.desde::timestamptz);

ALTER TABLE massa_ciclo ADD COLUMN numero int;
UPDATE massa_ciclo c SET numero = (SELECT count(*) FROM massa_ciclo x WHERE x.ass = c.ass AND x.n >= c.n);

INSERT INTO assinatura (id, id_estabelecimento, plano_chave, periodicidade, preco, status, financeiro, inadimplente_desde,
                        ancora, periodo_inicio, periodo_fim, metodo, ativada_em, encerrada_em, encerramento_motivo,
                        cancelamento_solicitado_em, cancelamento_motivo, created_at, updated_at)
SELECT s.ass, s.id, s.plano_chave, s.periodicidade, s.valor,
       CASE s.assinatura WHEN 'pendente' THEN 'pendente' WHEN 'encerrada' THEN 'encerrada' ELSE 'ativa' END,
       CASE s.assinatura WHEN 'em_atraso' THEN 'em_atraso' ELSE 'em_dia' END,
       CASE s.assinatura WHEN 'em_atraso' THEN s.inicio_atual END,
       (SELECT min(c.inicio) FROM massa_ciclo c WHERE c.ass = s.ass)::date,
       s.inicio_atual, s.inicio_atual + s.passo, 'pix',
       CASE WHEN s.assinatura <> 'pendente' THEN (SELECT min(c.inicio) FROM massa_ciclo c WHERE c.ass = s.ass) END,
       CASE WHEN s.assinatura = 'encerrada' THEN s.inicio_atual + interval '5 days' END,
       CASE WHEN s.assinatura = 'encerrada' THEN 'cancelada' END,
       CASE WHEN s.assinatura = 'encerrada' THEN s.inicio_atual END,
       CASE s.codigo WHEN 'churrascaria' THEN 'Fechou o salão' WHEN 'hanami' THEN 'Achou caro, foi para outro sistema' END,
       s.desde::timestamptz, now()
  FROM massa_ass s
ON CONFLICT DO NOTHING;

INSERT INTO assinatura_ciclo (id, id_assinatura, id_estabelecimento, numero, plano_chave, periodicidade, preco, inicio, fim, status, aplicado_em, created_at)
SELECT md5('zippy-massa:ciclo:' || c.codigo || ':' || c.numero)::uuid, c.ass, c.loja, c.numero, c.plano_chave, c.periodicidade, c.valor, c.inicio, c.fim,
       CASE WHEN c.n = 0 AND c.assinatura IN ('em_atraso','pendente') THEN 'a_pagar' ELSE 'pago' END,
       CASE WHEN c.assinatura <> 'pendente' THEN c.inicio END, c.inicio
  FROM massa_ciclo c
ON CONFLICT DO NOTHING;

INSERT INTO comercial_cobranca (id, id_estabelecimento, tipo, id_assinatura, id_ciclo, descricao, valor, vencimento, status, meio,
                                pago_em, pago_via, valor_pago, idempotency_key, created_at, updated_at)
SELECT md5('zippy-massa:cob:' || c.codigo || ':' || c.numero)::uuid, c.loja, 'ciclo', c.ass, a.id,
       'Assinatura Zippy ' || to_char(c.inicio, 'MM/YYYY'), c.valor,
       CASE WHEN c.assinatura = 'pendente' THEN now() + interval '3 days' ELSE c.inicio END,
       CASE WHEN a.status = 'a_pagar' THEN 'aberta' ELSE 'paga' END,
       CASE WHEN a.status = 'a_pagar' THEN NULL ELSE 'manual' END,
       CASE WHEN a.status = 'a_pagar' THEN NULL ELSE c.inicio + interval '1 day' END,
       CASE WHEN a.status = 'a_pagar' THEN NULL ELSE 'manual' END,
       CASE WHEN a.status = 'a_pagar' THEN 0 ELSE c.valor END,
       'massa:' || c.codigo || ':' || c.numero, c.inicio, now()
  FROM massa_ciclo c
  JOIN assinatura_ciclo a ON a.id = md5('zippy-massa:ciclo:' || c.codigo || ':' || c.numero)::uuid
 WHERE c.valor > 0
ON CONFLICT DO NOTHING;

UPDATE assinatura s SET id_ciclo_atual = c.id
  FROM assinatura_ciclo c
 WHERE c.id_assinatura = s.id AND s.id IN (SELECT ass FROM massa_ass)
   AND c.numero = (SELECT max(numero) FROM massa_ciclo x WHERE x.ass = s.id);

-- 4) serviços padrão do tipo (mesma regra da criação de loja pela Gestão)
INSERT INTO estabelecimento_servico (id_estabelecimento, servico_codigo)
SELECT a.id, ts.servico_codigo
  FROM massa_alvo a
  JOIN estabelecimentos e ON e.id = a.id
  JOIN tipo_servico ts ON ts.id_tipo_estabelecimento = e.id_tipo_estabelecimento AND ts.padrao
  JOIN servico_catalogo sc ON sc.codigo = ts.servico_codigo AND sc.ativo
 WHERE NOT EXISTS (SELECT 1 FROM unnest(sc.modulos_exigidos) m(nome) WHERE upper(m.nome) <> ALL (a.modulos))
ON CONFLICT DO NOTHING;

-- 5) usuários com permissões limitadas (quem não é dono nem gerente só pode o que está aqui)
CREATE TEMP TABLE massa_perm (email text, nome text, lojas text[], perm jsonb) ON COMMIT DROP;
INSERT INTO massa_perm VALUES
 ('atendente.pizzaria','Bia Nunes','{pizzaria}','{"Delivery":["visualizar","criar_pedido","editar_pedido","atribuir_motoboy"],"Cardapio":["visualizar"],"WhatsApp":["visualizar","enviar_mensagem","assumir_conversa"]}'),
 ('atendente.burger','Rafa Lima','{burger}','{"Delivery":["visualizar","criar_pedido","editar_pedido","atribuir_motoboy"],"Cardapio":["visualizar"],"WhatsApp":["visualizar","enviar_mensagem","assumir_conversa"]}'),
 ('sover.pizzaria','Só Visualiza','{pizzaria}','{"Delivery":["visualizar"],"Cardapio":["visualizar"],"WhatsApp":["visualizar"]}'),
 ('caixa.pizzaria','Operador de Caixa','{pizzaria}','{"Caixa":["visualizar","lancar"],"Delivery":["visualizar"]}'),
 ('caixaver.pizzaria','Caixa Só Vê','{pizzaria}','{"Caixa":["visualizar"]}'),
 ('semmotoboy.pizzaria','Sem Atribuir Motoboy','{pizzaria}','{"Delivery":["visualizar","criar_pedido","editar_pedido","gestao_motoboy"]}'),
 ('semifood.pizzaria','Sem iFood','{pizzaria}','{"Delivery":["visualizar","criar_pedido","editar_pedido","atribuir_motoboy","gestao_motoboy","configurar"]}'),
 ('semwhatsapp.pizzaria','Sem WhatsApp','{pizzaria}','{"Delivery":["visualizar","criar_pedido"],"Cardapio":["visualizar"]}'),
 ('semdelivery.pizzaria','Sem Delivery','{pizzaria}','{"Cardapio":["visualizar"],"WhatsApp":["visualizar"]}'),
 ('financeiro.cantina','Financeiro Só Vê','{cantina1,cantina2}','{"Financeiro":["visualizar"]}'),
 ('lanca.cantina','Lança Sem Corrigir','{cantina1,cantina2}','{"Financeiro":["visualizar","criar"]}'),
 ('garcom.bistro','João Garçom','{bistro}','{"Mesas":["visualizar","operar","caixa","reservas"]}'),
 ('cozinha.bistro','Clara Cozinha','{bistro}','{"Mesas":["visualizar","cozinha"]}'),
 ('bar.bistro','Téo Bar','{bistro}','{"Mesas":["visualizar","cozinha"]}'),
 ('semmesas.bistro','Sem Mesas','{bistro}','{"Cardapio":["visualizar"]}');

INSERT INTO usuario (nome, email, senha, senha_pendente, is_super_admin, ultimo_estabelecimento_acessado, provider, created_at, updated_at)
SELECT p.nome, p.email || '@grupotriangulo.test',
       CASE WHEN current_setting('massa.senha') <> '' THEN crypt(current_setting('massa.senha'), gen_salt('bf', 11)) END,
       current_setting('massa.senha') = '', FALSE, md5('zippy-massa:loja:' || p.lojas[1])::uuid, 'local', now(), now()
  FROM massa_perm p
 WHERE NOT EXISTS (SELECT 1 FROM usuario x WHERE lower(x.email) = p.email || '@grupotriangulo.test');

INSERT INTO usuario_empresas (id, id_usuario, id_empresa, tipo_acesso, status, data_convite, data_aprovacao, ativo, created_at, updated_at)
SELECT md5('zippy-massa:ue:' || p.email)::uuid, x.id, (SELECT empresa FROM massa_alvo LIMIT 1), 'colaborador', 'ativo', now(), now(), TRUE, now(), now()
  FROM massa_perm p JOIN usuario x ON lower(x.email) = p.email || '@grupotriangulo.test'
ON CONFLICT DO NOTHING;

INSERT INTO usuario_estabelecimentos (id, id_usuario, id_estabelecimento, tipo_acesso, status, data_convite, data_aprovacao, permissoes_customizadas, ativo, created_at, updated_at)
SELECT md5('zippy-massa:ul:' || p.email || ':' || c)::uuid, x.id, md5('zippy-massa:loja:' || c)::uuid, 'atendente', 'ativo', now(), now(), p.perm, TRUE, now(), now()
  FROM massa_perm p JOIN usuario x ON lower(x.email) = p.email || '@grupotriangulo.test' CROSS JOIN LATERAL unnest(p.lojas) c
ON CONFLICT DO NOTHING;
-- os dois atendentes criados no passo 2 recebem as permissões aqui
UPDATE usuario_estabelecimentos ue SET permissoes_customizadas = p.perm, updated_at = now()
  FROM massa_perm p JOIN usuario x ON lower(x.email) = p.email || '@grupotriangulo.test'
 WHERE ue.id_usuario = x.id AND ue.permissoes_customizadas IS NULL AND ue.tipo_acesso = 'atendente';

-- 6) funcionamento de cada loja: horários, zonas de entrega, regras e cardápio web
INSERT INTO estabelecimento_horario (estabelecimento_id, dia_semana, fechado, abre_as, fecha_as)
SELECT a.id, d,
       (a.codigo IN ('marmitaria','padaria') AND d = 0) OR (a.codigo = 'bistro' AND d = 1),
       CASE a.codigo WHEN 'marmitaria' THEN time '10:30' WHEN 'vovo' THEN time '10:30' WHEN 'padaria' THEN time '06:00'
                     WHEN 'acai' THEN time '11:00' WHEN 'tropical' THEN time '11:00' ELSE time '18:00' END,
       CASE a.codigo WHEN 'marmitaria' THEN time '14:30' WHEN 'vovo' THEN time '14:30' WHEN 'padaria' THEN time '19:00'
                     WHEN 'acai' THEN time '22:00' WHEN 'tropical' THEN time '22:00' WHEN 'adega' THEN time '03:00' ELSE time '23:30' END
  FROM massa_alvo a CROSS JOIN generate_series(0, 6) d
 WHERE a.codigo <> 'emporio'
   AND NOT EXISTS (SELECT 1 FROM estabelecimento_horario h WHERE h.estabelecimento_id = a.id AND h.dia_semana = d);

INSERT INTO delivery_settings (estabelecimento_id)
SELECT a.id FROM massa_alvo a WHERE a.codigo <> 'emporio' AND 'PEDIDOS' = ANY (a.modulos)
ON CONFLICT DO NOTHING;

INSERT INTO delivery_zona (id, estabelecimento_id, nome, raio_ate_km, taxa, cor, ordem, ativo, criado_em, atualizado_em)
SELECT md5('zippy-massa:zona:' || a.codigo || ':' || z.ordem)::uuid, a.id, z.nome, z.raio, z.taxa, z.cor, z.ordem, TRUE, now(), now()
  FROM massa_alvo a
 CROSS JOIN (VALUES (1,'Perto',2.0,5.00,'#16a34a'), (2,'Médio',4.0,8.00,'#f59e0b'), (3,'Longe',7.0,12.00,'#dc2626')) z(ordem, nome, raio, taxa, cor)
 WHERE a.codigo <> 'emporio' AND 'DELIVERY' = ANY (a.modulos)
ON CONFLICT DO NOTHING;

INSERT INTO cardapio_web_config (id_estabelecimento, nome_publico, publicado, aceita_entrega, aceita_retirada, delivery_time_label, created_at, updated_at)
SELECT a.id, a.nome, a.codigo NOT IN ('doceria','tapiocaria','churrascaria'), 'DELIVERY' = ANY (a.modulos), TRUE, '30 a 50 min', now(), now()
  FROM massa_alvo a WHERE a.codigo <> 'emporio' AND 'CARDAPIOWEB' = ANY (a.modulos)
ON CONFLICT DO NOTHING;

-- Relatório
SELECT a.ord, a.nome, coalesce(a.plano_chave, '(sem plano)') AS plano, a.situacao, a.assinatura,
       (SELECT count(*) FROM comercial_cobranca c WHERE c.id_estabelecimento = a.id) AS cobrancas,
       (SELECT count(*) FROM comercial_cobranca c WHERE c.id_estabelecimento = a.id AND c.status = 'aberta') AS em_aberto,
       (SELECT count(*) FROM usuario_estabelecimentos u WHERE u.id_estabelecimento = a.id) AS usuarios,
       array_to_string(a.modulos, ' ') AS modulos
  FROM massa_alvo a ORDER BY a.ord;

ROLLBACK;   -- troque por COMMIT para gravar
