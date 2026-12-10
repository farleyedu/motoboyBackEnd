-- =============================================================================
-- MASSA DE LOJAS — 05_apagar.sql
-- Apaga todas as lojas MENOS as duas que ficam (pelo id), e o que só servia a elas:
-- empresas sem loja, usuários e motoboys sem vínculo com as lojas que ficam.
--
-- POR PADRÃO É SIMULAÇÃO: faz tudo dentro da transação, mostra o resultado e termina em ROLLBACK.
-- Rode com Alt+X (executar script). O resultado é UMA tabela (secao | item | valor).
--
-- Para apagar de verdade (só depois do ok sobre os números da simulação):
--   1) troque  'nao'  por  'sim'  na linha  SET LOCAL massa.gravar  logo abaixo;
--   2) troque o ROLLBACK do fim por COMMIT.
--   Com gravar = 'sim' o script RECUSA rodar se ainda houver conta de integração de teste
--   (WhatsApp de teste, iFood autorizado, Mercado Pago, InfinitePay) numa loja que vai sair:
--   mova as contas antes (40_integracao_mover.sql / Gestão), para não perder credencial.
--
-- Atenção: o script desliga, dentro da transação, os gatilhos que impedem apagar lançamento/auditoria.
-- Enquanto ele roda essas tabelas ficam travadas para a API (segundos). Rode fora de teste em andamento.
--
-- Regras:
--  * as lojas que ficam não mudam: o script fotografa as linhas delas em todas as tabelas antes e
--    depois e aborta se qualquer contagem mudar;
--  * apaga de baixo para cima seguindo as chaves (NO ACTION/RESTRICT/CASCADE tratados igual, para
--    contar tudo) e também as colunas de loja SEM chave estrangeira;
--  * SET NULL e tabelas protegidas (catálogo global, teste_resultado) recebem NULL, nunca DELETE;
--  * usuário/motoboy/empresa só sai se nada mais apontar para ele (senão fica e aparece na lista);
--  * super admin nunca sai; teste_resultado nunca é tocada.
-- =============================================================================
ROLLBACK;  -- limpa transação abortada de execução anterior (aviso "no transaction" é normal)
BEGIN;

SET LOCAL massa.gravar = 'nao';   -- 'nao' = simulação | 'sim' = apagar de verdade

CREATE TEMP TABLE massa_fica(id uuid PRIMARY KEY) ON COMMIT DROP;
INSERT INTO massa_fica VALUES
  ('c8e5e622-ae35-43af-b196-653d48b3bc05'),  -- ZippyGo Centro
  ('97c5d396-a42c-47de-8f21-a38c3f79d118');  -- ZippyGo Restaurante

CREATE TEMP TABLE massa_sai ON COMMIT DROP AS
  SELECT id FROM estabelecimentos WHERE id NOT IN (SELECT id FROM massa_fica);

CREATE TEMP TABLE massa_empresa_fica ON COMMIT DROP AS
  SELECT DISTINCT id_empresa AS id FROM estabelecimentos WHERE id IN (SELECT id FROM massa_fica);

CREATE TEMP TABLE massa_log(secao text, item text, valor bigint, ordem serial) ON COMMIT DROP;
CREATE TEMP TABLE massa_foto(tabela text, coluna text, antes bigint, depois bigint, hash_antes text, hash_depois text) ON COMMIT DROP;
-- linha a linha (chave = pk da tabela) só para explicar o que mudou
CREATE TEMP TABLE massa_foto_linha(tabela text, chave text, fase text, j jsonb) ON COMMIT DROP;

-- Tabelas que nunca recebem DELETE (só NULL na coluna que aponta para o que sai)
CREATE TEMP TABLE massa_protegida(t text PRIMARY KEY) ON COMMIT DROP;
INSERT INTO massa_protegida VALUES ('usuario'), ('teste_resultado'), ('gestao_catalogo_global'), ('gestao_catalogo_categorias'),
  ('gestao_catalogo_kits'), ('gestao_curadoria_criterios'), ('gestao_curadoria_decisoes'), ('delivery_tracking_schema_versions');

