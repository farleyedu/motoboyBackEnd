-- Verificacao somente leitura das lojas ZippyClick.
DO $$
BEGIN
    IF to_regclass('zippyclick_loja') IS NULL OR to_regclass('apps_assinatura_conta') IS NULL THEN
        RAISE EXCEPTION 'Tabelas das lojas ZippyClick ausentes';
    END IF;
    IF EXISTS (SELECT 1 FROM zippyclick_loja WHERE taxa_percentual <> 0) THEN
        RAISE EXCEPTION 'A taxa da Zippy deveria nascer em zero';
    END IF;
END $$;
