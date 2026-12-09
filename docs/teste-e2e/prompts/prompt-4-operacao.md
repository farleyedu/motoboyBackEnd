# Prompt 4 — Operação: Simulador, Modo Comando e Chat (P20, P41, P42, P39)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 3**, depois que os prompts 1 e 2 terminaram.

---

Corrija os problemas de operação da Zippy achados num teste de ponta a ponta. A investigação completa está em `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\prompt-correcao-v2.md`, itens 4 (parte do Chat), 6, 7, 8 e 9 (encerrar expediente, editar no Modo Comando); leia antes. Leia também `docs/teste-e2e/entregas/prompt-2.md`: o prompt 2 criou em `zippy-admin/src/utils/axios.ts` uma função de gravação com repetição pela mesma chave que você vai usar no Chat.

**Repositórios:** API `C:\Users\farle\TI\Zippy\motoboyBackEnd` · painel `C:\Users\farle\TI\Zippy\zippy-admin` · app do motoboy `C:\Users\farle\TI\Zippy\zippygo-motoboy`.

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 5. Não rode `dotnet build` (outra sessão trabalha na mesma pasta da API ao mesmo tempo). No painel pode rodar `npx tsc --noEmit`; não rode `next build`.
- Outra sessão (prompt 3: retirada, pronto, mensagens) está editando ao mesmo tempo. **Não edite**: `Service/CardapioPedidoWebService.cs`, `Repository/CardapioPedidoWebRepository.cs`, `DTOs/Cardapio/**`, `Service/PedidoCoreService.cs`, `Service/OrderCoreRules.cs`, `Service/ManualOrderRules.cs`, `Repository/PedidoQueueRepository.ChatPedido.cs`, `Controllers/ChatPedidoV2Controller.cs`, `Repository/AtendimentoRepository.cs`, `Service/AtendenteConfirmacaoService.cs`, `Service/TrackingNoticeRules.cs`, `zippy-admin/src/app/components/apps/cardapio/**`, `zippy-admin/src/features/pedidos/**`, `zippy-admin/src/features/delivery/operations/cardapioPedidosApi.ts`. Também não edite `utils/axios.ts` (só use). Se precisar mudar algo ali, anote na entrega.
- **Suas áreas:** `Repository/PedidoQueueRepository.Oferta.cs`, `Repository/PedidoQueueRepository.cs`, `Service/OfertaRotaRules.cs`, a consulta do estado do mapa/fila usada pelo Modo Comando, `zippy-admin/src/features/delivery/**` (menos `cardapioPedidosApi.ts`), `zippy-admin/src/features/simulador/**`, `zippy-admin/src/features/chat/**`, `zippy-admin/src/app/context/ChatContext/**`, `zippygo-motoboy/**`.
- As linhas citadas são de 07/12/2026; confira antes de editar.
- Não faça commit nem publique.

## A. Simulador não aceita rota (P20) — CONFIRMADO

`motoboyApi.ts:84` `acceptOffer(token)` envia sem corpo; `SimulatedRider.tsx:828` chama sem argumentos; `PedidoQueueRepository.Oferta.cs:166` exige `expectedVersion` quando a oferta tem ganhos (sempre, porque o despacho exige remuneração).
- Enviar `expectedOfferId`, `expectedVersion` e `acceptedPedidoIds`, como o app (`zippygo-motoboy/services/mobileApi.ts:437`), a partir de `queue.offer.offerId`, `queue.version` e das paradas da oferta.
- `rejectOffer` do Simulador: enviar `expectedOfferId` também.
- App: `zippygo-motoboy/hooks/useFetchPedidos.ts:88` tem `acceptOffer` sem argumentos; remova se não for usado, corrija se for.

## B. Modo Comando (P41)

