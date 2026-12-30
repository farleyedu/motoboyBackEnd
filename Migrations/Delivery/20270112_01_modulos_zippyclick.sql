-- Modulos da loja ZippyClick (venda pela internet), no estilo da 20261203_01_modulo_mesas. Os valores sao criados SOZINHOS neste
-- arquivo: valor de enum recem-criado nao pode ser usado na mesma transacao. Nenhuma loja e nenhum pacote ganha modulo aqui; quem
-- liga e a Gestao, loja por loja. Idempotente. Rollback em rollback/20270112_01_modulos_zippyclick.down.sql.
ALTER TYPE modulo_enum ADD VALUE IF NOT EXISTS 'ZC_CHECKOUT';
ALTER TYPE modulo_enum ADD VALUE IF NOT EXISTS 'ZC_PAGINA';
ALTER TYPE modulo_enum ADD VALUE IF NOT EXISTS 'ZC_OFERTAS';
ALTER TYPE modulo_enum ADD VALUE IF NOT EXISTS 'ZC_DIVULGAR';
ALTER TYPE modulo_enum ADD VALUE IF NOT EXISTS 'ZC_ENTREGA';
ALTER TYPE modulo_enum ADD VALUE IF NOT EXISTS 'ZC_ASSINATURAS';
ALTER TYPE modulo_enum ADD VALUE IF NOT EXISTS 'ZC_CHAT';

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20270112_01_modulos_zippyclick')
ON CONFLICT (version) DO NOTHING;
