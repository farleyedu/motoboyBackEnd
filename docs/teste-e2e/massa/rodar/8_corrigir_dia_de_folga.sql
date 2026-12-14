-- =============================================================================
-- 8) CORRIGE O DIA DE FOLGA DA MASSA.
-- O script 2 gravou a folga como se dia_semana 0 fosse domingo. No app, 0 = SEGUNDA e 6 = domingo
-- (Acompanhamento/Dias/DiasOperacaoSql.cs). Resultado: Padaria e Marmitaria fechadas na segunda e abertas no
-- domingo; Bistrô fechado na terça em vez de segunda.
-- Só as 3 lojas de teste da massa. Grava direto (termina em COMMIT). Pode rodar de novo.
-- =============================================================================
ROLLBACK;
BEGIN;

CREATE TEMP TABLE massa_folga (codigo text, folga int, era int, abre time, fecha time) ON COMMIT DROP;
INSERT INTO massa_folga VALUES
 ('padaria',    6, 0, '06:00', '19:00'),
 ('marmitaria', 6, 0, '10:30', '14:30'),
 ('bistro',     0, 1, '18:00', '23:30');

-- o dia que estava fechado por engano volta a abrir
UPDATE estabelecimento_horario h
   SET fechado = FALSE, abre_as = f.abre, fecha_as = f.fecha
  FROM massa_folga f
 WHERE h.estabelecimento_id = md5('zippy-massa:loja:' || f.codigo)::uuid AND h.dia_semana = f.era;

-- a folga certa (mantém o horário gravado, só marca fechado)
UPDATE estabelecimento_horario h
   SET fechado = TRUE
  FROM massa_folga f
 WHERE h.estabelecimento_id = md5('zippy-massa:loja:' || f.codigo)::uuid AND h.dia_semana = f.folga;

-- conferência
SELECT f.codigo, h.dia_semana, h.fechado, h.abre_as, h.fecha_as
  FROM massa_folga f
  JOIN estabelecimento_horario h ON h.estabelecimento_id = md5('zippy-massa:loja:' || f.codigo)::uuid
 ORDER BY f.codigo, h.dia_semana;

COMMIT;
