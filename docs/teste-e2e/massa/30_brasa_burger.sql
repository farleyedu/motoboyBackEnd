-- =============================================================================
-- MASSA DE LOJAS — 30_brasa_burger.sql
-- Brasa Burger: cardápio e clientes (loja modelo). Rode depois do 20_lojas.sql gravado.
-- Idempotente. Telefones de cliente na faixa sem uso +55 34 90000-xxxx.
-- Por padrão termina em ROLLBACK; para gravar, troque por COMMIT.
-- =============================================================================
ROLLBACK;
BEGIN;

CREATE TEMP TABLE b ON COMMIT DROP AS SELECT md5('zippy-massa:loja:burger')::uuid AS loja;

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM estabelecimentos e JOIN b ON b.loja = e.id) THEN
    RAISE EXCEPTION 'Brasa Burger não existe: grave o 20_lojas.sql antes';
  END IF;
END $$;

CREATE TEMP TABLE c (ordem int, slug text, nome text, emoji text) ON COMMIT DROP;
INSERT INTO c VALUES (1,'burgers','Burgers artesanais','🍔'), (2,'combos','Combos','🍟'), (3,'porcoes','Porções','🧅'),
                     (4,'bebidas','Bebidas','🥤'), (5,'sobremesas','Sobremesas','🍨');

INSERT INTO cardapio_categoria (id, id_estabelecimento, nome, slug, emoji, descricao, ordem, ativo, created_at, updated_at)
SELECT md5('zippy-massa:burger:cat:' || c.slug)::uuid, b.loja, c.nome, c.slug, c.emoji, NULL, c.ordem, TRUE, now(), now()
  FROM c, b
ON CONFLICT DO NOTHING;

CREATE TEMP TABLE p (ordem int, cat text, slug text, nome text, preco numeric, descricao text, destaque boolean, disponivel boolean) ON COMMIT DROP;
INSERT INTO p VALUES
 ( 1,'burgers','brasa-classico','Brasa Clássico',28,'Pão brioche, 160 g de carne, queijo prato, alface, tomate e molho da casa.',TRUE,TRUE),
 ( 2,'burgers','cheddar-bacon','Cheddar Bacon',34,'160 g, cheddar cremoso, bacon crocante e cebola roxa.',TRUE,TRUE),
 ( 3,'burgers','duplo-cerrado','Duplo Cerrado',39,'Duas carnes de 120 g, queijo coalho e geleia de pimenta.',FALSE,TRUE),
 ( 4,'burgers','frango-crocante','Frango Crocante',29,'Sobrecoxa empanada, maionese verde e picles.',FALSE,TRUE),
 ( 5,'burgers','vegetariano','Horta na Brasa',31,'Burger de grão-de-bico, queijo e rúcula.',FALSE,TRUE),
 ( 6,'burgers','costela','Costela Desfiada',37,'Costela assada por 8 horas e cebola caramelizada.',FALSE,FALSE),
 ( 7,'combos','combo-classico','Combo Clássico',45,'Brasa Clássico, batata pequena e refrigerante.',TRUE,TRUE),
 ( 8,'combos','combo-casal','Combo Casal',89,'Dois Cheddar Bacon, batata grande e dois refrigerantes.',FALSE,TRUE),
 ( 9,'porcoes','batata','Batata frita',18,'400 g, sequinha.',FALSE,TRUE),
 (10,'porcoes','batata-cheddar','Batata com cheddar e bacon',29,'500 g.',FALSE,TRUE),
 (11,'porcoes','onion','Anéis de cebola',22,'12 unidades.',FALSE,TRUE),
 (12,'bebidas','refri-lata','Refrigerante lata',7,'350 ml.',FALSE,TRUE),
 (13,'bebidas','suco','Suco natural',11,'Laranja ou limão, 400 ml.',FALSE,TRUE),
 (14,'bebidas','agua','Água mineral',4,'500 ml.',FALSE,TRUE),
 (15,'bebidas','cerveja-artesanal','Cerveja artesanal',16,'Long neck. Venda para maiores de 18 anos.',FALSE,TRUE),
 (16,'sobremesas','brownie','Brownie com sorvete',19,'Brownie quente e sorvete de creme.',FALSE,TRUE),
 (17,'sobremesas','milkshake','Milkshake',18,'Chocolate, morango ou doce de leite.',FALSE,TRUE);

