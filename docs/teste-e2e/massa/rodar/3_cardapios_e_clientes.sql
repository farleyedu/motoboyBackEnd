-- =============================================================================
-- 3) CARDÁPIOS E CLIENTES de todas as lojas da massa.
-- Rode depois do 2 gravado. Termina em ROLLBACK; para gravar, troque por COMMIT.
-- Empório fica sem cardápio de propósito (loja recém-criada). Telefones +55 34 90000-xxxx (sem uso).
-- =============================================================================
ROLLBACK;
BEGIN;

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM estabelecimentos WHERE id = md5('zippy-massa:loja:burger')::uuid) THEN
    RAISE EXCEPTION 'As lojas não existem: grave o 2_lojas_e_acessos.sql antes';
  END IF;
END $$;

-- loja -> tipo de cardápio, ajuste de preço e quantos clientes
CREATE TEMP TABLE l (codigo text, menu text, fator numeric, clientes int) ON COMMIT DROP;
INSERT INTO l VALUES
 ('pizzaria','pizza',1,120), ('fornomineiro','pizza',0.95,40), ('burger','burger',1,80), ('cerrado','burger',0.9,20),
 ('trevo','burger',0.85,10), ('marmitaria','marmita',1,50), ('vovo','marmita',0.95,30), ('acai','acai',1,40),
 ('tropical','acai',1.05,20), ('bistro','bistro',1,60), ('japones','sushi',1,60), ('hanami','sushi',0.9,25),
 ('padaria','padaria',1,30), ('adega','adega',1,40), ('cantina1','cantina',1,50), ('cantina2','cantina',1.08,30),
 ('pastelaria','pastel',1,8), ('espetinho','espeto',1,25), ('tapiocaria','tapioca',1,20), ('churrascaria','espeto',1.3,15),
 ('frango','frango',1,45), ('doceria','doce',1,5);

