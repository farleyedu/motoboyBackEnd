# Prompt 7 — Prontidão da loja e o que a Gestão enxerga

Itens: P10, P12, P13, P18, P19, P21, P30 (só os números errados; o resto espera o esboço), P33, P35 (calendário do teste).
Sem testes escritos e sem suíte rodada (prompt 10). `npx tsc --noEmit` no painel passou limpo; no app ZippyBoy só sobram os erros antigos de tipos do jest em `*.test.ts`. `dotnet build` não rodado. Nada commitado.

---

## A. Uma fonte de prontidão (P18, P12, P10)

### P18 — Gestão e loja contam a mesma coisa
- `Service/ProntidaoRegras.cs`: novo `Contagem(itens)`. O grupo de infraestrutura conta como **um** item nas duas visões
  (antes: 6 na Gestão, 1 na loja). `Avaliar` usa essa contagem para `Percentual` e `PendenciasBloqueantes`.
- `Acompanhamento/Implantacao/ImplantacaoModelos.cs`: `ItemImplantacaoDto` ganhou `SoGestao` e `Prontidao` (código do item
  espelhado); `ImplantacaoDto` ganhou `Prontidao` (`ProntidaoNaFichaDto`: percentual, pendências, pode operar, pendentes só da
  Gestão e os itens da loja).
- `Acompanhamento/Implantacao/ImplantacaoRegras.cs`: `EspelhoDaProntidao` (cardapio→produto_vendavel, area_entrega→raio_entrega,
  whatsapp→whatsapp_recebendo). `AplicarProntidao` faz o item da implantação seguir a prontidão (ok/nao_se_aplica = feito);
  `Marcar` põe o código espelhado ou `SoGestao = true` (pedido de teste, dono entrou etc.).
- `Acompanhamento/Implantacao/ImplantacaoService.cs`: recebe `IProntidaoService` (opcional, DI já registrado); quando a loja
  existe lê a prontidão na visão da loja e monta `Prontidao`. **Mudança de comportamento:** `pendentes` (que também trava as
  passagens via `IImplantacaoPendencias`) passou a ser `prontidão.PendenciasBloqueantes + pendentes só da Gestão`.
- Painel `features/gestao/acompanhamento/fichas/`: `implantacaoApi.ts` (tipos), `implantacaoRegras.ts` (anel = percentual da
  loja; título "Falta N para operar"; subtítulo "Loja X% pronta · N no "Para operar" da loja + N só da Gestão"),
  `Implantacao.tsx` (bloco **"Para operar" da loja** no topo de ParaOperar, com o que falta e quem resolve; selo "só da Gestão";
  texto de "Pronta" cita o percentual), `Implantacao.module.css` (`.soGestao`).
- Texto da ficha conforme a fase: `fichaNova/regras/agora.ts` (sem plano: "nada é cobrado no teste" / "na implantação" /
  "a loja opera sem cobrança") e `fichaNova/plano/regras.ts` (`fraseDaSituacao` recebe `status`; operando sem plano diz que nada
  está sendo cobrado).

### P12 — Um só "Cadastro %"
- `features/configuracoes/loja/lojaRules.ts`: evento `CADASTRO_SALVO`; `completionPercent` é a única conta.
- `LojaScreen.tsx`: o percentual e o selo do topo usam o **salvo** (não o rascunho); ao salvar dispara `CADASTRO_SALVO`.
- `SettingsDock.tsx`: deixou de usar `completude.percentual` do servidor (lido uma vez); calcula com `missingSections` +
  `completionPercent` sobre os dados salvos e recarrega no evento.

### P10 — Indicador de zona do Delivery
- `features/configuracoes/delivery/journeyRules.ts`: `temAreaDeEntrega(raioKm, zonas)` = raio > 0 ou zona ativa (mesma regra da
  prontidão). Rótulo "Raio ou zona de entrega".
- `DeliveryJourney.tsx`: usa essa regra (antes contava qualquer taxa ou zona).

## B. Despachar sem remuneração (P19 — decidido: pode)
- `Service/MotoboyWorkService.cs`
  - `CaptureQuote`: sem regra (`plan == null`) só retorna, sem erro. A oferta fica com `Earnings = null`, então o aceite não
    exige `expectedVersion` (`PedidoQueueRepository.Oferta.cs:166`); a entrega vira lançamento com `mode/amount` nulos.
  - `CreateSettlement`: entrega sem valor não bloqueia mais o acerto, **exceto** quando o motoboy tem regra por entrega/distância
    (422 `SETTLEMENT_UNPRICED`: "N entrega(s) saíram sem remuneração definida. Use "Aplicar a regra a pedidos antigos"…"). Com
    regra por período ou sem regra, acerta: o dinheiro da loja conta, o ganho fica sem valor.
  - `Backfill`: primeiro precifica os lançamentos sem valor e ainda não acertados (UPDATE mode, plan_id, amount, distance_km,
    backfilled_by), depois segue o caminho antigo.
