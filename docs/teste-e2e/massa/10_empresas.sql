-- =============================================================================
-- MASSA DE LOJAS — 10_empresas.sql
-- Duas empresas, dois mundos (decisão do Farley, 09/12/2026):
--
--  * ZIPPY TESTE  — a empresa que já existe (hoje "ZippyGo LTDA", dona da ZippyGo Centro e da
--    ZippyGo Restaurante). Tudo dentro dela é TESTE: pode quebrar, mexer, ligar e desligar
--    integração. É o laboratório.
--  * GRUPO TRIÂNGULO — empresa nova, com nome normal. É a única com dados de "empresa real e
--    operando": as lojas por cenário, com histórico de anos (desde 2023), entram nela.
--
-- Idempotente: rodar de novo não duplica (empresa nova achada pelo CNPJ).
-- Por padrão termina em ROLLBACK (só mostra). Para gravar, troque o ROLLBACK final por COMMIT.
-- Dados fictícios: o CNPJ tem dígitos válidos mas é inventado; e-mail em domínio .test
-- (não entregável) e telefone sem uso (ver regra de telefones na massa).
-- =============================================================================
BEGIN;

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

-- Conferência
SELECT emp.id, emp.nome_fantasia, emp.razao_social, emp.cnpj, emp.data_criacao,
       (SELECT count(*) FROM estabelecimentos e WHERE e.id_empresa = emp.id) AS lojas
  FROM empresas emp
 WHERE emp.id = (SELECT id FROM massa_empresa_teste)
    OR regexp_replace(coalesce(emp.cnpj, ''), '\D', '', 'g') = '47158326000105';

ROLLBACK;   -- troque por COMMIT para gravar
