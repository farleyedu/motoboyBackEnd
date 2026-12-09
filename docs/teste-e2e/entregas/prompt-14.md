# Prompt 14: retirada do cardápio web vira pedido (P37 · E6 · E9)

Feito em 09/12/2026. Sem commit nos dois repositórios.

## O que mudou

**API (`motoboyBackEnd`)**
- `Service/CardapioPedidoWebService.cs`
  - `AceitarAsync`: o pedido real nasce também na retirada (antes só nascia dentro de `if (EhEntrega)`). `MontarPedido` já manda `Modalidade = retirada`. Se o núcleo recusar, o aceite é desfeito, como já acontecia na entrega.
  - `AndamentoDaEntregaAsync`: a retirada aceita também devolve o status do pedido real (`pendente`, `concluido`…). Só a entrega com motoboy ganha link de mapa.
  - `ProntoParaRetiradaAsync` agora devolve se a mensagem saiu. Novo `ProntoParaRetiradaDoPedidoAsync(loja, pedidoId)`: acha o pré-pedido pelo `id_pedido` e recusa pedido já concluído, cancelado ou encerrado.
- `Service/PedidoCoreService.cs`: retirada **nunca cobra taxa de entrega** (a taxa fixa da loja valeria até no ponto da própria loja) e não tenta autoatribuir motoboy.
- `Repository/CardapioPedidoWebRepository.cs` + interface: `ObterPorPedidoAsync` (só leitura, por `id_pedido`).
- `Controllers/CardapioPedidosWebController.cs`: nova rota `POST api/v2/delivery/cardapio-pedidos/pedido/{pedidoId}/pronto-retirada` (o card só conhece o número do pedido). A rota antiga por id do pré-pedido continua e agora devolve `clienteAvisado`.

**Painel (`zippy-admin`)**
- `src/features/pedidos/v2/ProntoRetirada.tsx` (novo): botão **"Pronto para retirada"** no card de Pedidos. Depois do clique o card mostra "Cliente avisado: pronto para retirada" (ou "aviso não enviado", quando o aviso está desligado ou não há conversa). Erro vai para a camada de avisos (`useAviso`).
- `pedidosRules.ts`: `podeAvisarPronto` mostra o botão só para retirada do cardápio web ainda não finalizada (iFood e balcão ficam de fora).
- `OrderDeck.tsx` / `OrderDeck.module.css`: liga o botão; classes novas `.pickupReady` e `.pickupDone`.
- `cardapioPedidosApi.ts`: `avisarProntoParaRetiradaDoPedido`.
- `cardapio/checkout/jornada.ts`: o cliente continua acompanhando a retirada até ela ser concluída, e a tela diz "Pedido retirado!" / "Retirado" (antes dizia "entregue").
- O status segue `estadoDoPedido.ts`: o aviso não muda o status. A retirada termina no botão **"Retirado"**, que já existia e conclui como retirada no balcão. Ela nunca passa por "Montar rota" nem pelo despacho, que já tinham trava para retirada.

## Testes (resultado real)
- `dotnet build`: ok.
- `dotnet test` filtrado em CardapioPedido*, PedidoCore* e CardapioPublicPedido: **147/147**. Os casos novos: aceite de retirada cria o pedido de retirada; entrega continua `delivery`; recusa do núcleo mantém a retirada esperando; pronto pelo número do pedido; pronto recusado em pedido encerrado; pedido fora do cardápio dá 404; retirada aceita mostra o andamento sem mapa; o núcleo não cobra taxa nem chama motoboy na retirada.
- Suíte de unidade inteira da API: 4111 passam, 1 falha **que não é deste trabalho** (`ModulosPorRotaTests`: `EnderecoController /api/endereco` sem módulo na tabela).
- Painel: `typecheck` ok; `lint` sem erro (só avisos antigos). Vitest de `src/features/pedidos/v2` (43) e `cardapio/checkout` (118): ok. Os testes de componente rodam sem navegador (renderização no servidor), então o clique em si não é testado. A suíte inteira só falha nos 3 testes de áudio × FFmpeg do Social, que não têm relação com isto.
- `npm run build`: ok (compilou, 116 páginas).

## Decisão que ficou com o dono: pedidos fantasma
Não deu para listar: não há credencial do banco de produção nesta máquina (o `appsettings` só tem `__DB_HOST__`). Consulta **só de leitura** para rodar no banco:

```sql
SELECT p.id_estabelecimento, e.nome_fantasia, COUNT(*) AS fantasmas, MIN(p.aceito_em) AS primeiro, MAX(p.aceito_em) AS ultimo
  FROM cardapio_pedido_publico p
  LEFT JOIN estabelecimento e ON e.id = p.id_estabelecimento
 WHERE p.status = 'aceito' AND p.id_pedido IS NULL AND p.tipo_entrega = 'retirada'
 GROUP BY p.id_estabelecimento, e.nome_fantasia
 ORDER BY fantasmas DESC;
```
(confira o nome da tabela/coluna da loja, `estabelecimento.nome_fantasia`, antes de rodar). Nada foi criado nem alterado. **Decisão do dono (09/12/2026): deixar como estão.** Os fantasmas antigos não viram pedido; só as retiradas aceitas daqui em diante.

## O que só o navegador prova
- E6/E9 de ponta a ponta: pedir retirada no cardápio, aceitar, ver em Pedidos > Novos/Preparando como Retirada, tocar "Pronto para retirada", conferir o WhatsApp de teste, tocar "Retirado", ver em Finalizados, no Caixa e no painel do cliente em Chats.
- A aparência do botão no card na largura real da coluna.

## Pendência menor (não corrigida)
Confirmar um rascunho de retirada (loja com "confirmar pedidos" ligado) recalcula o prazo com o tempo de **entrega**, não o de preparo (`PedidoQueueRepository.ConfirmPedidoAsync`). Isso vale também para o balcão.