-- Colunas que apontam para loja (com ou sem chave estrangeira)
CREATE TEMP TABLE massa_col_loja ON COMMIT DROP AS
SELECT c.table_name AS t, c.column_name AS col
  FROM information_schema.columns c
  JOIN information_schema.tables tb ON tb.table_schema = c.table_schema AND tb.table_name = c.table_name AND tb.table_type = 'BASE TABLE'
 WHERE c.table_schema = 'public'
   AND c.column_name ~* '^(id_estabelecimento|estabelecimento_id|id_loja|loja_id|recipient_estabelecimento_id)$'
   AND c.table_name NOT IN ('estabelecimentos', 'motoboy')   -- motoboy: passo 4, um a um
   AND c.table_name NOT IN (SELECT t FROM massa_protegida);

-- ---------------------------------------------------------------------------
-- apaga linhas de TAB que satisfazem COND, antes apagando/anulando quem aponta para elas
-- ---------------------------------------------------------------------------
CREATE FUNCTION pg_temp.massa_apagar(tab regclass, cond text, caminho regclass[] DEFAULT '{}') RETURNS void
LANGUAGE plpgsql AS $f$
DECLARE
  r record; filho_cond text; n bigint;
BEGIN
  IF cardinality(caminho) > 25 THEN RAISE EXCEPTION 'profundidade demais em %: %', tab, array_to_string(caminho, ' > '); END IF;
  FOR r IN
    SELECT c.conrelid::regclass AS filho, c.confdeltype AS tipo, c.conname,
           (SELECT string_agg(quote_ident(a.attname), ',' ORDER BY k.i) FROM unnest(c.conkey) WITH ORDINALITY k(n, i)
              JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.n) AS cols_filho,
           (SELECT string_agg(quote_ident(a.attname), ',' ORDER BY k.i) FROM unnest(c.confkey) WITH ORDINALITY k(n, i)
              JOIN pg_attribute a ON a.attrelid = c.confrelid AND a.attnum = k.n) AS cols_pai,
           -- UMA coluna da chave que aceita NULL (basta uma NULL para a chave deixar de valer: MATCH SIMPLE).
           -- Prefere a que não é coluna de loja nem faz parte de outra chave, para a linha continuar achável
           -- pela loja e ser apagada no passo dela (sem virar órfã).
           (SELECT quote_ident(a.attname) || ' = NULL' FROM unnest(c.conkey) k(n)
              JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.n
             WHERE NOT a.attnotnull
               AND a.attname !~* '^(id_estabelecimento|estabelecimento_id|id_loja|loja_id)$'
             ORDER BY EXISTS (SELECT 1 FROM pg_constraint o WHERE o.contype = 'f' AND o.conrelid = c.conrelid
                                AND o.oid <> c.oid AND a.attnum = ANY(o.conkey)), a.attnum
             LIMIT 1) AS anular,
           (SELECT string_agg(quote_ident(a.attname) || ' = NULL', ', ') FROM unnest(c.conkey) k(n)
              JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.n WHERE NOT a.attnotnull) AS anular_todas
      FROM pg_constraint c
     WHERE c.contype = 'f' AND c.confrelid = tab
  LOOP
    filho_cond := format('(%s) IN (SELECT %s FROM %s WHERE %s)', r.cols_filho, r.cols_pai, tab, cond);
    -- anula (não apaga) quando: SET NULL, tabela protegida, autorreferência ou ciclo (tabela já no caminho)
    r.anular := coalesce(r.anular, r.anular_todas);   -- SET NULL da própria chave: o banco também anula todas
    -- SET NULL numa coluna NOT NULL (ex.: profissionais.id_estabelecimento): o banco falharia; apaga a linha
    IF r.tipo = 'n' AND r.anular IS NULL AND r.filho::text NOT IN (SELECT t FROM massa_protegida)
       AND r.filho <> tab AND NOT r.filho = ANY(caminho) THEN
      PERFORM pg_temp.massa_apagar(r.filho, filho_cond, caminho || tab);
    ELSIF r.tipo = 'n' OR r.filho::text IN (SELECT t FROM massa_protegida) OR r.filho = tab OR r.filho = ANY(caminho) THEN
      IF r.anular IS NULL THEN
        RAISE EXCEPTION 'não dá para anular %.% (%): nenhuma coluna aceita NULL; caminho %', r.filho, r.cols_filho, r.conname,
          array_to_string(caminho || tab, ' > ');
      END IF;
      EXECUTE format('UPDATE %s SET %s WHERE %s', r.filho, r.anular, filho_cond);
      GET DIAGNOSTICS n = ROW_COUNT;
      IF n > 0 THEN INSERT INTO massa_log(secao, item, valor) VALUES ('anulado', r.filho::text || ' (' || r.conname || ')', n); END IF;
    ELSE
      PERFORM pg_temp.massa_apagar(r.filho, filho_cond, caminho || tab);
    END IF;
  END LOOP;
  EXECUTE format('DELETE FROM %s WHERE %s', tab, cond);
  GET DIAGNOSTICS n = ROW_COUNT;
  IF n > 0 THEN INSERT INTO massa_log(secao, item, valor) VALUES ('apagado', tab::text, n); END IF;
