# Prompt de correção v2 — teste de ponta a ponta (07/12/2026)

Versão revisada de `prompt-correcao.md`, depois de uma investigação só de leitura no código (API `e531c67`, painel `4013453`).
Cada item diz a causa confirmada, **o detalhe que muda a correção** e o que ainda precisa ser provado.
Copie tudo abaixo da linha em uma sessão nova.

---

Corrija os problemas abaixo, achados num teste de ponta a ponta da Zippy (API na Render, painel na Vercel, loja de teste "Lanchonete QA").

**Repositórios**
- API (ASP.NET + PostgreSQL): `C:\Users\farle\TI\Zippy\motoboyBackEnd`
- Painel e cardápio web (Next.js): `C:\Users\farle\TI\Zippy\zippy-admin`
- App do motoboy: `C:\Users\farle\TI\Zippy\zippygo-motoboy`
- Detalhe do teste: `motoboyBackEnd\docs\teste-e2e\relatorio.md` (números P__ abaixo).

**Regras**
- Responda em português.
- **CONFIRMADO** = causa lida no código e batendo com o que se viu na tela. **INVESTIGAR** = há uma pista, mas a causa não foi provada: reproduza e prove antes de mudar código.
- Escreva um teste que falhe antes de cada correção, quando der. Testes de banco: PostgreSQL portátil em `obj/delivery-validation/postgres/bin` (ver memória "Testes de banco"; o disco C: tem pouco espaço).
- As linhas citadas são de 07/12/2026; confira antes de editar.
- Não faça commit nem publique sem eu pedir. Não altere dados da Render sem eu pedir: consultas só de leitura.
- **Fora do escopo:** P36 (acesso aos dados do cliente pelo telefone). Não mexa. Atenção: `Service/ClienteAcessoService.cs:25` usa o mesmo `ObterDisplayPhoneParaServicoAsync` do item 3; a correção do item 3 muda o que ele recebe. Confira que a identificação continua funcionando, mas não mude a regra dela.

## Parte 1 — fazer primeiro

### 1. Retirada pelo cardápio web não vira pedido (P37) — CONFIRMADO

**Causa.** `Service/CardapioPedidoWebService.cs`, `AceitarAsync` (~381-468): o pedido real só nasce dentro de `if (EhEntrega(pedido))` (~404). Na retirada o pré-pedido vai para `aceito` com `id_pedido = NULL`. `MontarPedido` (~617) já monta `Modalidade = Retirada`, e `ManualOrderRules.Validate` já aceita retirada sem endereço (grava "Balcão" na posição da loja).

**O detalhe que muda a correção: só tirar o `if` cobra taxa de entrega na retirada.**
`PedidoCoreService.BuildAsync` (~283) chama `OrderCoreRules.Evaluate` sem olhar a modalidade. Na retirada a coordenada é a da loja (distância 0) e `ComputeFee` devolve `TaxaEntregaFixa` (R$ 6 na Lanchonete QA). O total do pedido real ficaria R$ 6 acima do que o cliente viu (a cotação pública zera a taxa da retirada). O mesmo vale para retirada criada pelo Chat (origem atendente) se ela não mandar `TaxaEntrega = 0`: confira.

**O que fazer**
- API: em `BuildAsync`, quando a modalidade for retirada, taxa = 0 e sem checagem de raio/zona (pedido mínimo continua valendo). Teste unitário no `PedidoCoreService`/`OrderCoreRules`.
- API: em `AceitarAsync`, criar o pedido real também na retirada (mesmo `try/catch` com `DesfazerAceiteAsync`). Teste que falha hoje: aceitar retirada chama `_core.CreateAsync` com `Modalidade = retirada` e grava `id_pedido`.
  - Testes existentes que fixam o comportamento atual e vão precisar mudar: `Tests/Unit/CardapioPedidoWebServiceTests.cs` (~208, ~645: `MarcarAceitoAsync(..., null)` com retirada).
  - Confirme que `CreateAsync` não autoatribui motoboy a pedido de retirada (`TryAutoAssignAsync`) e que a retirada não entra na fila de oferta.
