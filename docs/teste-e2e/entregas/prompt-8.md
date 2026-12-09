# Entrega — Prompt 8 (cardápio, horário e CEP)

Sem testes escritos, sem `dotnet build`. `npx tsc --noEmit` no painel: limpo.

## Arquivos mudados

**zippy-admin**
- `app/components/apps/cardapio/gestao/ProdutoModal.tsx` — P14/P15: lê `web-config.publicado`; tela "Produto salvo" diz onde o produto aparece de fato (balcão/WhatsApp agora; web só depois de publicar; categoria pausada = lugar nenhum); chip de categoria pausada ganha "· pausada"; `Canais` respeita categoria pausada e cardápio não publicado.
- `app/components/apps/cardapio/GestaoProdutos.tsx` — P15: lista de categorias mostra "· pausada".
- `features/cardapioweb/PublicarCardapioWeb.tsx` — P16: em Implantação diz "Publicado. O link abre para os clientes quando a loja começar a operar."
- `features/store-operation/storeControlRules.ts`, `StoreOperationProvider.tsx`, `StoreStatusControl.tsx` — P22: o estado `fechada` ganhou `proxima` (= `proximaAbertura` do servidor, igual ao cardápio); aviso do topo e ficha usam "abre amanhã às 18:00" e não `abreAs`. C4: o evento `zippy:store-operation-changed` agora relê na hora (cancela leitura em andamento e não depende da aba visível).
- `features/endereco/EnderecoFormulario.tsx` — P17: nunca copia o `complemento` do CEP para o Complemento.
- `app/components/apps/cardapio/CardapioWeb.tsx` — P31/P32: "Observação" com acento; avisos de loja fechada/indisponível com contraste (`AVISO_LEGIVEL_SX`); faixa "Entrega R$ X" (taxa fixa) ou "Taxa de entrega pelo endereço"; repassa `taxa` à sacola e ao checkout.
- `app/components/apps/cardapio/Sacola.tsx` — taxa fixa no resumo e no total; sem taxa fixa, "Pelo seu endereço" + nota de que a taxa entra depois.
- `app/components/apps/cardapio/checkout/CheckoutDialog.tsx` — na tela do WhatsApp: taxa fixa mostrada, ou o aviso "A taxa de entrega é calculada pelo seu endereço; confirme seu WhatsApp para ver." A verificação de identidade (P36) não mudou.
- `app/components/apps/cardapio/checkout/taxaEntrega.ts` (novo), `cardapioAdapter.ts`, `types.ts` — `fixedDeliveryFee`, `freeDeliveryAbove`.

**motoboyBackEnd**
- `Controllers/PublicCardapioSnapshotController.cs` — Implantação responde "Esta loja ainda não começou a receber pedidos."; demais com acento.
- `Service/CardapioContractService.cs`, `DTOs/Cardapio/CardapioFrontendContractDtos.cs` — snapshot público ganha `TaxaEntregaFixa` e `EntregaGratisAcimaDe` (fixa = sem zona ativa e sem valor por km; construtor com dois parâmetros opcionais novos).
- `Service/Endereco/EnderecoService.cs` — ViaCEP não devolve mais `complemento` (é faixa de numeração).

## O que o prompt 10 precisa testar
1. Salvar produto com cardápio web NÃO publicado: título "já está à venda no balcão e no WhatsApp", texto "No cardápio web, só depois de publicar"; canal "Cardápio web" apagado. Publicado: texto antigo.
2. Produto novo em categoria pausada: título "foi salvo", aviso de categoria pausada, todos os canais apagados; chip e rail mostram "pausada".
3. Loja em Implantação, `GET /api/.../publico`: 404 com "Esta loja ainda não começou a receber pedidos."; Bloqueada: "Cardápio indisponível no momento."
4. CEP 38400-128 no Novo pedido: Complemento fica vazio; `cep/{digitos}` não traz `complemento`.
5. "Fechar agora": aviso do topo e ficha dizem "abre amanhã às 18:00" (ou "hoje às…"), nunca a hora do fechamento. Criar exceção de horário: status atualiza sem recarregar.
6. Taxa fixa (sem zona, sem por km): faixa "Entrega R$ 6,00", sacola soma R$ 6,00 no total, tela do WhatsApp mostra a taxa; com frete grátis acima de X e subtotal ≥ X mostra "Grátis". Zona ou por km: "Taxa de entrega pelo endereço", aviso antes do WhatsApp, total sem taxa. Retirada: sem aviso.
7. Fora do raio continua bloqueando depois da identificação; sem WhatsApp confirmado continua sem cotação.
8. Testes existentes que citam "Calculada no endereço" (Sacola/CardapioWeb) podem precisar do texto novo.

## Decisões / pendências
- **P14 prévia**: "Não foi possível carregar o cardápio agora" vem de `features/configuracoes/loja/LojaVitrine.tsx` (área do prompt 7, não editei). Falta um estado "ainda não publicado" lá (a vitrine pública responde 404 em Implantação ou despublicado).
- Taxa fixa só é anunciada quando a loja não tem zona ativa nem valor por km; com zonas, mesmo que iguais, trata como "pelo endereço".
- O texto do snapshot `DeliveryFeeLabel` ("Calculada no endereço") segue no contrato, mas a tela não o usa mais.
