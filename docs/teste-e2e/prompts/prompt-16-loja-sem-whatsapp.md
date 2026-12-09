# Prompt 16 — Loja sem WhatsApp não recebe pedido online (P44 · E7)

Copie tudo abaixo da linha em uma sessão nova. **Rode depois do 15** (os dois mexem no cardápio público e no checkout). Pode rodar em paralelo com o 14, 17 e 18.

---

No teste de 07/12 e no reteste de 09/12 a loja **"ZippyGo Restaurante"** (id `97c5d396-a42c-47de-8f21-a38c3f79d118`), **sem número de WhatsApp conectado**, continua assim no cardápio público: "Aberto para pedidos · Até 40 min", o cliente monta a sacola, chega em "Finalizar pedido" e pede o WhatsApp dele, **sem nenhum aviso**. Em 07/12 o link/QR levava a um número que era de **outra loja** (a Lanchonete QA). Corrija.

**Leia primeiro (só estes):** `docs/teste-e2e/relatorio.md` seção "P44" (linhas ~364–395) e a "Reteste de 09/12", handoff seção 9, `entregas/prompt-11b.md`, `AGENTS.md` do painel.

## Regras

- Responda em português. API `motoboyBackEnd` (master), painel `zippy-admin` (main). **Commit e push só se eu pedir.** Não descarte mudança de outra IA.
- Não leia o projeto inteiro (Grep/Glob, trechos). **Não dispare WhatsApp real.** Para descobrir qual número o link usa, leia o código e escreva teste; não peça link para telefone nenhum.
- Visual: padrão de Configurações (`src/ui/zippy/`, CSS Modules, sem MUI). Texto curto em português do Brasil, sem jargão.

## O que fazer

1. **Descubra primeiro, sem mudar nada:** de onde sai o número do link/QR quando a loja não tem canal (WABA) conectado. Há o atalho do número de teste em `SqlWabaPhoneRepository.cs` (~61–78) e o cadastro antigo da loja. A Lanchonete QA usa o "Número de teste da Zippy, compartilhado entre lojas". Me diga em 5 linhas qual caminho vale hoje e quais lojas reais seriam afetadas se o atalho sair. **A decisão de remover o atalho do número de teste é minha:** se for preciso removê-lo para corrigir, pare e me pergunte antes.
2. **Sem canal conectado, a loja não recebe pedido online.** O servidor expõe isso na informação pública da loja (por exemplo `aceitaPedidoOnline` + motivo `CARDAPIO_SEM_WHATSAPP`, que hoje "não chega a aparecer").
3. **Cardápio público:** no lugar de "Aberto para pedidos", mostrar um aviso claro na entrada ("Esta loja ainda não recebe pedidos por aqui"), **bloquear** "Revisar sacola/Continuar" e o checkout, e nunca montar link/QR com número que não é da loja. Quem já tem sacola salva vê o aviso ao reabrir.
4. **Painel da loja e Gestão:** a loja sem canal não pode aparecer como "pronta para operar" nem "Recebendo pedidos"; mostrar o motivo e levar para Configurações > Atendimento. Na Gestão, ficha > Canais, mostrar o mesmo estado.
5. **Pedido que chegar por outro canal** (balcão, Atendente, iFood) não é afetado.
6. Testes: servidor devolve `aceitaPedidoOnline = false` sem canal e `true` com canal; criar link sem canal falha com o motivo e **não** usa número de outra loja; o cardápio bloqueia o checkout; com canal tudo segue igual.

## Como provar

No navegador, o cardápio da ZippyGo Restaurante mostra o aviso e não deixa chegar ao checkout; o da Lanchonete QA (com canal) continua normal. Conferir também com o que `fluxos.md` diz de E7.


## Testes: só o que você mexeu

Rode **somente** os testes da área que você tocou, nunca a suíte inteira. Na API: `dotnet test --filter "FullyQualifiedName~<nome da classe ou área>"` (e `dotnet build` uma vez no fim). No painel: `npm run typecheck`; lint só das pastas tocadas (`npx eslint <pastas>`); `npx vitest run <pastas tocadas>`; `npm run build` **uma vez**, no fim. A suíte inteira só se você mexeu em código compartilhado (`src/ui/`, `src/lib/`, `src/utils/`, tipos comuns). **Se um teste de outra área falhar** (há falhas antigas conhecidas na suíte com banco), não investigue nem conserte: anote o nome dele em `entregas/prompt-N.md` em "falhas que não são minhas" e siga. Teste lento ou travado: pare, anote qual e siga com os demais.

## Ao terminar

Grave `docs/teste-e2e/entregas/prompt-16.md` (o que mudou, testes e resultado real, a resposta do item 1, decisão que ficou comigo e o que só o navegador prova). Veja "Testes: só o que você mexeu" acima (filtro da loja pública/WABA).
