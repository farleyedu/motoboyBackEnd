# Prompt 26: Caixa, o que o teste com operador e gerente achou

Cole numa sessão nova, na pasta `motoboyBackEnd`. Os prompts 23, 24 e 25 **já foram aplicados**: não refaça o que eles
corrigiram. Não rode junto com uma sessão de desempenho que mexa em `GestaoLogica/Caixa`.

---

Corrija os defeitos abaixo. Vieram do teste do Caixa de 14/12/2026, com dois perfis ao mesmo tempo (operador de caixa
num navegador, gerente em outro), no painel publicado (`versao` 907f6e6, antes do commit de layout `6987dad`). Para cada
item: **confirme a causa lendo o código, corrija na raiz e escreva o teste que teria pego**. As pistas são o que eu li no
código; confira antes de confiar. Não mascare na tela o que está errado na API, nem o contrário.

Repos: `motoboyBackEnd` (API .NET 8, `master`) e `zippy-admin` (painel, `main`). Trabalhe direto neles, sem branch.
Outras sessões editam os mesmos repos: **nunca** `git add -A`; adicione só o que você mexeu. A API é publicada no Render
pelo dono: avise quando o painel depender de publicação.

Antes de mexer: `zippy-admin/testes/TESTAR.md`, `docs/banco/BANCO.md` (se tocar em SQL) e `docs/PROMPT-DESEMPENHO.md`.

## Alta

### 1. O operador de caixa não consegue vender (`venda-dinheiro-troco`)

Operador abre o Balcão e vê "cardápio não carregou... Confira a conexão". `GET /api/v2/cardapio/ficha` devolve 403.

Pista: `Controllers/CardapioFichaController.cs:28-29` exige `Delivery.criar_pedido`. O papel padrão "Operador de caixa"
não tem Delivery (`Security/GestaoPapeis.cs`, `PermissoesPadrao`; `features/gestao/pessoas/ConviteSheet.tsx:25`), mas
`POST api/gestao/caixa/balcao` (`GestaoCaixaController.cs:188`) só exige poder lançar no caixa. Ou seja: pode vender e
não pode ler o que vende. `GET /api/v2/delivery/turno-entrega` também devolve 403 para ele.

Solução esperada: quem tem `Caixa.lancar` lê a ficha (o `RequirePermission` aceita `OuModulo`/`OuAcao`). Não dê ao
operador o direito de criar pedido do Delivery. Para o turno de entrega, veja o que o Caixa usa dele e libere só a
leitura ou esconda a parte. A mensagem da tela não pode culpar a conexão num erro de permissão. Confira função desligada
na loja e loja sem o módulo Cardápio.

### 2. Fechar o caixa estoura o tempo e a tela fica mentindo (`fechar-batendo`)

Operador fechando com tudo batendo, 2 de 2 vezes: "O servidor demorou e não dá para saber se gravou", mas o fechamento
**tinha gravado**. Reenviar responde "O caixa de hoje já foi fechado" (não duplica), porém a tela continua no formulário
e "Voltar ao caixa" mostra o caixa **aberto** por mais de 1 minuto; só recarregar a página resolve. Na aprovação pela
tela "Abrir de novo" apareceu a mesma mensagem, com a aprovação gravada.

Pistas: o limite é de 30 s para escrita no Caixa (`utils/axios.ts:152`); `caixaApi.ts` (`erroDaApi`) gera a mensagem;
`FechamentoCaixa.tsx` (catch do fechar) não relê o dia nem nesse erro nem em "já foi fechado".

São duas correções: (a) no tempo estourado e no "já foi fechado/aprovado", **reler o dia** e levar para a tela certa,
dizendo que gravou; vale para fechar, aprovar, devolver e desfazer. (b) Medir por que `fechar` e a decisão passam de 30 s
(`CaixaService.cs`, `CaixaService.Aprovacao.cs`) e reduzir. Registre o tempo antes e depois. Não resolva aumentando o
limite.

### 3. Pedido de correção do operador nunca é decidido (`correcao-do-operador`, `desfazer-lancamento`)

O operador usa "Pedir correção ao gerente". A linha não fica marcada (só o botão some) e o gerente **não tem onde
aprovar nem recusar**: não há aviso nem lista. A linha com pedido pendente também perde os botões para o gerente. O
pedido fica preso para sempre.

Pistas: a única tela com aprovar/recusar é `OperarDia.tsx`, que nenhuma tela usa (só o teste). `caixaApi.ts` já tem
`correcoes` e `decidirCorrecao`; a API tem `GET solicitacoes` e `POST solicitacoes/{id}/decisao`. Em `CaixaPdv.tsx:992` o
botão some quando há `solicitacaoPendente`.

Esperado: linha marcada "correção pedida" para os dois; gerente vê o pedido com motivo e aprova ou recusa (recusar pede
motivo); só a aprovada muda totais; aviso ao gerente como o de fechamento para aprovar; operador vê a resposta. Pense no
pedido que sobrou de um dia já fechado. Na Padaria há dois pendentes de 14/12, bons para reproduzir.

## Média

### 4. Devolver apaga a 1ª contagem do histórico (`devolver`)

