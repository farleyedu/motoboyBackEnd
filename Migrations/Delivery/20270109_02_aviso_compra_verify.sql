-- Verificacao somente leitura do aviso da compra.
DO $$
BEGIN
    IF to_regclass('aviso_compra_config') IS NULL OR to_regclass('aviso_compra_loja_parada') IS NULL OR to_regclass('aviso_compra_envio') IS NULL THEN
        RAISE EXCEPTION 'Tabelas do aviso da compra ausentes';
    END IF;
    IF (SELECT COUNT(*) FROM aviso_compra_config) <> 1 THEN
        RAISE EXCEPTION 'aviso_compra_config deveria ter uma linha';
    END IF;
END $$;