- Botão "pronto para retirada": `avisarProntoParaRetirada` (`zippy-admin/src/features/delivery/operations/cardapioPedidosApi.ts:82`) não é chamada por nenhuma tela. **Proposta melhor que um botão solto:** ligar ao "Marcar pronto" que já existe para o pedido real (`POST api/v2/delivery/pedidos/{id}/pronto`, `PedidoQueueRepository.ChatPedido.cs` `MarcarProntoAsync`, grava `pronto_em`). Quando um pedido de **retirada** é marcado pronto, a API envia o aviso `ProntoRetiradaText` (o mesmo de `ProntoParaRetiradaAsync`), para qualquer origem com conversa (cardápio, Chat, Caixa com telefone). Assim um único botão serve a todas as retiradas. Depois exponha esse "Marcar pronto" no quadro de Pedidos (ver item 9).
- Cardápio do cliente: `ObterStatusAsync`/`AndamentoDaEntregaAsync` (~248) só olha o pedido real na entrega. Para retirada, mostrar "Pronto para retirar" quando `pronto_em` estiver preenchido.

**Dados existentes (não altere sem eu pedir).** Conte e liste, só leitura, na Render:
```sql
SELECT id, codigo, id_estabelecimento, aceito_em, total, pagamento_online, (id_intent_pago IS NOT NULL) AS pago
  FROM cardapio_pedido_publico
 WHERE status = 'aceito' AND id_pedido IS NULL AND lower(tipo_entrega) = 'retirada'
 ORDER BY aceito_em;
```
O relatório fala de 1 aceito em 07/12. Me diga quantos há e quais têm pagamento online aprovado (dinheiro recebido sem pedido nem venda). Proponha: criar o pedido real retroativo (pela mesma `MontarPedido`, com a data original) ou marcar como "aceito sem pedido" e lançar à mão. Eu decido.

**Pronto quando:** retirada aceita aparece no quadro, no Caixa (a receber ou paga) e no faturamento, com total igual ao que o cliente viu; marcar pronto avisa o cliente e a tela do cliente mostra "pronto".

### 2. "Copiar link do cardápio" abre loja de demonstração (P43) — CONFIRMADO

**Causa.** `zippy-admin/src/features/gestao/loja/LojaAbas.tsx:43` copia `/cardapio/<slug>`. A página `src/app/cardapio/[estabelecimentoId]/page.tsx` repassa o texto para `CardapioWeb`; `CardapioWeb.tsx:198` e `storage.ts:351` (`useCardapioStorefront`) só carregam do servidor se `isGuid(...)`; senão usam o mock ("Predileta Paes").

**O detalhe que muda a correção.** A carga principal do cardápio é `GET /api/cardapio/{estabelecimentoId:guid}/publico` (`Controllers/PublicCardapioSnapshotController.cs:26`), que **só aceita GUID**. As rotas de `api/cardapio/web/*` aceitam `estabelecimentoSlug`, mas o resto do front (sacola, pedido pendente, histórico, sessão) usa o GUID como chave do `localStorage`. Por isso o caminho mais seguro é **resolver o slug uma vez, no servidor da página**, e seguir com o GUID:
- API: rota pública que resolve slug → id (por exemplo `GET api/cardapio/slug/{slug}` devolvendo só o id), com as mesmas barreiras do snapshot (Implantação/Bloqueado/sem módulo CARDAPIOWEB = 404), e com limite de taxa como as demais públicas.
- Front: em `src/app/cardapio/[estabelecimentoId]/page.tsx`, se o parâmetro não for GUID, resolver no servidor; achou → renderizar com o GUID (ou redirecionar para a URL com GUID, decida e diga); não achou → tela "Cardápio não encontrado".
- `CardapioWeb`/`useCardapioStorefront`: rota pública nunca cai no mock. O mock só pode existir em rota interna de demonstração.
- `src/app/cardapio/page.tsx` (sem id) também mostra o mock em rota pública: trate igual (não encontrado).
- Outros que montam o link: `features/cardapioweb/PublicarCardapioWeb.tsx:86` e `features/configuracoes/loja/LojaScreen.tsx:363` usam o GUID (ok). `features/experience/ClientJourney.tsx:402` é o site-pitch (fictício, não mexer).
- Pense em slug trocado depois de divulgado: o link antigo passa a dar "não encontrado". Diga se vale guardar slugs antigos (não implemente sem eu pedir).

