# Prompt 34: Caixa, recarga pesada depois de fechar, barra do PDV no celular e chip do Débito

Cole numa sessão nova, na pasta `motoboyBackEnd`. Os prompts 23 a 33 **já foram aplicados** (o 30 cortou as idas ao banco da
venda e do fechamento; o 33 criou o extrato de vendas). Não refaça o que eles corrigiram.

---

Corrija os três pontos abaixo. Vieram do reteste de 15/12/2026 (API `c4891ef`, painel `c85a369`). Para cada item:
**veja se ainda acontece no código atual, confirme a causa, corrija na raiz e escreva o teste que teria pego**. Não
mascare na tela o que está errado na API, nem o contrário.

Repos: `motoboyBackEnd` (API .NET 8, `master`) e `zippy-admin` (painel, `main`). Trabalhe direto neles, sem branch.
Outras sessões editam os mesmos repos: **nunca** `git add -A`; adicione só o que você mexeu. A API é publicada no Render
pelo dono: avise quando o painel depender de publicação.

Antes de mexer: `zippy-admin/testes/TESTAR.md`, `docs/banco/BANCO.md` (se tocar em SQL) e `docs/PROMPT-DESEMPENHO.md`.

Contexto: depois do prompt 30 os tempos medidos como operador na Pão da Praça caíram. Venda em dinheiro de R$ 5: de ~20 s
para **3,5 s**. "Ver o resultado" da conferência: de ~12 s para **1,4 s**. Gravar o fechamento (`POST /fechar`): de 8–10 s
para **2,6 s**. O que sobra está no item 1.

## Baixa (desempenho)

### 1. Depois de fechar o caixa a tela recarrega tudo e só assenta em ~6 s (`fechar-batendo`)

Medido no navegador (Resource Timing), logo depois do clique em "Fechar caixa" como operador, 4º turno do dia 15/12:

| Chamada | Quantas | Tempo de cada |
|---|---|---|
| `POST /api/gestao/caixa/fechar` | 1 | 2,6 s |
| `GET /api/gestao/caixa/dias/{data}` dos **14 dias passados** (01/12 a 14/12) | 14 | 0,65 s a 2,8 s |
| `GET /api/gestao/caixa/operacao` | 3 | 0,6 s a 3,3 s |
| `GET /api/v2/delivery/pedidos/{id}` e `.../{id}/historico` de **cada pedido do dia** (#4928 a #4934) | ~13 | 2 s a 2,7 s |
| `a-receber`, `dias/{hoje}/motoboys`, `solicitacoes`, `solicitacoes/respostas`, `chamados/abertos`, `comercial/situacao`, `auth/me`, `configuracoes/.../operacao` | 1 cada | 0,4 s a 1,4 s |

Total: cerca de **30 chamadas**; a tela só assenta em ~6 s. O fechamento em si é rápido; o que pesa é o painel
**recarregar tudo** logo depois, inclusive dias que não mudaram.

Esperado: depois de fechar, recarregar só o que o fechamento muda (o dia de hoje e o estado do caixa). Perguntas que a
investigação deve responder, com medida antes e depois:

- Por que o painel busca os 14 dias passados após fechar? (histórico de fechamentos, comparativo da semana anterior,
  "último fechamento"?) Isso precisa ser recarregado? Se for necessário, dá para vir numa única rota (uma ida) ou ficar
  em cache e só invalidar o dia de hoje?
- Por que o detalhe e o histórico de **cada pedido** do dia são buscados? (resumo do expediente, pedidos em aberto,
  extrato?) Dá para a API devolver o que a tela precisa na rota do dia, sem N+1?
- `operacao` e `configuracoes/.../operacao` são chamadas 3 vezes na mesma carga: deduplicar.
- Veja o que os prompts 29 e 30 já fizeram ("gravar não relê o dia") e se este caminho ficou de fora.

Meta: depois de fechar, a tela assenta em **até 2 s** com a API aquecida, com no máximo uma chamada por recurso. O
mesmo vale para o resto do Caixa: confira se "abrir o caixa", "abrir de novo" e "aprovar o fechamento" têm o mesmo
padrão (recarga total) e corrija junto. Não mude plano nem variável do Render: se parte do tempo for partida fria,
prove com medida.

## Baixa (visual)

### 2. No celular a barra de ações do PDV fica por cima do campo de busca (`venda-visual`)

No perfil do operador, em janela estreita (cerca de 595 px de largura, o painel embutido do Claude; o mesmo vale para
celular), a barra de rodapé **Sangria · Suprimento · Pagar · Devolução · Extrato · Fechar caixa** fica **por cima** do
campo "Buscar produto ou código". Ao tocar na busca, quem recebe o toque é "Pagar" e abre "Pagar em dinheiro" sem querer
(fechei sem registrar nada). Dá para registrar um movimento de gaveta por engano.

Esperado: a busca e a barra de ações **não se sobrepõem** em nenhuma largura (320, 375, 414, 595, 768, 800×600 e
1366×768). A barra ocupa o seu espaço no fluxo (ou o conteúdo ganha o respiro da altura da barra), sem cobrir o campo,
a lista de produtos nem o botão "Ver venda". Alvos de toque de pelo menos 44 px e sem texto cortado. Veja
`CaixaPdv.tsx`, `caixa.module.css` e a barra inferior de navegação do celular (Pedidos · Caixa · Clientes · Ajuda), que
também ocupa o rodapé: as duas barras não podem se empilhar uma sobre a outra.

Teste: um teste de componente que renderiza o PDV com `window` estreita e confirma que a barra e a busca não se
sobrepõem (posição/`z-index`/`padding`), mais conferência no navegador nas larguras acima.

## Baixa (extrato)

### 3. O chip "Débito 1 · R$ 0,00" confunde (`extrato-filtros`)

No extrato de vendas de 15/12 (prompt 33), o chip mostra **"Débito 1 · R$ 0,00"**: conta uma venda e o valor é zero.
O motivo: o pedido #4932 (R$ 5,00, pago no débito) é "pago antes da entrega" e fica **fora da soma** do "Vendido". O
rodapé diz isso ("Fora deste total: pago antes da entrega R$ 5,00"), mas o chip não.

Duas dúvidas para a investigação:

- Um pedido de **Balcão** aparecer como "Pago antes da entrega" faz sentido? O #4932 foi uma venda de balcão (retirada
  paga, "Na cozinha"). Confira como o rótulo é decidido (`extratoModelo.ts`) e se a classificação está certa.
