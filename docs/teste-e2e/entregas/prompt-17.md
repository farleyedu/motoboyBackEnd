# Prompt 17: aceite do motoboy no Simulador (P20 · H2)

Feito em 09/12/2026. Sem commit.

## Causa
O Simulador chamava `POST /api/v2/motoboys/me/session/queue/offer/accept` **sem corpo**. Quando a oferta tem ganhos
calculados, o servidor exige a versão da fila que o motoboy viu e responde 409 `OFFER_EARNINGS_CHANGED`
("Confira novamente os pedidos e os ganhos da oferta antes de aceitar"), sempre. O defeito era do painel; o servidor
está certo e não mudou.

**App real: não tem o mesmo defeito** (leitura do código, inclusive o publicado em `origin`): `src/ui/OfferPrompt.tsx`
envia `expectedOfferId` e `expectedVersion`. Sobrou em `hooks/useFetchPedidos.ts` um `acceptOffer` sem esses dados,
que nenhuma tela chama.

## O que mudou (`zippy-admin`)
- `motoboyApi.acceptOffer` envia a oferta e a versão, como o app. `SimulatedRider.tsx` passa o que está na tela.
- Segundo defeito, no modal "Nova rota recebida" do Simulador: com oferta pendente ele abria vazio e "Aceitar rota"
  não aceitava a oferta. Agora, se a rota ainda é oferta, o modal não é usado: a tela seleciona o motoboy, que mostra
  Aceitar/Recusar. O modal continua para reordenar rota já aceita.
- Teste novo `motoboyApi.offer.test.ts`. Na API, teste novo em `Tests/Integration/RiderWorkDatabaseTests.cs`
  (sem versão recusa; expirada 410; recusa devolve os pedidos; com a versão lida a entrega vai para "em rota").

## Testes (resultado real)
- API, PostgreSQL 18 temporário: ofertas, correções de entrega e encerramento **57/57**.
- Painel: `typecheck` ok; `eslint` das pastas tocadas sem erro (7 avisos de `<img>`/acessibilidade);
  Vitest de `delivery`, `simulador` e `store-operation`: ver `prompt-18.md`.

## Só o navegador prova (depois de publicar o painel)
H2 de ponta a ponta e depois H3–H8 e F8. Não abri o navegador.