- `Service/ProntidaoRegras.cs`: mensagem do item `remuneracao_padrao` (recomendado, não bloqueia): "Sem remuneração definida, as
  entregas saem normalmente, mas sem registro do ganho do motoboy (acerto e relatórios ficam sem valor)."
- Painel
  - `features/configuracoes/remuneracao/AvisoSemRemuneracao.tsx` (novo): faixa discreta "Entrega sem remuneração definida ·
    Definir agora" → `/apps/configuracoes/remuneracao`. Só aparece se a loja não tem padrão; **uma vez por sessão**
    (`sessionStorage 'zippy:aviso-sem-remuneracao'`), fechável.
  - `features/zippy-gestao/caixa/ColunaDespachar.tsx`: mostra a faixa no topo (cobre o Caixa e o modal de rota de Pedidos v2,
    que reusa a coluna). Não pus na bancada do chat nem no `RouteComposer` (outras áreas).
  - `RemuneracaoScreen.tsx`: mesmos dizeres do "Para operar".
  - `RiderRows.tsx`: lançamento sem valor e acerto só com lançamentos sem valor mostram "sem remuneração definida" (não R$ 0,00).
  - `features/delivery/operations/contracts.ts`: `RouteStop.earnings` (opcional) e `features/delivery/simulator/RouteReceiveModal.tsx`:
    aviso "Ganho não informado pela loja" na oferta do Simulador (inteira ou "em parte dos pedidos").
- App ZippyBoy (`zippygo-motoboy`): `src/delivery/offerDetails.ts` e `src/ui/OfferEarnings.tsx` → "Ganho não informado pela
  loja"; `app/(motoboy)/ganhos.tsx`, `historico.tsx`, `rotaHistorico.tsx`, `historicoRotas.tsx`, `reciboHistorico.tsx`,
  `acerto.tsx` → "Sem remuneração definida" no lugar de "Não registrado"/R$ 0,00.
- Não existe `docs/teste-e2e/entregas/prompt-4.md` (citado no prompt); segui só a decisão do prompt 7.

## C. WhatsApp depois de mudar de loja (P21)
- `Service/ProntidaoRegras.cs`: `CanalEstadoLeitura.DesdeNaLoja`. Com ele, "recebendo" exige recebimento (ou envio ok, no número
  da Zippy/central) **depois** da chegada nesta loja. Pendência: "O número chegou a esta loja e ainda não recebeu mensagem por ela."
- `Service/ProntidaoService.cs`: lê `MAX(created_at_utc)` de `canal_whatsapp_auditoria` onde o destino é esta loja e a origem é
  outra; três níveis de `Seguro` (sem a tabela de auditoria cai na consulta antiga).

## D. "Quando o plano começar" (P13)
- `features/comercial/FasesDaLoja.tsx`: sem plano escolhido não lista nada como "Sai": "Ainda sem plano escolhido: nada sai agora.
  Os módulos do teste continuam se a loja contratar um plano com eles." Com plano: "Sai X · não está no plano, continua se contratar".

## E. Saúde da loja na Gestão (P30) — só os números errados
- **Cancelado contava como pedido:** os filtros usavam `status_pedido <> 6` (6 = Rascunho); Cancelado é **4**. Agora
  `NOT IN (4, 6)` em `Acompanhamento/Saude/SaudeSql.cs`, `Acompanhamento/Resumo/ResumoLojaSql.cs`,
  `Acompanhamento/Dias/DiasOperacaoSql.cs` e `Service/GestaoCentralService.cs` (lista de Lojas). Vale para uso do teste, sugestão
  de plano, queda de pedidos, mapa/gráfico e dias de operação.
- **Calendário do teste "0/0, nenhum dia com horário" (P35):** `Acompanhamento/Dias/DiaOperacaoRegras.cs` `Avaliar`: dia com
  pedido é **operou**, mesmo sem abertura registrada, antes do horário ou em dia sem horário (antes: aguardando/folga).
- **USO "—" na lista de Lojas:** `features/gestao/carteira/CarteiraScreen.tsx` escreve o número embaixo das barras ("N pedidos
  em 7 dias" / "nenhum em 7 dias" / "sem pedidos ainda"); barras zeradas pareciam um traço. (A coluna continua oculta abaixo de
  1100 px.)
