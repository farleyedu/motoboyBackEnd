# Entrega do prompt 9 — Pedidos, atendimento e clientes

Itens: P24, P27, P28, P29, P31, P34, P35, J2, J6. P25 só confirmado (existe `DesmarcarProntoAsync` em `ChatPedidoV2Controller`; não reexecutado no navegador).
Nada foi commitado nem publicado. Sem `dotnet build`, sem testes. `npx tsc --noEmit` no `zippy-admin` passou sem erros.

## Arquivos alterados

### motoboyBackEnd
- `Service/PedidoCoreService.cs` — P24: prazo da retirada deixa de ser 1 min. Balcão usa `TempoPreparoMin` da loja (padrão 20, `DefaultPreparoRetiradaMin`); retirada sem previsão no `BuildAsync` também usa o preparo.
- `Repository/TrackingRepository.cs` — P27: o map-state passa a enxergar cancelamento sem parada de rota (data do cancelamento via `pedido_evento`, tipo `cancelado`, quando a tabela existe). P28: `DeliveredToday` soma as entregas manuais (saiu da loja + entregue hoje), retirada não entra.
- `Service/AtendimentoRules.cs` — P35: frases rápidas ao motoboy e ao operador com acento.
- `Automation/Infra/SqlConversationRepository.cs` — P34: `AguardandoDesde` vira `NULL` quando a conversa não tem nenhuma mensagem.
- `Repository/RastreioRepository.cs` — J6: o aviso "saiu para entrega" usa o nome do cadastro (`clientes.nome`) quando `pedido.nome_cliente` está vazio ou é o texto "Cliente".

### zippy-admin
- `features/pedidos/v2/pedidosRules.ts`, `OrderDeck.tsx`, `OrderFocus.tsx`, `OrderDeck.module.css` — P24 (cartão de retirada: "Pronto em N min", "Pronto até", "Retirada no balcão/na loja", etapas Recebido → Na cozinha → Pronto → Retirado, sem bairro nem motoboy) e P31 (sobreposição de "min restantes" com o preço).
- `features/delivery/components/command/{OrderCard,OrderSituation,BaseSidebar,CommandListHead}.tsx`, `components/OrderPanels.tsx`, `map/orderPin.ts`, `hooks/useMapRendering.ts` — P24 no Modo Comando; P28: rótulo "N entrega(s) hoje" com explicação de que retirada não conta.
- `features/clientes/ClienteFicha.tsx` — P29: editar e excluir endereço (confirmação ao excluir), reaproveitando `clienteEnderecosApi` do Chat.
- `features/chat/clientes/bancada/entrega/{EntregaDaBancada.tsx,tela/Decisao.tsx,tela/Envios.tsx}` — P31: nome completo do motoboy em "Montar rota".
- `features/configuracoes/operar/ParaOperarScreen.tsx` — P31: "Começar a operar" recarrega as fases (hipótese, ver pendências).
- `features/delivery/simulator/SimulatedRider.tsx`, `features/atendimento/AtendimentoBotPanels.tsx`, `features/configuracoes/atendimento/PhoneTest.tsx` — P35: acentos; botões não aparecem duplicados; código `menu:2_servicos` vira texto legível (`regraLegivel`).
- `features/chat/clientes/regras/filaPorEspera.ts` — P34: conversa sem mensagem não é "esperando" (nem entra no contador).
- `features/chat/base/conversa.module.css` — P35: cabeçalho quebra linha e o nome tem largura mínima de 160px (não vira "Cli"/"+55 34" a 1280×800).
- `features/chat/base/mensagemLogica.ts` — J2: `*negrito*` do WhatsApp vira negrito no balão (além do `**negrito**` que já existia).

## O que o prompt 10 deve testar
1. **Retirada (P24):** criar pedido de balcão retirada sem previsão → prazo = tempo de preparo da loja (ou 20 min), não 1 min. No Pedidos e no Modo Comando: sem bairro, sem passos de motoboy/rota, etapas Recebido/Na cozinha/Pronto/Retirado, textos "Pronto em/até".
2. **Cancelados (P27):** cancelar um pedido que nunca teve rota → contador "cancelados" = quantidade no Histórico do dia.
3. **Entregues (P28):** marcar entrega manual (saiu + entregue) → "N entregas hoje" sobe; entregar retirada não sobe.
4. **Endereço (P29):** Clientes → ficha → editar endereço (não duplica) e excluir (pede confirmação, some da lista e do Chat).
5. **Cartão (P31):** "min restantes" e preço sem sobrepor em cartões estreitos; "Montar rota" com nome completo; "Começar a operar" muda a fase de "Implantação".
6. **Fila (P34):** conversa sem mensagem (cliente excluído) não conta no contador da doca nem no título da aba.
7. **Cabeçalho (P35):** 1280×800, nome e telefone legíveis; frases rápidas ao motoboy com acento; "Teste do robô" mostra botões uma vez e regra em português.
8. **J2/J6:** mensagem com `*texto*` aparece em negrito; aviso de saída usa o nome do cliente.

## Testes existentes que podem precisar de ajuste (não mexi)
- `Tests/Unit/AtendimentoRulesTests.cs` (~195): frases sem acento.
- Qualquer teste que cite "entregues hoje" ou o texto entre colchetes de `simulationLines`.
- `features/chat/clientes/regras/filaPorEspera.test.ts`: o helper `chat()` usa `excerpt: ""` mas `lastMessageAt` preenchido, então continua válido; adicionar caso "sem mensagem não espera".
- `PedidoCoreService`: testes que assumam `PrevisaoMinutos = 1` no balcão.

## Pendências e decisões
- **Decisão do usuário:** retirada **não** conta em "HOJE ENTREGUES"; o rótulo diz isso.
- **"Implantação" (P31):** a correção (recarregar as fases após "Começar a operar") é hipótese; não reproduzi. Se persistir, a causa está na fase gravada no servidor.
- O bairro "Centro" ainda é gravado no pedido de balcão retirada; apenas deixou de aparecer na interface.
- J6: a consulta de candidatos agora faz `LEFT JOIN clientes cl ON cl.id = p.cliente_id`; confirmar em banco real (esquema core).
- P34: não investiguei a exclusão em si (soft delete vs. apagar); a regra "sem mensagem não conta" cobre o caso relatado.
- Áreas proibidas (prompt 6) não foram tocadas.
