# Prompt 29: Caixa, o que o reteste do prompt 26 achou

Cole numa sessão nova, na pasta `motoboyBackEnd`. Os prompts 23 a 28 **já foram aplicados** (o 28 é `093f778` na API e
`1132342` no painel): não refaça o que eles corrigiram.

---

Corrija os três defeitos abaixo. Vieram do teste de 14/12/2026, como gerente, no painel com o `7999596` (antes do 28).
Para cada item: **veja se ainda acontece no código atual, confirme a causa, corrija na raiz e escreva o teste que teria
pego**. Não mascare na tela o que está errado na API, nem o contrário.

Repos: `motoboyBackEnd` (API .NET 8, `master`) e `zippy-admin` (painel, `main`). Trabalhe direto neles, sem branch.
Outras sessões editam os mesmos repos: **nunca** `git add -A`; adicione só o que você mexeu. A API é publicada no Render
pelo dono: avise quando o painel depender de publicação.

Antes de mexer: `zippy-admin/testes/TESTAR.md`, `docs/banco/BANCO.md` (se tocar em SQL) e `docs/PROMPT-DESEMPENHO.md`.

## Média

### 1. Com o caixa fechado, o gerente não consegue decidir a correção (`correcao-do-operador`)

Na Pão da Praça, com o caixa do dia fechado, o aviso "2 correções de caixa para decidir" aparece nas outras telas. O
botão **Abrir** leva ao Caixa, que mostra o resumo do expediente sem nenhum pedido. Dentro do Caixa o aviso some. Como a
loja estava fechada, também não dava para abrir um turno.

Causa lida no código: em `zippy-gestao/caixa/CaixaTela.tsx` (perto da linha 374), `faixaCorrecoes`
(`PedidosDeCorrecao`) só é desenhada no caminho do caixa **aberto** (`CaixaPdv`). Os retornos de dia fechado, sem caixa,
aguardando aprovação, outro dia e caixa atrasado não a incluem.

Esperado: o gerente vê e decide os pedidos em qualquer estado do Caixa, inclusive "Abrir de novo" e dia sem caixa.
Aprovar um pedido de caixa já fechado mostra a resposta da API na própria faixa; recusar tem de funcionar sempre. O
operador também vê o que pediu e a resposta quando o caixa já fechou. Confira se o texto do aviso ainda diz "din" depois
do 28.

## Baixa

### 2. Correção do fundo de troco não aparece em lugar nenhum (`corrigir-fundo`)

No Espetinho do Gaúcho, corrigi o fundo de R$ 100 para R$ 120. A janela diz "A abertura original continua na fita.
Entra uma linha de correção com a diferença", e o aviso confirma. Mas a lista de lançamentos passou a mostrar a
**abertura** com R$ 120, sem linha nova, e não há nada em "O que aconteceu" nem na linha do tempo do fechamento.

Causa lida no código: `GestaoLogica/Caixa/CaixaService.cs:776` pula `TipoCorrecaoFundo` na fita, e a abertura usa o
fundo **efetivo** (`:215` e `:773`). O registro existe (`gestao_caixa_fundo_ajustes`, devolvido em `CorrecoesFundo`), mas
o painel não o mostra; só o modo simulado cria a linha (`caixaAdaptador.ts:687`).

Esperado: abertura com o valor original, uma linha "Correção do fundo · R$ 100 → R$ 120" com quem, quando e motivo, e a
mesma informação na linha do tempo. **Cuidado:** não somar a diferença duas vezes na gaveta, no esperado nem nos totais.
Confira turno 2 em diante e mais de uma correção no mesmo turno.

### 3. Texto do botão "Entregue agora" sai da caixa (`venda-visual`)

No Balcão, em 1707×710 (e na captura de 1568×652), "Entregue agora / conclui na hora" quebra em três ou quatro linhas e
passa da borda do botão; "Retirada" e "Entrega" cabem. Pista: `CaixaPdv.tsx:877` e `pdv.module.css`. Confira também em
1366×768.

## Como testar

Painel `https://zippy-admin-one.vercel.app`. Item 1: loja **Pão da Praça**, com o super admin do dono; há dois pedidos
pendentes de 14/12 (um é desfazer R$ 11,00 do pedido #4903). Para criar outro, o operador
`operador.padaria@grupotriangulo.test` precisa do caixa aberto, entre 06:00 e 19:00; o dono faz o login dele (**não
digite senha**). Itens 2 e 3: loja **Espetinho do Gaúcho**. Não abra loja fechada, não mude configuração, não contrate
motoboy, não cadastre pessoa. Deixe o caixa fechado e aprovado no fim.

## Como terminar

1. Testes da API, `npm test`, `npm run build` e lint passam.
2. Reenvie os ids testados com `node scripts/enviar-resultado.mjs <arquivo.json>` (sem `ok_do_dono`).
3. Commit só dos seus arquivos e push.

Responda no fim com uma tabela: item, causa, o que mudou, como foi verificado (e o que ficou sem verificar).
