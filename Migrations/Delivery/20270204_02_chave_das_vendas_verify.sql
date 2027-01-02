-- So leitura. Tudo deve voltar TRUE.
SELECT to_regclass('compra_zippy_chave') IS NOT NULL AS chave,
       EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270204_01_chave_das_vendas') AS versao;
