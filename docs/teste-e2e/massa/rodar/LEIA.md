# Massa de teste: rodar nesta ordem

Faça um backup no Railway antes. No DBeaver, abra o arquivo, execute como script (Alt+X) e confira o resultado.
Todos vêm em modo de simulação (terminam em `ROLLBACK`). Gostou do resultado: troque o `ROLLBACK` do final por
`COMMIT` e rode de novo. Só passe para o próximo depois de gravar o anterior.

| Ordem | Arquivo | O que resolve |
|---|---|---|
| 1 | `1_apagar_lojas_antigas.sql` | Apaga as lojas antigas; ficam ZippyGo Centro e ZippyGo Restaurante. Para gravar, troque também `massa.gravar` para `'sim'` |
| 2 | `2_lojas_e_acessos.sql` | Empresa Grupo Triângulo, 23 lojas, usuários e permissões, assinaturas, horários, zonas, cardápio web |
| 3 | `3_cardapios_e_clientes.sql` | Cardápio e clientes das lojas (Empório fica vazio, é loja nova) |
| 4 | `4_motoboys_e_pedidos.sql` | Motoboys, 45 dias de pedidos e entregas, pedidos de hoje em andamento |
| 5 | `5_caixa_financeiro_estoque_mesas.sql` | Caixa, contas, estoque, equipe e mesas do Bistrô |

Os pedidos "de hoje" usam a hora em que o 4 for gravado. Grave o 4 e o 5 no mesmo dia.

## Senha

No 2, preencha `SET LOCAL massa.senha = '...'` só na hora de rodar. Vazia, os usuários ficam com senha pendente.
E-mails terminam em `@grupotriangulo.test` (ex.: `dono@`, `gerente.pizzaria@`, `caixa.pizzaria@`, `garcom.bistro@`).

## Situações para testar

| Loja | Situação |
|---|---|
| Espetinho | pagamento em atraso e caixa de anteontem aberto |
| Tapiocaria | bloqueada |
| Adega | caixa de ontem com R$ 12,50 de diferença; sem WhatsApp |
| Pizzaria | usuários com permissões limitadas |
| Bistrô | mesas (uma indisponível, uma aguardando limpeza) |
| Cantinas | duas unidades, mês retrasado fechado |
| Empório | recém-criada, sem plano nem cardápio |

## Fora dos scripts

- Contas de teste de WhatsApp, iFood e Mercado Pago se ligam pelo painel.
- Pedidos de iFood não são gerados.
