-- PROPOSTA (não roda sozinha): encerra as sessões do cardápio abertas pelo método antigo (telefone digitado + conversa
-- na última hora), que valiam 30 dias. Rodar uma vez, logo depois de publicar o link com código (20261229_01).
-- Efeito para o cliente: quem estava identificado no aparelho precisa tocar no link do WhatsApp de novo
-- (ou pedir um link novo no checkout). Pedidos, endereços e cadastro não mudam.
-- Troque o horário abaixo pelo momento da publicação (UTC): sessões criadas depois dele já são do método novo.
BEGIN;
SELECT COUNT(*) AS sessoes_que_serao_encerradas FROM cliente_sessoes WHERE created_at_utc < TIMESTAMPTZ '2026-12-10 00:00:00+00';
DELETE FROM cliente_sessoes WHERE created_at_utc < TIMESTAMPTZ '2026-12-10 00:00:00+00';
COMMIT;
