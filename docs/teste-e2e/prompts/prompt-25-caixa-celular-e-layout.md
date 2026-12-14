# Prompt 25: Caixa no celular e botões encobertos

Cole numa sessão nova, na pasta `zippy-admin`. Pode rodar **junto** com o prompt 23. Não rode junto com o 24.

---

No celular, o Caixa **não deixa fechar, abrir nem registrar sangria**: o menu inferior ou o recibo cobre o botão. Corrija
o layout. É só apresentação: **não mude regra, texto de negócio nem chamada de API**. Toque em TSX só o que for preciso
para a estrutura (contêiner com rolagem, ordem dos blocos). Os defeitos vieram do teste de 11/12/2026, em tela
**emulada** de 375 px (a verificação em aparelho real fica com o dono).

Repo: `zippy-admin` (branch `main`, trabalhe direto). Outras sessões editam o mesmo repo: **nunca** `git add -A`.
Pasta do Caixa: `src/features/zippy-gestao/caixa/` (CSS em `*.module.css`: `fechar`, `abrirDeNovo`, `caixa`, `pdv`,
`motoboys`, `atrasado`, `moldura`). Veja o que já existe para telas estreitas antes de criar regra nova.

## Defeitos (todos no Caixa da Padaria, exceto o 6)

1. **[ALTA] `gaveta-visual`**: em 375 px o menu inferior cobre o botão "Registrar sangria" e a janela não rola. Esperado:
   a janela cabe na altura útil (descontando o menu inferior e a área segura do aparelho), com **rolagem interna** e o
   botão de confirmar sempre alcançável. Vale para sangria, suprimento, pagamento e devolução (`MovimentoDeGaveta.tsx`).
2. **[ALTA] `fechar-visual`**: na contagem do fechamento o menu inferior cobre "Continuar" e a página não rola, então não
   dá para fechar. Confira **os três passos** (contar a gaveta, conferir a maquininha, revisar e fechar) e o recibo ao lado
   (`FechamentoCaixa.tsx`, `RevisaoDoFechamento.tsx`, `fechar.module.css`).
3. **[ALTA] `resumo-rever-e-som`**: na tela "Caixa fechado", o recibo e o gráfico ficam por cima da coluna da esquerda e
   cobrem "Abrir o caixa de novo", "Ver fechamento e ajustar" e "Ver de novo" (`ResumoDoExpediente.tsx`,
   `ReciboFechamento.tsx`, `GraficoDasHoras.tsx`). Em coluna única, ações primeiro, recibo e gráfico depois.
4. **[ALTA] `abrir-visual`**: na tela "Abrir de novo", o recibo cobre texto, fundo de troco e opções
   (`AbrirDeNovo.tsx`, `abrirDeNovo.module.css`). Confira também a **primeira abertura do dia** (`AberturaCaixa.tsx`), que
   não foi testada.
5. **[MÉDIA] `venda-visual`**: em 1366×768 o botão "Finalizar venda" (e "Criar entrega", "Receber agora", "Sai pela aba
   Motoboys") cobre "Vendido hoje" e "Gaveta" do rodapé. Em 375 px, o seletor Chat/Caixa fica com **fundo branco no tema
   escuro**.
6. **[MÉDIA] `motoboys-visual`**: com o painel de "Caixa de DD/MM ainda aberto" (`CaixaAtrasadoPainel.tsx`) em 1366×768, as
   três colunas de motoboys viram uma tira de ~90 px e o botão "Enviar para <motoboy>" fica **encoberto**. O painel
   atrasado deve ceder espaço (recolher, limitar altura, rolar) em vez de espremer a operação. Teste no **Espetinho do
   Gaúcho**, que está com o caixa de 08/12 aberto.

## Como medir (não aceite "parece certo")

Use o navegador do app (`resize_window`) em **375×812**, **768×1024**, **1024×768** e **1366×768**. Em cada tela e
tamanho, para o botão principal: está dentro da janela? Algum elemento cobre o centro dele? (`document.elementFromPoint`
no centro do botão deve devolver o próprio botão.) A página ou o contêiner rola até ele? Registre antes e depois, com
captura quando o defeito for visual. Teclado: Tab e Enter alcançam o botão. Tema claro e escuro.

Painel publicado: `https://zippy-admin-one.vercel.app`, super admin do dono, alternando de loja pelo seletor "Contexto
ativo". **Padaria** (Pão da Praça): fica aberta das 06:00 às 19:00; o caixa pode ser fechado e reaberto à vontade
("Abrir o caixa de novo"), mas deixe fechado no fim. **Espetinho**: item 6, sem abrir a loja nem mudar configuração. Na
Padaria, para ter o que fechar, faça uma venda de balcão antes. Não contrate motoboy.

## Como terminar

1. `npm test`, `npm run build` e o lint do projeto passam. Teste de componente só onde der (rolagem interna presente,
   botão fora de contêiner `overflow: hidden`); o resto é medição no navegador.
2. Reenvie os ids (`gaveta-visual`, `fechar-visual`, `resumo-rever-e-som`, `abrir-visual`, `venda-visual`,
   `motoboys-visual`) com `node scripts/enviar-resultado.mjs <arquivo.json>`, formato dos lotes em `testes/caixa/`. Diga
   em cada um que foi tela emulada.
3. Commit só dos seus arquivos e push.

Responda no fim com uma tabela: defeito, causa, o que mudou, medição antes/depois por tamanho de tela.