- Se a venda está fora do total por regra, o chip não deve contar a venda como se estivesse dentro.

Esperado: o chip e a soma contam a mesma coisa. Ou a venda entra (e o chip mostra R$ 5,00 e o "Vendido" a soma), ou
fica fora (e o chip mostra "0" ou uma marca clara, como "Débito 0 · R$ 0,00 · +1 fora do total"). Decida pela regra do
recibo e do fechamento: **a soma do extrato continua batendo com o "Vendido" do recibo** (R$ 29,00 no dia 15/12 antes do
4º turno; R$ 34,00 depois).

## Como testar

- Pão da Praça. O dia 15/12 tem 4 turnos fechados e aprovados (3º: fundo R$ 70, bateu; 4º: fundo R$ 50, 1 venda de R$ 5,
  cofre R$ 5). O operador é `operador.padaria@grupotriangulo.test`: **o dono entra com a senha, você não digita senha**.
  O gerente é o super admin Farley.
- Para medir o item 1, abra o 5º turno como gerente ("Abrir o caixa de novo"), venda R$ 5 como operador e feche, medindo
  com `performance.getEntriesByType('resource')` antes e depois (como na tabela acima).
- Não abra loja fechada, não mexa em configuração, sem motoboy, sem cadastro de pessoa, não comprometa o Espetinho do
  Gaúcho. Nunca mostre `ok_do_dono`.

## Como terminar

Testes (`npm test` no painel, testes de integração da API), `build` e `lint` passando. Reenvie os resultados dos ids
`caixa/fechar-batendo`, `caixa/venda-visual` e `caixa/extrato-filtros` com `node scripts/enviar-resultado.mjs` (sem
`ok_do_dono`). Commit só dos seus arquivos e push. Responda com uma tabela: o que estava errado, onde, como ficou, e a
tabela de chamadas **antes e depois** do item 1 (quantidade e tempo).
