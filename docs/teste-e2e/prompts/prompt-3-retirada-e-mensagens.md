# Prompt 3 — Retirada pelo cardápio, "pronto" e mensagens ao cliente (P37, P38)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 4**, depois que os prompts 1 e 2 terminaram.

---

Corrija os problemas de retirada e de mensagens ao cliente da Zippy, achados num teste de ponta a ponta. A investigação completa está em `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\prompt-correcao-v2.md`, itens 1, 6.1 e 9 (partes de pronto, editar no quadro e cancelamento pelo cliente); leia antes. Leia também `docs/teste-e2e/entregas/prompt-1.md` (o prompt 1 mexeu no cardápio público antes de você).

**Repositórios:** API `C:\Users\farle\TI\Zippy\motoboyBackEnd` (ASP.NET + PostgreSQL) · painel e cardápio `C:\Users\farle\TI\Zippy\zippy-admin` (Next.js).

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 5. Não rode `dotnet build` (outra sessão trabalha na mesma pasta da API ao mesmo tempo). No painel pode rodar `npx tsc --noEmit`; não rode `next build`.
- Outra sessão (prompt 4: Simulador, Modo Comando, Chat) está editando ao mesmo tempo. **Não edite**: `Repository/PedidoQueueRepository.Oferta.cs`, `Repository/PedidoQueueRepository.cs`, `Service/OfertaRotaRules.cs`, as consultas de mapa/fila do Modo Comando, `zippy-admin/src/features/delivery/**` (exceto `operations/cardapioPedidosApi.ts`, que é seu), `zippy-admin/src/features/simulador/**`, `zippy-admin/src/features/chat/**`, `zippy-admin/src/app/context/ChatContext/**`, `zippygo-motoboy/**`. Pode **ler e importar** componentes de lá (por exemplo a bancada de edição do Chat), sem alterá-los. Se precisar mudar algo ali, anote na entrega.
- **Suas áreas:** `Service/CardapioPedidoWebService.cs`, `Repository/CardapioPedidoWebRepository.cs`, `DTOs/Cardapio/CardapioPedidoWebDtos.cs`, `Service/PedidoCoreService.cs`, `Service/OrderCoreRules.cs`, `Service/ManualOrderRules.cs`, `Repository/PedidoQueueRepository.ChatPedido.cs`, `Controllers/ChatPedidoV2Controller.cs`, `Repository/AtendimentoRepository.cs`, `Service/AtendenteConfirmacaoService.cs`, `Service/TrackingNoticeRules.cs`, `Service/CardapioPagamentoService.cs` (só se o cancelamento pedir), `zippy-admin/src/app/components/apps/cardapio/**` (acompanhamento do pedido e checkout), `zippy-admin/src/features/pedidos/**`, `zippy-admin/src/features/delivery/operations/cardapioPedidosApi.ts`.
- As linhas citadas são de 07/12/2026; confira antes de editar.
- Não faça commit nem publique. Banco da Render: só consultas de leitura, e só se tiver acesso.

## A. Retirada pelo cardápio web não vira pedido (P37)

**Causa.** `CardapioPedidoWebService.AceitarAsync` (~381-468): o pedido real só nasce dentro de `if (EhEntrega(pedido))` (~404). `MontarPedido` (~617) já monta `Modalidade = Retirada` e `ManualOrderRules.Validate` aceita retirada sem endereço.

**Atenção: só tirar o `if` cobra R$ 6 de taxa na retirada.** `PedidoCoreService.BuildAsync` (~283) chama `OrderCoreRules.Evaluate` sem olhar a modalidade; na retirada a distância é 0 e `ComputeFee` devolve a taxa fixa. O total do pedido ficaria acima do que o cliente viu.

**O que fazer**
- `BuildAsync`: retirada → taxa 0 e sem checagem de raio/zona (pedido mínimo continua). Confira a retirada criada pelo Chat (origem atendente) com a mesma regra.
- `AceitarAsync`: criar o pedido real também na retirada (mesmo `try/catch` com `DesfazerAceiteAsync`). Confirme que retirada não é autoatribuída a motoboy nem entra na fila de oferta.
- **Dados antigos (não altere sem eu pedir).** Rode (leitura) e me diga quantos e quais têm pagamento online aprovado:
  ```sql
  SELECT id, codigo, id_estabelecimento, aceito_em, total, pagamento_online, (id_intent_pago IS NOT NULL) AS pago
    FROM cardapio_pedido_publico
   WHERE status = 'aceito' AND id_pedido IS NULL AND lower(tipo_entrega) = 'retirada'
   ORDER BY aceito_em;
  ```
  Proponha: criar o pedido retroativo ou acertar à mão. Eu decido.
