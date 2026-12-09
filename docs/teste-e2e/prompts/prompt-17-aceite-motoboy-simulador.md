# Prompt 17 — Motoboy não consegue aceitar a rota no Simulador (P20 · H2, destrava H3–H8 e F8)

Copie tudo abaixo da linha em uma sessão nova. Pode rodar **em paralelo com o 14, 15, 16 e 18**. É o mais importante para destravar o teste: sem aceite, entrega, rota e fechamento não se testam.

---

Nos testes de 07/12 e 09/12/2026 o **aceite da rota pelo motoboy no Simulador nunca funciona**, com motoboys e pedidos diferentes. O painel mostra "Confira novamente os pedidos e os ganhos da oferta antes de aceitar." e o motoboy fica em "Oferta de rota". Investigue a causa e corrija. Detalhe em `docs/teste-e2e/entregas/reteste-09-12-handoff.md`, seção 8.

## Regras

- Responda em português. API `motoboyBackEnd` (master), painel `zippy-admin` (main), app `zippygo-motoboy`. **Commit e push só se eu pedir.** Não descarte mudança de outra IA. Não leia o projeto inteiro (Grep/Glob, trechos).
- **O Simulador espelha o app do motoboy real.** Antes de mudar o servidor, confirme se o **app real** (`/api/v2/motoboys/me/session/...`) tem o mesmo defeito. Se tiver, é grave: me avise logo na primeira resposta.
- Não crie pedido nem mande oferta em produção sem eu pedir. Prove com teste automático (banco de teste, como descrito nas entregas anteriores).

## Fato (09/12)

Pedidos > Novo pedido (#212, R$ 33,00) > Montar rota > "Enviar para João" põe o #212 em "Aguardando motoboy". No Simulador o João recebe "Nova rota recebida, 1 pedido(s) aguardando resposta". Aceitar (3 tentativas, na lista e em `/apps/delivery/simulador/motoboy/detalhe?motoboy=28` > "Aceitar rota") mostra "Confira novamente os pedidos e os ganhos da oferta antes de aceitar.", mesmo recarregando.

## Pistas (código, leitura; não confirmadas)

- `Repository/PedidoQueueRepository.Oferta.cs:160-169`: o servidor lança 409 `OFFER_EARNINGS_CHANGED` com essa frase quando `before.Offer.Stops.Any(s => s.Earnings != null)` e `expectedVersion != currentVersion`. Também há `OFFER_CHANGED` e `OFFER_EXPIRED` logo abaixo.
- Painel: `src/features/delivery/simulator/RouteReceiveModal.tsx:244` chama `acceptSimulatorRoute(event.motoboyId, queue.version, orderedIds)` (`operatorApi.ts:217`, rota `POST .../simulator/motoboys/{id}/rota/aceitar`). A tela de detalhes e a lista do Simulador podem usar **outro caminho**; ache quem chama o aceite em cada tela (`Grep` "Aceitar rota" e "rota/aceitar").
- Hipóteses a testar: (a) a versão enviada vem de uma leitura antiga ou de um evento em tempo real em vez da fila atual; (b) `LockQueuesAsync` ou a montagem do snapshot muda/incrementa a versão a cada leitura, então nunca bate; (c) a oferta tem `Earnings` calculado só no servidor e a versão enviada é 0/nula; (d) o painel manda `pedidoIdsOrdenados` diferente do da oferta.
- Observação: na primeira rodada da sessão de teste a rede só mostrou OPTIONS de outras rotas; o filtro usado foi "accept" e a rota se chama `aceitar`, então **não é prova** de que o aceite não saiu. Capture a requisição `rota/aceitar` (corpo e resposta) antes de concluir.

## O que fazer

1. Reproduza com um **teste automático** na API: criar oferta com ganhos, ler a fila, aceitar com a versão lida. O teste tem que falhar hoje (se não falhar, o defeito está no painel).
2. Ache a causa e corrija no lugar certo (servidor ou painel), sem enfraquecer a proteção contra oferta mudada: se a oferta realmente mudou, o 409 continua certo.
3. Garanta que aceitar → pedido sai de "Aguardando motoboy" para "Na rua"/"Em rota" na loja, e o motoboy vai a "Em entrega" no Simulador e na Gestão. Recusar e a expiração de 2 minutos continuam devolvendo o pedido para a loja.
4. Testes: aceite com versão certa funciona; versão antiga dá 409; oferta expirada dá 410; recusa; e o caminho do app real.

## Como provar

No navegador: repetir H2 (criar pedido, montar rota, enviar para o João, aceitar no Simulador). Depois seguir H3–H8 e F8 do `fluxos.md` o quanto der (a sessão de reteste faz isso no prompt 20).


## Testes: só o que você mexeu

Rode **somente** os testes da área que você tocou, nunca a suíte inteira. Na API: `dotnet test --filter "FullyQualifiedName~<nome da classe ou área>"` (e `dotnet build` uma vez no fim). No painel: `npm run typecheck`; lint só das pastas tocadas (`npx eslint <pastas>`); `npx vitest run <pastas tocadas>`; `npm run build` **uma vez**, no fim. A suíte inteira só se você mexeu em código compartilhado (`src/ui/`, `src/lib/`, `src/utils/`, tipos comuns). **Se um teste de outra área falhar** (há falhas antigas conhecidas na suíte com banco), não investigue nem conserte: anote o nome dele em `entregas/prompt-N.md` em "falhas que não são minhas" e siga. Teste lento ou travado: pare, anote qual e siga com os demais.

## Ao terminar

Grave `docs/teste-e2e/entregas/prompt-17.md` (causa encontrada, onde estava, o que mudou, testes e resultado real, se o app real tinha o mesmo defeito, o que só o navegador prova). Veja "Testes: só o que você mexeu" acima (filtro de fila/oferta).