**Pronto quando:** o link copiado abre a loja certa e envia pedido; slug inexistente mostra "Cardápio não encontrado"; nenhuma rota pública mostra dado de demonstração. Teste do resolvedor (API) e da página (front).

### 3. Loja sem WhatsApp manda o cliente para o número de outra loja (P44) — CONFIRMADO

**Causa.** `Automation/Infra/SqlWabaPhoneRepository.cs`, `ObterDisplayPhoneParaServicoAsync` (~61-79): loja sem nenhum canal cai em `_canais.ObterTesteUtilizavelAsync()` (~78), que devolve o número de teste principal **onde quer que ele esteja**. O webhook roteia cada número para **uma única loja** (`ObterIdEstabelecimentoPorPhoneNumberIdAsync` → `canal.IdEstabelecimento`), e `TentarConfirmarPorMensagemAsync` procura o código só na loja dona da conversa. Ou seja: esse atalho **nunca** funciona para outra loja; o cliente manda o código, a mensagem cai na loja dona do número e o pedido nunca é confirmado.
O caso legítimo (número de teste ligado à própria loja) já é coberto pelo ramo `deTeste` (~69-72). As lojas criadas no modo "central" recebem o canal movido para elas (`GestaoService.CriarWhatsappDaLojaAsync` → `_canalCentral.SalvarAsync(... destino)`), então também têm canal próprio.

**Decisão minha antes de mudar.** Rode (só leitura) e me mostre as lojas que hoje dependem do atalho:
```sql
SELECT e.id, e.nome_fantasia, e.situacao_comercial
  FROM estabelecimentos e
 WHERE NOT EXISTS (SELECT 1 FROM canal_whatsapp c WHERE c.id_estabelecimento = e.id AND c.status <> 'inativo')
   AND e.situacao_comercial IN ('implantacao', 'teste', 'ativo')
 ORDER BY e.situacao_comercial, e.nome_fantasia;
```
Se eu aprovar, remova o atalho (~74-78).

**O que fazer depois da minha decisão**
- Remover o fallback; ajustar `Tests/Unit/WabaPhoneAdaptadorTests.cs` (há testes de número de teste, ~84 e ~110; confira se algum fixa o atalho).
- Aviso logo na entrada: incluir no snapshot público (`CardapioContractService.ObterSnapshotPublicoAsync` / DTO `CardapioPublicoSnapshotDto`) um campo como `recebePedidoOnline` calculado pelo mesmo `ObterDisplayPhoneParaServicoAsync(loja, "cardapio_web")`. Se o snapshot tiver cache, esse campo não pode ficar velho por muito tempo. No `CardapioWeb`, sem canal: faixa "Esta loja não está recebendo pedidos online agora" e botão de finalizar desativado (o cardápio continua visível). O aviso `semLink` de `CheckoutDialog.tsx:906` fica como última barreira; a API já recusa com `CARDAPIO_SEM_WHATSAPP` (`CardapioPublicService.cs:424`).
- Considere também tratar como "sem canal" o canal em estado que não recebe (configurando, erro de webhook): veja o que `ObterParaServicoAsync` considera usável e diga se concorda.

**Pronto quando:** o número de teste só é oferecido pela loja que o possui; loja sem canal avisa na entrada e não deixa finalizar.

### 4. "Sem conexão" com a operação feita, e dinheiro fora do Caixa (P39, P23, P46) — CONFIRMADO

