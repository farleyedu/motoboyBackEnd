# Reteste de 09/12 — passagem para quem for investigar e corrigir

Escrito durante o prompt 12 (`docs/teste-e2e/prompts/prompt-12-reteste-final.md`), que ainda **não terminou**. Este arquivo cobre só o que já foi feito até agora e é atualizado ao fim do reteste. A tabela completa e os números estão em `relatorio.md` (seção "Reteste de 09/12") e em `zippy-admin/testes/ponta-a-ponta/resultados.json`.

Quem testa **não corrige**. Quem lê isto: cada defeito abaixo traz o que foi visto na tela (fato), o que a leitura do código mostrou (marcado "código") e o que é só suspeita (marcado "suspeita"). Confirme antes de mudar.

## 1. Ambiente e versões

- Produção: painel `https://zippy-admin-one.vercel.app`, API `https://zippy-api.onrender.com`.
- Commits: API `motoboyBackEnd` `25af0c2` (master, publicado), painel `zippy-admin` `b3e806d` (main, publicado), app `zippygo-motoboy` `6731f08` (4 commits locais sem push; não entrou nos testes). **Não foi conferido** se Render e Vercel estão rodando esses commits.
- Loja de teste: **Lanchonete QA** (id `3e4edeb4-de6f-440a-b4cf-54866f19d354`), Uberlândia, em Teste até 22/12. Gerente: "Gerente QA". Produto "X-Burger QA" R$ 27 com adicional "Bacon extra" R$ 4. Cardápio web publicado, retirada ligada.
- Dois navegadores ao mesmo tempo: Gestão (super admin) no navegador embutido do app Claude; loja (Gerente QA) no Chrome do dono. Um navegador guarda uma sessão só; por isso são dois.
- Cliente de teste: o WhatsApp do próprio dono, **(34) 99148-0112**, que na loja aparece como conversa "Cliente Web QA". O dono autorizou esse número só para este teste. Cliente chegou pelo celular dele.
- Janela do Chrome estreita (cerca de 870 px de largura): vários layouts saem no modo estreito.

## 2. O que foi testado até agora

| Fluxo | Resultado | Onde está o detalhe |
| --- | --- | --- |
| M1 Situação da loja bate | ⚠️ | defeito P30 continua (Gestão não mostra aberta/fechada) |
| M2 Pedidos refletem | ⚠️ | só contagem |
| M3 Motoboy reflete | ⚠️ | melhorou; não conferido em rota |
| M4 Contagem do dia | ✅ | 8 / 8 / 8 batem |
| M5 Cliente e valores | ❌ | P30 continua |
| E6 Pedido web de retirada | ❌ | seção 3.1 |
| E9 Pronto para retirada | ⛔ (depende do E6) | seção 3.1 |
| Link do robô (P36, parte) | ❌ no computador | seção 3.2 (P47) |

## 3. O que corrigir

### 3.1 P37 — Retirada do cardápio web aceita, mas nunca vira pedido (E6) e não há como avisar "pronto" (E9)

