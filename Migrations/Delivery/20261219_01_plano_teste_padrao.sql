-- Plano de teste padrão (só da Gestão, sem preço) e a escolha de módulos de cada loja. Fica fora de pacotes_comerciais para
-- nunca aparecer como plano à venda. Não muda os módulos de nenhuma loja existente. Aditiva e idempotente.
-- Rollback em rollback/20261219_01_plano_teste_padrao.down.sql.
BEGIN;

CREATE TABLE IF NOT EXISTS plano_teste_padrao (
    id             boolean PRIMARY KEY DEFAULT TRUE CHECK (id),
    modulos_ativos modulo_enum[] NOT NULL,
    atualizado_em  timestamptz NOT NULL DEFAULT NOW(),
    atualizado_por int
);

INSERT INTO plano_teste_padrao (modulos_ativos)
VALUES (ARRAY['GERAL','PEDIDOS','MAPA','DELIVERY','REMUNERACAO','IMPRESSAO','MESAS','CARDAPIO','CARDAPIOWEB','WHATSAPP',
              'IFOOD','CLIENTES','FINANCEIRO']::modulo_enum[])
ON CONFLICT (id) DO NOTHING;

-- NULL: segue a fase (implantação e teste usam a lista do teste). 'sem': usa sempre os módulos do plano.
-- 'fixo': usa a lista do teste em qualquer fase, até a Gestão tirar.
ALTER TABLE estabelecimentos
    ADD COLUMN IF NOT EXISTS plano_teste_uso text CHECK (plano_teste_uso IN ('sem', 'fixo'));

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20261219_01_plano_teste_padrao')
ON CONFLICT (version) DO NOTHING;

COMMIT;
