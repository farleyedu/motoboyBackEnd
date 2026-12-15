# Prompt 33: Caixa, extrato de vendas do dia (para conferir e fechar)

Cole numa sessão nova, na pasta `motoboyBackEnd`. Os prompts 23 a 32 devem estar aplicados; confira com `git log` nos dois
repos antes de começar. Se o 32 (estorno no painel) ainda não entrou, não o refaça aqui.

---

## O problema

Hoje o Caixa não tem **um lugar que mostre tudo o que foi vendido no dia**. Quem fecha o caixa, ou o gerente que quer
saber "como foi o dia", só encontra:

- o **recibo** (vendas por forma de pagamento, totais);
- o gráfico de vendas por hora, "Números do dia" e "Por canal";
- a **fita** (hora, movimento, valor, saldo da gaveta: é o dinheiro, não o que foi vendido);
- a lista "Pedidos do dia" (`PedidosDoDia.tsx`), que existe **só com o caixa aberto**, serve para receber e entregar, e
  some depois do fechamento.

Falta uma lista **do que foi vendido**: cada venda com hora, itens, valor, forma de pagamento, e a **soma** conferindo
com o fechamento. Veio do dono, ao ver o resumo do dia da Pão da Praça: "eu quero bater o olho e ter uma lista do que
foi vendido, com a soma".

## O que construir

Um **Extrato do dia**, pensado para quem está fechando o caixa. Deve estar a um toque do resumo do dia, **com o caixa
aberto, durante o fechamento e depois de fechado**, e também para **dias passados** (histórico de fechamentos).
Gerente e operador veem (o operador só do que a permissão dele já enxerga).

**Uma linha por venda** (pedido), mais nova em cima ou em ordem de hora (escolha e deixe o toque para inverter):

- hora, número do pedido e canal (balcão, entrega, retirada, iFood, app);
- os itens, resumidos ("2× pão de queijo, 1× café") e, ao tocar, o detalhe completo (itens, adicionais, descontos,
  taxa, troco, quem lançou, em que turno);
- **forma de pagamento** (dinheiro, Pix, débito, crédito, dividido com as partes, iFood) e valor;
- situação: recebido, a receber, devolvido, cancelado; a venda devolvida aparece riscada com o valor da devolução.

**Soma sempre visível** (rodapé fixo, ou cabeçalho fixo): total vendido, quantidade de vendas, ticket médio, e o total
**por forma de pagamento**, no mesmo vocabulário do recibo. **A soma tem que bater, centavo a centavo, com o "Vendido"
do recibo e com o que o fechamento usa.** Se houver diferença (pedido a receber, devolução, venda em outro turno),
mostre a conta dela em vez de esconder.

**Filtros que ajudam a fechar** (chips grandes, um toque): turno (1º, 2º, 3º, todos), forma de pagamento, "a receber",
"devolvidas". Busca por número do pedido, cliente ou item. O filtro muda a lista **e a soma**, e a soma diz o filtro
("Pix · 3 vendas · R$ 13,00").

**Ajuda ao fechamento:** ao filtrar por "Dinheiro", a soma deve ser o dinheiro que entrou, para o funcionário comparar
com o que contou na gaveta. Ao lado das formas digitais, a soma por forma deve servir para conferir com a maquininha.

## Como deve ser a tela (importa tanto quanto os números)

Esta tela é lida de relance, por quem está cansado no fim do turno, às vezes em notebook de 14" ou celular. Faça
**bonita e clara**, no mesmo visual do resto do Caixa (cores, pílulas `PilulaEstado`, tipografia, modo escuro,
animações do OrderFocus; veja `ReciboFechamento.tsx`, `FitaDoCaixa.tsx`, `PedidosDoDia.tsx` e `docs/referencias/`):

- tipografia grande para o valor e a hora; número do pedido e canal discretos; forma de pagamento como pílula colorida;
- a soma do dia em destaque, bem legível, sem competir com a lista;
- linhas com respiro e zebra leve; devolvida riscada e esmaecida; a receber com pílula de aviso;
- vazio bonito ("Nenhuma venda neste filtro"); carregamento com esqueleto, nada de tela em branco;
- teclado: `↑ ↓` percorrem, `Enter` abre o detalhe, `/` busca, `Esc` volta (como o resto do Caixa);
- celular: lista em cartões, soma fixa embaixo, filtros que rolam na horizontal; sem texto cortado nem rolagem dupla;
- nada de tabela espremida: no notebook, colunas Hora · Pedido · Itens · Pagamento · Valor, com Itens ocupando o resto.

Se a lista for longa (centenas de vendas), virtualize ou pagine, sem travar. Se der, uma ação "copiar/exportar o dia"
(CSV) para o contador, discreta.

## Dados

Veja o que a API já entrega para o dia (`caixaApi.ts`, `caixaListasApi.ts`, a lista de pedidos do dia, e o que o
fechamento soma) antes de criar rota. Se faltar o detalhe dos itens por venda ou o turno de cada uma, crie na API
**uma única rota de leitura** do extrato do dia (por data e por loja, com os filtros acima), no padrão das outras do
Caixa, com as permissões de leitura que já existem. **Uma só ida ao banco por tela**, sem N+1; leia
`docs/PROMPT-DESEMPENHO.md` e `docs/banco/BANCO.md`. A soma do extrato deve ser calculada **pela mesma regra do
fechamento** (reuse o código, não reescreva a conta).

## Cuidados

- Dia passado e dia com virada às 05:00: o extrato é do **dia de operação**, igual ao fechamento.
- Venda dividida em duas formas: uma linha, com as partes, e cada parte entra na soma da sua forma.
- Pedido a receber não entra em "Vendido" do fechamento? Siga a regra do recibo e mostre a linha com a pílula "a
  receber", fora da soma, com o total dessa pendência à parte.
- Estorno de sangria e movimentos de gaveta não são vendas: ficam fora do extrato (a fita continua sendo o lugar deles).
- Não mostre dados que o operador não pode ver (lucro, custo). Nunca exiba `ok_do_dono`.

## Como testar

Pão da Praça, 15/12 (3 turnos fechados, 4 vendas: 3 em dinheiro R$ 16,00 e 2 em Pix R$ 13,00 no recibo; confira os
números reais na hora). Gerente (super admin Farley) e operador (`operador.padaria@grupotriangulo.test`; o dono entra
com a senha, **você não digita senha**). Confira: a soma do extrato = "Vendido" do recibo; o filtro Dinheiro = dinheiro
do recibo; o filtro por turno bate com o recibo de cada turno; dia passado (14/12); em 800×600, 1366×768 e celular;
teclado e modo escuro. Não abra loja fechada, não mexa em configuração, sem motoboy, sem cadastro de pessoa.

Adicione ao plano de testes (`zippy-admin/testes/caixa/plano.json`) os itens `extrato-soma-bate-com-recibo`,
`extrato-filtros`, `extrato-dia-passado`, `extrato-visual` e `extrato-operador`.

## Como terminar

Testes (`npm test` no painel; integração da API para a rota nova, incluindo "soma do extrato = soma do fechamento"),
`build` e `lint` passando. Reenvie os resultados com `node scripts/enviar-resultado.mjs` (sem `ok_do_dono`). Commit só
dos seus arquivos, nunca `git add -A`, e push (trabalhe direto na `master`/`main`). Responda com uma tabela do que foi
feito, com captura da tela em notebook e celular e a conferência da soma contra o recibo.
