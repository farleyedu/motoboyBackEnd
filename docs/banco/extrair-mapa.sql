-- =============================================================================
-- MAPA DO BANCO — extrair-mapa.sql  (SÓ LEITURA: não altera nada)
-- Devolve UMA célula (mapa) com a estrutura do banco real: tabelas, colunas, chaves, índices únicos,
-- gatilhos, funções, views e tamanho aproximado. Não lê dado de cliente, só estrutura e contagens.
--
-- Como rodar no DBeaver:
--   1) Ctrl+Enter com o cursor no SELECT (uma aba só);
--   2) clique na célula "mapa" > painel de valor (F7) > botão "Salvar em arquivo..."
--      e salve como  docs/banco/mapa-banco.json
--   3) rode:  node docs/banco/gerar-mapa.mjs   → gera docs/banco/MAPA-GERADO.md
-- =============================================================================
ROLLBACK;  -- limpa transação abortada de execução anterior (aviso "no transaction" é normal)

SELECT jsonb_build_object(
  'extraido_em', now(),
  'versao_postgres', current_setting('server_version'),
  'banco', current_database(),

  -- tabelas: [nome, linhas_aprox, tamanho_kb, comentario, colunas[], pk[]]
  -- coluna: "nome|tipo|N" (N = NOT NULL) + "|d" se tem default
  'tabelas', (
    SELECT jsonb_agg(jsonb_build_array(
             c.relname,
             greatest(coalesce(s.n_live_tup, 0), c.reltuples::bigint, 0),
             pg_total_relation_size(c.oid) / 1024,
             obj_description(c.oid, 'pg_class'),
             (SELECT jsonb_agg(a.attname || '|' || format_type(a.atttypid, a.atttypmod)
                               || CASE WHEN a.attnotnull THEN '|N' ELSE '|' END
                               || CASE WHEN a.atthasdef THEN '|d' ELSE '' END ORDER BY a.attnum)
                FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped),
             (SELECT jsonb_agg(a.attname ORDER BY k.i)
                FROM pg_constraint p CROSS JOIN LATERAL unnest(p.conkey) WITH ORDINALITY k(n, i)
                JOIN pg_attribute a ON a.attrelid = p.conrelid AND a.attnum = k.n
               WHERE p.conrelid = c.oid AND p.contype = 'p')
           ) ORDER BY c.relname)
      FROM pg_class c
      JOIN pg_namespace ns ON ns.oid = c.relnamespace AND ns.nspname = 'public'
      LEFT JOIN pg_stat_user_tables s ON s.relid = c.oid
     WHERE c.relkind IN ('r', 'p')),

  -- chaves estrangeiras: [tabela, colunas, tabela_pai, colunas_pai, on_delete, nome]
  'fks', (
    SELECT jsonb_agg(jsonb_build_array(
             c.conrelid::regclass::text,
             (SELECT jsonb_agg(a.attname ORDER BY k.i) FROM unnest(c.conkey) WITH ORDINALITY k(n, i)
                JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.n),
             c.confrelid::regclass::text,
             (SELECT jsonb_agg(a.attname ORDER BY k.i) FROM unnest(c.confkey) WITH ORDINALITY k(n, i)
                JOIN pg_attribute a ON a.attrelid = c.confrelid AND a.attnum = k.n),
             CASE c.confdeltype WHEN 'a' THEN 'NO ACTION' WHEN 'r' THEN 'RESTRICT' WHEN 'c' THEN 'CASCADE'
                                WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' END,
             c.conname) ORDER BY 1, 6)
      FROM pg_constraint c
      JOIN pg_namespace ns ON ns.oid = c.connamespace AND ns.nspname = 'public'
     WHERE c.contype = 'f'),

  -- únicos (além da pk): [tabela, nome, definição]
  'unicos', (
    SELECT jsonb_agg(jsonb_build_array(t.relname, i.relname, pg_get_indexdef(x.indexrelid)) ORDER BY t.relname, i.relname)
      FROM pg_index x
      JOIN pg_class i ON i.oid = x.indexrelid
      JOIN pg_class t ON t.oid = x.indrelid
      JOIN pg_namespace ns ON ns.oid = t.relnamespace AND ns.nspname = 'public'
     WHERE x.indisunique AND NOT x.indisprimary),

  -- gatilhos: [tabela, nome, quando, eventos, função, ligado, recusa_com_erro]
  'gatilhos', (
    SELECT jsonb_agg(jsonb_build_array(
             tg.tgrelid::regclass::text, tg.tgname,
             CASE WHEN tg.tgtype & 2 <> 0 THEN 'BEFORE' WHEN tg.tgtype & 64 <> 0 THEN 'INSTEAD OF' ELSE 'AFTER' END,
             concat_ws(' ', CASE WHEN tg.tgtype & 4 <> 0 THEN 'INSERT' END, CASE WHEN tg.tgtype & 8 <> 0 THEN 'DELETE' END,
                            CASE WHEN tg.tgtype & 16 <> 0 THEN 'UPDATE' END, CASE WHEN tg.tgtype & 32 <> 0 THEN 'TRUNCATE' END),
             p.proname, tg.tgenabled <> 'D', p.prosrc ~* 'raise\s+exception') ORDER BY 1, 2)
      FROM pg_trigger tg
      JOIN pg_proc p ON p.oid = tg.tgfoid
      JOIN pg_class c ON c.oid = tg.tgrelid
      JOIN pg_namespace ns ON ns.oid = c.relnamespace AND ns.nspname = 'public'
     WHERE NOT tg.tgisinternal),

  -- funções do schema public: [nome, argumentos, retorno]
  'funcoes', (
    SELECT jsonb_agg(jsonb_build_array(p.proname, pg_get_function_identity_arguments(p.oid), pg_get_function_result(p.oid)) ORDER BY 1, 2)
      FROM pg_proc p JOIN pg_namespace ns ON ns.oid = p.pronamespace AND ns.nspname = 'public'
     WHERE NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = p.oid AND d.deptype = 'e')),

  'views', (
    SELECT jsonb_agg(c.relname || CASE c.relkind WHEN 'm' THEN ' (materializada)' ELSE '' END ORDER BY 1)
      FROM pg_class c JOIN pg_namespace ns ON ns.oid = c.relnamespace AND ns.nspname = 'public'
     WHERE c.relkind IN ('v', 'm')),

  'extensoes', (SELECT jsonb_agg(extname || ' ' || extversion ORDER BY 1) FROM pg_extension),

  -- migrations já aplicadas (ledger do runner)
  'migrations_aplicadas', (
    SELECT to_jsonb(count(*)) FROM delivery_tracking_schema_versions)
) AS mapa;