**Causa no Caixa.** `Controllers/GestaoCaixaController.cs`, `Balcao` (~183-218):
1. `ExigirNaoAtrasado`, `Hoje`, `CarregarDia` (com `ct`)
2. `pedidos.CreateBalcaoAsync(...)` (sem `ct`, transação própria no `PedidoQueueRepository`) → pedido já nasce "Pago"
3. `service.RegistrarAdiantamentoDoBalcao(..., ct)` (`GestaoLogica/Caixa/CaixaService.Antecipado.cs:85`, **outra** transação)
4. `CarregarDia` de novo (com `ct`)

O painel (`zippy-admin/src/utils/axios.ts`, `timeout: 10000`) desiste aos 10 s; a conexão fecha, o `RequestAborted` cancela o passo 3 e o pedido fica pago sem o dinheiro na gaveta. Repetir com a mesma chave funciona porque `CreateBalcaoAsync` devolve `JaExistia` e o passo 3 é idempotente (`jaTem` + chave do adiantamento). Compare com `ReceberAntecipado` no mesmo arquivo: lá a mudança do pedido e o lançamento estão **na mesma transação** (o modelo certo).

**O que fazer**
- API, mínimo: depois que o pedido existe, nada pode ser cancelado pelo cliente: passe `CancellationToken.None` ao passo 3 e à releitura final (ou ignore cancelamento a partir do passo 2).
- API, ideal: gravar pedido e adiantamento na mesma transação. Avalie o custo (o pedido nasce no `PedidoQueueRepository`, o livro no `CaixaService`); se for grande, fique no mínimo e diga.
- API, rede de segurança: uma conferência que acha pedido de balcão `Pago`, não concluído, sem acontecimento `adiantamento`/`venda` e lança o adiantamento (no carregamento do dia ou num trabalhador). Diga se #210/#211 ainda estão nessa situação (consulta só de leitura) antes de qualquer acerto.
- Painel: tempo limite maior para gravações (não para leituras). Ao estourar o tempo ou cair a rede **numa gravação com chave**, repetir sozinho com a mesma chave (1-2 vezes) antes de mostrar erro; se der certo, limpar o cupom e mostrar o resultado. Mensagem diferente para "o servidor demorou, conferindo" e "sem conexão".
- Painel, divisão de pagamento (`CaixaPdv.tsx` ~455-470): são três chamadas seguidas (`venderBalcao`, `concluirPedido`, `receber`), cada uma com 10 s. Aplique o mesmo tratamento a cada passo.
- Chat (P39): `features/chat/clientes/bancada/pedido/dados.ts` `useCriarPedido` guarda a tentativa no rascunho e `chaveDeIdempotencia` = tentativa + hash do conteúdo (`regrasDoPedido.ts:232`). **Confirmado:** reenviar sem mudar nada devolve o mesmo pedido. **Risco real:** depois do erro o atendente corrige qualquer coisa (endereço, item, troco) → hash novo → chave nova → **pedido duplicado**. Ao não saber o resultado, repetir sozinho com a mesma chave antes de liberar edição; se existir, limpar o rascunho e abrir o pedido criado.
- A API grava `OrigemRef = Idempotency-Key` e devolve `JaExistia`: confira com teste que a criação pelo Chat com a mesma chave não cria dois pedidos.

**INVESTIGAR: por que leva 10-25 s.** Meça antes de mexer (log com tempo por etapa, ou `Server-Timing`, na Render). Suspeitos achados na leitura:
- `PedidoCoreService.CreateAsync` (~53-75) envia a confirmação por WhatsApp **dentro da requisição** (`_confirmacaoAtendente.TrySendAsync`) e tenta autoatribuir motoboy. `CardapioPedidoWebService.AceitarAsync` também envia WhatsApp em linha.
- `Balcao` carrega o dia inteiro duas vezes (`CarregarDia` antes e depois).
- `ReceberAntecipado` consulta `information_schema` e `to_regclass` a cada recebimento; o repositório da fila faz checagens de esquema (`HasOfertaSchemaAsync`) por chamada.
- Plano da Render (instância que dorme / CPU) e distância API ↔ banco.
Se o envio de WhatsApp for o maior custo, proponha tirá-lo da requisição (fila/outbox já existe para eventos do pedido). Não mude sem medir.