-- menu, ordem da categoria, categoria, emoji, "nome:preço; nome:preço"
CREATE TEMP TABLE m (menu text, ordem int, categoria text, emoji text, itens text) ON COMMIT DROP;
INSERT INTO m VALUES
 ('pizza',1,'Pizzas salgadas','🍕','Mussarela:45; Calabresa:48; Portuguesa:54; Frango com catupiry:55; Quatro queijos:58; Marguerita:50; Pepperoni:58; Atum:56; Bacon com milho:54; Lombo canadense:59; Napolitana:49; Brócolis:52; Carne seca:62; Palmito:55; Vegetariana:53'),
 ('pizza',2,'Pizzas doces','🍫','Chocolate:46; Romeu e Julieta:47; Banana com canela:44; Prestígio:49'),
 ('pizza',3,'Bebidas','🥤','Refrigerante 2L:14; Refrigerante lata:7; Suco 500 ml:11; Água:4; Cerveja long neck:12'),
 ('burger',1,'Burgers artesanais','🍔','Brasa Clássico:28; Cheddar Bacon:34; Duplo Cerrado:39; Frango Crocante:29; Horta na Brasa:31; Costela Desfiada:37'),
 ('burger',2,'Combos','🍟','Combo Clássico:45; Combo Casal:89'),
 ('burger',3,'Porções','🧅','Batata frita:18; Batata com cheddar e bacon:29; Anéis de cebola:22'),
 ('burger',4,'Bebidas','🥤','Refrigerante lata:7; Suco natural:11; Água mineral:4; Cerveja artesanal:16'),
 ('burger',5,'Sobremesas','🍨','Brownie com sorvete:19; Milkshake:18'),
 ('marmita',1,'Marmitas do dia','🍱','Marmita P:18; Marmita M:22; Marmita G:28; Marmita fit:26; Feijoada (sábado):32; Vegetariana:21'),
 ('marmita',2,'Extras e bebidas','🥤','Ovo frito:3; Salada extra:6; Suco 300 ml:7; Refrigerante lata:6; Pudim:8'),
 ('acai',1,'Açaí','🍧','Açaí 300 ml:16; Açaí 500 ml:22; Açaí 700 ml:29; Açaí 1 litro:39; Barca de açaí:59'),
 ('acai',2,'Cremes e vitaminas','🥛','Creme de cupuaçu 300 ml:17; Creme de ninho 300 ml:18; Vitamina de açaí:15; Água de coco:9'),
 ('bistro',1,'Entradas','🥗','Burrata com tomate:42; Bruschettas:29; Carpaccio:39; Bolinho de bacalhau:36'),
 ('bistro',2,'Pratos','🍽️','Filé ao molho madeira:79; Risoto de cogumelos:68; Salmão grelhado:84; Nhoque de mandioquinha:59; Costelinha ao barbecue:72'),
 ('bistro',3,'Drinks e vinhos','🍷','Gin tônica:32; Caipirinha:24; Taça de vinho:28; Garrafa da casa:110; Chope:14; Água com gás:7'),
 ('bistro',4,'Sobremesas','🍮','Petit gâteau:29; Cheesecake:27; Crème brûlée:28'),
 ('sushi',1,'Combinados','🍣','Combinado 20 peças:69; Combinado 36 peças:119; Combinado 50 peças:158; Barco do chef:219'),
 ('sushi',2,'Peças e temakis','🍙','Temaki salmão:34; Hot roll (10):32; Niguiri salmão (4):24; Sashimi (8):38; Guioza (6):29'),
 ('sushi',3,'Bebidas','🍵','Chá verde:9; Refrigerante lata:8; Saquê dose:22'),
 ('padaria',1,'Pães e salgados','🥖','Pão francês (kg):19; Pão de queijo:5; Coxinha:8; Croissant:11; Pão na chapa:8'),
 ('padaria',2,'Café e doces','☕','Café coado:5; Cappuccino:11; Bolo (fatia):9; Torta no pote:14; Suco de laranja:10'),
 ('adega',1,'Cervejas','🍺','Pilsen lata:5; IPA long neck:14; Fardo pilsen 12un:52; Cerveja sem álcool:7'),
 ('adega',2,'Destilados e vinhos','🥃','Gin 750 ml:89; Vodka 1L:55; Whisky 1L:139; Vinho tinto:42; Espumante:49'),
 ('adega',3,'Kits e gelo','🧊','Kit gin tônica:119; Kit churrasco:79; Gelo 5 kg:12; Energético 2L:19; Carvão 4 kg:24'),
 ('cantina',1,'Massas','🍝','Espaguete à bolonhesa:42; Fettuccine Alfredo:46; Lasanha da Nonna:52; Nhoque ao sugo:40; Ravioli de queijo:49'),
 ('cantina',2,'Carnes','🥩','Parmegiana de filé:68; Polpetone:55; Frango à milanesa:46'),
 ('cantina',3,'Bebidas e doces','🍷','Vinho da casa (taça):22; Refrigerante lata:7; Tiramisù:24; Cannoli:16'),
 ('pastel',1,'Pastéis','🥟','Carne:12; Queijo:11; Pizza:12; Frango com catupiry:13; Palmito:13'),
 ('pastel',2,'Bebidas','🥤','Caldo de cana 500 ml:9; Refrigerante lata:6; Água:3'),
 ('espeto',1,'Espetos','🍢','Espeto de alcatra:12; Frango:9; Linguiça:9; Queijo coalho:10; Coração:10'),
 ('espeto',2,'Acompanhamentos e bebidas','🥤','Mandioca cozida:14; Vinagrete:8; Cerveja 600 ml:14; Refrigerante lata:6'),
 ('tapioca',1,'Tapiocas','🫓','Queijo:13; Carne de sol:19; Frango:16; Coco com leite condensado:14; Café com leite:8'),
 ('frango',1,'Frango assado','🍗','Frango inteiro:52; Meio frango:29; Frango + farofa + maionese:69; Costela assada (kg):79'),
 ('frango',2,'Acompanhamentos','🥔','Maionese 500 g:18; Farofa:9; Arroz:12; Refrigerante 2L:13'),
 ('doce',1,'Doces','🧁','Brigadeiro:4; Fatia de bolo:14; Torta holandesa:16; Caixa com 12 doces:42; Café:5');

