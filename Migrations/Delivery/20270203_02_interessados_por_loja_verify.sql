-- Verificacao somente leitura das conversas de venda por loja.
DO $$
BEGIN
    IF to_regclass('atendimento_zippyclick_config') IS NULL THEN
        RAISE EXCEPTION 'Tabela atendimento_zippyclick_config ausente';
    END IF;
    IF (SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'atendimento_zippy_conversa'
         AND column_name IN ('id_estabelecimento', 'vende', 'email', 'demonstracao_codigo', 'encerrada_sozinha', 'espera_avisada_em', 'ultima_do_cliente_em')) <> 7 THEN
        RAISE EXCEPTION 'Colunas das conversas por loja ausentes';
    END IF;
END $$;