**INVESTIGAR: o mesmo padrão em outras rotas de dinheiro.** Na leitura: `Acertar`, `CorrigirAcerto`, `Receber` (`CaixaService.Acertos.cs`), `RegistrarBaixa` (Estoque) e `ReceberAntecipado` usam uma transação só; `ComprasService.Registrar/Conferir` fazem uma gravação idempotente. O único "dois passos" achado foi o `Balcao`. Procure mais em controladores que chamam dois serviços seguidos (pedido + livro) e confirme.

**Pronto quando:** derrubar a conexão no meio da venda (teste com cancelamento do `ct` depois do pedido criado) não deixa pedido pago sem adiantamento; o Caixa e o Chat se recuperam sozinhos de um tempo esgotado sem duplicar.

### 5. Resumo do Caixa não fecha (P40) — CONFIRMADO

**Causa.** `zippy-admin/src/features/zippy-gestao/caixa/CaixaPdv.tsx`:
- ~916-917 `entradasDin`/`saidasDin` somam toda linha em dinheiro, sem `contaNaForma` (`caixaModelo.ts:281`). O pedido pago antes da entrega tem a linha `adiant` (destino gaveta) **e** depois a `venda` com destino `adiantamento`: entra duas vezes. Trocar por `entradasEmDinheiro` e `retiradasEDevolucoes` (`caixaModelo.ts:304-308`). Atenção: `entradasEmDinheiro` inclui suprimento; o resumo mostra "Entradas", então suprimento entra ali (fundo + entradas − saídas = gaveta). Se quiser separar suprimento numa linha própria, mantenha a conta fechando.
- ~930 "Maquininha · confira no fechamento" soma só `tipo === 'venda'` com destino `maquininha` ou sem destino. Pago antes da entrega no cartão/Pix: a linha `adiant` não é `venda` e a `venda` tem destino `adiantamento` → R$ 0,00. Use `somaDaForma` para `pix`, `deb`, `cre` (só maquininha física, `daMaquininha`). Mesma revisão na linha "iFood · recebível".
- `resumoExpediente.ts` (~82, relatório de fechamento): `entradas = venda em dinheiro com valor > 0`. Com pedido pago e ainda não entregue no fechamento, o dinheiro do `adiant` fica de fora (o relatório não fecha); com pedido entregue conta a `venda` com destino `adiantamento` (uma vez, ok), mas também conta venda com destino `outro`/pendência, que a gaveta não conta. Use a mesma regra (`naGaveta`) com os tipos `venda`, `adiant` e `corr`, e confira que fundo + entradas + suprimentos − sangrias − pagamentos − devoluções = esperado.

**Pronto quando:** fundo + entradas − saídas = gaveta em todos os casos (pago antes e entregue depois, pago antes e não entregue, venda direta, misto com cartão), com teste em `caixa.test.ts`/`resumoExpediente.test.ts`; maquininha mostra o cartão pago antes da entrega.

### 6. Simulador não consegue aceitar rota (P20) — CONFIRMADO

**Causa.** `zippy-admin/src/features/delivery/operations/motoboyApi.ts:84` `acceptOffer(token)` faz `POST /queue/offer/accept` sem corpo; `SimulatedRider.tsx:828` chama sem argumentos. `Repository/PedidoQueueRepository.Oferta.cs:166`: com ganhos na oferta exige `expectedVersion == currentVersion` → `OFFER_EARNINGS_CHANGED`. Como o despacho exige remuneração (P19), toda oferta tem ganhos e o Simulador nunca aceita.

