# Prompt 16 — Loja sem WhatsApp não recebe pedido online (P44 · E7)

09/12/2026. Nada commitado nem publicado.

## De onde saía o número (item 1)

1. Loja sem nenhum número caía no fim de `SqlWabaPhoneRepository.ObterDisplayPhoneParaServicoAsync`, que devolvia o número de teste principal da Zippy. O cadastro antigo não era usado.
2. O número de teste atende uma loja por vez e a confirmação só vale dentro dela: a mensagem ia para outra loja.
3. Afetadas pela remoção: só lojas sem número (ex.: ZippyGo Restaurante).
4. Não mudam: lojas com número próprio ou com o número de teste vinculado a elas (Lanchonete QA).
5. Não conferido: quantas lojas reais estão sem número em produção.

**Decisão do dono:** remover o atalho (autorizado). A Gestão continua podendo pôr o número de teste em qualquer loja; ele atende uma loja por vez.

## O que mudou

**API**
- Atalho removido (e `ObterTesteUtilizavelAsync`, que ficou sem uso).
- Cardápio público (`/publico` e catálogo): `aceitaPedidoOnline` e `motivoSemPedidoOnline` (`CARDAPIO_SEM_WHATSAPP`).
- `pedir-link` e `reenviar-link` recusam com o motivo, sem enviar nada.
- Prontidão: campo `semPedidoOnline`; o item de WhatsApp fica pendente quando nenhum número atende o cardápio.

**Painel**
- Cardápio público: "Esta loja ainda não recebe pedidos por aqui", "Revisar sacola" e "Continuar" desativados, checkout não abre. Acompanhar pedido já feito continua.
- Barra da loja: "Sem pedido online". Configurações > Loja: "Aberta, sem pedido online", com "Conectar WhatsApp".
- Gestão, ficha > Canais: "Sem pedido pelo cardápio".

Balcão, Atendente e iFood não foram tocados.

## Testes (resultado real)

- API: `dotnet test` filtrado (LojaSemWhatsapp, WabaPhoneAdaptador, Prontidao, ClienteAcesso, CardapioPublicPedido, CardapioPedidoWebService, ErrosOperacionais): **213 aprovados, 5 ignorados (sem banco), 0 falhas**. `dotnet build`: 0 erros.
- Painel: `npm run typecheck` ok; eslint das pastas tocadas: 0 erros (13 avisos); vitest das pastas tocadas: **283 aprovados**.
- `npm run build`: ok (rodado em cópia isolada do painel, para não mexer na `.next` do servidor da porta 3001).

## Falhas que não são minhas

Nenhuma nos filtros rodados.

## Só o navegador prova (fica com o dono, depois de publicar API e painel)

1. Cardápio da ZippyGo Restaurante: aviso na entrada, sacola sem "Continuar", sem checkout (inclusive reabrindo com sacola salva).
2. Cardápio da Lanchonete QA: igual a antes.
3. Painel da ZippyGo Restaurante e Gestão > ficha > Canais: o motivo aparece.

## Observação

O servidor de desenvolvimento da porta 3001 (outra sessão) estava respondendo 500 por módulo ausente na `.next`. Não mexi; basta reiniciá-lo.