- **Vinculados com simulado:** `Service/GestaoCentralService.cs` `MotoboysDaLojaAsync` devolve também o simulado ativo com
  `Simulado = true`; `features/gestao/loja/LojaAbas.tsx` não conta como vinculado e mostra à parte ("Simulado · 1", "+ 1 simulado
  (não conta)"); `gestaoApi.ts` (campo); `configuracoes/equipe/useMotoboysDaLoja.ts` filtra o simulado.
- O resto da parte E (filtro de período, faixa "Agora", sinais, linha de argumento, cor da lista, constantes) **espera o esboço**.

## F. iFood (P33)
- `features/gestao/plataforma/PlataformaScreen.tsx`: `conexaoViva` (status ≠ revoked/disabled e saúde ≠ disconnected). Contagem,
  "com problema" e o alerta "iFood pede atenção" só com conexões vivas; desfeitas aparecem num bloco "Desconectadas · N", sem
  "Conferir agora", "Desconectar" nem a chave "Entrega Zippy"; o resumo diz "· N desconectada(s)".
- `features/ifood/IfoodStoreSettings.tsx`: os selos (Integração, Eventos, Importação…) só ficam verdes com vínculo autorizado.

---

## Casos de teste para o prompt 10

Prontidão / implantação
1. Mesma loja: `ProntidaoRegras.Avaliar` visão loja e visão Gestão dão o mesmo `Percentual` e `PendenciasBloqueantes`
   (infra pendente conta 1 nas duas).
2. Ficha: item `cardapio` vira feito quando `produto_vendavel` está ok na prontidão, mesmo sem o fato antigo; `pedido_teste` sai
   com `SoGestao = true`.
3. `ImplantacaoService` com prontidão: `Pendentes = PendenciasBloqueantes + só da Gestão`; sem loja (ou sem serviço), conta antiga.
   Passagem de fase travada enquanto houver pendência da prontidão.
4. Ficha mostra "Falta N para operar" e "Loja X% pronta" com o mesmo X do "Para operar" da loja.
5. Cadastro: editar sem salvar não muda o % do topo nem do dock; salvar muda os dois juntos (evento `CADASTRO_SALVO`).
6. Delivery: raio 0 e nenhuma zona ativa → indicador pendente; só taxa cadastrada → continua pendente; raio 3 → ok.

Remuneração
7. Loja sem padrão e motoboy sem regra: despachar e aceitar a oferta funciona (sem 4xx); a oferta vem com `earnings = null`;
   aceitar sem `expectedVersion` passa.
8. Concluir essa entrega cria `delivery_rider_work_entries` com `amount` nulo e `store_cash` certo.
9. Acerto: sem regra (ou regra por período) acerta com o lançamento sem valor; com regra por entrega/distância → 422
   `SETTLEMENT_UNPRICED`; depois de "Aplicar a regra a pedidos antigos" o lançamento ganha valor e o acerto passa.
10. Backfill não mexe em lançamento já acertado.
11. Faixa "Entrega sem remuneração definida" aparece no despacho só sem padrão, uma vez por sessão; some depois de fechar.
12. Simulador e app: oferta sem ganho mostra "Ganho não informado pela loja"; ganhos/histórico/acerto mostram "Sem remuneração
    definida" em vez de R$ 0,00.

WhatsApp
13. Canal movido da loja A para B: em B fica pendente ("chegou a esta loja e ainda não recebeu…") até chegar mensagem depois do
    movimento, mesmo com webhook "recebendo" e `ultimo_recebimento_em` antigo.
14. Sem `canal_whatsapp_auditoria`: cai na consulta antiga sem erro.

Plano
15. `FasesDaLoja` sem `planoNome` não renderiza "Sai"; com plano renderiza "Sai X · não está no plano, continua se contratar".

Gestão
16. Pedido cancelado (status 4) não entra em `Pedidos7d/28d`, no uso do teste, no resumo nem nos dias.
17. `DiaOperacaoRegras.Avaliar`: dia com pedidos e sem abertura → operou; dia sem horário e com pedidos → operou; sem pedidos
    segue igual (aguardando/nao_abriu/folga).
18. Lista de motoboys da Gestão: simulado ativo vem com `simulado: true`, não entra em "Vinculados", aparece em "Simulado";
    simulado inativo não vem.
19. Plataforma: conexão revogada não entra em "loja(s) conectadas" nem em "com problema"; com só desfeitas, nada "pede atenção".
20. Tela iFood da loja sem merchant: nenhum selo verde.

Testes existentes que provavelmente mudam
- `ProntidaoRegrasTests` (percentual/pendências com infra), testes da implantação (pendentes e passagens), `implantacao.test.tsx`
  (status/anel), `fichaNova` `agora.test.ts` e `plano/regras.test.ts` (textos sem plano), `lojaRules`/`SettingsDock` (percentual),
  `journeyRules` (rótulo e regra), `fasesRegras.test.tsx` (continua passando: o caso tem `planoNome`), testes do
  `MotoboyWorkService` que esperavam `RIDER_PAY_PLAN_REQUIRED` ou acerto recusado, testes do app com "Ganho não informado" /
  "Remuneração indisponível" / "Não registrado".

## Decisões
- P19: despachar sem remuneração é permitido; o lançamento fica sem valor (não R$ 0,00) para não perder o dinheiro da loja no
  acerto. Acerto só trava quando existe regra por entrega/distância que poderia precificar.
- P18: a prontidão da loja é a fonte; a implantação só acrescenta o que é da Gestão.
- P30: simulado não conta como vinculado (mostrado à parte). Dia com pedido conta como operado.
- P33: conexão desfeita fica visível, mas fora da contagem e do alerta.

## Esboço pendente (parte E) — aguardando aprovação
Ver o resumo para o usuário no fim da sessão; nada disso foi implementado.