**O que fazer**
- `motoboyApi.acceptOffer(token, expectedOfferId, expectedVersion, acceptedPedidoIds)` enviando o corpo como o app (`zippygo-motoboy/services/mobileApi.ts:437`). No `SimulatedRider`, pegar `queue.offer.offerId`, `queue.version` e os `pedidoId` das paradas (`contracts.ts:58`, `:69`).
- `rejectOffer` do Simulador também não envia `expectedOfferId` (o app envia): corrija junto.
- App: `zippygo-motoboy/hooks/useFetchPedidos.ts:88` expõe `acceptOffer` sem argumentos (falharia igual). Se não for usado, remova; se for, corrija.
- Depois, teste o que ficou bloqueado (H4–H6, H8, F8): vagas, reordenar fila, concluir, transferir, travar. Registre no relatório.

### 6.1. Cliente recebe os itens em código (P38) — CONFIRMADO

**Causa.** `Repository/AtendimentoRepository.cs`, `GetPedidoVariablesAsync` (~303-333): `values["itens"] = row.Items` (coluna legada `pedido.items`, JSON `[{"nome","quantidade","preco"}]`) e `values["endereco"] = row.EnderecoEntrega`. Usado por `AtendenteConfirmacaoService.cs:62`, `AtendimentoService.cs:62` (respostas rápidas) e `TrackingNoticeService.cs:137` (avisos de rastreio).

**O que fazer**
- Montar `{itens}` a partir de `pedido_item` (nome, quantidade, `adicionais` JSONB, `observacao`, ordem), uma linha por item no formato de `CardapioConfirmacaoRules.LinhaDoItem` ("1x X-Burger QA (+ Bacon extra)") e a observação na linha seguinte. Sem linhas em `pedido_item` (pedido antigo/iFood), ler o JSON legado e formatar igual; JSON inválido → texto cru nunca, melhor omitir.
- `{endereco}`: na retirada o valor gravado é "Balcão"; mostrar "Retirada no balcão" (e, se der, o template de confirmação dizer "Retirada" em vez de "📍 Endereço").
- `{loja}` aqui usa `nome_fantasia`; o cardápio usa o nome público (`NomeDaLojaAsync`). Diga se deve ser o mesmo (provavelmente sim).
- Teste em `AtendenteConfirmacaoServiceTests`/`TrackingNoticeTests` com item com adicional e observação, e com retirada.

## Parte 2 — depois

### 7. Modo Comando mostra estado errado (P41)

- **Filtros "Entrega 0 / Retirada 0 / No local 0" — CONFIRMADO.** `zippy-admin/src/features/delivery/hooks/useOrderFilters.ts` (~30 e ~116-126) usa `order.identidadeExterna?.orderType`, que só existe em pedido do iFood. Os pedidos próprios têm `modalidade` (`types.ts:46`, `mappers.ts:115`). Mapear `delivery` → DELIVERY, `retirada` → TAKEOUT para o filtro **e** para a contagem (hoje escolher "Entrega" esconde todos os pedidos próprios).
- **"Todos 4" com 2 na lista — provável, confirme.** As contagens de origem/modalidade usam `allOrders` (todas as fases); a lista aplica os grupos de fase ligados (finalizados desligados por padrão). Decida se o número deve seguir a lista ou dizer "4 no total".
- **"Pronto" vira "Preparando" — INVESTIGAR, com pista forte.** A expiração (`ExpireOffersAsync` → `RejectOfferCoreAsync` → `ReturnPedidoToPendingAsync`, `PedidoQueueRepository.cs:627`) volta o status para Pendente e **não toca em `pronto_em`**. Mas `etapaOperacional` (`operations/orderLifecycle.ts:60`) só põe no grupo "ready" pedido do iFood (`preparationState`); pedido próprio nunca aparece como pronto no Modo Comando, e o Caixa ("Na cozinha", `pedidos/v2/pedidosRules.ts:91`) também não lê `pronto_em`. Prove no banco que `pronto_em` continua preenchido depois da expiração; se sim, o defeito é de leitura: levar `prontoEm` ao mapa/Caixa e usar uma regra só de "pronto" (a mesma do Chat).
- **"Recusado pelo motoboy" na expiração — CONFIRMADO.** A expiração grava `stop_status = 'refused'` com motivo "Sem resposta do motoboy no prazo." e o painel (`mappers.ts:140`) escreve "Recusado pelo motoboy" para todo `refused`. Diferenciar expiração (por exemplo pelo motivo `OfertaRotaRules.MotivoSemResposta`, ou um tipo próprio) e escrever "Sem resposta no prazo".
- **"Em rota / chega em 2 min" com oferta pendente — INVESTIGAR.** Veja como `LifecycleInput` (`orderLifecycle.ts`, `routeStopStatus`) e o mapa tratam parada `assigned` com `offered_at` ainda não aceita; deveria ser "oferta enviada, aguardando o motoboy". Avisar antes de ofertar quando o motoboy está "Sem contato".