CREATE TEMP TABLE p ON COMMIT DROP AS
SELECT l.codigo, md5('zippy-massa:loja:' || l.codigo)::uuid AS loja, m.ordem AS ordem_cat, m.categoria, m.emoji, l.menu, t.ord::int AS ordem,
       trim(split_part(t.item, ':', 1)) AS nome, round(split_part(t.item, ':', 2)::numeric * l.fator, 2) AS preco
  FROM l JOIN m ON m.menu = l.menu
 CROSS JOIN LATERAL unnest(string_to_array(m.itens, ';')) WITH ORDINALITY t(item, ord);

INSERT INTO cardapio_categoria (id, id_estabelecimento, nome, slug, emoji, descricao, ordem, ativo, created_at, updated_at)
SELECT DISTINCT md5('zippy-massa:' || codigo || ':cat:' || ordem_cat)::uuid, loja, categoria, 'cat-' || ordem_cat, emoji, NULL::text, ordem_cat, TRUE, now(), now()
  FROM p
ON CONFLICT DO NOTHING;

-- um item esgotado por loja (o terceiro da primeira categoria) para testar disponibilidade
INSERT INTO cardapio_produto (id, id_estabelecimento, categoria_id, nome, slug, emoji, descricao, descricao_curta, preco_base,
                              is_club, eco_friendly, ordem, ativo, destaque, disponivel, publico_web, created_at, updated_at)
SELECT md5('zippy-massa:' || codigo || ':prod:' || ordem_cat || ':' || ordem)::uuid, loja, md5('zippy-massa:' || codigo || ':cat:' || ordem_cat)::uuid,
       nome, 'p' || ordem_cat || '-' || ordem, emoji, nome || ' da casa.', nome, preco, FALSE, FALSE, ordem_cat * 100 + ordem, TRUE,
       ordem = 1, NOT (ordem_cat = 1 AND ordem = 3), TRUE, now(), now()
  FROM p
ON CONFLICT DO NOTHING;

-- grupos de escolha: menu, ordem, nome, mínimo, máximo, categorias onde entra, "opção:preço; ..."
CREATE TEMP TABLE g (menu text, ordem int, nome text, minimo int, maximo int, cats int[], opcoes text) ON COMMIT DROP;
INSERT INTO g VALUES
 ('pizza',1,'Tamanho',1,1,'{1,2}','Média:0; Grande:12; Família:22'),
 ('pizza',2,'Borda',0,1,'{1}','Catupiry:9; Cheddar:9; Chocolate:11'),
 ('pizza',3,'Adicionais',0,4,'{1}','Bacon:7; Catupiry:6; Azeitona:3; Cebola:2'),
 ('burger',1,'Ponto da carne',1,1,'{1,2}','Mal passado:0; Ao ponto:0; Bem passado:0'),
 ('burger',2,'Molhos',1,2,'{1,3}','Maionese verde:0; Barbecue:0; Molho da casa:0; Alho assado:2'),
 ('burger',3,'Turbine seu burger',0,3,'{1}','Bacon extra:5; Cheddar extra:4; Ovo:3; Carne extra:10'),
 ('marmita',1,'Guarnições',1,2,'{1}','Mandioca:0; Legumes:0; Macarrão:0; Purê:0'),
 ('marmita',2,'Proteína',1,1,'{1}','Frango grelhado:0; Bife acebolado:0; Linguiça:0; Costela:4'),
 ('acai',1,'Complementos grátis',0,4,'{1}','Granola:0; Banana:0; Leite em pó:0; Paçoca:0; Mel:0; Aveia:0'),
 ('acai',2,'Complementos pagos',0,8,'{1}','Morango:4; Nutella:7; Leite condensado:3; Kiwi:4; Ovomaltine:4; Bis:3; Gotas de chocolate:3'),
 ('bistro',1,'Ponto',0,1,'{2}','Ao ponto:0; Bem passado:0; Mal passado:0'),
 ('sushi',1,'Variação',0,1,'{2}','Tradicional:0; Com cream cheese:3; Maçaricado:5'),
 ('cantina',1,'Adicionais',0,3,'{1}','Parmesão extra:6; Bacon:7; Molho extra:5'),
 ('pastel',1,'Extras',0,2,'{1}','Queijo extra:3; Ovo:2'),
 ('tapioca',1,'Extras',0,2,'{1}','Queijo extra:3; Manteiga:0');

