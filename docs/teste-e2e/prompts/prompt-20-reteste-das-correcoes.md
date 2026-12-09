# Prompt 20 — Reteste no navegador dos prompts 14 a 19

Copie tudo abaixo da linha em uma sessão nova, **depois** de os prompts 14 a 19 terminarem, serem commitados e publicados (Render + Vercel). Roda sozinho. É a continuação do prompt 12.

---

Você é QA. Refaça no navegador, de verdade, **só** o que o reteste de 09/12/2026 deixou com defeito e que os prompts 14 a 19 corrigiram. **Não corrija nada**: só teste e registre. Responda em português. Não faça commit nem publique sem eu pedir. Nunca digite senha; espere eu entrar. Para cada passo que precisar de mim (celular, WhatsApp chegando, escanear QR), me peça e espere.

**Leia primeiro:** `docs/teste-e2e/entregas/reteste-09-12-handoff.md` (o que foi testado e como), `entregas/prompt-14.md` a `prompt-19.md` (o que mudou, o que "só o navegador prova", decisões), `fluxos.md` (passo a passo dos fluxos) e o `testes/README.md` do painel (formato do `resultados.json`).

**Ambiente (igual ao de 09/12):** painel `https://zippy-admin-one.vercel.app`, API `https://zippy-api.onrender.com`. Dois navegadores abertos ao mesmo tempo: Gestão (super admin) no navegador embutido do Claude e a loja Lanchonete QA (Gerente QA) no Chrome. Cliente de teste: o WhatsApp do dono, (34) 99148-0112, **só com autorização dele nesta sessão** (pergunte). E7 usa a "ZippyGo Restaurante" (id `97c5d396-a42c-47de-8f21-a38c3f79d118`). Anote a versão testada (`git rev-parse --short HEAD` nos repositórios e o deploy) e confirme que Render e Vercel estão com ela.

## O que testar, nesta ordem

1. **H2 → H3–H8 e F8** (prompt 17): pedido novo, Montar rota, enviar ao João, **aceitar no Simulador**, rota, entrega, concluir; conferir loja, Gestão e fechamento. Recusa e expiração de 2 min também.
2. **E6 e E9** (prompt 14): retirada pelo cardápio, aceitar, ver em Pedidos como Retirada, "Pronto para retirada" (aviso no WhatsApp do dono), concluir; Finalizados e Caixa. Conferir também o que o prompt 14 decidiu sobre os pedidos fantasma.
3. **P47** (prompt 15): checkout no computador, QR/link, tocar no celular, o computador confirma sozinho e mantém Retirar e sacola. Também: digitar o telefone de outra pessoa **não** confirma nem mostra dados.
4. **E7 / P44** (prompt 16): ZippyGo Restaurante mostra o aviso e bloqueia o checkout; Lanchonete QA segue normal. **Não** digite telefone na loja sem canal.
5. **F9 / P45** (prompt 18): "Encerrar expediente" na loja, com pedido aberto (aviso) e sem; Caixa antigo liberado; Simulador offline→online sem recarregar.
6. **M1, M2, M5 / P30** (prompt 19): conferir só o que o dono aprovou; o que ele decidiu "não mostra" fica marcado como decidido, não como defeito. Também `/apps/gestao/lojas` e a ficha em janela estreita.
7. **Só o que foi corrigido.** Não refaça fluxos que passaram e não foram tocados; não faça "volta rápida" nos ✅. Se uma entrega (14 a 19) apontar um fluxo vizinho como risco de regressão, teste só esse, só o caminho principal.

Os ⚠️ que sobraram (A2, A3, A4, A6) e os ⛔ que dependem do dono (G1–G4, L1–L9, E10, E12, E11): pergunte se fazemos agora; se não, deixe com o motivo.

## Onde gravar

- `docs/teste-e2e/relatorio.md`: atualize a tabela e a seção "Reteste de 09/12" (ou crie "Reteste de DD/MM") com o que mudou; defeitos novos numerados a partir de **P48**; P__ que continuam abertos.
- `zippy-admin/testes/ponta-a-ponta/resultados.json` no formato de `testes/README.md` (chave longa, ex.: `h2-motoboy-aceita-a-oferta-simulador`; `situacao` passou/defeito/bloqueado; `versao`; `passos` com o que viu e `print`). **Não preencha `ok_do_dono`.** Grave na hora, a cada fluxo.
- `docs/teste-e2e/entregas/reteste-DD-MM-handoff.md` novo, no mesmo molde do de 09/12, para quem for corrigir o que sobrar.
- Se puder, salve prints em `testes/ponta-a-ponta/evidencias/` (`computer` com `save_to_disk`) e aponte no `print`.

## Ao terminar

Veredito atualizado no fim do `relatorio.md` (visão loja, visão gestão, "a loja pequena pode operar?") e um resumo para mim: quantos passaram, defeitos por prioridade, o que falta para colocar a loja do amigo.
