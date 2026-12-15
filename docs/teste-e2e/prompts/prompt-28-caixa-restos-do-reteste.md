# Prompt 28: Caixa, o que sobrou do reteste dos prompts 23 e 24

Cole numa sessão nova, na pasta `motoboyBackEnd`. Os prompts 23 a 27 **já foram aplicados**: não refaça o que eles
corrigiram.

---

Corrija os defeitos abaixo. Vieram do reteste do Caixa de 14/12/2026 (loja Espetinho do Gaúcho, perfil de gerente), no
painel publicado, que passou de `907f6e6` para `71f3e6d` (layout e fontes) durante o teste, **antes** do prompt 26
(`7999596` no painel, `94e7b8e` na API). Para cada item: **veja se ainda acontece no código atual, confirme a causa, corrija na raiz e
escreva o teste que teria pego**. As pistas são o que eu li no código; confira antes de confiar. Não mascare na tela o
que está errado na API, nem o contrário.

Repos: `motoboyBackEnd` (API .NET 8, `master`) e `zippy-admin` (painel, `main`). Trabalhe direto neles, sem branch.
Outras sessões editam os mesmos repos: **nunca** `git add -A`; adicione só o que você mexeu. A API é publicada no Render
pelo dono: avise quando o painel depender de publicação. Antes de começar, confira se o `main` do painel está igual ao
`origin/main` (o commit do prompt 26 aparecia só local).

Antes de mexer: `zippy-admin/testes/TESTAR.md`, `docs/banco/BANCO.md` (se tocar em SQL) e `docs/PROMPT-DESEMPENHO.md`.

## Média

### 1. Motoboy que entra online aparece como "Motoboy" / "M1" (`despachar-rota`)

Com o Caixa aberto na aba Motoboys, coloquei Carlos Rocha online no simulador: o cartão em "Quem leva" apareceu como
"M1 Motoboy". Só recarregando a página virou "CR Carlos". O prompt 24 (item 14) pedia isso e continua.

Pistas: `features/delivery/realtime/state.ts:57` e `:86` gravam o texto provisório `Motoboy ${id}` quando o evento chega
sem `nome`, e os eventos seguintes mantêm (`existing?.nome`), então o nome de verdade nunca é buscado.
`zippy-gestao/caixa/quadroDosMotoboys.ts:56` ainda prefere `ao?.name` (o provisório) ao `dia?.nome`. Veja também se o
evento de presença da API deveria levar o nome. "M1" são as iniciais de "Motoboy 1xx".

Esperado: nome e foto certos sem recarregar, no Caixa, no mapa e onde mais usar a mesma lista.

## Baixa

### 2. Textos do servidor sem acento

"O endereco esta dentro da area de entrega." e "Achamos so a regiao do endereco. Confirme ou ajuste o ponto no mapa."
aparecem para o operador. Pistas: `Service/Endereco/CoberturaRules.cs:86-91` e `Service/Endereco/EnderecoLocalizador.cs:30`.
Acerte todas as mensagens desses dois arquivos (e outras sem acento que o usuário veja no mesmo fluxo). Procure quem
compara o texto antes de mudar (testes da API, simulador).

### 3. "din" no lugar de "Dinheiro" na linha do tempo do resumo

"O que aconteceu" mostra "Pedido #4923 recebido no caixa · din · R$ 8,00". A descrição é gravada com o código
(`CaixaService.Acertos.cs:365` e `:405`) e o painel a repete (`ResumoDoExpediente.tsx:162-167`).

**Cuidado:** a API lê a forma de volta a partir dessa descrição (`CaixaService.cs:746` e `:810`,
`CaixaService.Correcoes.cs:366`) e há registros antigos no banco. Não mude o que já é interpretado sem tratar os dois
formatos; o mais seguro é traduzir na hora de mostrar. Vale para `din`, `deb`, `cred` e `pix`, na fita também.

### 4. "1 itens"

O cupom diz "1 itens". Pistas: `CaixaPdv.tsx:857` e `PedidosDoDia.tsx:61`; veja também a contagem do cardápio em
`CaixaPdv.tsx:772`. Os avisos (`:402`, `:419`, `:532`, `:550`) já tratam o singular.

### 5. Erro do cardápio espremido numa coluna estreita (`venda-cardapio-vazio`)

"Não deu para carregar o cardápio. Confira a conexão." e o "Tentar de novo" ficam numa coluna de um card de produto,
uma ou duas palavras por linha. A mensagem deve ocupar a largura da grade. Pista: `CaixaPdv.tsx`, perto da linha 772.

### 6. Gaveta antiga depois de a releitura falhar (`gaveta-resposta-perdida`)

Registrei uma sangria com o GET do dia bloqueado. O aviso "registrada, mas a tela não conseguiu atualizar" saiu certo,
mas, ao reabrir a janela de sangria, a gaveta ainda mostrava o valor anterior, sem dizer que estava desatualizada.
Releia ao reabrir, ou marque o valor como desatualizado até a releitura dar certo.

## Layout: continua mesmo com o `6987dad` publicado

O deploy com o commit de layout saiu às 20:23 de 14/12; os dois casos foram vistos depois disso.

- **[MÉDIA]** 7. Entrega no Balcão (1568×652): o formulário sobe por cima do topo do cupom (itens e total ficam ilegíveis
  atrás dos campos) e o botão "Criar entrega" fica cortado embaixo; o primeiro clique nele não fez nada.
- **[BAIXA]** 8. Resumo do gerente (`resumo-do-expediente`): o texto de "O que saiu do caixa" passa por cima da coluna
  "Resultado do caixa". O prompt 26 também citava; veja se o `7999596`, ainda não publicado, já resolveu.

## Investigar (aconteceu uma vez, não sei se é defeito)

Ao clicar "Fechar caixa" no 1º turno, a aba parou de responder por cerca de 2 minutos (nem captura de tela nem
JavaScript). O fechamento foi salvo. Não se repetiu nos turnos 2 e 3, nos quais não havia venda nem sangria. Tente
reproduzir com o perfil de desempenho do navegador, num fechamento com movimento, na animação do recibo e do resumo. Se
não reproduzir, diga isso e não mude nada.

## Como testar

Painel `https://zippy-admin-one.vercel.app`, loja **Espetinho do Gaúcho**, com o super admin do dono. Motoboy online:
simulador em `/apps/delivery/simulador`, usando um motoboy de teste que já existe. Não abra loja fechada, não mude
configuração, não contrate motoboy, não cadastre pessoa. Os pedidos #4925 e #4926 ficaram em aberto de propósito e
servem para o despacho. Deixe o caixa fechado e aprovado no fim.

## Como terminar

1. Testes da API, `npm test`, `npm run build` e lint passam.
2. Reenvie os ids testados com `node scripts/enviar-resultado.mjs <arquivo.json>` (sem `ok_do_dono`).
3. Commit só dos seus arquivos e push.

Responda no fim com uma tabela: item, causa, o que mudou, como foi verificado (e o que ficou sem verificar).
