-- Verificação da 20261220_01_agentes_um_por_usuario: só leitura. Cada linha deve ter ok = true.
SELECT 'nenhum usuario com dois agentes' AS item,
       NOT EXISTS (SELECT 1 FROM agentes WHERE usuarioid IS NOT NULL GROUP BY usuarioid HAVING COUNT(*) > 1) AS ok
UNION ALL SELECT 'indice unico criado', to_regclass('ux_agentes_usuarioid') IS NOT NULL
UNION ALL SELECT 'versão registrada', EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20261220_01_agentes_um_por_usuario');
