# Prompt 15 — Checkout do computador avança depois da confirmação por WhatsApp (P47)

Copie tudo abaixo da linha em uma sessão nova. **Rode antes do 16** (os dois mexem no cardápio público e no checkout). Pode rodar em paralelo com o 14, 17 e 18.

---

No reteste de 09/12/2026 (`docs/teste-e2e/entregas/reteste-09-12-handoff.md`, seção 3.2) o checkout do cardápio web, aberto no **computador**, **não avança sozinho** depois que o cliente confirma pelo WhatsApp. O dono: "a ideia é atualizar sozinho depois da confirmação; do jeito que está, ele quer que eu entre no celular e faça o pedido de novo, não faz sentido". Corrija.

**Leia primeiro (só estes):** o handoff seção 3.2, `docs/teste-e2e/prompts/prompt-11-seguranca-cliente.md` e `entregas/prompt-11b.md` (regras do P36: o link do robô identifica o cliente; digitar o telefone de outra pessoa **não** mostra dados), `AGENTS.md` do painel.

## Regras

- Responda em português. API `motoboyBackEnd` (master), painel `zippy-admin` (main). **Commit e push só se eu pedir.** Não descarte mudança de outra IA.
- Não leia o projeto inteiro (Grep/Glob, trechos). Não dispare WhatsApp real: teste com testes automáticos.
- **Segurança é regra, não preferência:** nada que faça o computador receber a sessão de um telefone cujo dono não abriu o link. Digitar o número de outra pessoa continua não mostrando nada.
- Visual: padrão de Configurações (`src/ui/zippy/`, CSS Modules, sem MUI).

## O que está errado

1. No computador: monta o pedido, informa o WhatsApp, toca "Receber link no WhatsApp". A tela mostra "Mandamos um link no seu WhatsApp" com abas Link e QR code.
2. O QR abre o WhatsApp no celular com "Olá! Quero receber o link do cardápio."; o robô responde com `.../cardapio/<id>?c=<código>`. Ao tocar, o cardápio abre **no celular**, com a sacola vazia.
3. O checkout do computador **fica parado**: não consulta o servidor (só um OPTIONS apareceu na rede). Recarregar volta a escolha para Entrega e deixa o telefone preenchido **não confirmado**.

Código (leitura): `src/app/components/apps/cardapio/checkout/useClienteAcesso.ts` guarda a sessão em `clienteSessionStorage` por loja e atualiza ao ouvir `storage` e `visibilitychange` (~43–81), o que só funciona no **mesmo navegador/aparelho**. `CheckoutDialog.tsx` só faz polling do acompanhamento do pedido (`POLL_MS`, ~550). O texto promete "Sua sacola fica guardada", mas a sacola só existe no navegador de origem.

## O que fazer

**Desenho recomendado (confirme no código que cabe; se não couber, explique antes de mudar):**
- Ao pedir o link, o computador gera um **token de espera** aleatório e de uso único, ligado àquele pedido de link. O servidor guarda a ligação token → telefone → código.
- Quando o **dono do WhatsApp abrir o link** (prova de posse), o servidor marca o token como confirmado. O computador consulta o servidor (polling curto, com limite de tempo e parada ao fechar a tela) e, ao ver "confirmado", **recebe a sessão do cliente** e mostra "WhatsApp confirmado" sozinho, **mantendo a sacola, a modalidade (Retirar/Entrega) e o telefone**.
- Token expira junto com o link e só entrega a sessão uma vez. Sem confirmação, nada é entregue.
- Se o dono do aparelho abrir o link **no computador** (mesmo navegador) continua funcionando como hoje.
- Ajuste os textos para dizer o que acontece de verdade (a sacola do computador **não** vai para o celular; ela fica onde está).
- Recarregar o computador no meio da espera mantém a espera (guarde o token na sessão do navegador) e não volta a modalidade escolhida.

Alternativas só se a recomendada não couber: QR que leva a sacola junto, ou não oferecer QR/link no computador. Decida com base no código e me diga o motivo.

## Testes

Servidor: token confirmado só depois de abrir o link; token de outro telefone não confirma; token expirado e reutilizado não entrega sessão; digitar telefone alheio não confirma nada. Painel: o checkout do computador muda para confirmado quando o servidor responde confirmado; para de consultar ao fechar; recarregar mantém a espera.

## Como provar

Repetir os passos 1–3 no navegador: depois de tocar o link no celular, o checkout do computador mostra "WhatsApp confirmado" sozinho, mantendo Retirar e a sacola, sem pedir o número de novo.


## Testes: só o que você mexeu

Rode **somente** os testes da área que você tocou, nunca a suíte inteira. Na API: `dotnet test --filter "FullyQualifiedName~<nome da classe ou área>"` (e `dotnet build` uma vez no fim). No painel: `npm run typecheck`; lint só das pastas tocadas (`npx eslint <pastas>`); `npx vitest run <pastas tocadas>`; `npm run build` **uma vez**, no fim. A suíte inteira só se você mexeu em código compartilhado (`src/ui/`, `src/lib/`, `src/utils/`, tipos comuns). **Se um teste de outra área falhar** (há falhas antigas conhecidas na suíte com banco), não investigue nem conserte: anote o nome dele em `entregas/prompt-N.md` em "falhas que não são minhas" e siga. Teste lento ou travado: pare, anote qual e siga com os demais.

## Ao terminar

Grave `docs/teste-e2e/entregas/prompt-15.md` (o que mudou, testes e resultado real, decisão tomada e por quê, o que só o navegador prova). Veja "Testes: só o que você mexeu" acima (filtro do cardápio/sessão do cliente).
