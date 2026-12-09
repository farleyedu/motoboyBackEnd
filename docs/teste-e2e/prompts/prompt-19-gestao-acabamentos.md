# Prompt 19 — Gestão: o que a ficha da loja mostra e acabamentos (P30 · M1 · M5)

Copie tudo abaixo da linha em uma sessão nova. Pode rodar **em paralelo com o 14 a 18**, desde que nenhum deles esteja mexendo na tela da Gestão (`src/features/gestao/`).

---

No reteste de 09/12/2026 a **ficha da loja na Gestão** continua sem mostrar o que o dono esperava (`docs/teste-e2e/entregas/reteste-09-12-handoff.md`, seções 3.3 e 3.4; `relatorio.md`, P30): M1 sem loja aberta/fechada, M2 só a contagem, M5 sem valor de pedido nem cliente. E há três acabamentos menores. Este prompt **começa perguntando**, porque parte disso é decisão de produto.

## Regras

- Responda em português. Painel `zippy-admin` (main), API `motoboyBackEnd` (master) se precisar de dado novo. **Commit e push só se eu pedir.** Não descarte mudança de outra IA. Não leia o projeto inteiro.
- Visual: padrão de Configurações (`src/ui/zippy/`, CSS Modules, sem MUI); corpo 13 px, nada acima de 24 px. Leia `AGENTS.md` do painel (§1).
- Privacidade: a Gestão é a Zippy olhando várias lojas. Não mostre dado de cliente final sem eu aprovar.

## Primeiro, me pergunte (uma mensagem, 3 perguntas, com sua recomendação em cada)

1. **Loja aberta/fechada na ficha (M1):** mostrar "Aberta até 23:00 / Fechada" na ficha e na lista de lojas? (Recomendação: sim, é só estado, sem dado pessoal.)
2. **Pedidos na ficha (M2/M5):** mostrar além da contagem os últimos pedidos com **número, valor e situação**, sem nome do cliente? (Recomendação: sim, sem cliente.)
3. **Cliente do pedido (M5):** a Gestão deve ver o nome/telefone do cliente final? (Recomendação: não; só a loja vê.)

Espere minha resposta antes de implementar os itens 1–3 abaixo. Os acabamentos A–C podem ser feitos já.

## O que fazer depois da resposta

1. Mostre na ficha o que eu aprovar, usando o que o servidor já tem; se faltar dado, diga qual rota nova seria preciso e implemente só o necessário.
2. Não edite `relatorio.md` nem `resultados.json`: quem registra resultado de teste é o prompt 20. Aqui só implemente.
3. Se eu disser "não" para algum item, deixe M1/M2/M5 documentados como "decidido: a Gestão não mostra" em `entregas/prompt-19.md`, para o teste parar de cobrar isso.

## Acabamentos (podem começar já)

- **A. `/apps/gestao/lojas` dá 404.** A lista é `/apps/gestao/carteira`. Faça `/apps/gestao/lojas` redirecionar para ela.
- **B. Ficha da loja em janela estreita (~555 px):** os botões ("Painel da loja", "Ativar", "Criar assinatura", "Dar extra", "Bloquear") ficam sobrepostos ao título "Caminho da loja", que quebra letra por letra. Ajuste o layout para a largura real (o dono usa notebook 14–16" a 90%). Teste na largura estreita.
- **C. Aba Motoboys da ficha** já melhorou ("Nenhum motoboy vinculado (o simulado não conta)", "SIMULADO · 2"). Só confira que continua assim depois das suas mudanças.


## Testes: só o que você mexeu

Rode **somente** os testes da área que você tocou, nunca a suíte inteira. Na API: `dotnet test --filter "FullyQualifiedName~<nome da classe ou área>"` (e `dotnet build` uma vez no fim). No painel: `npm run typecheck`; lint só das pastas tocadas (`npx eslint <pastas>`); `npx vitest run <pastas tocadas>`; `npm run build` **uma vez**, no fim. A suíte inteira só se você mexeu em código compartilhado (`src/ui/`, `src/lib/`, `src/utils/`, tipos comuns). **Se um teste de outra área falhar** (há falhas antigas conhecidas na suíte com banco), não investigue nem conserte: anote o nome dele em `entregas/prompt-N.md` em "falhas que não são minhas" e siga. Teste lento ou travado: pare, anote qual e siga com os demais.

## Ao terminar

Grave `docs/teste-e2e/entregas/prompt-19.md` (respostas que recebi, o que mudou, testes e resultado real, o que só o navegador prova). Veja "Testes: só o que você mexeu" acima.
