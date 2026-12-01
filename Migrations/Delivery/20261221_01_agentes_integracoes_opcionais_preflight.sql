-- Executar antes da migracao para identificar restricoes reais do banco.
SELECT a.attname AS coluna, format_type(a.atttypid, a.atttypmod) AS tipo,
       a.attnotnull AS obrigatoria, pg_get_expr(d.adbin, d.adrelid) AS valor_default
FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
WHERE a.attrelid = 'agentes'::regclass AND a.attnum > 0 AND NOT a.attisdropped
ORDER BY a.attnum;
SELECT conname, pg_get_constraintdef(oid) AS definicao
FROM pg_constraint WHERE conrelid = 'agentes'::regclass;
SELECT indexrelid::regclass AS indice, pg_get_indexdef(indexrelid) AS definicao
FROM pg_index WHERE indrelid = 'agentes'::regclass;
SELECT e.enumlabel FROM pg_attribute a JOIN pg_enum e ON e.enumtypid = a.atttypid
WHERE a.attrelid = 'agentes'::regclass AND a.attname = 'funcao'
ORDER BY e.enumsortorder;
