# Prompt 14 — Retirada do cardápio web vira pedido de verdade (P37 · E6 · E9)

Copie tudo abaixo da linha em uma sessão nova. Pode rodar **em paralelo com o 17 e o 18** (não editam os mesmos arquivos). Não rode junto com o 15 ou o 16 se eles mexerem em `CardapioPedidoWebService.cs`.

---

No reteste de 09/12/2026 (`docs/teste-e2e/entregas/reteste-09-12-handoff.md`, seção 3.1) a **retirada pelo cardápio web** continuou quebrada: o cliente pede "Retirar na loja", a loja aceita, o cliente é avisado, e o pedido **some**. Não aparece em Pedidos, Histórico, Caixa nem Chats. E não existe botão "Pronto para retirada". Corrija.

**Leia primeiro (só estes):** `docs/teste-e2e/entregas/reteste-09-12-handoff.md` seção 3.1, `docs/teste-e2e/relatorio.md` (P37 e o fluxo E6/E9), `AGENTS.md` do painel (§1 visual, §3 trabalho, §5 status de pedido).

## Regras

- Responda em português. API em `motoboyBackEnd` (branch master), painel em `zippy-admin` (branch main). **Commit e push só se eu pedir.** Outra IA pode estar mexendo na pasta: não descarte mudança que não é sua.
- Não leia o projeto inteiro. Use Grep/Glob e leia só o trecho.
- Não dispare WhatsApp real nem mexa em dado de produção sem eu confirmar. Para testar, use testes automáticos; navegador só se eu pedir.
- No painel, tela nova ou refeita segue o padrão de Configurações (`src/ui/zippy/`, CSS Modules, sem MUI). Botão de estado de pedido usa o que já existe no card de Pedidos.

## O que está errado (fato + código)

- Painel: cardápio da Lanchonete QA, X-Burger, retirada, dinheiro, R$ 27. A loja aceita pelo sino "aguardando aceite". Depois do aceite o pedido não está em Pedidos (todas as colunas 0), Histórico, Caixa nem Chats ("Sem pedido aberto").
- `Service/CardapioPedidoWebService.cs`, `AceitarAsync` (~350): o pedido real (`_core.CreateAsync`) só nasce dentro de `if (EhEntrega(pedido))` (~373). Para retirada o bloco não roda, `pedidoId` fica `null` e `MarcarAceitoAsync(..., null)` marca o pré-pedido (`cardapio_pedido_publico`) como `aceito` **sem criar linha em `pedido`**.
- `MontarPedido` (~619) já sabe montar `Modalidade = Retirada`. A linha ~219 só trata entrega ao ler o pedido aceito.
- `ProntoParaRetiradaAsync` (~479) e `POST api/.../{id}/pronto-retirada` (`Controllers/CardapioPedidosWebController.cs`) existem. No painel, `avisarProntoParaRetirada` (`src/features/delivery/operations/cardapioPedidosApi.ts:82`) **não tem chamador**.

## O que fazer

1. **Aceite de retirada cria o pedido** (modalidade Retirada, **fora da fila de motoboy**, sem taxa de entrega). Ele tem que aparecer em Pedidos (Novos/Preparando), no Caixa quando for pago e em Chats (painel do cliente). Cuidado para não mandar retirada para "Montar rota" nem para o despacho.
2. **Botão "Pronto para retirada"** no card do pedido de retirada em Pedidos, chamando a rota que já existe. Depois dele o pedido segue a regra de status de `estadoDoPedido.ts` (só `concluido` é entregue). O cliente recebe o aviso "pronto" pelo WhatsApp. Retirada concluída aparece em Finalizados e no Caixa.
3. **Ler o pedido aceito** (linha ~219 e o que mais só trata entrega): retirada também.
4. **Pedidos fantasma:** liste (só leitura) os pré-pedidos de retirada já `aceito` sem `id_pedido` e me diga quantos são e de quais lojas. **Pergunte antes** de criar os pedidos que faltam ou deixá-los como estão. Não rode nada que grave em produção sem minha resposta.
5. Escreva testes: aceite de retirada cria pedido de retirada; aceite de entrega continua igual; pronto-retirada muda o status; o card de retirada mostra o botão e o de entrega não.

## Como provar

Repetir E6 e E9 do `fluxos.md`: pedir retirada pelo cardápio, aceitar, ver o pedido em Pedidos como "Retirada", marcar pronto, conferir o aviso (teste automático ou, se eu autorizar, no WhatsApp de teste), concluir e ver em Finalizados e no Caixa.


## Testes: só o que você mexeu

Rode **somente** os testes da área que você tocou, nunca a suíte inteira. Na API: `dotnet test --filter "FullyQualifiedName~<nome da classe ou área>"` (e `dotnet build` uma vez no fim). No painel: `npm run typecheck`; lint só das pastas tocadas (`npx eslint <pastas>`); `npx vitest run <pastas tocadas>`; `npm run build` **uma vez**, no fim. A suíte inteira só se você mexeu em código compartilhado (`src/ui/`, `src/lib/`, `src/utils/`, tipos comuns). **Se um teste de outra área falhar** (há falhas antigas conhecidas na suíte com banco), não investigue nem conserte: anote o nome dele em `entregas/prompt-N.md` em "falhas que não são minhas" e siga. Teste lento ou travado: pare, anote qual e siga com os demais.

## Ao terminar

Grave `docs/teste-e2e/entregas/prompt-14.md` com: o que mudou (arquivos), testes que rodou e o resultado real, decisão que ficou comigo (pedidos fantasma) e o que só o navegador consegue provar. Veja "Testes: só o que você mexeu" acima (filtro `CardapioPedido`).