- **Filtros de modalidade — CONFIRMADO.** `hooks/useOrderFilters.ts` (~30, ~116-126) usa `identidadeExterna?.orderType` (só iFood). Usar também `modalidade` do pedido próprio (`delivery` → DELIVERY, `retirada` → TAKEOUT) no filtro e na contagem.
- **"Todos 4" com 2 na lista.** As contagens usam todas as fases; a lista só as fases ligadas. Escolha uma regra coerente e explique.
- **"Pronto" vira "Preparando" — INVESTIGAR.** A expiração (`ExpireOffersAsync` → `RejectOfferCoreAsync` → `ReturnPedidoToPendingAsync`, `PedidoQueueRepository.cs:627`) não mexe em `pronto_em`; `etapaOperacional` (`operations/orderLifecycle.ts:60`) só reconhece "pronto" do iFood. Confirme no banco local ou por leitura que `pronto_em` sobrevive à expiração; se sim, levar `prontoEm` ao estado do mapa e ao `mappers.ts` e mostrar o pedido próprio no grupo "Prontos".
- **"Recusado pelo motoboy" na expiração — CONFIRMADO.** A expiração grava `refused` com o motivo `OfertaRotaRules.MotivoSemResposta`; `mappers.ts:140` escreve "Recusado pelo motoboy" para todo `refused`. Diferenciar e escrever "Sem resposta no prazo".
- **"Em rota / chega em 2 min" com oferta ainda não aceita — INVESTIGAR.** Veja `LifecycleInput`/`routeStopStatus` e o mapa para parada `assigned` com oferta pendente; deve aparecer "oferta enviada, aguardando o motoboy". Avisar antes de ofertar a motoboy "Sem contato".
- **Editar pedido no Modo Comando** (hoje só em Chats > Histórico > Editar): reaproveitar a bancada do Chat.

## C. Chat preso em "Carregando a conversa" (P42) — INVESTIGAR

`ConversaClientes.tsx:511` fica "carregando" enquanto `String(aberta.id) !== ctx.conversaId`; o efeito em ~111-115 só sincroniza com `chat.setActiveChatId` quando `ctx.conversaId` muda. Hipótese: ao recarregar, o `ChatContext` troca ou zera a conversa ativa depois desse efeito e nada iguala de novo (trocar de conversa resolve, como no teste). Reproduza (painel local), prove e corrija a sincronização. Não mostrar "Nenhuma mensagem ainda" antes da primeira resposta.

## D. Chat diz "não foi possível conectar" com o pedido criado (P39)

`features/chat/clientes/bancada/pedido/dados.ts` `useCriarPedido`: a chave é tentativa + hash do conteúdo (`regrasDoPedido.ts:232`). Reenviar igual não duplica; **corrigir qualquer coisa depois do erro gera chave nova e duplica**.
- Usar a função de gravação com repetição do prompt 2: em tempo esgotado, repetir com a mesma chave antes de liberar edição; existindo, limpar o rascunho e abrir o pedido criado.
- Enquanto o resultado é incerto, travar a edição do rascunho com aviso "conferindo se o pedido foi criado".

## D.1 Lentidão (só medir)

O repositório da fila faz checagem de esquema a cada chamada (`HasOfertaSchemaAsync` em `PedidoQueueRepository*`). Coloque log de tempo nas rotas de oferta/aceite e anote se a checagem pesa; não troque por cache sem medir. O prompt 2 mediu o Caixa e o prompt 3 a criação de pedido.

## E. Encerrar expediente

`closeDay` (`operations/operatorApi.ts:269`, API `pedidos/encerrar-expediente`) não é usada por nenhuma tela. **Pergunte onde colocar** antes de fazer. No Simulador, ficar online logo após ficar offline dá "O attemptId pertence a uma sessão já encerrada" até recarregar (P45): gere tentativa nova ao reconectar.

## Ao terminar

Escreva `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\entregas\prompt-4.md` com:
- Cada arquivo mudado e o que mudou.
- **O que o prompt 5 precisa testar**, em casos concretos (aceite do Simulador com ganhos; contagem e filtro de modalidade; pedido pronto que teve oferta expirada continua "Pronto"; expiração escrita como "sem resposta"; Chat recarregado abre a conversa lembrada; criação pelo Chat com tempo esgotado não duplica mesmo se o atendente editar depois).
- Os fluxos que ficaram para reteste no ambiente: H4–H6, H8, F8 (vagas, reordenar fila, concluir, transferir, travar).
- Pendências e decisões.
Depois me resuma em poucas linhas.
