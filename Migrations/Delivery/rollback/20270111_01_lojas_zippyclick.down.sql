BEGIN;
-- Perde quais lojas estavam liberadas e em que conta cada assinatura nasceu. Vendas, contas conectadas e a loja que ja vendia nao dependem destas tabelas.
-- Volte antes o codigo anterior da API. Antes de rodar, guarde uma copia de apps_assinatura_conta se alguma loja trocou de conta com assinatura ativa.
DROP TABLE IF EXISTS apps_assinatura_conta;
DROP TABLE IF EXISTS zippyclick_loja;
DELETE FROM delivery_tracking_schema_versions WHERE version = '20270111_01_lojas_zippyclick';
COMMIT;
