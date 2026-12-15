# Prompt 32: Caixa, estorno de sangria contando como devolução no painel

Cole numa sessão nova, na pasta `motoboyBackEnd`. Os prompts 23 a 31 **já foram aplicados** (o 31 é `dddf4cb` na API: a
linha de estorno leva `anula` com o tipo da linha desfeita). Não refaça o que eles corrigiram.

---

Corrija o ponto abaixo. Veio do reteste de 15/12/2026 (API `f563452`, já publicada). **Veja se ainda acontece no código
atual, confirme a causa, corrija na raiz e escreva o teste que teria pego.** Não mascare na tela o que está errado na
API, nem o contrário.

Repos: `motoboyBackEnd` (API .NET 8, `master`) e `zippy-admin` (painel, `main`). Trabalhe direto neles, sem branch.
Outras sessões editam os mesmos repos: **nunca** `git add -A`; adicione só o que você mexeu. A API é publicada no Render
pelo dono: avise quando o painel depender de publicação.

Antes de mexer: `zippy-admin/testes/TESTAR.md`, `docs/banco/BANCO.md` (se tocar em SQL) e `docs/PROMPT-DESEMPENHO.md`.

## Médio

### 1. O estorno de sangria aparece como "Devolução" e baixa o lucro do dia (`estorno-de-sangria`)

Na Pão da Praça, 15/12, o gerente desfez uma sangria de R$ 20,00 ("Estorno: teste QA desfaz sangria", 11:42). Na tela
do **Caixa fechado**, no bloco "Só para o gerente":

- **Resultado do caixa** mostra `Devoluções − R$ 20,00` e `Sobrou no caixa R$ 4,00`. Sem o estorno o dia mostrava
  `Devoluções R$ 0,00` e `Sobrou R$ 24,00`.
- **O que saiu do caixa** lista "1 saída em dinheiro: 11:42 · Estorno: teste QA desfaz sangria".

Dois erros de uma vez: um estorno **não é devolução a cliente** e não é saída. Desfazer uma sangria devolve o dinheiro
à gaveta; não pode baixar o resultado do dia nem aparecer como saída.

Esperado: o estorno (de sangria, suprimento, pagamento ou devolução) anula a linha que ele desfaz. Nem a linha original
nem o estorno entram em Devoluções, em "O que saiu do caixa" nem em "Sobrou no caixa"; o recibo (gaveta, esperado,
contado) continua batendo. Na fita, a linha desfeita aparece marcada e o estorno aponta para ela.

Pistas: `caixaModelo.ts` (`retiradasEDevolucoes`, `devolucoesEmDinheiro`, comentário "não desfaz outro movimento") já
tem uma regra para isso; veja se o painel lê o campo `anula` que o prompt 31 passou a gravar, ou se o bloco
"Só para o gerente" (`ResumoDoExpediente.tsx`, `resumoExpediente.ts`) soma por outro caminho. Olhe também o que a API
manda em `resumo` do dia (se a soma vem pronta de lá, corrija lá).

## Como testar

- Pão da Praça, perfil gerente (super admin Farley). O dia 15/12 já tem o estorno de R$ 20,00 descrito acima: use-o
  para conferir antes e depois.
- Repita com estorno de suprimento e de pagamento em dinheiro, e com um estorno feito num turno e visto no resumo do dia
  (3 turnos).
- Não abra loja fechada, não mexa em configuração, sem motoboy, sem cadastro de pessoa. Nunca mostre `ok_do_dono`.

## Como terminar

Testes (`npm test` no painel, testes de integração da API), `build` e `lint` passando. Reenvie o resultado de
`caixa/estorno-de-sangria` com `node scripts/enviar-resultado.mjs` (sem `ok_do_dono`). Commit só dos seus arquivos e
push. Responda com uma tabela: o que estava errado, onde, como ficou, e os números de antes e depois do dia 15/12.
