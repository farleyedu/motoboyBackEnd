# Prompt 13 — Painel de testes vira uma tela da Gestão

Copie tudo abaixo da linha em uma sessão nova. Pode rodar a qualquer momento (não depende dos prompts 1–12), mas **não em paralelo** com outra sessão que edite `zippy-admin/src/features/gestao/**`.

---

Transforme o painel de testes, que hoje é um HTML solto servido em localhost (`zippy-admin/testes/rascunho/index.html`), numa **tela de verdade da Gestão** no painel da Zippy (Next.js), publicada junto com o resto na Vercel.

**Repositório:** `zippy-admin` (raiz = `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`).

**Leia primeiro:**
- `testes/README.md` (formato de `modulos.json`, `<modulo>/plano.json`, `<modulo>/resultados.json`, `evidencias/`) e `testes/TESTAR.md`.
- `testes/rascunho/index.html` inteiro: é o protótipo aprovado (visão geral, abas por módulo, mapa do dia, plano, cobertura, lista, modal do caminho com passos/prints/arquivos, "Testar de novo", "Copiar prompt", "Esperando você", ok do dono). O dono já ajustou: fonte maior (base 15px) e cada etapa do mapa rolando por dentro (a página não pode crescer com a quantidade de caminhos).
- Como a Gestão é montada: `src/features/gestao/areas.ts` (doca), `src/app/(DashboardLayout)/apps/gestao/(central)/**` (rotas e layout), `GestaoDock.tsx`, uma área pronta como referência (ex.: `plataforma/`), e como a Gestão restringe à conta da plataforma (Alkem).

## Regras

- Responda em português. Não faça commit nem publique sem eu pedir.
- Siga o visual da Gestão (componentes, CSS modules, tokens, tema claro/escuro), não o do rascunho: o rascunho define **o conteúdo e o comportamento**, a Gestão define **a aparência**. Mantenha a fonte legível (nada abaixo de 12,5px) e a regra de não fazer a página crescer com os caminhos.
- Reaproveite a lógica do rascunho (situações, contagens, "testar de novo", cobertura tipo × etapa) num arquivo de regras puro com testes (`vitest`), separado dos componentes.

## O que fazer

1. **Rota e acesso:** área nova "Testes" na doca da Gestão (`/apps/gestao/testes`, e `/apps/gestao/testes/[modulo]`), só para a conta da plataforma. Ícone e cor no padrão de `areas.ts`.
2. **De onde vêm os dados (proponha e me mostre antes de codar):** os arquivos estão no repositório (`testes/**`), escritos pelo Claude local enquanto testa. Na Vercel não há disco para ler em tempo real. Opções:
   - (a) **Na hora do build:** uma rota/`import` lê `testes/**` (JSON) e as evidências vão para `public/testes/` (ou um passo de build copia). Os resultados aparecem depois de cada commit + deploy. Simples, sem banco.
   - (b) **Pela API:** os resultados vão para uma tabela da API e o Claude grava por um endpoint. Tempo real em produção, mas é mais trabalho e precisa de autenticação para quem grava.
   Recomendação: (a) agora; em `next dev` local continuar lendo do disco a cada poucos segundos (como o rascunho), para acender enquanto testa.
3. **"Testar de novo":** o rascunho compara a `versao` do resultado com o último commit dos `arquivos` do caminho. No build, gere esse dado (último commit por arquivo, via `git log`) num JSON, porque a Vercel não tem o `git` disponível em tempo de execução.
4. **Ok do dono:** hoje é só um campo no JSON. Na tela, o botão "Dar ok" precisa gravar em algum lugar: com a opção (a), gere o JSON atualizado para eu commitar (ou grave pela API de configuração, se existir algo adequado). Me diga como resolveu.
5. **Prints:** servir `testes/<modulo>/evidencias/*.png` na tela (otimizar tamanho; cuidado para não pesar o deploy — se passar de alguns MB, me avise e proponha onde guardar).
6. **Ponta a ponta:** a tela também mostra o módulo `ponta-a-ponta` (o teste de 07/12; o prompt 12 cria `testes/ponta-a-ponta/plano.json` e `resultados.json` a partir de `motoboyBackEnd/docs/teste-e2e/`). Se ainda não existir quando você rodar, crie o `plano.json` a partir de `fluxos.md` e o `resultados.json` a partir da tabela do `relatorio.md` (✅ → passou, ⚠️ → passou com nota no `defeito`, ❌ → defeito, ⛔ → bloqueado com o motivo).
7. **"Copiar prompt":** mantém, com a escolha Local/Produção.
8. **Rascunho:** depois que a tela nova funcionar, apague `testes/rascunho/` e a entrada `testes-rascunho` de `.claude/launch.json`, e atualize `testes/README.md` dizendo onde a tela fica.

## Pronto quando

- `/apps/gestao/testes` abre em produção só para a conta da plataforma, com a visão geral e todos os módulos de `modulos.json`; em local, acende sozinha enquanto um teste grava resultados.
- Nenhuma tela de módulo faz a página rolar mais que uma altura de tela por causa da quantidade de caminhos.
- Testes das regras passando; `npx tsc --noEmit`, lint e `next build` (numa cópia na pasta temporária se eu estiver com `next dev` aberto) sem erro.

Ao terminar, me resuma o que mudou, a opção de dados escolhida e o que ficou pendente.
