# Massa de lojas — decisões

Registro do que foi decidido para o prompt 21 (`../prompts/prompt-21-massa-de-lojas.md`).

| Data | Decisão |
|---|---|
| 09/12/2026 | Banco é HML: **sem backup** antes de apagar. |
| 09/12/2026 | Scripts SQL nesta pasta, numerados; **o Farley roda no DBeaver**. Os que alteram algo terminam em `ROLLBACK` e só gravam trocando por `COMMIT`. |
| 09/12/2026 | A Zippy deve parecer existir **há vários anos** (desde 2023): datas variadas, várias lojas, lojas que entraram e saíram, cobranças antigas. |
| 09/12/2026 | **Dois mundos, duas empresas.** A empresa que já existe (hoje "ZippyGo LTDA", dona da ZippyGo Centro e da ZippyGo Restaurante) vira **"Zippy Teste"**: tudo nela é teste, pode quebrar. Os dados de empresa **real e operando** ficam só numa outra empresa, de nome normal: **"Grupo Triângulo"** (Triângulo Gastronomia e Serviços Ltda). Script: `10_empresas.sql`. |
| 09/12/2026 | Amazon Nautica, Samurai Motors e Citrocar **saem** junto com as outras (confirmado). |
| 09/12/2026 | `05_apagar.sql` é simulação por padrão (`massa.gravar = 'nao'` + `ROLLBACK`); com `'sim'` recusa rodar se sobrar conta de integração de teste em loja que sai. |
| 09/12/2026 | As contas de integração de teste (WhatsApp central, iFood `…bcf8`, Mercado Pago) vão para a **ZippyGo Restaurante**, e não para uma loja nova. Prompt: `prompts/prompt-22-integracoes-na-restaurante.md`. Rodar antes do `05_apagar.sql` gravando. |

## Lojas que ficam (pelo id)

- `c8e5e622-ae35-43af-b196-653d48b3bc05` — ZippyGo Centro
- `97c5d396-a42c-47de-8f21-a38c3f79d118` — ZippyGo Restaurante

## Ordem dos scripts

1. `00_inventario.sql` — só leitura.
2. `05_apagar.sql` — a escrever depois do inventário (Parada 2).
3. `10_empresas.sql` — renomeia a de teste e cria o Grupo Triângulo.
4. `20_...` em diante — lojas por cenário (depois do ok da Parada 1).

## Catálogo aprovado (10/12/2026)

- **Planos ficam exatamente como estão.** Nenhum script cria, altera ou arquiva plano.
- **Social não se usa**: nenhuma loja da massa recebe o módulo.
- Produto principal: **caixa + delivery de pedidos**; plano principal: **Turbo**.
- Pelo menos uma loja em cada plano; módulos a mais ou a menos por loja, para facilitar o teste.
- Amazon Nautica, Samurai Motors e Citrocar saem. Uma conta de teste de cada integração.
- Mais 8 lojas parecidas, com situações variadas na Gestão (lista em `20_lojas.sql`).
