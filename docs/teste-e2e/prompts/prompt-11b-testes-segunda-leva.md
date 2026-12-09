# Prompt 11b — Terminar os testes da segunda leva (continuação do prompt 10)

Copie tudo abaixo da linha em uma sessão nova. Roda **sozinho**, depois que o prompt 11 terminou (o 11 deixa arquivos sem commit nos mesmos repositórios). Substitui o resto do prompt 10, que foi interrompido.

---

O prompt 10 (testes das correções dos prompts 6 a 9) foi interrompido no meio das suítes completas. Sua tarefa é **terminar o que falta, sem refazer o que ele já fez**: investigar as falhas novas, consertar o que for regressão das correções e fechar com um relatório. **Não abra o navegador**: o reteste no navegador é todo do prompt 12.

**Leia primeiro:** `motoboyBackEnd/docs/teste-e2e/prompts/prompt-10-testes-e-fechamento-2.md` (o método), `prompt-5-testes-e-fechamento.md` (o mesmo método, mais detalhado), `relatorio.md` (P1–P35), `entregas/prompt-6.md` a `prompt-9.md` e `entregas/prompt-11.md` (se existir), e `git status` nos repositórios.

**Repositórios** (raiz = `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`): API `motoboyBackEnd` · painel `zippy-admin` · app `zippygo-motoboy`.

## O que o prompt 10 já fez (09/12/2026, conferido no disco)

