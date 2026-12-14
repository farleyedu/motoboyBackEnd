-- =============================================================================
-- 7) CONTAS DE TESTE DO CAIXA NA PADARIA (Pão da Praça Padaria e Café).
-- Por quê: o formulário "Novo usuário" da Gestão não tem o módulo Caixa na lista de permissões, então operador de
-- caixa só nasce por aqui (igual às contas da Pizzaria no script 2). A Padaria abre das 06:00 às 19:00, a Pizzaria só às 18:00.
-- Rode depois do 2. Grava direto (termina em COMMIT). Pode rodar de novo: o que já existe não é recriado.
-- Senha: vazia = senha pendente; gere o link de primeiro acesso pela Gestão (Usuários) e abra no outro navegador.
-- Não salve o arquivo com a senha preenchida.
--
--   operador.padaria   Caixa: ver, lançar e fechar      → papel "operador de caixa"; o fechamento vai para o gerente
--   caixaver.padaria   Caixa: só ver                    → sem lançar, sem fechar
--   lanca.padaria      Financeiro: ver e criar          → gerente que não corrige (sem estorno nem ajuste)
--   semcaixa.padaria   Delivery: só ver                 → sem o módulo Caixa
-- O gerente da loja (gerente.padaria) já existe no script 2.
-- =============================================================================
ROLLBACK;
BEGIN;
SET LOCAL massa.senha = '';

CREATE TEMP TABLE massa_loja_alvo ON COMMIT DROP AS
SELECT e.id AS loja, e.id_empresa AS empresa
  FROM estabelecimentos e
 WHERE e.id = md5('zippy-massa:loja:padaria')::uuid;

DO $$
BEGIN
  IF (SELECT count(*) FROM massa_loja_alvo) <> 1 THEN
    RAISE EXCEPTION 'Padaria da massa não encontrada: rode o script 2 antes';
  END IF;
END $$;

CREATE TEMP TABLE massa_conta (email text, nome text, perm jsonb) ON COMMIT DROP;
INSERT INTO massa_conta VALUES
 ('operador.padaria@grupotriangulo.test','Operador de Caixa Padaria','{"Caixa":["visualizar","lancar","fechar"],"Delivery":["visualizar"]}'),
 ('caixaver.padaria@grupotriangulo.test','Caixa Só Vê Padaria','{"Caixa":["visualizar"]}'),
 ('lanca.padaria@grupotriangulo.test','Lança Sem Corrigir Padaria','{"Financeiro":["visualizar","criar"]}'),
 ('semcaixa.padaria@grupotriangulo.test','Sem Caixa Padaria','{"Delivery":["visualizar"]}');

INSERT INTO usuario (nome, email, senha, senha_pendente, is_super_admin, ultimo_estabelecimento_acessado, provider, created_at, updated_at)
SELECT c.nome, c.email,
       CASE WHEN current_setting('massa.senha') <> '' THEN crypt(current_setting('massa.senha'), gen_salt('bf', 11)) END,
       current_setting('massa.senha') = '', FALSE, (SELECT loja FROM massa_loja_alvo), 'local', now(), now()
  FROM massa_conta c
 WHERE NOT EXISTS (SELECT 1 FROM usuario x WHERE lower(x.email) = lower(c.email));

INSERT INTO usuario_empresas (id, id_usuario, id_empresa, tipo_acesso, status, data_convite, data_aprovacao, ativo, created_at, updated_at)
SELECT md5('zippy-massa:ue:' || c.email)::uuid, x.id, (SELECT empresa FROM massa_loja_alvo), 'colaborador', 'ativo', now(), now(), TRUE, now(), now()
  FROM massa_conta c JOIN usuario x ON lower(x.email) = lower(c.email)
ON CONFLICT DO NOTHING;

INSERT INTO usuario_estabelecimentos (id, id_usuario, id_estabelecimento, tipo_acesso, status, data_convite, data_aprovacao, permissoes_customizadas, ativo, created_at, updated_at)
SELECT md5('zippy-massa:ul:' || c.email || ':padaria')::uuid, x.id, (SELECT loja FROM massa_loja_alvo), 'atendente', 'ativo', now(), now(), c.perm, TRUE, now(), now()
  FROM massa_conta c JOIN usuario x ON lower(x.email) = lower(c.email)
ON CONFLICT DO NOTHING;

-- conferência: as 4 contas, a loja e as permissões gravadas
SELECT x.email, ue.tipo_acesso, ue.ativo, ue.permissoes_customizadas
  FROM massa_conta c
  JOIN usuario x ON lower(x.email) = lower(c.email)
  JOIN usuario_estabelecimentos ue ON ue.id_usuario = x.id AND ue.id_estabelecimento = (SELECT loja FROM massa_loja_alvo)
 ORDER BY x.email;

COMMIT;