END $f$;

-- Primeira tabela que ainda aponta (por chave) para TAB.id = ID, fora das tabelas de vínculo que o próprio passo limpa.
-- Roda DEPOIS de apagar os dados das lojas que saem: o que sobrou é dado de loja que fica (ou global) → quem é citado fica.
CREATE FUNCTION pg_temp.massa_citado_por(tab regclass, id_txt text, ignorar text[]) RETURNS text LANGUAGE plpgsql AS $f$
DECLARE r record; achou bool;
BEGIN
  FOR r IN
    SELECT c.conrelid::regclass AS filho, a.attname AS col
      FROM pg_constraint c JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = c.conkey[1]
     WHERE c.contype = 'f' AND c.confrelid = tab AND cardinality(c.conkey) = 1
       AND c.conrelid <> tab AND NOT (c.conrelid::regclass::text = ANY(ignorar))
  LOOP
    EXECUTE format('SELECT EXISTS (SELECT 1 FROM %s WHERE %I::text = %L)', r.filho, r.col, id_txt) INTO achou;
    IF achou THEN RETURN r.filho::text || '.' || r.col; END IF;
  END LOOP;
  RETURN NULL;
END $f$;

-- "Foto" das lojas que ficam: contagem e md5 do conteúdo de cada linha, em toda tabela com coluna de loja.
-- Se qualquer linha delas mudar (inclusive por UPDATE/anulação), o script aborta.
CREATE FUNCTION pg_temp.massa_fotografar(fase text) RETURNS void LANGUAGE plpgsql AS $f$
DECLARE r record; n bigint; h text;
BEGIN
  FOR r IN SELECT t, col FROM massa_col_loja UNION SELECT 'estabelecimentos', 'id' LOOP
    EXECUTE format('SELECT count(*), md5(coalesce(string_agg(x::text, ''|'' ORDER BY x::text), '''')) FROM %I x WHERE %I::text IN (SELECT id::text FROM massa_fica)', r.t, r.col)
      INTO n, h;
    EXECUTE format('INSERT INTO massa_foto_linha SELECT %L, %s, %L, to_jsonb(x) FROM %I x WHERE %I::text IN (SELECT id::text FROM massa_fica)',
                   r.t,
                   coalesce((SELECT 'concat_ws(''|'',' || string_agg('x.' || quote_ident(a.attname) || '::text', ',' ORDER BY k.i) || ')'
                               FROM pg_constraint p CROSS JOIN LATERAL unnest(p.conkey) WITH ORDINALITY k(n, i)
                               JOIN pg_attribute a ON a.attrelid = p.conrelid AND a.attnum = k.n
                              WHERE p.conrelid = format('public.%I', r.t)::regclass AND p.contype = 'p'), 'md5(x::text)'),
                   fase, r.t, r.col);
    IF fase = 'antes' THEN INSERT INTO massa_foto VALUES (r.t, r.col, n, NULL, h, NULL);
    ELSE UPDATE massa_foto SET depois = n, hash_depois = h WHERE tabela = r.t AND coluna = r.col; END IF;
  END LOOP;
END $f$;

-- ---------------------------------------------------------------------------
DO $$
DECLARE
  r record; n bigint; v_sai text := '(SELECT id::text FROM massa_sai)';
  pend int;
BEGIN
  IF (SELECT count(*) FROM estabelecimentos WHERE id IN (SELECT id FROM massa_fica)) <> 2 THEN
    RAISE EXCEPTION 'As duas lojas que ficam não foram achadas pelo id: pare.';
  END IF;

  -- 0) contas de integração ainda nas lojas que saem
  INSERT INTO massa_log(secao, item, valor)
  SELECT 'PENDENTE: mover conta', x.item, 1 FROM (
    SELECT 'WhatsApp de teste ' || cw.numero_e164 || ' na loja ' || left(cw.id_estabelecimento::text, 8) AS item
      FROM canal_whatsapp cw WHERE cw.id_estabelecimento IN (SELECT id FROM massa_sai) AND (cw.teste OR cw.central)
    UNION ALL
    SELECT 'iFood ' || ic.merchant_id || ' autorizado na loja ' || left(ic.estabelecimento_id::text, 8)
      FROM ifood_connections ic WHERE ic.estabelecimento_id IN (SELECT id FROM massa_sai) AND ic.status = 'authorized'
    UNION ALL
    SELECT 'Mercado Pago na loja ' || left(m.id_estabelecimento::text, 8) FROM mp_conta_loja m WHERE m.estado <> 'desconectada' AND m.id_estabelecimento IN (SELECT id FROM massa_sai)
    UNION ALL
    SELECT 'InfinitePay na loja ' || left(i.id_estabelecimento::text, 8) FROM infinitepay_conta_loja i WHERE i.id_estabelecimento IN (SELECT id FROM massa_sai)
  ) x;
  GET DIAGNOSTICS pend = ROW_COUNT;
  IF pend > 0 AND current_setting('massa.gravar') = 'sim' THEN
    RAISE EXCEPTION 'Há % conta(s) de integração em loja que vai sair. Mova antes de apagar.', pend;
  END IF;

  PERFORM pg_temp.massa_fotografar('antes');
  CREATE TEMP TABLE massa_super ON COMMIT DROP AS
    SELECT id FROM usuario WHERE coalesce(is_super_admin, false) OR id = 1;

  -- Travas de "livro imutável" (gestao_bloqueia_*, auditoria de pagamento): desligadas SÓ dentro desta
  -- transação e só nos gatilhos que recusam DELETE/UPDATE; religadas no fim (passo 8) e desfeitas no ROLLBACK.
  CREATE TEMP TABLE massa_gatilho ON COMMIT DROP AS
  SELECT tg.tgrelid::regclass AS tabela, tg.tgname AS gatilho
    FROM pg_trigger tg
    JOIN pg_proc p ON p.oid = tg.tgfoid
   WHERE NOT tg.tgisinternal
     AND tg.tgenabled <> 'D'
     AND (tg.tgtype & 24) <> 0                      -- dispara em DELETE (8) ou UPDATE (16)
     AND p.prosrc ~* 'raise\s+exception';
  FOR r IN SELECT tabela, gatilho FROM massa_gatilho LOOP
    EXECUTE format('ALTER TABLE %s DISABLE TRIGGER %I', r.tabela, r.gatilho);
  END LOOP;
  INSERT INTO massa_log(secao, item, valor)
  SELECT 'trava desligada só durante o script', tabela::text || '.' || gatilho, 1 FROM massa_gatilho;

  -- 1) colunas que apontam para loja mas não são "de loja" (último acesso etc.): NULL
  UPDATE usuario SET ultimo_estabelecimento_acessado = NULL
   WHERE ultimo_estabelecimento_acessado::text IN (SELECT id::text FROM massa_sai);
  GET DIAGNOSTICS n = ROW_COUNT;
  IF n > 0 THEN INSERT INTO massa_log(secao, item, valor) VALUES ('anulado', 'usuario.ultimo_estabelecimento_acessado', n); END IF;

  -- 2) tudo que tem coluna de loja (com e sem chave), de baixo para cima
  FOR r IN SELECT t, col FROM massa_col_loja ORDER BY t LOOP
    PERFORM pg_temp.massa_apagar(format('public.%I', r.t)::regclass, format('%I::text IN %s', r.col, v_sai));
  END LOOP;

  -- 3) as lojas
  PERFORM pg_temp.massa_apagar('public.estabelecimentos'::regclass, format('id::text IN %s', v_sai));

  -- 4) motoboys sem vínculo com as lojas que ficam (um a um: se algo ainda aponta, fica)
  --    canonical_motoboy_id é NOT NULL e aponta para o próprio motoboy (ou para o "principal" de um duplicado):
  --    o motoboy sai junto com os duplicados dele que também saem, num DELETE só (a chave é conferida no fim do comando).
  CREATE TEMP TABLE massa_motoboy_sai ON COMMIT DROP AS
    SELECT m.id, m.nome FROM motoboy m
     WHERE (m.id_estabelecimento IS NULL OR m.id_estabelecimento::text NOT IN (SELECT id::text FROM massa_fica))
       AND NOT EXISTS (SELECT 1 FROM motoboy_estabelecimento me WHERE me.motoboy_id = m.id AND me.estabelecimento_id IN (SELECT id FROM massa_fica));
  FOR r IN SELECT id, nome FROM massa_motoboy_sai ORDER BY id LOOP
    CONTINUE WHEN NOT EXISTS (SELECT 1 FROM motoboy WHERE id = r.id);   -- já saiu como duplicado de outro
    IF EXISTS (SELECT 1 FROM motoboy x WHERE x.canonical_motoboy_id = r.id AND x.id <> r.id
                 AND x.id NOT IN (SELECT id FROM massa_motoboy_sai)) THEN
      INSERT INTO massa_log(secao, item, valor) VALUES ('motoboy MANTIDO (é o principal de um motoboy que fica)', r.id || ' ' || r.nome, 0);
      CONTINUE;
    END IF;
    IF pg_temp.massa_citado_por('motoboy', r.id::text, ARRAY['motoboy_estabelecimento']) IS NOT NULL THEN
      INSERT INTO massa_log(secao, item, valor) VALUES ('motoboy MANTIDO (aparece em dado de loja que fica)',
        r.id || ' ' || r.nome || ': ' || pg_temp.massa_citado_por('motoboy', r.id::text, ARRAY['motoboy_estabelecimento']), 0);
      CONTINUE;
    END IF;
    BEGIN
      DELETE FROM motoboy WHERE id = r.id OR (canonical_motoboy_id = r.id AND id IN (SELECT id FROM massa_motoboy_sai));
      GET DIAGNOSTICS n = ROW_COUNT;
      INSERT INTO massa_log(secao, item, valor) VALUES ('motoboy apagado', r.id || ' ' || r.nome || CASE WHEN n > 1 THEN ' (+' || (n - 1) || ' duplicado)' ELSE '' END, n);
    EXCEPTION WHEN foreign_key_violation OR not_null_violation THEN
      INSERT INTO massa_log(secao, item, valor) VALUES ('motoboy MANTIDO (referenciado)', r.id || ' ' || r.nome || ': ' || SQLERRM, 0);
    END;
  END LOOP;

  -- 5) usuários sem vínculo com as lojas/empresa que ficam; super admin nunca
  FOR r IN
    SELECT u.id, u.nome, u.email FROM usuario u
     WHERE NOT coalesce(u.is_super_admin, false)
       AND u.id <> 1                                   -- Farley (super admin): nunca sai, nem se a flag mudar
       AND NOT EXISTS (SELECT 1 FROM usuario_estabelecimentos ue WHERE ue.id_usuario = u.id AND ue.id_estabelecimento IN (SELECT id FROM massa_fica))
       AND NOT EXISTS (SELECT 1 FROM usuario_empresas ux WHERE ux.id_usuario = u.id AND ux.id_empresa IN (SELECT id FROM massa_empresa_fica))
     ORDER BY u.id
  LOOP
    IF pg_temp.massa_citado_por('usuario', r.id::text, ARRAY['usuario_empresas', 'usuario_estabelecimentos', 'usuario_refresh_tokens', 'agentes']) IS NOT NULL THEN
      INSERT INTO massa_log(secao, item, valor) VALUES ('usuário MANTIDO (aparece em dado de loja que fica)',
        r.id || ' ' || r.nome || ': ' || pg_temp.massa_citado_por('usuario', r.id::text, ARRAY['usuario_empresas', 'usuario_estabelecimentos', 'usuario_refresh_tokens', 'agentes']), 0);
      CONTINUE;
    END IF;
    BEGIN
      -- dados que são só do usuário (sem loja): saem com ele
      PERFORM pg_temp.massa_apagar(to_regclass('public.usuario_refresh_tokens'), format('id_usuario = %s', r.id))
        WHERE to_regclass('public.usuario_refresh_tokens') IS NOT NULL;
      PERFORM pg_temp.massa_apagar(to_regclass('public.agentes'), format('usuarioid = %s', r.id))
        WHERE to_regclass('public.agentes') IS NOT NULL;
      DELETE FROM usuario_empresas WHERE id_usuario = r.id;
      UPDATE usuario_empresas SET convidado_por = NULL WHERE convidado_por = r.id;
      UPDATE usuario_empresas SET aprovado_por = NULL WHERE aprovado_por = r.id;
      DELETE FROM usuario WHERE id = r.id;
      INSERT INTO massa_log(secao, item, valor) VALUES ('usuário apagado', r.id || ' ' || r.nome || ' <' || r.email || '>', 1);
    EXCEPTION WHEN foreign_key_violation OR not_null_violation THEN
      INSERT INTO massa_log(secao, item, valor) VALUES ('usuário MANTIDO (referenciado)', r.id || ' ' || r.nome || ': ' || SQLERRM, 0);
    END;
  END LOOP;

  -- 6) empresas sem loja (menos a que fica)
  FOR r IN
    SELECT emp.id, emp.nome_fantasia FROM empresas emp
     WHERE emp.id NOT IN (SELECT id FROM massa_empresa_fica)
       AND NOT EXISTS (SELECT 1 FROM estabelecimentos e WHERE e.id_empresa = emp.id)
     ORDER BY emp.nome_fantasia
  LOOP
    BEGIN
      -- linhas da plataforma que guardam a empresa sem chave (CRM, auditoria de webhook)
      PERFORM pg_temp.massa_apagar(format('public.%I', x.table_name)::regclass, format('%I::text = %L', x.column_name, r.id::text))
         FROM information_schema.columns x
         JOIN information_schema.tables tb ON tb.table_schema = x.table_schema AND tb.table_name = x.table_name AND tb.table_type = 'BASE TABLE'
        WHERE x.table_schema = 'public' AND x.column_name IN ('empresa_id', 'id_empresa')
          AND x.table_name NOT IN ('estabelecimentos', 'empresas')
          AND x.table_name NOT IN (SELECT t FROM massa_protegida);
      DELETE FROM empresas WHERE id = r.id;
      INSERT INTO massa_log(secao, item, valor) VALUES ('empresa apagada', r.nome_fantasia, 1);
    EXCEPTION WHEN foreign_key_violation THEN
      INSERT INTO massa_log(secao, item, valor) VALUES ('empresa MANTIDA (referenciada)', r.nome_fantasia || ': ' || SQLERRM, 0);
    END;
  END LOOP;

  -- 8) religa as travas (vale para o COMMIT)
  --    antes, confere agora as chaves adiadas (DEFERRABLE): com conferência pendente o Postgres não deixa
  --    religar gatilho (erro 55006). Se faltar alguma linha, o erro de chave aparece aqui, com o nome da tabela.
  SET CONSTRAINTS ALL IMMEDIATE;
  FOR r IN SELECT tabela, gatilho FROM massa_gatilho LOOP
    EXECUTE format('ALTER TABLE %s ENABLE TRIGGER %I', r.tabela, r.gatilho);
  END LOOP;

  -- 7a) prova: nenhum super admin saiu nem perdeu a marca
  IF EXISTS (SELECT 1 FROM massa_super sa LEFT JOIN usuario u ON u.id = sa.id
              WHERE u.id IS NULL OR (sa.id <> 1 AND NOT coalesce(u.is_super_admin, false))) THEN
    RAISE EXCEPTION 'Um super admin sumiu ou perdeu a marca: pare.';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM usuario WHERE id = 1) THEN RAISE EXCEPTION 'O usuário 1 (Farley) sumiu: pare.'; END IF;

  -- 7) prova: as lojas que ficam não mudaram
  PERFORM pg_temp.massa_fotografar('depois');
  -- o que mudou, coluna por coluna, vai para o relatório; gravando de verdade, aborta
  INSERT INTO massa_log(secao, item, valor)
  SELECT 'MUDOU NA LOJA QUE FICA', a.tabela || '.' || k.key || '  (ex.: ' || min(left(coalesce(a.j ->> k.key, 'null'), 40)) || ' → '
         || min(left(coalesce(d.j ->> k.key, 'null'), 40)) || ')', count(*)
    FROM massa_foto_linha a
    JOIN massa_foto_linha d ON d.tabela = a.tabela AND d.chave = a.chave AND d.fase = 'depois'
    CROSS JOIN LATERAL jsonb_object_keys(a.j) k(key)
   WHERE a.fase = 'antes' AND (a.j -> k.key) IS DISTINCT FROM (d.j -> k.key)
   GROUP BY a.tabela, k.key;
  INSERT INTO massa_log(secao, item, valor)
  SELECT 'MUDOU NA LOJA QUE FICA', a.tabela || ': linha sumiu', count(*)
    FROM massa_foto_linha a
   WHERE a.fase = 'antes' AND NOT EXISTS (SELECT 1 FROM massa_foto_linha d WHERE d.tabela = a.tabela AND d.chave = a.chave AND d.fase = 'depois')
   GROUP BY a.tabela;
  IF current_setting('massa.gravar') = 'sim' AND
     EXISTS (SELECT 1 FROM massa_foto WHERE antes IS DISTINCT FROM depois OR hash_antes IS DISTINCT FROM hash_depois) THEN
    RAISE EXCEPTION 'Linhas das lojas que ficam mudaram: %',
      (SELECT string_agg(tabela || '.' || coluna || ' ' || antes || '->' || depois, ', ') FROM massa_foto WHERE antes IS DISTINCT FROM depois OR hash_antes IS DISTINCT FROM hash_depois);
  END IF;
END $$;

-- ---------------------------------------------------------------------------
-- RESULTADO (uma tabela só)
-- ---------------------------------------------------------------------------
SELECT secao, item, valor FROM (
  SELECT 0 AS g, 'MODO' AS secao, CASE current_setting('massa.gravar') WHEN 'sim' THEN 'APAGAR (troque ROLLBACK por COMMIT)' ELSE 'SIMULAÇÃO (termina em ROLLBACK)' END AS item, NULL::bigint AS valor, 0 AS o
  UNION ALL SELECT 1, secao, item, valor, ordem FROM massa_log WHERE secao LIKE 'PENDENTE%'
  UNION ALL SELECT 2, 'apagado (total por tabela)', item, sum(valor), min(ordem) FROM massa_log WHERE secao = 'apagado' GROUP BY item
  UNION ALL SELECT 3, 'anulado (total por coluna)', item, sum(valor), min(ordem) FROM massa_log WHERE secao = 'anulado' GROUP BY item
  UNION ALL SELECT 4, secao, item, valor, ordem FROM massa_log WHERE secao ~ '^(motoboy|usuário|empresa)'
  UNION ALL SELECT 1, secao, item, valor, ordem FROM massa_log WHERE secao = 'MUDOU NA LOJA QUE FICA'
  UNION ALL SELECT 1, 'trava desligada só durante o script (religada)', 'gatilhos', count(*), 0 FROM massa_log WHERE secao LIKE 'trava%'
  UNION ALL SELECT 5, 'lojas que ficam: linhas conferidas', 'tabelas com coluna de loja', count(*), 0 FROM massa_foto
  UNION ALL SELECT 5, 'lojas que ficam: linhas conferidas', 'linhas (mesma contagem e mesmo conteúdo antes e depois)', sum(depois), 0 FROM massa_foto
  UNION ALL SELECT 6, 'SOBRA: lojas', e.nome_fantasia || ' (' || left(e.id::text, 8) || ')', NULL, 0 FROM estabelecimentos e
  UNION ALL SELECT 6, 'SOBRA: empresas', emp.nome_fantasia, (SELECT count(*) FROM estabelecimentos e WHERE e.id_empresa = emp.id), 0 FROM empresas emp
  UNION ALL SELECT 6, 'SOBRA: super admin (nunca sai)', u.id || ' ' || u.nome || ' <' || u.email || '>', NULL, 0 FROM usuario u WHERE coalesce(u.is_super_admin, false) OR u.id = 1
  UNION ALL SELECT 6, 'SOBRA: usuários', count(*)::text, NULL, 0 FROM usuario
  UNION ALL SELECT 6, 'SOBRA: motoboys', count(*)::text, NULL, 0 FROM motoboy
  UNION ALL SELECT 7, 'colunas com loja no nome NÃO tratadas (conferir)', x.table_name || '.' || x.column_name, NULL, 0
    FROM information_schema.columns x
    JOIN information_schema.tables tb ON tb.table_schema = x.table_schema AND tb.table_name = x.table_name AND tb.table_type = 'BASE TABLE'
   WHERE x.table_schema = 'public' AND x.column_name ~* '(estabelec|loja)'
     AND NOT EXISTS (SELECT 1 FROM massa_col_loja m WHERE m.t = x.table_name AND m.col = x.column_name)
     AND NOT (x.table_name = 'estabelecimentos')
     AND NOT (x.table_name = 'motoboy' AND x.column_name = 'id_estabelecimento')
     AND NOT (x.table_name = 'usuario' AND x.column_name = 'ultimo_estabelecimento_acessado')
) z
ORDER BY g, o, item;

ROLLBACK;   -- troque por COMMIT só com massa.gravar = 'sim' e depois do ok
