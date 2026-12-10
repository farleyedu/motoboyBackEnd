-- =============================================================================
-- MASSA DE LOJAS — 00_inventario.sql  (SÓ LEITURA: só SELECT, não altera nada)
-- Rode no DBeaver com Ctrl+Enter (cursor dentro do SELECT). Sai UMA linha, UMA coluna
-- ("inventario"). Para me passar: botão direito na célula > Exportar dados... ou abra a
-- célula (Shift+Enter), Ctrl+A, Ctrl+C e salve em massa/inventario.json; me diga que salvou.
-- Segredos (token, secret, senha, chave, hash...) e imagens são retirados.
-- Lojas que ficam (pelo id): c8e5e622-... ZippyGo Centro, 97c5d396-... ZippyGo Restaurante
-- =============================================================================
WITH
fica(id) AS (VALUES ('c8e5e622-ae35-43af-b196-653d48b3bc05'::uuid), ('97c5d396-a42c-47de-8f21-a38c3f79d118'::uuid)),
seg(re) AS (VALUES ('(token|secret|senha|password|chave|key|hash|cert|refresh|access|logo|imagem|foto|banner)'::text)),
cols_loja AS (
  SELECT col.table_name AS t, col.column_name AS c
    FROM information_schema.columns col
    JOIN information_schema.tables tb
      ON tb.table_schema = col.table_schema AND tb.table_name = col.table_name AND tb.table_type = 'BASE TABLE'
   WHERE col.table_schema = 'public'
     AND col.column_name ~* '^(id_estabelecimento|estabelecimento_id|id_loja|loja_id)$'
)
SELECT jsonb_pretty(jsonb_build_object(

  -- 1) lojas
  'lojas', (SELECT jsonb_agg(
              jsonb_build_object('fica', e.id IN (SELECT id FROM fica))
              || (SELECT jsonb_object_agg(k, v) FROM jsonb_each(to_jsonb(e)) j(k, v), seg WHERE k !~* seg.re)
              ORDER BY e.id)
              FROM estabelecimentos e),

  -- 2) empresas
  'empresas', (SELECT jsonb_agg((SELECT jsonb_object_agg(k, v) FROM jsonb_each(to_jsonb(emp)) j(k, v), seg WHERE k !~* seg.re))
                 FROM empresas emp),

  -- 3) chaves estrangeiras (a=NO ACTION r=RESTRICT c=CASCADE n=SET NULL d=SET DEFAULT)
  'fks', (SELECT jsonb_agg(format('%s.%s -> %s [%s]', c.conrelid::regclass,
                   (SELECT string_agg(a.attname, ',') FROM pg_attribute a WHERE a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)),
                   c.confrelid::regclass, c.confdeltype) ORDER BY c.confrelid::regclass::text, c.conrelid::regclass::text)
            FROM pg_constraint c
           WHERE c.contype = 'f'
             AND c.confrelid::regclass::text IN ('estabelecimentos','empresas','usuario','motoboy','pedido','clientes','conversas')),

  -- 4) colunas de loja/empresa SEM chave estrangeira
  'colunas_sem_fk', (SELECT jsonb_agg(col.table_name || '.' || col.column_name ORDER BY col.table_name, col.column_name)
                       FROM information_schema.columns col
                       JOIN information_schema.tables t
                         ON t.table_schema = col.table_schema AND t.table_name = col.table_name AND t.table_type = 'BASE TABLE'
                      WHERE col.table_schema = 'public'
                        AND col.column_name ~* '(estabelecimento|empresa|loja)(_id)?$|^id_(estabelecimento|empresa|loja)$'
                        AND NOT EXISTS (
                          SELECT 1 FROM pg_constraint c
                            JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
                           WHERE c.contype = 'f' AND c.conrelid = format('public.%I', col.table_name)::regclass
                             AND a.attname = col.column_name)),

  -- 5) linhas por loja em cada tabela (só tabelas com dado; loja = 8 primeiros caracteres do id)
  'linhas_por_loja', (SELECT jsonb_object_agg(t || '.' || c, r)
                        FROM (SELECT t, c, (xpath('/row/r/text()', query_to_xml(format(
                                 'SELECT string_agg(left(k,8) || ''='' || n, '' '' ORDER BY n DESC) AS r
                                    FROM (SELECT %I::text AS k, count(*) AS n FROM %I GROUP BY 1) x', c, t),
                                 false, true, '')))[1]::text AS r
                                FROM cols_loja) z
                       WHERE r IS NOT NULL),

  -- 6) usuários e vínculos
  'usuarios', (SELECT jsonb_agg(
                 (SELECT jsonb_object_agg(k, v) FROM jsonb_each(to_jsonb(u)) j(k, v), seg WHERE k !~* seg.re)
                 || jsonb_build_object(
                      'lojas', (SELECT string_agg(left(ue.id_estabelecimento::text, 8), ' ') FROM usuario_estabelecimentos ue WHERE ue.id_usuario = u.id),
                      'ligado_a_loja_que_fica', EXISTS (SELECT 1 FROM usuario_estabelecimentos ue
                                                         WHERE ue.id_usuario = u.id AND ue.id_estabelecimento IN (SELECT id FROM fica))))
                 FROM usuario u),

  -- 7) motoboys e vínculos
  'motoboys', (SELECT jsonb_agg(jsonb_build_object(
                 'id', m.id, 'nome', m.nome, 'simulado', m.is_simulated, 'loja', left(m.id_estabelecimento::text, 8),
                 'vinculos', (SELECT string_agg(left(me.estabelecimento_id::text, 8) || CASE WHEN me.ativo THEN '' ELSE '(inativo)' END, ' ')
                                FROM motoboy_estabelecimento me WHERE me.motoboy_id = m.id)) ORDER BY m.id)
                 FROM motoboy m),

  -- 8) integrações (sem segredos)
  'integracoes', jsonb_build_object(
      'ifood_connections',       (SELECT jsonb_agg((SELECT jsonb_object_agg(k, v) FROM jsonb_each(to_jsonb(x)) j(k, v), seg WHERE k !~* seg.re)) FROM ifood_connections x),
      'canal_whatsapp',          (SELECT jsonb_agg((SELECT jsonb_object_agg(k, v) FROM jsonb_each(to_jsonb(x)) j(k, v), seg WHERE k !~* seg.re)) FROM canal_whatsapp x),
      'infinitepay_conta_loja',  (SELECT jsonb_agg((SELECT jsonb_object_agg(k, v) FROM jsonb_each(to_jsonb(x)) j(k, v), seg WHERE k !~* seg.re)) FROM infinitepay_conta_loja x),
      'pagamento_provedor_loja', (SELECT jsonb_agg((SELECT jsonb_object_agg(k, v) FROM jsonb_each(to_jsonb(x)) j(k, v), seg WHERE k !~* seg.re)) FROM pagamento_provedor_loja x)),

  -- 9) tabelas que podem disparar mensagem/tarefa (conferir antes de popular)
  'tabelas_de_envio', (SELECT jsonb_agg(table_name ORDER BY table_name) FROM information_schema.tables
                        WHERE table_schema = 'public'
                          AND table_name ~* '(outbox|fila|job|agend|schedul|lembrete|aviso|notific|campanha|disparo|push)')

)) AS inventario;
