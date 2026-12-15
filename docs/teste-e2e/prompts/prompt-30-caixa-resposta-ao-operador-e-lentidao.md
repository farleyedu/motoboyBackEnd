# Prompt 30: Caixa, a resposta ao operador e a lentidão

Cole numa sessão nova, na pasta `motoboyBackEnd`. Os prompts 23 a 29 **já foram aplicados** (o 29 é `b901821` na API e
`3f821cb` no painel): não refaça o que eles corrigiram.

---

Corrija os dois pontos abaixo. Vieram do reteste de 15/12/2026 (painel `3f821cb`, API `b901821`). Para cada item:
**veja se ainda acontece no código atual, confirme a causa, corrija na raiz e escreva o teste que teria pego**. Não
mascare na tela o que está errado na API, nem o contrário.

Repos: `motoboyBackEnd` (API .NET 8, `master`) e `zippy-admin` (painel, `main`). Trabalhe direto neles, sem branch.
Outras sessões editam os mesmos repos: **nunca** `git add -A`; adicione só o que você mexeu. A API é publicada no Render
pelo dono: avise quando o painel depender de publicação.

Antes de mexer: `zippy-admin/testes/TESTAR.md`, `docs/banco/BANCO.md` (se tocar em SQL) e `docs/PROMPT-DESEMPENHO.md`.

## Baixa

### 1. O operador não vê a resposta do gerente à correção (`correcao-do-operador`)

Na Pão da Praça, o operador pediu duas correções em 14/12. Em 15/12 o gerente **recusou** uma, com motivo (o painel
avisou "Operador vai ver o motivo"). Depois disso, no perfil do operador, **nada** mostra a recusa nem o motivo: nem a
tela de abertura do caixa, nem o PDV com o caixa aberto, nem o resumo do caixa fechado.

Esperado: o operador vê, até ler, a resposta a cada pedido dele (aprovada ou recusada, quem decidiu, o motivo), em
qualquer estado do Caixa (sem caixa, aberto, fechado, aguardando aprovação). Depois de lida, some. Veja onde o painel
guarda a decisão (a API devolve o motivo ao operador?) e se existe algum lugar que já a mostra; use o mesmo padrão do
`AvisoDeAprovacao.tsx` e do `PedidosDeCorrecao.tsx`.

## Desempenho

### 2. Venda e fechamento levam de 10 a 20 segundos (`venda-dinheiro-troco`, `fechar-batendo`)

Como operador, no perfil da Padaria, nesta ordem de grandeza:

| Ação | Tempo observado |
|---|---|
| Finalizar uma venda de dinheiro com 1 item | cerca de 20 s ("Finalizando venda..." girando) |
| "Ver o resultado" da conferência no fechamento | cerca de 12 s |
| "Fechar caixa" | cerca de 8 a 10 s |

No prompt 26 o fechamento do gerente já tinha caído para perto de 9 s, e isso ainda é muito. Pode ser Render frio, mas
confirme: meça cada chamada (tempo da API por rota, número de idas ao banco, consultas em série dentro de uma mesma
requisição, `list_logs`/métricas do Render se o dono liberar) e ache o que domina. Procure: leituras repetidas do mesmo
dia, fuso e contas lidos em cada requisição, recálculo do dia inteiro a cada venda, `await` em série que poderia ser
paralelo, falta de índice nas tabelas `gestao_caixa_*`.

Meta: venda em até 3 s e cada passo do fechamento em até 3 s com a API quente. Se uma parte for só Render frio, diga
com a medida que prova e proponha o que fazer (sem mexer em plano nem em variáveis do Render).

## Como testar

Painel `https://zippy-admin-one.vercel.app`. Loja **Pão da Praça**, entre 06:00 e 19:00: o operador
`operador.padaria@grupotriangulo.test` (o dono faz o login dele, **não digite senha**) e o super admin do dono como
gerente. Há uma correção de suprimento (desfazer R$ 20,00 de 14/12) ainda pendente, que serve para o item 1: recuse
ou aprove e veja do lado do operador. A Padaria tem um 2º turno aberto de teste (fundo R$ 70); feche e aprove no fim.
Não abra loja fechada, não mude configuração, não contrate motoboy, não cadastre pessoa. Não comprometa o Espetinho do
Gaúcho (fecha às 18:00 e só abre depois).

## Como terminar

1. Testes da API, `npm test`, `npm run build` e lint passam.
2. Reenvie os ids testados com `node scripts/enviar-resultado.mjs <arquivo.json>` (sem `ok_do_dono`).
3. Commit só dos seus arquivos e push.

Responda no fim com uma tabela: item, causa, o que mudou, como foi verificado (e o que ficou sem verificar). No item 2
inclua as medidas de antes e depois.