INSERT INTO cardapio_produto (id, id_estabelecimento, categoria_id, nome, slug, emoji, descricao, descricao_curta, preco_base,
                              is_club, eco_friendly, ordem, ativo, destaque, disponivel, publico_web, created_at, updated_at)
SELECT md5('zippy-massa:burger:prod:' || p.slug)::uuid, b.loja, md5('zippy-massa:burger:cat:' || p.cat)::uuid, p.nome, p.slug, c.emoji,
       p.descricao, p.descricao, p.preco, FALSE, FALSE, p.ordem, TRUE, p.destaque, p.disponivel, TRUE, now(), now()
  FROM p JOIN c ON c.slug = p.cat CROSS JOIN b
ON CONFLICT DO NOTHING;

-- Grupos: ponto da carne obrigatório (1), molhos (mín. 1, máx. 2) e extras (até 3)
CREATE TEMP TABLE g (ordem int, slug text, nome text, minimo int, maximo int, cats text[]) ON COMMIT DROP;
INSERT INTO g VALUES (1,'ponto','Ponto da carne',1,1,'{burgers,combos}'), (2,'molhos','Molhos',1,2,'{burgers,porcoes}'),
                     (3,'extras','Turbine seu burger',0,3,'{burgers}');

INSERT INTO cardapio_grupo_adicional (id, id_estabelecimento, nome, tipo, descricao, min_selecionados, max_selecionados, ordem, ativo, created_at, updated_at)
SELECT md5('zippy-massa:burger:grp:' || g.slug)::uuid, b.loja, g.nome, 'adicional_global', NULL, g.minimo, g.maximo, g.ordem, TRUE, now(), now()
  FROM g, b
ON CONFLICT DO NOTHING;

INSERT INTO cardapio_grupo_adicional_item (id, id_grupo, nome, descricao, preco, ordem, ativo, created_at, updated_at)
SELECT md5('zippy-massa:burger:adi:' || i.grp || ':' || i.ordem)::uuid, md5('zippy-massa:burger:grp:' || i.grp)::uuid, i.nome, NULL, i.preco, i.ordem, TRUE, now(), now()
  FROM (VALUES ('ponto',1,'Mal passado',0), ('ponto',2,'Ao ponto',0), ('ponto',3,'Bem passado',0),
               ('molhos',1,'Maionese verde',0), ('molhos',2,'Barbecue',0), ('molhos',3,'Molho da casa',0), ('molhos',4,'Alho assado',2),
               ('extras',1,'Bacon extra',5), ('extras',2,'Cheddar extra',4), ('extras',3,'Ovo',3), ('extras',4,'Carne extra',10)) AS i(grp, ordem, nome, preco)
ON CONFLICT DO NOTHING;

INSERT INTO cardapio_produto_grupo (id_produto, id_grupo, ordem, created_at)
SELECT md5('zippy-massa:burger:prod:' || p.slug)::uuid, md5('zippy-massa:burger:grp:' || g.slug)::uuid, g.ordem, now()
  FROM p JOIN g ON p.cat = ANY (g.cats)
 WHERE NOT (g.slug = 'ponto' AND p.slug IN ('frango-crocante','vegetariano','costela'))
ON CONFLICT DO NOTHING;

-- 60 clientes (passa de uma página)
INSERT INTO clientes (id, id_estabelecimento, telefone_e164, nome, data_criacao, data_atualizacao)
SELECT md5('zippy-massa:burger:cli:' || n)::uuid, b.loja, '+55349000010' || lpad(n::text, 2, '0'),
       (ARRAY['Ana','Bruno','Carla','Diego','Elisa','Fábio','Gabi','Hugo','Iara','João','Karen','Lucas'])[1 + n % 12] || ' ' ||
       (ARRAY['Alves','Barbosa','Cardoso','Dias','Esteves'])[1 + n % 5],
       now() - make_interval(days => n * 11), now() - make_interval(days => n)
  FROM generate_series(0, 59) n, b
ON CONFLICT DO NOTHING;

SELECT 'categorias' AS item, count(*) AS total FROM cardapio_categoria, b WHERE id_estabelecimento = b.loja
UNION ALL SELECT 'produtos', count(*) FROM cardapio_produto, b WHERE id_estabelecimento = b.loja
UNION ALL SELECT 'grupos', count(*) FROM cardapio_grupo_adicional, b WHERE id_estabelecimento = b.loja
UNION ALL SELECT 'clientes', count(*) FROM clientes, b WHERE id_estabelecimento = b.loja;

ROLLBACK;   -- troque por COMMIT para gravar
