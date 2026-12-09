# Prompt 7 — Prontidão da loja e o que a Gestão enxerga (P10, P12, P13, P18, P19, P21, P30, P33)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 8**, depois que os prompts 6 e 9 terminaram.

---

Corrija os problemas de prontidão ("Para operar") e de acompanhamento pela Gestão da Zippy, achados num teste de ponta a ponta. O detalhe de cada um está em `motoboyBackEnd/docs/teste-e2e/relatorio.md`; leia antes, e também `docs/teste-e2e/entregas/prompt-6.md` (mexeu na criação de loja pela Gestão).

**Repositórios** (raiz = `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`): API `motoboyBackEnd` · painel `zippy-admin`.

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 10. Não rode `dotnet build`. No painel pode rodar `npx tsc --noEmit`.
- Outra sessão (prompt 8: cardápio, horário e CEP) está editando ao mesmo tempo. **Não edite**: `zippy-admin/src/app/components/apps/cardapio/**`, `zippy-admin/src/app/(DashboardLayout)/apps/cardapio/**`, `zippy-admin/src/features/store-operation/**`, `Controllers/PublicCardapio*.cs`, os componentes de CEP/endereço do Novo pedido.
- **Suas áreas:** `Service/ProntidaoRegras.cs` e quem a chama, `Acompanhamento/**`, `Controllers/EstablishmentOperationController.cs`, `Controllers/SituacaoComercialController.cs`, `Service/MotoboyWorkService.cs` (só a regra do P19), `zippy-admin/src/features/gestao/**` (ficha, acompanhamento, carteira/lista de lojas, plataforma/iFood), `zippy-admin/src/features/configuracoes/delivery/**`, `configuracoes/operar/**`, `configuracoes/ifood/**`.
- As linhas citadas são de 09/12/2026; confira antes de editar.
- Não faça commit nem publique. Banco da Render: só leitura.

## A. Uma fonte só de prontidão (P18, P12, P10)

- **P18:** Gestão diz "faltam 2" (5 de 7, com "Pedido de teste") e a loja diz "falta 1". Depois de operar, a ficha ainda diz "nada é cobrado na implantação". Faça a Gestão e a loja lerem a mesma lista (`ProntidaoRegras`), com o percentual; itens só da Gestão (ex.: pedido de teste) aparecem marcados como tal. Texto da ficha muda com a fase.
- **P12:** cabeçalho "Cadastro 17%" com a página em 33% e depois 50%. Um cálculo só, atualizado ao salvar.
- **P10:** tela de Delivery mostra o indicador verde de zona de entrega com raio 0 e nenhuma zona, enquanto "Para operar" diz pendente. O indicador segue a regra da prontidão.

## B. Remuneração "recomendada" que bloqueia (P19) — DECIDIDO: despachar sem remuneração

"Para operar" lista a remuneração como recomendada e a tela de Remuneração diz que sem ela "só fica sem registro"; ao despachar, `MotoboyWorkService.cs:47` recusa: "Defina a remuneração padrão…".

**Decisão do dono:** a loja **pode despachar sem remuneração** (a entrega sai sem registro de ganho do motoboy), mas o lojista precisa ser **avisado de que dá para configurar** e de como fazer.
- API: sem plano de remuneração, o despacho/oferta segue com ganho vazio (não lança erro). Confira o efeito em tudo que lê o ganho: oferta ao motoboy (app e Simulador — com ganho vazio, o aceite não pode exigir `expectedVersion` de ganhos; veja `PedidoQueueRepository.Oferta.cs` ~166), acerto do motoboy no Caixa, fechamento do dia da Equipe, relatórios. Nada pode quebrar nem mostrar R$ 0,00 como se fosse um valor combinado: mostrar "sem remuneração definida".
- Avisos (curtos, com link para Configurações > Remuneração): no "Para operar" (item recomendado, não bloqueia); no momento de despachar/montar rota quando a loja não tem padrão ("Entrega sem remuneração definida · Definir agora"); no app/Simulador do motoboy, na oferta ("Ganho não informado pela loja"). Não repetir o aviso a cada pedido de forma irritante: uma faixa discreta por sessão basta.
- Textos da tela Remuneração e do "Para operar" batendo com essa regra.
- Atenção: o prompt 4 mexeu no aceite do Simulador (P20) e o `MotoboyWorkService`/oferta pode ter mudado; leia `entregas/prompt-4.md`.

## C. Item "WhatsApp recebendo mensagens" (P21)

Ao mover o número de teste para outra loja, o item (`ProntidaoRegras.cs:189`) vira ok na hora, usando um recebimento da loja anterior. Contar só recebimento depois da troca do canal para esta loja.

## D. "Quando o plano começar" (P13)

