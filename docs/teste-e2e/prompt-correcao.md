# Prompt de correção — teste de ponta a ponta (07/12/2026)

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
- Cada item está marcado **CONFIRMADO** (visto na tela e a causa achada no código) ou **INVESTIGAR** (visto na tela, causa não provada). Nos de investigar, reproduza e prove a causa antes de mudar código.
- Escreva um teste que falhe antes de cada correção, quando der.
- As linhas citadas são de 07/12/2026; confira antes de editar.
- Não faça commit nem publique sem eu pedir.
- **Fora do escopo:** P36 (acesso aos dados do cliente pelo telefone). Não mexa.

## Parte 1 — fazer primeiro

### 1. Retirada pelo cardápio web não vira pedido (P37) — CONFIRMADO
- **Sintoma:** a loja aceita, o cliente vê "Pedido aceito / Em preparo", mas não surge pedido em Pedidos, Histórico, Caixa nem Chats, nem entra no faturamento.
- **Causa:** `Service/CardapioPedidoWebService.cs`, `AceitarAsync`: o pedido real só é criado dentro de `if (EhEntrega(pedido))`. `MontarPedido` já sabe montar `Modalidade = Retirada` (perto da linha 650).
- **Também falta:** `avisarProntoParaRetirada` (`zippy-admin/src/features/delivery/operations/cardapioPedidosApi.ts`) não é chamada por nenhuma tela; a API é `POST .../{id}/pronto-retirada`.
- **Pronto quando:** retirada aceita aparece no quadro, no Caixa (a receber ou paga) e no faturamento; há botão "pronto para retirada" e o cliente é avisado.
- **Atenção:** há retiradas já aceitas sem pedido no banco; diga quantas e proponha o que fazer, sem alterar dados por conta própria.

### 2. "Copiar link do cardápio" abre uma loja de demonstração (P43) — CONFIRMADO
- **Causa:** `zippy-admin/src/features/gestao/loja/LojaAbas.tsx` (~43) copia `/cardapio/<slug>`; `app/components/apps/cardapio/CardapioWeb.tsx` (~198) só trata como loja real se `isGuid(estabelecimentoId)`, senão mostra `mockData.ts` ("Predileta Paes").
- **Caminho:** a API pública já aceita `estabelecimentoSlug` (`Controllers/PublicCardapioController.cs`, `Service/CardapioPublicService.cs`). Resolver o slug no front; confira se todas as chamadas do cardápio (sessão do cliente, pedido, acompanhamento) aceitam slug ou precisam do GUID resolvido antes.
- **Pronto quando:** o link copiado abre a loja certa e rota pública nunca mostra dado de demonstração (slug inexistente = "cardápio não encontrado").

### 3. Loja sem WhatsApp manda o cliente para o número de outra loja (P44) — CONFIRMADO
- **Causa:** `Automation/Infra/SqlWabaPhoneRepository.cs`, `ObterDisplayPhoneParaServicoAsync` (~61-78): loja sem nenhum número cai em `ObterTesteUtilizavelAsync()`, o número de teste da Zippy. O comentário diz que vale para loja de teste, mas o código não verifica se a loja é de teste. O número de teste entrega as mensagens a uma única loja (hoje "Lanchonete QA"), então o cliente das outras nunca é confirmado.
- **Pronto quando:** o número de teste só é usado pela loja que de fato recebe as mensagens dele; sem canal, o cardápio avisa logo na entrada que não está recebendo pedido online, em vez de só no checkout. A tela já tem o aviso `semLink` em `CheckoutDialog.tsx`.
- **Decisão minha antes de mudar:** se alguma loja de teste depende hoje desse atalho, pergunte.

