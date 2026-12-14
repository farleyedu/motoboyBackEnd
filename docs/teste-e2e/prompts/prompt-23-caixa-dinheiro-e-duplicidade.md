# Prompt 23: Caixa, dinheiro registrado duas vezes ou com valor diferente

Cole numa sessão nova, na pasta `motoboyBackEnd`. Rode **junto** com o prompt 25 (só layout) e **antes** do prompt 24.

---

Corrija os defeitos abaixo, que mexem em **dinheiro**: lançamento duplicado, valor que não bate entre telas e contagem
errada. Vieram do teste do Caixa de 11/12/2026 (plano `zippy-admin/testes/caixa/plano.json`, resultados em Gestão >
Testes). Para cada item: **reproduza lendo o código primeiro, ache a causa, corrija na raiz, escreva o teste que teria
pego**. Não mascare na tela o que está errado na API, nem o contrário.

Repos: `motoboyBackEnd` (API .NET 8, branch `master`) e `zippy-admin` (painel, branch `main`). Trabalhe direto nelas, sem
branch. Outras sessões editam os mesmos repos: **nunca** `git add -A`; adicione só os arquivos que você mexeu. A API é
publicada no Render pelo dono: avise quando o que você mudou na API precisar de publicação para o painel funcionar.

Antes de mexer: `docs/banco/BANCO.md` (se tocar em SQL), `docs/teste-e2e/prompt-correcao-v2.md` (já fala de transação e
idempotência no Caixa) e `zippy-admin/testes/TESTAR.md`.

## Itens

### 1. [ALTA] `gaveta-resposta-perdida`: sangria gravada duas vezes

Registrei sangria de R$ 3 com a releitura do dia bloqueada (simulando rede ruim). A sangria **gravou**, mas a janela
disse "Sem conexão com o servidor. Tente de novo." e a gaveta continuou com o valor antigo. Fechei a janela, reabri (veio
sem aviso, com R$ 100 preenchido), registrei R$ 3 de novo: ficaram **duas** sangrias (10:05 e 10:06).

Pista: `MovimentoDeGaveta.tsx` gera `novaChave('caixa:mov')` e a **renova ao abrir a janela** (linhas ~58-63). A chave só
protege a repetição enquanto a janela fica aberta. Fechar a janela depois de uma falha de rede joga fora a única defesa.
Decida e implemente: manter a chave de um movimento "não confirmado" até a releitura do dia mostrar se ele gravou, **e**/ou
avisar ao reabrir ("a última sangria de R$ 3 pode ter sido gravada: confira a fita"). Vale para sangria, suprimento,
pagamento e devolução. Veja também onde mais o painel renova chave depois de falha (`caixaApi.ts`: movimentos, vendas,
recebimentos, acerto de motoboy).

### 2. [ALTA] `ajustar-contado`: clique duplo grava dois ajustes

Clique duplo em "Registrar ajuste" no fechamento gravou **dois** ajustes iguais (146 → 140). A tela só mostrou depois de
recarregar. Em "Abrir de novo" a prévia ficou com Contado 146 e diferença "faltou 6". O botão precisa travar no primeiro
clique e o envio precisa ser idempotente (mesma chave por tentativa; confira se o servidor, em `CaixaService.Correcoes.cs`
ou onde o ajuste é gravado, recusa o segundo). Teste servidor e tela.

### 3. [ALTA] `regularizar-atrasado`: esperado diferente entre telas

Adega, caixa atrasado de 10/12. O painel de regularização e a revisão diziam "Esperado R$ 162,50, faltou R$ 12,50", mas
rodapé, Resumo e fita mostravam gaveta de R$ 150,00. Os R$ 12,50 coincidem com uma diferença pendente de 09/12. Descubra
de onde vem cada número (`CaixaService.Atraso.cs`, `CaixaAtrasoRegras.cs`, `CaixaService.Turnos.cs`, e no painel
`CaixaAtrasadoPainel.tsx`, `caixaModelo.ts`) e qual está certo. Se uma diferença pendente de outro dia entra no esperado do
atrasado, ela tem que aparecer **explicada** (ou não entrar). Escreva o teste de integração com os dois dias.

### 4. [MÉDIA] `vendas-resumo`: venda dividida conta como duas vendas

Um pedido pago em Dinheiro + Pix aparece como 2 vendas. Com 3 pedidos a aba Vendas e o Resumo diziam "4 vendas, ticket
R$ 12,00" (certo: 3 vendas, ticket R$ 16,00); no resumo do dia, "15 vendas, ticket R$ 9,20". O total vendido bate. Conte
**pedidos**, não lançamentos de pagamento. Aproveite: aparece "1 vendas" (plural errado) em vários pontos, incluindo o
agrupamento por hora ("1 vendas · R$ 44,00"); use o plural certo.

### 5. [MÉDIA] `venda-dividida-falha-no-meio`

Venda dividida com o recebimento bloqueado: o pedido #4906 foi criado e entregue, mas a tela só disse "Sem conexão com o
servidor. Tente de novo." Deve dizer que **o pedido foi criado e falta receber**, com o caminho para receber. Repetir
recebeu o mesmo pedido sem duplicar (bom), mas demorou mais de 25 s e mostrou "O servidor demorou e não dá para saber se
gravou" tendo gravado: investigue por que o recebimento demorou tanto e se a tela pode reler o pedido para saber a verdade.

### 6. [MÉDIA] `desfazer-fechamento`: sem rastro

Desfiz um fechamento (motivo "Contei errado"), a fita voltou certa e fechei de novo. Em "Ver fechamento" e no histórico do
Financeiro **não há sinal de que foi desfeito**, e as contagens anteriores (09:42 a 09:44) sumiram. Só o Financeiro mostra a
linha de estorno. Quem audita o caixa precisa ver: quem desfez, quando, por quê, e a contagem anterior. Guarde, não apague.

### 7. [BAIXA, incerto] `fechar-maquininha-fisica`

O fechamento avisou "4 venda(s) em Pix/cartão ficaram sem conta de maquininha e não estão no esperado", mas o esperado
(Débito 5, Crédito 16, Pix 21) **incluía** essas vendas. Ou o aviso mente ou o esperado está errado. Confirme qual e
corrija o que estiver errado. Se o aviso só descreve outra coisa, ajuste o texto.

## Como terminar

1. `dotnet test` (os que usam banco são pulados sem a variável de conexão; rode os de integração se tiver banco, e diga
   se não rodou) e `npm test` no `zippy-admin`. Nada que passava pode falhar.
2. Reteste no painel publicado (`https://zippy-admin-one.vercel.app`, usuário super admin do dono, trocando de loja
   quando precisar). **Padaria** (Pão da Praça): sangria/ajuste/fechamento/vendas. **Adega** (Esquina 24): atrasado.
   Não mude configuração de loja nem contrate motoboy. Dia vira às 05:00; a Padaria funciona das 06:00 às 19:00.
3. Reenvie os ids acima com `node scripts/enviar-resultado.mjs <arquivo.json>` (`zippy-admin`), no mesmo formato dos lotes
   de `testes/caixa/`. Reenviar o mesmo id atualiza. O que a API ainda não tem publicada fica "testando", com o motivo.
4. Commit só dos seus arquivos, com o rodapé `Co-Authored-By` que a sessão pedir, e push.

Responda no fim com uma tabela: item, causa achada, o que mudou, teste novo, reteste.
