-- So leitura. Tudo deve voltar TRUE.
SELECT to_regclass('compra_zippy') IS NOT NULL AS compra,
       to_regclass('compra_zippy_alerta') IS NOT NULL AS alerta,
       to_regclass('compra_zippy_mensagem') IS NOT NULL AS mensagem,
       to_regclass('ux_compra_zippy_loja') IS NOT NULL AS uma_loja_por_compra,
       to_regclass('ux_compra_zippy_demo_numero') IS NOT NULL AS uma_demonstracao_por_numero,
       EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270201_01_compras_zippy') AS versao;
-- Conferir antes de ligar: e-mail repetido em usuario (o codigo recusa, o banco pode nao recusar). Deve voltar zero linhas.
SELECT lower(email) AS email_repetido, COUNT(*) FROM usuario WHERE email IS NOT NULL GROUP BY 1 HAVING COUNT(*) > 1;
