-- Diagnóstico de desempenho do banco. SÓ LEITURA. Rode no DBeaver com Ctrl+Enter, clique na célula "diagnostico",
-- abra o painel de valor (F7) e salve como docs/banco/diagnostico-desempenho.json (não vai para o Git se tiver dado sensível).
-- Não traz linhas de tabelas: só nomes de tabelas, índices e contadores do próprio PostgreSQL.
-- "consultas_lentas" usa a extensão pg_stat_statements; se ela não estiver instalada, apague esse bloco.
SELECT jsonb_pretty(jsonb_build_object(
  'tabelas_mais_varridas_sem_indice', (
    SELECT jsonb_agg(t) FROM (
      SELECT relname AS tabela, seq_scan, seq_tup_read, idx_scan, n_live_tup AS linhas
        FROM pg_stat_user_tables
       WHERE seq_scan > 0 AND n_live_tup > 500
       ORDER BY seq_tup_read DESC LIMIT 20) t),
  'chaves_estrangeiras_sem_indice', (
    SELECT jsonb_agg(f) FROM (
      SELECT c.conrelid::regclass::text AS tabela, pg_get_constraintdef(c.oid) AS chave
        FROM pg_constraint c
       WHERE c.contype = 'f'
         AND NOT EXISTS (SELECT 1 FROM pg_index i WHERE i.indrelid = c.conrelid AND i.indkey[0] = c.conkey[1])
       ORDER BY 1) f),
  'indices_nunca_usados', (
    SELECT jsonb_agg(u) FROM (
      SELECT s.relname AS tabela, s.indexrelname AS indice, pg_size_pretty(pg_relation_size(s.indexrelid)) AS tamanho
        FROM pg_stat_user_indexes s JOIN pg_index i ON i.indexrelid = s.indexrelid
       WHERE s.idx_scan = 0 AND NOT i.indisunique
       ORDER BY pg_relation_size(s.indexrelid) DESC LIMIT 20) u),
  'conexoes_agora', (
    SELECT jsonb_object_agg(coalesce(state, 'outros'), n) FROM (
      SELECT state, count(*) AS n FROM pg_stat_activity WHERE datname = current_database() GROUP BY state) a),
  'consultas_lentas', (
    SELECT jsonb_agg(q) FROM (
      SELECT calls, round(mean_exec_time::numeric, 1) AS media_ms, round(total_exec_time::numeric) AS total_ms,
             rows, left(query, 600) AS consulta
        FROM pg_stat_statements
       WHERE dbid = (SELECT oid FROM pg_database WHERE datname = current_database())
       ORDER BY total_exec_time DESC LIMIT 25) q)
)) AS diagnostico;
