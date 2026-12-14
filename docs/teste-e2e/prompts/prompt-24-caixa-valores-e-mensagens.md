# Prompt 24: Caixa, validação de valores e o que a tela diz

Cole numa sessão nova, na pasta `motoboyBackEnd`. Rode **depois** do prompt 23 (mexe nos mesmos arquivos de movimento e de
fechamento) e **sem** o prompt 25 ao mesmo tempo, que também toca nas telas de abertura e fechamento.

---

Corrija os defeitos abaixo: campos de valor que aceitam o que não deveriam, telas que dizem uma coisa diferente do que
está acontecendo e mensagens que o operador não entende. Vieram do teste do Caixa de 11/12/2026 (plano
`zippy-admin/testes/caixa/plano.json`, resultados em Gestão > Testes). Para cada item: leia o código, ache a causa,
corrija e escreva o teste. **Valide no servidor também**, não só no campo da tela.

Repos: `motoboyBackEnd` (API .NET 8, `master`) e `zippy-admin` (painel, `main`). Trabalhe direto nelas. Outras sessões
editam os mesmos repos: **nunca** `git add -A`, adicione só os seus arquivos. A API é publicada no Render pelo dono.

Textos da tela em português **com acento**. Vários textos de erro saem do servidor sem acento ("nao", "endereco",
"Nao informado"); onde a mensagem chega ao operador, corrija na API ou traduza no painel, o que for mais simples e
consistente.

## A. Valores que entram sem validação

1. `abrir-fundo-invalido` [MÉDIA]: no fundo de troco, "abc" e "-50" deixam o botão "Abrir caixa" ligado, sem aviso.
2. `movimento-zero-e-texto` [MÉDIA]: na sangria, "-50" deixa o botão ligado e a prévia mostra retirada de R$ 50. Negativo
   não pode virar o sinal contrário. Revise `CampoDinheiro.tsx`, que serve a vários campos, e confira o servidor
   (`CaixaRegras.cs`): "0", negativo, texto e mais de 2 casas.
3. `venda-troco-menor-que-total` [MÉDIA]: entrega de R$ 58 "pagar na entrega" com "Troco para 50" foi criada sem aviso.
   Troco para valor menor que o total deve avisar (ou recusar, decida e justifique).
4. `venda-entrega-campos` [BAIXA]: telefone sem o 9º dígito (`3499990000`) foi enviado como digitado. Normalize quando
   der (DDD + 8 dígitos começando em 6-9, celular sem o 9) ou recuse com motivo. Fixo (DDD + 8 dígitos começando em 2-5)
   é válido.
5. `troco-e-cofre` [BAIXA]: com R$ 50 contados, troco de amanhã R$ 80 foi aceito sem aviso; gravou R$ 50. O troco não pode
   passar do contado: limite no campo e avise.
6. `diferenca-exige-motivo` [MÉDIA]: tocar num motivo pronto ("Venda lançada em outra forma:", "Troco dado errado:") fecha
   gravando só o prefixo. O complemento é obrigatório quando a frase termina em ":" (`MotivoComSugestoes.tsx` e o servidor).

## B. A tela diz o que não é verdade

7. `em-aberto-vai-para-amanha` e `resumo-do-expediente` [MÉDIA]: o fechamento tinha pedido em aberto (#4894, a revisão
   avisou), mas o resumo disse "Nada em aberto e nada a receber" (`ResumoDoExpediente.tsx`, ~linha 387). O pedido apareceu
   no turno seguinte. O resumo tem que dizer o que ficou e para onde vai.
8. Resumo durante o turno [MÉDIA]: com R$ 22 recebidos em Pix de entregas pagas, o Resumo dizia "Maquininha · confira no
   fechamento R$ 0,00" e "nenhuma venda ainda". O fechamento esperou os R$ 22 e bateu. O adiantamento não fatura (regra
   em `CaixaService.Antecipado.cs`), mas a linha da maquininha tem que mostrar o que o fechamento vai esperar, ou dizer
   claramente "R$ 22,00 recebidos antes da entrega".
9. `venda-entrega-falha-pagamento` [BAIXA]: o aviso "criado, mas o pagamento não foi registrado... registre em A receber"
   manda para "A receber", mas o pedido estava em "A entregar" (com "Receber agora"). Corrija o texto ou a lista.
   Também há ponto duplo ("Tente de novo..").
10. `venda-preco-muda` [MÉDIA]: com o produto pausado já no cupom, a venda é recusada com
    `itens[0]: produto nao encontrado ou indisponivel para venda.` e o produto continua no cupom. Diga o **nome** do
    produto, tire-o do cupom (ou marque-o) e releia o cardápio.
11. `venda-cardapio-vazio` [MÉDIA]: cardápio que falhou ao carregar aparece como "0 itens · Nenhum produto com esse nome".
    Falha de carga precisa de mensagem própria e botão "Tentar de novo".
12. `abrir-falha-na-carga` [MÉDIA]: a leitura do dia falhou, apareceu "Sem conexão com o servidor. Tente de novo.", e 40 s
    depois, com a rede de volta, nada acontecia. Precisa de botão "Tentar de novo" e de uma nova tentativa automática.
13. `abrir-pendente-de-ontem` [MÉDIA]: com o fechamento de 09/12 esperando aprovação, o gestor clica "Aprovar" e aprova
    **sem ver o fechamento**. Mostre o fechamento (valores, diferença, motivo) antes do botão ou na confirmação.
14. `despachar-rota` [MÉDIA] e `motoboys-visual` [BAIXA]: o botão mostra "Enviar para Motoboy" / avatar "M1" em vez do
    nome do motoboy que entrou online com o Caixa aberto; corrija. A lista de despacho e os cartões de Pedidos mostram o
    valor técnico `cartao_entrega`; traduza. "Nao informado" sem acento.
15. `venda-busca` [BAIXA]: buscar "pao" não acha "Pão". Busca sem acento e sem diferença de maiúscula.

## C. Ações que o plano espera e não existem (investigue antes de agir)

16. `corrigir-forma-da-linha`: clicar numa venda na aba Vendas não oferece trocar a forma de pagamento.
17. `desfazer-lancamento`: clicar num lançamento não oferece Desfazer.
18. `corrigir-fundo`: não há como corrigir o fundo de abertura; só sangria e suprimento.

O backend tem `CaixaService.Correcoes.cs`. Descubra o que ele já expõe. **Se a API já corrige e a tela não mostra**, ligue a
tela (com permissão e confirmação, e deixando rastro). **Se a API não corrige**, não invente: escreva o que falta, o que
cada correção mexeria no livro e nos fechamentos, e devolva ao dono para decidir. Diga também se o plano está pedindo algo
que o produto decidiu não ter.

## Como terminar

1. `dotnet test` e `npm test` no `zippy-admin`; nada que passava pode falhar.
2. Reteste no painel publicado (`https://zippy-admin-one.vercel.app`, super admin do dono, alternando de loja). Padaria
   (Pão da Praça) para quase tudo; Adega (Esquina 24) para o item 13; Espetinho do Gaúcho para o 14 (simulador em
   `/apps/delivery/simulador`; a Padaria não tem motoboy contratado). Não mude configuração de loja nem contrate motoboy.
3. Reenvie os ids com `node scripts/enviar-resultado.mjs <arquivo.json>` (`zippy-admin`), formato dos lotes em
   `testes/caixa/`.
4. Commit só dos seus arquivos e push.

Responda no fim com uma tabela: item, causa, o que mudou, teste, reteste. Itens C: o que a API já tinha.
