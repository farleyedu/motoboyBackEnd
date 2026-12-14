# Correções do teste de ponta a ponta — 5 prompts

Origem: `docs/teste-e2e/prompt-correcao-v2.md` (investigação de 07/12/2026). Cada prompt abaixo é para uma sessão nova.

## Ordem

| Rodada | Em paralelo | Assunto |
|---|---|---|
| A | `prompt-1-cardapio-publico.md` + `prompt-2-caixa.md` | Link e WhatsApp do cardápio · Caixa e tempo limite |
| B | `prompt-3-retirada-e-mensagens.md` + `prompt-4-operacao.md` | Retirada, pronto e mensagens · Simulador, Modo Comando e Chat |
| C | `prompt-5-testes-e-fechamento.md` (sozinho) | Testes de tudo, compilação e o que faltou |

| D | `prompt-6-criar-loja.md` + `prompt-9-pedidos-e-atendimento.md` | Criar empresa/loja na Gestão (P1–P9, P11) · Pedidos, atendimento e clientes (P24, P27–P29, P31, P34, P35) |
| E | `prompt-7-prontidao-e-gestao.md` + `prompt-8-cardapio-e-horario.md` | Prontidão e visão da Gestão (P10, P12, P13, P18, P19, P21, P30, P33) · Cardápio, horário e CEP (P14–P17, P22, P32) |
| F | ~~`prompt-10-testes-e-fechamento-2.md`~~ | Interrompido em 09/12 nas suítes completas; o resto foi para o 11b |
| — | `prompt-11-seguranca-cliente.md` (depois do 5, sem o 1, 3 ou 8 rodando) | P36: o link do cardápio enviado pelo robô já identifica o cliente; digitar o telefone só manda o link |
| — | `prompt-11b-testes-segunda-leva.md` (sozinho, depois do 11) | Termina os testes da segunda leva (6–9) a partir do que o 10 fez: investiga as falhas novas, conserta regressões, limpa. Sem navegador |
| G | `prompt-12-reteste-final.md` (sozinho, depois do 11b) | Reteste no navegador de tudo que não passou; grava no relatório e no painel de testes |
| — | `prompt-13-painel-testes-na-gestao.md` (a qualquer momento, sem outra sessão na Gestão) | O painel de testes vira a tela `/apps/gestao/testes` |

| H | `prompt-14-retirada-vira-pedido.md` · `prompt-17-aceite-motoboy-simulador.md` · `prompt-18-encerrar-expediente.md` · `prompt-15-checkout-outro-aparelho.md` (em paralelo; arquivos de áreas diferentes) | Defeitos que sobraram do reteste de 09/12: retirada some (P37) · aceite do motoboy no Simulador (P20) · encerrar expediente (P45) · checkout não avança (P47) |
| I | `prompt-16-loja-sem-whatsapp.md` (depois do 15, pelo checkout/cardápio) + `prompt-19-gestao-acabamentos.md` (começa com 3 perguntas ao dono) | Loja sem WhatsApp (P44) · Gestão: aberta/fechada, pedidos, 404 e layout (P30) |
| J | `prompt-20-reteste-das-correcoes.md` (sozinho, depois de H e I publicados) | Reteste no navegador de tudo da H e da I; grava no relatório e no painel de testes |

Decisões já tomadas (09/12): P19 despacha sem remuneração, com aviso de onde configurar; P30 "Saúde da loja" na ficha da Gestão; P32 é de propósito, mas taxa fixa aparece desde o começo.

Comece a rodada B só depois que as duas sessões da A terminarem; o 5 só depois da B. A segunda leva (D, E, F) vem depois do 5, na mesma lógica. O P25 ficou com o prompt 3.

Situação em 09/12/2026: nenhum P foi corrigido ainda (conferido no código: API `628f966`, painel `479e780`).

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

## Correções do teste do Caixa (11/12/2026)

Origem: Gestão > Testes, módulo Caixa (31 defeitos). Cada prompt é para uma sessão nova.

| Rodada | Em paralelo | Assunto |
|---|---|---|
| H | `prompt-23-caixa-dinheiro-e-duplicidade.md` + `prompt-25-caixa-celular-e-layout.md` | Lançamento duplicado, valor diferente entre telas e fechamento (API e painel) · Botões cobertos no celular (só CSS e estrutura) |
| I | `prompt-24-caixa-valores-e-mensagens.md` (sozinho, depois do 23) | Validação de valores, resumo que diz o que não é verdade, mensagens e ações de correção que faltam |