### 8. Chat preso em "Carregando a conversa" (P42) — INVESTIGAR

Pista: `ConversaClientes.tsx:511` considera carregando enquanto `String(aberta.id) !== ctx.conversaId`; o efeito em ~111-115 só copia `ctx.conversaId` para `chat.setActiveChatId` **quando `ctx.conversaId` muda**. Se, ao recarregar, o `ChatContext` (`src/app/context/ChatContext/index.tsx`) zerar ou trocar a conversa ativa depois desse efeito (lista chegando, loja ativa sendo definida), os dois ficam diferentes e nada os iguala de novo; trocar de conversa dispara o efeito e resolve, que é o sintoma. Reproduza, confirme e corrija a sincronização (não só a condição de "carregando"). O "Nenhuma mensagem ainda" antes de carregar é o mesmo estado intermediário: não mostrar vazio antes da primeira resposta.

### 9. Botões que faltam

- **Encerrar expediente — CONFIRMADO.** `closeDay` (`operatorApi.ts:269`, API `pedidos/encerrar-expediente`) não é usada. **Pergunte onde colocar** antes de fazer.
- **Cliente cancelar pedido aguardando aceite.** A API já permite: `PodeCancelar` (`CardapioPedidoWebService.cs:241`) inclui `AguardandoAceite`, e `CardapioPagamentoService.CancelarPeloClienteAsync` só recusa depois de `aceitando`. O front recebe `podeCancelar` (`checkout/jornada.ts:367`) mas **nenhuma tela usa**; a chamada existe em `checkout/pagamentoOnlineApi.ts:77`. É regra de negócio: **pergunte** antes de expor. Se eu aprovar, botão "Cancelar pedido" enquanto `podeCancelar`, com confirmação, e a loja vê o pedido sumir da fila de aceite.
- **Editar pedido fora do Chat.** Hoje só em Chats > Histórico > Editar. Falta no quadro de Pedidos e no Modo Comando (reaproveitar a mesma bancada/`updatePedido`).
- **Marcar pronto no quadro de Pedidos.** Hoje só em Chats > Agora. Reaproveitar `POST .../pedidos/{id}/pronto` (e, com o item 1, ele passa a avisar a retirada).

### 10. Outros do Caixa — INVESTIGAR

- **Devolução não pergunta o pedido** e não abate "Vendido hoje": `vendidoHoje` (`CaixaPdv.tsx:579`) soma só `tipo === 'venda'`; a devolução é `canc`. Veja se a devolução deve ser ligada a um pedido (e gerar o estorno da venda) ou se é só saída de dinheiro; o texto atual promete marcar o pedido como devolvido.
- **Entregador externo com dinheiro** não aparece em Caixa > Motoboys: `CaixaService.MotoboysDoDia` (`CaixaService.Acertos.cs:90`) agrupa por `MotoboyId` (inteiro); a saída manual com nome digitado não tem motoboy. Descubra onde esse dinheiro fica hoje (a receber? pendência?) e proponha como acertar (grupo "Entregadores externos" por nome, ou receber no Caixa).

## Ao terminar

Para cada item: o que era, o que mudou, como foi testado (com o teste que falhava antes) e o que ficou sem verificar. Liste as decisões que deixei para mim (dados de retirada sem pedido, lojas sem canal, encerrar expediente, cancelamento pelo cliente, slug antigo).