Depois de devolver, a contagem de R$ 55 (falta de 5) some de "Contagens" e da linha do tempo; a nova aparece como "1ª
contagem · às cegas" e a devolução não consta em "O que aconteceu". O dado continua em `gestao_caixa_contagens`.
Pista: `CaixaService.Conferencia.cs`, `ContagensDoCiclo` filtra por `devolvido_em`. O operador continua contando às
cegas; o gerente e o histórico veem tudo, com a devolução e o motivo. Hoje o motivo só aparece num aviso de 7 s
(`CaixaTela.tsx:251`): deixe fixo na tela de fechamento do operador.

### 5. Rótulo de contagem errado (`recontagem`)

Depois de desfazer um fechamento, a contagem nova aparece como "1ª contagem · às cegas" logo abaixo de "Recontagem 3",
feita por quem já viu o esperado. E trocar o valor digital **depois de recontar e antes de "Ver o resultado"** não marca
"valor trocado depois de ver o esperado" (`FechamentoCaixa.tsx:113-117` olha a conferência atual, que foi zerada).
O rascunho antigo também volta depois do desfazer (o servidor recusa, certo): comece limpo.

### 6. Aprovar com recontagem troca quem abriu o caixa (`aprovar-com-correcao`)

Histórico passa a mostrar "Caixa aberto · Farley · fundo de troco" e o recibo leva o nome do gerente. Quem abriu foi o
operador. Pistas: `CaixaService.Aprovacao.cs:163` (`fechadoPor` vira o gerente na recontagem);
`HistoricoFechamentos.tsx:94` usa `f.operador` na abertura. Guarde e mostre os três separados: quem abriu, quem contou,
quem aprovou.

### 7. Não há como corrigir o fundo de troco (`corrigir-fundo`)

A API tem `POST dias/{dia}/corrigir-fundo` (operador recebe 202). O painel publicado não tem a ação: `caixaApi.ts` não
implementa `corrigirFundo` (só o modo simulado), então o link de `CaixaPdv.tsx:1021` nunca aparece. O pedido do operador
entra na mesma decisão do item 3.

### 8. "1 venda ficou sem conta de maquininha" parece aviso falso (investigar)

Apareceu no fechamento com o Pix esperado igual à única venda digital do turno. A venda tinha sido lançada em Débito e
trocada para Pix. Suspeita: a consulta de `CaixaService.Conferencia.cs:43-49` conta o acontecimento original
(`corrige_id IS NULL`) mesmo já corrigido. **Confirme no banco antes de mexer**; se o aviso estiver certo, explique na
tela qual é a venda.

## Baixa

9. `decidir-duas-vezes`: em duas abas, aprovar numa e devolver na outra: a segunda vira "Caixa fechado" sem dizer nada.
   O 409 traz o texto, mas `AprovacaoFechamento.tsx` guarda o erro num componente que desmonta. Avise na tela que fica.
10. `suprimento`: "Suprimento de R$ 20,00 **registrada**" (`caixaApi.ts:391`); concorde com cada tipo.
11. `venda-falha-e-repetir`: "Sem conexão com o servidor" sai num aviso com ícone verde de sucesso.
12. Textos: a espera do operador diz "(sem diferença R$ 0,00)" quando só o digital não bateu; o painel do gerente mostra
    "Sobrou no caixa − R$ 4,00" (quando negativo é falta).

## Conferir depois do 25 (só corrija se continuar)

Reteste no publicado, já com o `6987dad`. **[ALTA]** o primeiro: se persistir, o gerente não consegue recontar.

- `aprovar-com-correcao`: em "Recontar ou corrigir" (1707×710) os cartões das notas encolhiam para 18 px, um sobre o
  outro, cobrindo quantidade, "−", troco e motivo. Atenção: `AprovacaoFechamento.tsx:122` sobrescreve `.cedulas` com
  estilo em linha (`flex: 'none', gridAutoRows: 'auto'`), então a correção do CSS pode não valer ali.
- `venda-visual` (1366×768): "Finalizar venda" sobre "Vendido hoje"/"Gaveta".
- `resumo-do-expediente` (1366×768): gráfico "Vendas por hora" sobre "Números do dia"; no gerente, o texto de "O que saiu
  do caixa" sobre a coluna ao lado.
- `selecionar-lancamento`: o título "Suprimento · Reforço de troco" passa por cima do link "resumo".

## Como testar

Painel `https://zippy-admin-one.vercel.app`, loja **Pão da Praça** (Padaria, 06:00 às 19:00). Gerente: o super admin do
dono. Operador: `operador.padaria@grupotriangulo.test`, num segundo navegador; o dono faz o login dele (gere o link de
acesso, **não digite senha**). Não abra loja fechada, não mude configuração, não contrate motoboy, não cadastre pessoa.
Deixe o caixa fechado e aprovado no fim.

## Como terminar

1. Testes da API, `npm test`, `npm run build` e lint passam.
2. Reenvie os ids testados com `node scripts/enviar-resultado.mjs <arquivo.json>` (sem `ok_do_dono`).
3. Commit só dos seus arquivos e push.

Responda no fim com uma tabela: item, causa, o que mudou, como foi verificado (e o que ficou sem verificar).
