-- So leitura. Tudo deve voltar TRUE.
SELECT to_regclass('usuario_link_envio') IS NOT NULL AS envio,
       to_regclass('ix_usuario_link_envio_usuario') IS NOT NULL AS indice,
       EXISTS (SELECT 1 FROM delivery_tracking_schema_versions WHERE version = '20270202_01_link_de_senha') AS versao;
