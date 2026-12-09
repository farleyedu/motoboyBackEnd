# Prompt 12 — Reteste final do teste de ponta a ponta

Copie tudo abaixo da linha em uma sessão nova. Roda **sozinho**, depois que os prompts 1 a 11 e o **11b** terminaram (e foram commitados e publicados, se o reteste for na Render).

---

Refaça no navegador, de verdade, tudo o que **não passou** no teste de ponta a ponta da Zippy de 07/12/2026, agora que as correções (prompts 1 a 11) foram feitas. Você atua como QA: opera pela loja (gerente/atendente) e confere pela Gestão se cada ação aparece lá.

**Leia primeiro:** `motoboyBackEnd/docs/teste-e2e/README.md` (papel, ambiente, pergunta de negócio), `fluxos.md` (o passo a passo de cada fluxo), `relatorio.md` (o resultado de 07/12 e os P__), e `entregas/prompt-1.md` a `prompt-9.md`, `prompt-11.md` e `prompt-11b.md` (o que mudou, os testes automáticos e as decisões do dono). **O prompt 10 foi interrompido e o 11b não abre o navegador: nenhum fluxo foi retestado no navegador ainda — é tudo seu.** Leia em `entregas/prompt-11b.md` o que ficou "sem verificar, precisa do navegador".

**Repositórios** (raiz = `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`): API `motoboyBackEnd` · painel `zippy-admin` · app `zippygo-motoboy`.

## Regras

- Responda em português. **Não corrija nada**: só teste e registre. Não faça commit nem publique sem eu pedir.
- Ambiente: pergunte se é a Render + Vercel ou local antes de começar. Use só a loja de teste "Lanchonete QA" (e a "ZippyGo Restaurante" para o E7). Espere eu entrar com as contas; nunca digite senha.
- Passo que precisa de mim (celular com o app ZippyBoy, WhatsApp chegando no celular, impressora, maquininha, iFood sandbox): me peça e espere.
- Anote a versão testada (`git rev-parse --short HEAD` nos repositórios e o deploy, se for na Render/Vercel).

## O que retestar

1. **Todos os ❌ e ⚠️** da tabela do `relatorio.md` (34 fluxos), na ordem dos grupos A → M. Inclui os da segunda leva (prompts 6–9): A2, A3, A4, A6, B1, B4, B5, C3, C4, D2, E1, F3/F4 (cartão de retirada), F6, H7 (entregues), K3, M1–M5 e J2/J6.
   - Os ✅ que já estão no `zippy-admin/testes/ponta-a-ponta/resultados.json` de 09/12 (fase 1) **não** precisam ser refeitos, salvo pelo item 4.
2. **Os ⛔ que estavam bloqueados por defeito** e agora podem rodar: H2, H4, H5, H6, H8, F8 (dependiam do P20); F9 (encerrar expediente); E9 (pronto para retirada); E11 (cliente cancelar, se o dono aprovou no prompt 3).
3. **Os ⛔ que dependem de mim** (G1–G4 com motoboy real, L1–L9 iFood sandbox, E10/E12 pagamento online): pergunte se vamos fazer agora; se não, deixe ⛔ com o motivo.
4. **Uma volta rápida nos ✅** que passam por arquivos mudados nas entregas (veja os arquivos citados em cada entrega): refaça só o caminho principal, para pegar regressão. Inclua os que passam pelos arquivos do prompt 11 e pelos consertos do 11b.
5. **P36 (prompt 11):** teste o link do cardápio enviado pelo robô (entra identificado, reabre em 24 h, link vencido pede um novo) e que digitar o telefone de outra pessoa não mostra dados.
6. **Cada P__ corrigido** tem que ser conferido na tela pelo que o "O que precisa ser feito" dele pedia, não só pelo fluxo.

## Onde gravar

- `relatorio.md`: atualize a tabela (status e resumo de cada fluxo retestado, com a data) e acrescente uma seção "Reteste de DD/MM" com o que mudou, defeitos novos (numere a partir de P47) e P__ que continuam abertos.
- **Painel de testes:** grave também em `zippy-admin/testes/ponta-a-ponta/resultados.json`, no formato de `zippy-admin/testes/README.md` (um caminho por fluxo, id = `a1`, `e6`… em minúsculas; `situacao` passou/defeito/bloqueado; `versao`; `passos` com o que viu e o print em `testes/ponta-a-ponta/evidencias/`). Se `testes/ponta-a-ponta/plano.json` ainda não existir, crie-o primeiro a partir de `fluxos.md` (etapas = grupos A–M; caminhos = fluxos; passos = o passo a passo do fluxo) e acrescente o módulo `ponta-a-ponta` em `testes/modulos.json` (grupo "Ponta a ponta", perfil "gerente"). Grave na hora, a cada fluxo, para o painel acender enquanto você testa. **Não preencha `ok_do_dono`**: é só meu.

## Ao terminar

Veredito atualizado no fim do `relatorio.md` (visão loja, visão gestão, "a loja pequena pode operar?") e um resumo para mim: quantos passaram, defeitos por prioridade, e o que falta para colocar a loja do amigo.