A lista diz "Sai Cardápio, Sai Pedidos…" para todos os módulos e assusta o lojista. Mostrar o que muda de fato (o que depende de contratar como "continua se contratar"), sem listar tudo como saída.

## E. Saúde da loja na Gestão (P30) — DECIDIDO: o agente da Zippy precisa saber exatamente como a loja está

Hoje a ficha mostra fase, fim do teste e quantidade de pedidos. Falta: loja aberta/fechada; estado dos pedidos do dia; valores; motoboys ("Vinculados 0/10, nenhum motoboy" com motoboy simulado ativo — simulado não conta como vinculado, mas aparece separado como "simulado"); coluna USO da lista de Lojas fica "—"; o pedido cancelado conta como pedido do teste; o calendário do teste diz "0/0, nenhum dia com horário" no dia 1 com horário cadastrado (P35).

**Objetivo do dono:** quem acompanha a loja pela Gestão precisa saber como ela está operando, se precisa de ajuda e que problemas estão se formando — **o necessário para argumentar com o cliente ou ajudá-lo, sem poluir a tela**.

**Não crie área nova: melhore o que já existe na ficha do Acompanhamento** (`zippy-admin/src/features/gestao/acompanhamento/fichas/**`):
- Aba **"Teste"** (`Implantacao.tsx`, `EmTeste`, ~480): grade de 15 dias (`@/ui/zippy/FaixaDeDias`), "Para virar cliente", andamento da implantação.
- Aba **"Como está"** da loja operando (`Operando.tsx`, `ComoEsta`): alerta com motivo, 4 semanas de dias, gráfico 7/30/90 dias, quando vende, o que vende, sinais vitais (`Vitais`, `operandoRegras.ts`).
- Componentes `Sinais`/`FalhasDaZippy` em `partes.tsx` e o resumo da loja da API (`Acompanhamento/Resumo/**`).

O que fazer:
1. **Filtro de período nos dias.** A grade e o gráfico devem ter um filtro simples: mês (seletor "dez/2026 ‹ ›") e os atalhos que já existem (7/30/90). Um filtro só para a aba inteira (grade, gráfico, quando vende, o que vende usam o mesmo período), não um por bloco. No teste, o padrão continua sendo os 15 dias do teste. Com mais de ~35 dias, a grade vira calendário por semana (linhas de 7), não uma fileira enorme. [Confirmar com o dono qual tela ele viu "mostrando tudo" se não for a grade/gráfico.]
2. **"Agora" no topo da aba, numa linha só** (chips pequenos, só o que importa): aberta/fechada (e "deveria estar aberta"), pedidos de hoje e valor, aguardando aceite, motoboys online, WhatsApp ok/caiu. Só mostra o chip em vermelho/amarelo quando há problema; o resto fica neutro.
3. **Precisa de ajuda / tendência:** encaixar nos `Sinais`/`Vitais` que já existem, não em blocos novos — pedido web parado aguardando aceite, cancelamentos acima do normal, erros recentes (WhatsApp, iFood), caixa de dia anterior aberto, dias sem pedido, fim do teste chegando sem uso. Cada sinal com uma frase do que fazer ou dizer ao cliente.
4. **Argumentos para o cliente** (pouco, mas útil): no teste, uma linha com o que a loja já fez com a Zippy ("10 pedidos, R$ 560 em 8 dias, melhor dia sáb"); mostra junto do "Mandar o link de pagamento".
5. A lista de Lojas ganha a mesma cor do pior sinal, para o agente achar rápido quem precisa de atenção.
- Regra: **nada de bloco novo que não responda "o que eu falo ou faço com esse cliente"**. Se um número não leva a uma ação, fica fora ou vai para o detalhe (passar o mouse).
- Os limites ("X min", "acima do normal") em constantes com nome.
- **Me mostre um esboço (print ou lista do que entra em cada aba) antes de implementar**; os números errados (USO, cancelado, calendário, vinculados) pode corrigir direto.

## F. iFood: conexões desfeitas como conectadas (P33)

Gestão > Plataforma diz "3 loja(s) conectadas · 2 com problema", e as "com problema" são conexões desfeitas, com "Conferir agora", "Desconectar" e "Entrega Zippy"; o alerta "iFood pede atenção" fica permanente. Na loja sem merchant, a tela iFood diz "Sem vínculo" com sete selos verdes. Separar desconectadas da contagem e do alerta; selos verdes só com vínculo.

## Ao terminar

Escreva `motoboyBackEnd/docs/teste-e2e/entregas/prompt-7.md` com cada arquivo mudado, **o que o prompt 10 precisa testar** em casos concretos (ex.: mesma contagem de prontidão na loja e na Gestão; raio 0 sem zona → indicador pendente; troca de canal → item WhatsApp pendente até a primeira mensagem nova; conexão desfeita fora do alerta) e as decisões tomadas. Depois me resuma em poucas linhas.