- **Pronto quando:** a retirada aceita aparece no quadro de Pedidos, no Caixa (a receber ou paga) e no faturamento, com total igual ao que o cliente viu. Confira por leitura onde o Caixa e o faturamento buscam esses pedidos.

## B. "Pronto para retirada" num botão só

`avisarProntoParaRetirada` (`cardapioPedidosApi.ts:82`) não é chamada por nenhuma tela. Em vez de botão solto: quando um pedido de **retirada** é marcado pronto (`POST api/v2/delivery/pedidos/{id}/pronto`, `PedidoQueueRepository.ChatPedido.cs` `MarcarProntoAsync`, grava `pronto_em`), a API envia ao cliente o aviso `ProntoRetiradaText` (o mesmo de `ProntoParaRetiradaAsync`), para qualquer origem com conversa. O envio não pode derrubar a marcação (falha de WhatsApp vira aviso, não erro) nem sair duas vezes num clique duplo.
- Quadro de Pedidos (`features/pedidos/v2/**`): botão "Marcar pronto" (hoje só em Chats > Agora) e situação "Pronto" quando `prontoEm` vier preenchido (`pedidosRules.ts:91` mostra "Na cozinha"). Se a leitura do quadro não trouxer `prontoEm` e a consulta for do prompt 4, anote.
- Cardápio do cliente: `ObterStatusAsync`/`AndamentoDaEntregaAsync` (~212-264) só olham o pedido real na entrega; para retirada, devolver e mostrar "Pronto para retirar" quando houver `pronto_em`.

## C. Itens em código na mensagem ao cliente (P38)

`AtendimentoRepository.GetPedidoVariablesAsync` (~303-333) põe a coluna legada `pedido.items` (JSON) em `{itens}` e `endereco_entrega` em `{endereco}`. Usado pela confirmação do atendente, respostas rápidas e avisos de rastreio.
- `{itens}` a partir de `pedido_item` (nome, quantidade, `adicionais` JSONB, `observacao`, ordem), no formato de `CardapioConfirmacaoRules.LinhaDoItem` ("1x X-Burger QA (+ Bacon extra)"), observação na linha seguinte. Sem linhas (pedido antigo/iFood): formatar o JSON legado; JSON inválido → omitir os itens, nunca mandar JSON cru.
- `{endereco}` na retirada: "Retirada no balcão" (hoje sai "Balcão"); se der, o modelo padrão dizer "Retirada" em vez de "📍 Endereço".
- `{loja}` usa `nome_fantasia`; o cardápio usa o nome público. Me diga se unifico.

## D. Envio de WhatsApp dentro da requisição (lentidão, INVESTIGAR)

`PedidoCoreService.CreateAsync` (~53-75) envia a confirmação por WhatsApp e tenta autoatribuir motoboy dentro da requisição; `AceitarAsync` também envia em linha. Coloque log com o tempo de cada etapa para medirmos na Render. Não tire o envio da requisição sem medir; anote a proposta.

## E. Editar pedido e cancelamento pelo cliente

- Editar pedido no quadro de Pedidos (hoje só em Chats > Histórico > Editar): reaproveite a bancada do Chat **sem alterá-la**; se ela não servir sem mudança, anote para o prompt 5.
- Cancelamento pelo cliente enquanto aguarda aceite: a API já permite (`PodeCancelar`, `CardapioPedidoWebService.cs:241`; a chamada existe em `checkout/pagamentoOnlineApi.ts:77`; o front recebe `podeCancelar` e não usa). **Pergunte se eu quero** antes de pôr o botão.

## Ao terminar

Escreva `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\entregas\prompt-3.md` com:
- Cada arquivo mudado e o que mudou.
- **O que o prompt 5 precisa testar**, em casos concretos (por exemplo: aceitar retirada cria pedido com taxa 0 e total igual ao do cliente; marcar pronto uma retirada envia o aviso uma vez; `{itens}` com adicional e observação), e os testes atuais que vão quebrar (`Tests/Unit/CardapioPedidoWebServiceTests.cs` ~208 e ~645 esperam `MarcarAceitoAsync(..., null)` na retirada).
- Pendências e decisões.
Depois me resuma em poucas linhas.