1. **Compilou** API e painel; checou os tipos do app do motoboy (mudanças do prompt 7 ainda sem commit em `zippygo-motoboy`).
2. **Testes novos da API** (sem commit, em `motoboyBackEnd`): `Tests/Integration/GestaoCriacaoDatabaseTests.cs` (P1/P2/P6/P8), `CrmLojaHerdaLeadDatabaseTests.cs` (P11), `ProntidaoCanalDatabaseTests.cs` (P21), `RiderWorkSemRemuneracaoDatabaseTests.cs` (P19), `Tests/Unit/ProntidaoVisoesTests.cs` (P10/P18), e mudanças em `ImplantacaoDatabaseTests.cs` (pedido cancelado fora do resumo e da contagem do dia), `RiderWorkDatabaseTests.cs`, `DiaOperacaoRegrasTests.cs`, `AtendimentoRulesTests.cs` (textos com acento, P35). Ele disse: 28 passam no código novo e os 3 novos falham no velho.
3. **Uma correção de código:** `Service/ProntidaoService.cs` `LerCanaisAsync` (P21: só troca de número entre lojas conta para "WhatsApp recebendo").
4. **Testes novos do painel** (sem commit, em `zippy-admin`): `src/features/correcoesPrompts6a9.test.ts` (P4, P10, P34, J2, retirada) e testes atualizados em `whatsappDaLoja.test.ts` (P2 agora manda `proprio_depois`) e `storeControlRules.test.ts` (P22 `proxima`). Ele disse: 11 passam; os 8 novos falham no código velho.
5. **Suítes completas**, rodadas em cópias na pasta temporária `C:\Users\farley.silva\AppData\Local\Temp\claude\s\532499564798\scratchpad\` (worktrees `base-api` = 628f966, `cur-api`, `base-admin` = 479e780, `cur-admin`; resultados em `trx\base.trx`, `trx\atual.trx`, `vitest-base.json`, `vitest-cur.json`). Comparação por nome:
   - **API:** base 171 falhas, atual 184; **19 novas**, 6 consertadas. Novas:
     - `DeliverySyncDatabaseTests` (5): `AplicarARegraNaoMexeEmLancamentoQueJaEntrouNumAcerto`, `ComRegraPorEntregaOAcertoRecusaAtePrecificarEAplicarPrecificaOLancamento`, `RegraPorPeriodoNaoTravaOAcertoDeEntregaSemValor`, `SemRegraNenhumaOAcertoFechaComODinheiroDoClienteESemGanho`, `SemRemuneracaoAEntregaSaiEOLancamentoFicaSemValor` — **provável regressão do P19** (despacho sem remuneração).
     - `CrmLojaHerdaLeadDatabaseTests.Cnpj_de_outra_loja_ou_incompleto_fica_vazio_e_a_loja_nasce_mesmo_assim` (teste novo do 10 que falha no código atual: o teste ou o P11 está errado).
     - `ClienteEnderecosDatabaseTests.Sessao_persistente_expira_revoga_e_nao_atravessa_lojas` (provável efeito do prompt 11: sessão de 7 dias).
     - `UsuariosIsolamentoDatabaseTests.GerenteDaLojaNaoEntregaPermissaoQueNaoTem` e `GerenteNaoCriaNemPromoveParaPapelDeGestao(papel: "gerente_estabelecimento")` (verifique se é do P2/P6: gerente criado junto com a loja).
     - `AgentesDatabaseTests.DezCliquesJuntosCriamUmSoAgente`, `ChatNovoDatabaseTests.EsperaEmSqlBateComARegraEmDadosAleatorios`, `GestaoBaixaVendasDatabaseTests.Baixa_so_de_venda_concluida_...`, `GestaoCaixaListasDatabaseTests.DesativarERenomearPadrao...`, `GestaoDespesasCadastrosDatabaseTests.Conta_fixa_editada_e_reativada_com_historico`, `GestaoEquipeAtividadeDatabaseTests.Entregas_do_turno_...`, `GestaoTempoRealDatabaseTests.Aviso_fora_do_livro_sai_so_no_commit`, `GestaoVendasFichaDatabaseTests.Ficha_persiste_...`, `MesasNucleoDatabaseTests.Configuracao_grava_historico_e_repetir_nao_duplica`, `PrintingDatabaseTests.RenamingStationAndRemovingPrinterKeepRulesConsistent` (podem ser instáveis — concorrência, dados aleatórios — ou efeito do `GestaoRepository`/serviços padrão do P1–P9).
   - **Painel:** base 3 falhas, atual 5; **2 novas**: `AtendimentoBotPanels.test.tsx` "testar atendimento mostra a conversa, a regra aplicada e bloqueia enviar sem texto" (o arquivo tem mudança sem commit — veja de quem é) e `PedidosAguardandoMenu.test.tsx` "sem permissão ou sem o módulo não aparece" (P24/P31?).
   - As 171 falhas da base existem antes de qualquer correção: não são do seu escopo, só não podem aumentar.

## O que fazer

1. **Antes de tudo:** veja se as cópias e os resultados acima ainda existem. Se sim, aproveite-os; não rode as suítes de novo só para ter a lista. Se o prompt 11 já terminou, as mudanças dele estão no disco sem commit: separe o que é do 11 (link do cardápio: `ClienteAcesso*`, `ClienteLinkCardapio*`, `CardapioPedidoWeb*`, `CardapioPublic*`, `Atendimento/**`, `cardapio/checkout/**`, `linkDoCardapio*`, migrações `20261229_*`) e não mexa nelas.
2. **Cada uma das 19 + 2 falhas novas:** rode isolada, 3 vezes, no código atual e na base. Classifique: **instável** (falha às vezes nas duas), **regressão** (passa na base, falha sempre no atual — ache qual prompt mudou o quê), **teste desatualizado** (a mudança foi pedida; atualize o teste e diga qual P/decisão justifica), **efeito do prompt 11** (só anote; é do 11).
3. **Conserte as regressões** dos prompts 6–9 (DeliverySync/P19 primeiro), com o teste que falhava passando. Não mude comportamento pedido pelo dono: P19 = despachar sem remuneração, lançamento sem valor e aviso.
4. **Rode de novo as suítes completas** (API e painel) no estado final e compare por nome com a base: nenhuma falha nova sem explicação. App do motoboy: `npx tsc --noEmit` e os testes dele.
5. **Limpe:** pare e apague o cluster PostgreSQL e as worktrees do prompt 10 (`git worktree remove` das quatro pastas acima e da pasta `pg`), e o seu, ao terminar (pouco espaço no C:). Não mexa em outras worktrees (`.claude-worktrees`, `.codex-worktrees`).

## Regras

- Responda em português. **Não abra o navegador** (é do prompt 12). Não faça commit nem publique sem eu pedir. Render: só leitura.
- Fora do escopo: P36 (prompt 11) e P30 parte 2/3 (esboço do prompt 7 aguardando o dono).
- Testes de banco: PostgreSQL portátil em `motoboyBackEnd/obj/delivery-validation/postgres/bin`, cluster na pasta temporária.
- Não mexa na tabela de fluxos do `relatorio.md` (é do 12).

## Ao terminar

Escreva `docs/teste-e2e/entregas/prompt-11b.md`: para cada P dos prompts 6–9, o que mudou, qual teste prova e se passou; a lista das 21 falhas novas com a classificação e o que foi feito; números finais das suítes (base × atual); o que ficou sem verificar e precisa do navegador (para o prompt 12); decisões pendentes minhas. Me dê um resumo curto.
