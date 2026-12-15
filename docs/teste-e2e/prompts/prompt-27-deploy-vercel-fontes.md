# Prompt 27: o build do painel quebra na Vercel (`next/font`)

Cole numa sessão nova, na pasta `zippy-admin`. É curto e urgente: enquanto o build falha, nada novo do painel é
publicado.

---

O build do `zippy-admin` (branch `main`) falhou na Vercel em 14/12/2026:

```
12:15:27.512 Failed to compile.
12:15:27.513 An error occurred in `next/font`.
12:15:27.513 TypeError: Cannot read properties of null (reading '1')
12:15:27.595 Error: [BUILD_UTILS_SPAWN_1] Command "npm run build" exited with 1
```

Por causa disso, o publicado parou no `907f6e6`; o `6987dad` (ajustes de layout do Caixa) não está no ar.

## O que já foi visto (confira)

- Next 15.1.12. A linha que casa com o erro é
  `node_modules/next/dist/compiled/@next/font/dist/google/loader.js:122`:
  `/\.(woff|woff2|eot|ttf|otf)$/.exec(googleFontFileUrl)[1]`. Ela quebra quando o Google Fonts devolve uma URL de fonte
  sem extensão.
- Fontes via `next/font/google`: `src/ui/zippy/font.ts` (Inter, Saira 800/900 itálico),
  `src/utils/theme/Typography.tsx` (Plus Jakarta Sans 300 a 700, `latin-ext`) e
  `src/features/atendimento/painel/fontes.ts` (Inter, Sora).
- No mesmo dia, à noite, o CSS do Google para Inter, Saira e Plus Jakarta Sans veio todo com extensão (não testei a
  Sora). Então a falha é intermitente ou depende de onde o build roda: um "Redeploy" pode passar, e pode voltar a quebrar.

## Correção esperada

O build não pode depender de o Google responder. Troque `next/font/google` por `next/font/local`, com os arquivos das
fontes no repositório (os pacotes `@fontsource` servem de origem; todas são OFL). Mantenha:

- as mesmas famílias, pesos, estilos e subconjuntos (acentos do português incluídos);
- os mesmos nomes de variável CSS, `fallback` e `display: 'swap'`;
- `plus.style.fontFamily`, usado pelo tema do MUI.

Os testes que simulam `next/font/google` (`DeliveryScreen.smoke.test.tsx`, `conversasPanel.test.tsx` e outros que você
achar) precisam simular o novo módulo. Acrescente um teste que falhe se alguém voltar a importar `next/font/google`.

## Como verificar

1. `npm run build`, `npm test` e lint passam.
2. No `.next` gerado, as fontes saem de `_next/static/media` e não há chamada a `fonts.googleapis.com` nem a
   `fonts.gstatic.com`.
3. Rode o painel e compare: logo "ZippyGo" (Saira), telas novas (Inter), telas antigas (Plus Jakarta) e painel de
   conversas. Acentos certos.
4. Depois do push, confirme que o deploy da Vercel passou. Se não der para ver a Vercel, diga isso e peça ao dono.

## Cuidados

Trabalhe direto na `main`, sem branch. **Outra sessão pode estar editando o Caixa** neste mesmo repositório: rode
`git status` antes, nunca `git add -A`, e commite só os seus arquivos. Não inclua mudança alheia nem pela metade; se o
build local quebrar por causa dela, avise o dono em vez de mexer.
