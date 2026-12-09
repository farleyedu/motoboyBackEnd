# Correções do teste de ponta a ponta — 5 prompts

Origem: `docs/teste-e2e/prompt-correcao-v2.md` (investigação de 07/12/2026). Cada prompt abaixo é para uma sessão nova.

## Ordem

| Rodada | Em paralelo | Assunto |
|---|---|---|
| A | `prompt-1-cardapio-publico.md` + `prompt-2-caixa.md` | Link e WhatsApp do cardápio · Caixa e tempo limite |
| B | `prompt-3-retirada-e-mensagens.md` + `prompt-4-operacao.md` | Retirada, pronto e mensagens · Simulador, Modo Comando e Chat |
| C | `prompt-5-testes-e-fechamento.md` (sozinho) | Testes de tudo, compilação e o que faltou |

Comece a rodada B só depois que as duas sessões da A terminarem; o 5 só depois da B.

## Por que esta divisão

- Dentro de cada rodada, os dois prompts **não editam nenhum arquivo em comum**. Cada prompt traz a lista de áreas que são dele e a das que são do par.
- Entre rodadas pode haver arquivo em comum (por exemplo, o 3 mexe no cardápio do cliente depois que o 1 terminou); como rodam em sequência, não há conflito.
- Os prompts 1 a 4 **não escrevem testes nem rodam a suíte** e **não compilam a API** (dois `dotnet build` ao mesmo tempo na mesma pasta brigam por `obj/` e `bin/`). No painel podem rodar `npx tsc --noEmit`.
- Cada um dos 1 a 4 termina escrevendo `docs/teste-e2e/entregas/prompt-N.md` (arquivo só dele) com o que mudou, o que testar e o que ficou pendente. O 5 lê os quatro.

## Decisões que vão chegar para você

- Prompt 1: lojas sem número de WhatsApp que hoje usam o atalho do número de teste (remover o atalho?).
- Prompt 2: venda de balcão paga sem o dinheiro lançado (#210/#211 ou outras): acertar?
- Prompt 3: retiradas do cardápio aceitas sem pedido (o que fazer com elas) e se o cliente pode cancelar pedido que aguarda aceite.
- Prompt 4: onde colocar o botão "Encerrar expediente".
