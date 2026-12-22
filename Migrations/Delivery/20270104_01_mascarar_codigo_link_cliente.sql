-- Segurança (#109): o link de acesso do cliente leva um código de 43 caracteres (?c=…) que nunca deveria ser
-- gravado — ele só vai no link enviado ao WhatsApp. O corpo das mensagens foi gravado inteiro, então no painel um
-- atendente poderia abrir o cardápio e entrar como o cliente. A partir de agora o servidor grava e mostra o corpo
-- com o código oculto; esta migração limpa o que já estava gravado. Só mexe em mensagens cujo conteudo tem o
-- parâmetro c= com código longo; o resto do texto e do link fica igual.
BEGIN;

UPDATE mensagens
   SET conteudo = regexp_replace(conteudo, '([?&]c=)[A-Za-z0-9_-]{20,}', '\1oculto', 'g')
 WHERE conteudo ~ '[?&]c=[A-Za-z0-9_-]{20,}';

INSERT INTO delivery_tracking_schema_versions (version)
VALUES ('20270104_01_mascarar_codigo_link_cliente')
ON CONFLICT (version) DO NOTHING;

COMMIT;
