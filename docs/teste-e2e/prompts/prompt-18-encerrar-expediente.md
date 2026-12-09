# Prompt 18 — Encerrar expediente tem botão e destrava o Caixa (P45 · F9)

Copie tudo abaixo da linha em uma sessão nova. Pode rodar **em paralelo com o 14, 15, 16 e 17**.

---

No reteste de 09/12/2026 não existe como **encerrar o expediente** em nenhuma tela. O painel de opções da loja (clicar em "Aberta até 23:00") só tem "Fechar agora" e "Alterar horário". A função `closeDay` (`zippy-admin/src/features/delivery/operations/operatorApi.ts:269`) existe e **ninguém chama**. Consequência real: o **Caixa de 07/12 continua aberto** ("passou do fim do expediente há 36 h"), o que bloqueia venda de balcão e a abertura do caixa de hoje. Corrija. Detalhe em `docs/teste-e2e/entregas/reteste-09-12-handoff.md` (3.4 e 7) e `relatorio.md` (P45).

## Regras

- Responda em português. API `motoboyBackEnd` (master), painel `zippy-admin` (main). **Commit e push só se eu pedir.** Não descarte mudança de outra IA. Não leia o projeto inteiro.
- Visual: padrão de Configurações (`src/ui/zippy/`, `Modal`, CSS Modules, sem MUI). Texto curto em português do Brasil.
- Não feche caixa nem expediente de loja real em produção para testar: use testes automáticos.
- Regra de produto já definida: **só a Gestão bloqueia cliente**; encerrar expediente não bloqueia nada.

## O que fazer

1. **Ache o que `closeDay` faz no servidor** (rota, o que muda no expediente, no Caixa, nos motoboys online e nos pedidos abertos). Me diga em poucas linhas antes de ligar um botão a ela.
2. **Botão "Encerrar expediente"** no painel de opções da loja, ao lado de "Fechar agora" (**local padrão; se achar um lugar melhor, diga por quê e use**). Abre confirmação no `Modal` do Zippy que lista o que vai acontecer: pedidos ainda abertos, motoboys em rota, caixa aberto. Se houver pedido em aberto ou motoboy em rota, o botão **avisa e pede confirmação explícita**, nunca encerra no escuro.
3. **O Caixa travado de 07/12:** definir como ele sai desse estado pelo painel (encerrar o expediente do dia passado e/ou fechar o caixa antigo), sem apagar valor. Se precisar de decisão de negócio (o que fazer com o dinheiro não conferido), **pare e me pergunte**.
4. **Simulador:** corrija o que o P45 também registrou: ficar online logo depois de ficar offline dá "O attemptId pertence a uma sessão já encerrada" até recarregar. Ao reconectar, gerar nova tentativa.
5. Testes: encerrar expediente muda o estado esperado no servidor; o botão aparece e chama a rota; confirmação lista pendências; reconexão do Simulador após offline funciona; o Caixa antigo deixa de bloquear a venda de balcão.

## Como provar

No navegador (Lanchonete QA): abrir o painel da loja, tocar "Encerrar expediente", confirmar, ver o Caixa liberado e a loja fechada para o dia. No Simulador: Ficar offline e Ficar online em seguida sem recarregar.


## Testes: só o que você mexeu

Rode **somente** os testes da área que você tocou, nunca a suíte inteira. Na API: `dotnet test --filter "FullyQualifiedName~<nome da classe ou área>"` (e `dotnet build` uma vez no fim). No painel: `npm run typecheck`; lint só das pastas tocadas (`npx eslint <pastas>`); `npx vitest run <pastas tocadas>`; `npm run build` **uma vez**, no fim. A suíte inteira só se você mexeu em código compartilhado (`src/ui/`, `src/lib/`, `src/utils/`, tipos comuns). **Se um teste de outra área falhar** (há falhas antigas conhecidas na suíte com banco), não investigue nem conserte: anote o nome dele em `entregas/prompt-N.md` em "falhas que não são minhas" e siga. Teste lento ou travado: pare, anote qual e siga com os demais.

## Ao terminar

Grave `docs/teste-e2e/entregas/prompt-18.md` (o que `closeDay` faz, o que mudou, testes e resultado real, decisão que ficou comigo, o que só o navegador prova). Veja "Testes: só o que você mexeu" acima (filtro de expediente/caixa).