### 4. Erro "sem conexão" com a operação feita, e dinheiro fora do Caixa (P39, P23, P46) — CONFIRMADO
- **Sintoma:** em venda de retirada paga no balcão, após 10 s aparece "Sem conexão com o servidor", o pedido existe como "Pago", mas os R$ não entram na gaveta; o cupom continua montado, até depois de recarregar. Reproduzido 2 vezes (#210 e #211). Clicar de novo não duplicou e lançou o dinheiro; entregar o pedido também lança.
- **Causa:** `zippy-admin/src/utils/axios.ts` tem `timeout: 10000` e a API leva mais que isso. Em `Controllers/GestaoCaixaController.cs`, `Balcao`, o pedido é criado (`CreateBalcaoAsync`) e só depois o dinheiro é lançado (`RegistrarAdiantamentoDoBalcao(..., ct)`); quando o navegador desiste, o `ct` da requisição cancela o segundo passo.
- **Mesmo sintoma no Chat:** criar pedido mostra "Nao foi possivel conectar ao servidor." e o pedido é criado (#207). A bancada guarda chave de idempotência (`features/chat/clientes/bancada/pedido/dados.ts`), então reenviar sem mudar nada não deve duplicar; confirme.
- **Pronto quando:** pedido e lançamento são gravados juntos (ou o segundo não é cancelável pelo cliente); gravações têm tempo limite maior; ao não saber o resultado, a tela confere com a mesma chave e limpa o cupom se deu certo.
- **INVESTIGAR:** por que criar pedido e lançar venda levam de 10 a 25 s na Render (plano da hospedagem, consultas repetidas, avisos de WhatsApp dentro da requisição). Meça antes de mexer.
- **INVESTIGAR:** o mesmo padrão "grava em dois passos com `ct`" em outras rotas de dinheiro.

### 5. Resumo do Caixa não fecha (P40) — CONFIRMADO
- **Sintoma:** fundo 100 + entradas 101 mostradas = 201, mas gaveta 174. A gaveta está certa; o resumo é que conta duas vezes o pedido pago antes da entrega.
- **Causa:** `zippy-admin/src/features/zippy-gestao/caixa/CaixaPdv.tsx` (~916-917) recalcula `entradasDin`/`saidasDin` sem a regra `contaNaForma`. Use `entradasEmDinheiro` e `retiradasEDevolucoes` de `caixaModelo.ts`.
- **Mesma família, pela leitura do código:** a linha "Maquininha · confira no fechamento" (~930) só soma `tipo === 'venda'`, então ignora cartão/Pix pago antes da entrega (vi R$ 0,00 com venda no débito). Veja `somaDaForma`.
- **INVESTIGAR:** `resumoExpediente.ts` (~82) soma só `tipo === 'venda'`; confira o relatório de fechamento quando há pedido pago e ainda não entregue.
- **Pronto quando:** fundo + entradas − saídas = gaveta em todos os casos (pago antes, entregue depois, misto), com teste.

### 6. Simulador não consegue aceitar rota (P20) — CONFIRMADO
- **Causa:** `zippy-admin/src/features/delivery/operations/motoboyApi.ts` (`acceptOffer`) envia `/queue/offer/accept` sem corpo. Com ganhos na oferta, `Repository/PedidoQueueRepository.Oferta.cs` (~166) exige `expectedVersion` e responde `OFFER_EARNINGS_CHANGED`.
- **Correção:** o Simulador deve enviar `expectedOfferId`, `expectedVersion` e `acceptedPedidoIds`, como o app faz em `zippygo-motoboy` (`services/mobileApi.ts`, `acceptOffer`).
- **Depois:** teste o que ficou bloqueado (fluxos H4–H6, H8, F8): vagas, reordenar fila, concluir, transferir, travar.

### 6.1. Cliente recebe os itens em código (P38) — CONFIRMADO
- **Sintoma:** a confirmação de pedido criado pelo Chat chega assim: `[{"nome":"X-Burger QA","quantidade":1,"preco":27.00}]`.
- **Causa:** `Repository/AtendimentoRepository.cs` (~328) faz `values["itens"] = row.Items`, a coluna JSON crua (a consulta usa `p.items::text`). Quem renderiza: `Service/AtendenteConfirmacaoService.cs` (~62), modelo em `Service/TrackingNoticeRules.cs` (~45).
- **Pronto quando:** os itens saem como "1x X-Burger QA" (com adicionais e observação). Confira também `{endereco}`, preenchido do mesmo jeito (linha seguinte), e as respostas rápidas, que usam as mesmas variáveis.

## Parte 2 — depois

### 7. Modo Comando mostra estado errado (P41) — INVESTIGAR
- Filtros "Entrega 0 / Retirada 0 / No local 0" com 4 entregas em "Todas"; "Todos 4" com 2 na lista.
- Ao ofertar rota, o mapa diz "Em rota / chega em 2 min" com o pedido "Aguardando motoboy" e o motoboy "Sem contato"; não avisa antes de ofertar.
- Oferta expirada devolve pedido que estava Pronto para "Preparando" e diz "Recusado pelo motoboy".
- Caixa mostra "Na cozinha" para o pedido que o Chat mostra "Pronto".
- **Caminho:** `zippy-admin/src/features/delivery/components/command/`, `OrderPanels.tsx`; na API, a expiração de oferta em `Repository/PedidoQueueRepository.Oferta.cs` (que estado ela restaura).

### 8. Chat preso em "Carregando a conversa" (P42) — INVESTIGAR
- Com a conversa lembrada, recarregar deixa carregando sem fim (3 vezes, API de mensagens respondeu 200); trocar de conversa e voltar resolve. Antes de carregar aparece "Nenhuma mensagem ainda".
- **Caminho:** `zippy-admin/src/features/chat/clientes/ConversaClientes.tsx` e o estado da conversa selecionada que vem do armazenamento local.

### 9. Botões que faltam
- **Encerrar expediente — CONFIRMADO:** `closeDay` em `features/delivery/operations/operatorApi.ts` (API `pedidos/encerrar-expediente`) não é usada por nenhuma tela. Me pergunte onde colocar.
- **Cliente cancelar pedido aguardando aceite — INVESTIGAR:** `app/components/apps/cardapio/checkout/jornada.ts`, `canGoBackToCart`, não cobre o estado em que o pedido já chegou à loja. Pode ser regra de negócio: pergunte antes.
- **Editar pedido fora do Chat:** hoje só em Chats > Histórico > Editar. Falta no quadro de Pedidos e no Modo Comando.
- **Marcar pronto no quadro de Pedidos:** hoje só em Chats > Agora.

### 10. Outros do Caixa — INVESTIGAR
- Devolução não pergunta qual pedido, embora diga que ele será marcado como devolvido, e não abate "Vendido hoje".
- Entregador externo ("Saiu para entrega" com nome digitado) com dinheiro não aparece em Caixa > Motoboys para acerto.

## Ao terminar
Para cada item: o que era, o que mudou, como foi testado e o que ficou sem verificar.