**Visto (fato, 09/12 ~17:03–17:20):**
1. Cardápio público da Lanchonete QA, X-Burger na sacola, "Retirar na loja", dinheiro, R$ 27,00, enviado pelo celular do dono. Tela do celular: "Pedido enviado ao restaurante!", "Pagar na retirada", "Recebido pela loja".
2. Na loja (Chrome): o sino "1 pedido do cardápio aguardando aceite" mostrou a caixa "Aguardando aceite" com o card "Cliente · R$ 27,00 · 1x X-Burger QA · Retirada na loja · Dinheiro · (34) 99148-0112".
3. Clique em "Aceitar pedido": a tela mostrou "Pedido de Cliente aceito" e a caixa ficou vazia.
4. Depois do aceite o pedido **não aparece em**: Pedidos > Agora (todas as colunas em 0, mesmo recarregando), Pedidos > Histórico ("Nenhum pedido nesse período"), Caixa (a aba "A receber 1" é o #206 antigo de 07/12, R$ 37), Chats > "Cliente Web QA" (painel "Sem pedido aberto"; "Já pediu" só tem o de 07/12 R$ 37).
5. Mesmo comportamento do teste de 07/12 (`relatorio.md`, P37).

**Código (leitura, não executado):**
- `motoboyBackEnd/Service/CardapioPedidoWebService.cs`, `AceitarAsync` (linha ~350). O pedido real só nasce dentro de `if (EhEntrega(pedido)) { ... _core.CreateAsync(...) ... }` (linha ~373). Para retirada esse bloco não roda, `pedidoId` fica `null`, e `MarcarAceitoAsync(estabelecimentoId, id, null)` marca o pré-pedido (`cardapio_pedido_publico`) como `aceito` sem criar linha em `pedido`. O cliente é avisado do aceite (mensagem "AcceptedText").
- O comentário na linha ~618 diz "entrega vai para motoboy, retirada não": existe um `MontarPedido` com `Modalidade = Retirada` (linha ~619), então o núcleo sabe criar retirada. Só o `AceitarAsync` não chama para retirada. Suspeita: o `if (EhEntrega(...))` foi escrito antes de existir a modalidade Retirada no núcleo ou por engano. Também linha ~219 só trata entrega ao ler o pedido aceito.
- `ProntoParaRetiradaAsync` (linha ~479) e a rota `POST api/.../{id}/pronto-retirada` (`Controllers/CardapioPedidosWebController.cs`) **existem**; no painel há a função `avisarProntoParaRetirada` em `zippy-admin/src/features/delivery/operations/cardapioPedidosApi.ts:82`, mas nenhuma tela a chama (busca por `avisarProntoParaRetirada` só acha a definição). É por isso que não há botão (E9).

**Para corrigir (a decidir com o dono):** ou o aceite de retirada cria o pedido (modalidade Retirada, fora da fila de motoboy) e ele aparece em Pedidos/Caixa/Chats e ganha o botão "Pronto para retirada" que chama a rota existente; ou define-se outro lugar onde a retirada aceita vive. A regra de status está em `AGENTS.md` (§5) e `src/features/zippy-gestao/caixa/estadoDoPedido.ts`.

**Como provar depois de corrigir:** repetir os passos 1–4; esperar o pedido em Pedidos > Novos/Preparando como "Retirada"; marcar pronto e conferir o aviso no WhatsApp do número de teste; concluir e ver em Finalizados e no Caixa.

### 3.2 P47 (novo) — Checkout do computador não avança depois da confirmação por WhatsApp

**Visto (fato):**
1. Cliente monta o pedido no computador, informa o WhatsApp e toca "Receber link no WhatsApp". A tela mostra "Mandamos um link no seu WhatsApp" com abas Link e QR code.
2. O dono escaneou o QR code com o celular, que abriu o WhatsApp com a mensagem pronta "Olá! Quero receber o link do cardápio." (16:56); o robô respondeu às 16:57 com "Toque aqui para continuar seu pedido: https://zippy-admin-one.vercel.app/cardapio/<id>?c=<código>". Ele tocou: abriu o cardápio **no celular**.
3. O checkout do computador **continuou parado** na mesma tela por mais de um minuto; pelo painel de rede só apareceu uma requisição (OPTIONS do cardápio público), sem consulta repetida.
4. Recarregar o computador manteve a sacola (1 item), mas voltou a escolha de Retirar para Entrega e, no checkout, o campo de WhatsApp veio preenchido e **não confirmado**: pediu "Receber link" de novo.
5. O dono pensa que o checkout deveria atualizar sozinho depois da confirmação e acha sem sentido refazer o pedido no celular.

**Código (leitura):**
- `zippy-admin/src/app/components/apps/cardapio/checkout/useClienteAcesso.ts` guarda a sessão do cliente em `clienteSessionStorage` (por loja) e atualiza ao ouvir `storage` e `visibilitychange` (linhas ~43–81). Isso só funciona **no mesmo navegador/aparelho** (outra aba). Não há consulta ao servidor para saber se o link foi aberto em outro aparelho; o link é aberto no aparelho que tocou nele (aqui, o celular).
- Suspeita: o desenho assume que quem pede o link toca nele no mesmo aparelho. Pelo QR code (computador → celular) isso nunca é verdade, e a sacola (guardada no navegador do computador) não vai junto, então no celular o pedido recomeça.
- Também suspeito: o texto da tela promete "Sua sacola fica guardada", mas a sacola só existe no navegador de origem.

**Para corrigir (a decidir):** ao pedir o link, o computador consulta o servidor até a sessão ser confirmada e então recebe a sessão (e o telefone fica verificado); ou o QR code leva a sacola junto; ou o QR code/link deixa de ser oferecido no computador. Texto da tela deve combinar com o que acontece.

**Como provar depois:** repetir os passos 1–4 e esperar que o checkout do computador mostre "WhatsApp confirmado" sozinho, mantendo Retirar e a sacola, sem pedir o número de novo.

### 3.3 P30 / M5 — Gestão não mostra valor de pedido nem cliente

**Visto:** ficha da Lanchonete QA na Gestão (aba Resumo): "8 pedidos no teste", "8 pedidos na semana", cobranças da Zippy R$ 0. Nenhum valor de pedido, nenhum cliente. M1 também continua sem mostrar loja aberta/fechada; M2 só a contagem.

**Observado a favor:** a aba Motoboys agora lista "Nenhum motoboy vinculado (o simulado não conta)" e "SIMULADO · 2" (João Silva, Motoboy QA Um, 0 entregas na semana). Em 07/12 a Gestão dizia "Vinculados 0/10, nenhum motoboy".

**Decisão de produto que falta:** a Gestão deve mesmo mostrar valores e clientes dos pedidos de uma loja? (Pode ser uma escolha de privacidade.) Se sim, definir quais campos. Sem essa decisão não corrigir.

### 3.4 Observações menores

- `https://zippy-admin-one.vercel.app/apps/gestao/lojas` dá 404; a lista de lojas é `/apps/gestao/carteira`.
- Ficha da loja na Gestão em janela estreita (~555 px): botões ("Painel da loja", "Ativar", "Criar assinatura", "Dar extra", "Bloquear") ficam sobrepostos ao texto "Caminho da loja" que quebra letra por letra.
- Caixa de 07/12 continua aberto ("passou do fim do expediente há 36 h"). Bloqueia venda de balcão e a abertura do caixa de hoje. O teste não fecha caixa.
- Duas mensagens de 07/12 no WhatsApp do dono: "Recebemos seu pedido" e "não conseguiu aceitar... Motivo: Item em falta" (a recusa de teste de 07/12). Não são de hoje.

## 4. Estado que ficou no ambiente

- Lanchonete QA **aberta até 23:00** de 09/12 (aberta pelo teste).
- Um pedido de retirada web aceito (id do pré-pedido em `cardapio_pedido_publico`, status `aceito`, total R$ 27, sem `id_pedido`). O sistema avisou o cliente do aceite. Esse pedido "fantasma" serve para provar a correção do P37 (o aceite já foi feito; confira o que o banco tem).
- Cliente "Cliente Web QA" com sessão aberta no celular do dono.
- Nenhuma loja ou empresa nova criada; A2, A3, A4, A6 **não foram retestados** de propósito (criam dado real e mandam link por WhatsApp). Ficam ⚠️ até o dono dar um WhatsApp de teste.

## 5. Ainda não retestado (pendente do prompt 12)

F9 (encerrar expediente: botão; ver também o Caixa de 07/12 aberto), H2 (aceite do motoboy no Simulador, P20), E7 (loja sem WhatsApp; exige tirar o número, pedir confirmação ao dono), H4–H8, F8, E11, A2/A3/A4/A6, os ⚠️ das etapas B–D, e a volta rápida nos ✅. Os ⛔ que dependem do dono (G1–G4, L1–L9, E10/E12) seguem ⛔.

## 6. Como esta sessão registrou

- `zippy-admin/testes/ponta-a-ponta/resultados.json`: chaves M1–M5, E6 e E9 atualizadas (versão `b3e806d`, loja Lanchonete QA, sem prints; `ok_do_dono` intocado).
- `motoboyBackEnd/docs/teste-e2e/relatorio.md`: seção "Reteste de 09/12 (em andamento)".
- Este arquivo.
- Nenhum arquivo de código foi alterado e nada foi commitado.

## 7. Acréscimo (F9)

**P45 (F9) continua.** Visto: na loja, clicar em "Aberta até 23:00" abre um painel com "13 dias de teste", "Turno de entrega: 0 de 3" e só dois botões, "Fechar agora" e "Alterar horário". Não há "Encerrar expediente". Código: `closeDay` em `zippy-admin/src/features/delivery/operations/operatorApi.ts:269` não é chamado por nenhum arquivo (busca em `src`). Corrigir: expor o botão ou tirar do escopo (decisão do dono). O Caixa de 07/12 também ficou aberto por falta disso (ver 3.4), o que conecta os dois.

## 8. Acréscimo (H2, P20)

**H2 reproduzido, continua ❌.** Passo a passo: Pedidos > Novo pedido (Cliente QA Reteste, X-Burger QA, Av. Afonso Pena 400, dinheiro) vira o #212 (R$ 33,00 com taxa de R$ 6). 'Montar rota' > 'Enviar para João' coloca o #212 em 'Aguardando motoboy'. No Simulador (`/apps/delivery/simulador/motoboy`) o João recebe a oferta com Aceitar/Recusar. Aceitar (3 tentativas, também em `.../motoboy/detalhe?motoboy=28`, 'Aceitar rota') não aceita e mostra "Confira novamente os pedidos e os ganhos da oferta antes de aceitar."

Causa provável no código: o servidor devolve 409 `OFFER_EARNINGS_CHANGED` em `motoboyBackEnd/Repository/PedidoQueueRepository.Oferta.cs:165` quando a oferta tem `Earnings` e `expectedVersion != currentVersion`. O painel envia `queue.version` em `zippy-admin/src/features/delivery/simulator/RouteReceiveModal.tsx:244` (`acceptSimulatorRoute`, rota `simulator/motoboys/{id}/rota/aceitar`). Investigar de onde vem a versão enviada pelos detalhes do motoboy e se a versão da fila muda a cada leitura (ex.: a leitura da fila incrementa a versão). Nenhuma chamada de aceite apareceu na rede nas tentativas pela lista (o botão pode usar outro caminho).

**Estado deixado:** pedido #212 na Lanchonete QA, oferta ao João expira sozinha em 2 min e o pedido volta para a loja (Prontos/Aguardando). Esse pedido de teste fica aberto no Caixa. H3 a H8 e F8 dependem de aceite: seguem ⛔.

## 9. Acréscimo (E7, P44)

**E7 continua ❌.** Teste feito na "ZippyGo Restaurante" (id `97c5d396-a42c-47de-8f21-a38c3f79d118`), que está sem número conectado (Gestão > Lojas > Canais). Não mexi no WhatsApp da Lanchonete QA. Cardápio público `/cardapio/97c5d396-...`: mostra "Aberto para pedidos · Até 40 min"; item adicionado, Revisar sacola > Continuar abre "Finalizar pedido" pedindo o WhatsApp do cliente, sem aviso de loja sem WhatsApp. Parei antes de digitar telefone (enviaria mensagem real). Não foi conferido qual número o link/QR usa. Corrigir: sem canal conectado, bloquear na entrada do cardápio ("esta loja não recebe pedido online agora").

Sacola da ZippyGo Restaurante ficou com 1 item no navegador (só no aparelho, nada gravado no servidor).