INSERT INTO cardapio_grupo_adicional (id, id_estabelecimento, nome, tipo, descricao, min_selecionados, max_selecionados, ordem, ativo, created_at, updated_at)
SELECT md5('zippy-massa:' || l.codigo || ':grp:' || g.ordem)::uuid, md5('zippy-massa:loja:' || l.codigo)::uuid, g.nome, 'adicional_global', NULL,
       g.minimo, g.maximo, g.ordem, TRUE, now(), now()
  FROM l JOIN g ON g.menu = l.menu
ON CONFLICT DO NOTHING;

INSERT INTO cardapio_grupo_adicional_item (id, id_grupo, nome, descricao, preco, ordem, ativo, created_at, updated_at)
SELECT md5('zippy-massa:' || l.codigo || ':adi:' || g.ordem || ':' || t.ord)::uuid, md5('zippy-massa:' || l.codigo || ':grp:' || g.ordem)::uuid,
       trim(split_part(t.item, ':', 1)), NULL, split_part(t.item, ':', 2)::numeric, t.ord::int, TRUE, now(), now()
  FROM l JOIN g ON g.menu = l.menu CROSS JOIN LATERAL unnest(string_to_array(g.opcoes, ';')) WITH ORDINALITY t(item, ord)
ON CONFLICT DO NOTHING;

INSERT INTO cardapio_produto_grupo (id_produto, id_grupo, ordem, created_at)
SELECT md5('zippy-massa:' || p.codigo || ':prod:' || p.ordem_cat || ':' || p.ordem)::uuid, md5('zippy-massa:' || p.codigo || ':grp:' || g.ordem)::uuid, g.ordem, now()
  FROM p JOIN g ON g.menu = p.menu AND p.ordem_cat = ANY (g.cats)
ON CONFLICT DO NOTHING;

INSERT INTO clientes (id, id_estabelecimento, telefone_e164, nome, data_criacao, data_atualizacao)
SELECT md5('zippy-massa:' || l.codigo || ':cli:' || n)::uuid, md5('zippy-massa:loja:' || l.codigo)::uuid,
       '+5534900' || lpad((abs(hashtext(l.codigo)) % 90 + 10)::text, 2, '0') || lpad(n::text, 4, '0'),
       (ARRAY['Ana','Bruno','Carla','Diego','Elisa','Fábio','Gabriela','Hugo','Iara','João','Karen','Lucas','Marina'])[1 + n % 13] || ' ' ||
       (ARRAY['Alves','Barbosa','Cardoso','Dias','Esteves','Ferreira','Gomes'])[1 + (n * 3) % 7],
       now() - make_interval(days => n * 5), now() - make_interval(days => n % 40)
  FROM l CROSS JOIN LATERAL generate_series(1, l.clientes) n
ON CONFLICT DO NOTHING;

SELECT l.codigo AS loja,
       (SELECT count(*) FROM cardapio_produto x WHERE x.id_estabelecimento = md5('zippy-massa:loja:' || l.codigo)::uuid) AS produtos,
       (SELECT count(*) FROM cardapio_grupo_adicional x WHERE x.id_estabelecimento = md5('zippy-massa:loja:' || l.codigo)::uuid) AS grupos,
       (SELECT count(*) FROM clientes x WHERE x.id_estabelecimento = md5('zippy-massa:loja:' || l.codigo)::uuid) AS clientes
  FROM l ORDER BY 1;

ROLLBACK;   -- troque por COMMIT para gravar
