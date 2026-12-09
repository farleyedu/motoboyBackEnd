# Prompt 10 — Testes e fechamento da segunda leva (prompts 6 a 9)

Copie tudo abaixo da linha em uma sessão nova. Roda **sozinho**, depois que os prompts 6 a 9 terminaram.

---

Quatro sessões corrigiram, sem testes, a segunda leva de problemas do teste de ponta a ponta da Zippy (P1–P35). Sua tarefa é provar que as correções funcionam, consertar o que quebrou e fechar o que ficou pendente. Siga o mesmo método do `prompt-5-testes-e-fechamento.md` (compilar, testes que falham antes e passam depois, suítes completas comparadas por nome com a linha de base, reteste no navegador).

**Leia primeiro:** `motoboyBackEnd/docs/teste-e2e/relatorio.md`, `entregas/prompt-6.md` a `prompt-9.md`, e `git status`/`git diff` nos repositórios (confira se as entregas batem com o disco).

## Regras

- Responda em português. Não faça commit nem publique sem eu pedir. Render: só leitura.
- **Fora do escopo:** P36 (é do prompt 11).
- Testes de banco: PostgreSQL portátil em `motoboyBackEnd/obj/delivery-validation/postgres/bin`, cluster na pasta temporária, apagado ao terminar (pouco espaço no C:).

## 1. Compilar

API `dotnet build`; painel `npx tsc --noEmit`, lint e `next build` numa cópia na pasta temporária.

## 2. Testes de cada item

Use a lista "o que o prompt 10 precisa testar" de cada entrega. No mínimo:
- **P1/P2/P6/P8 (API):** teste de integração que cria empresa e loja pelo `GestaoRepository` com cadastro mínimo (hoje não existe nenhum); `modo = "proprio"` aceito; duplicado com código próprio.
- **P11/P18/P21/P10 (API):** prontidão igual para loja e Gestão; CNPJ do lead chega à loja; item WhatsApp só com mensagem depois da troca de canal; raio 0 sem zona pendente.
- **P19:** a regra que eu escolhi (obrigatória na prontidão ou despacho sem remuneração).
- **Painel:** sugestão de módulos pelo tipo (P4); contadores de cancelados e entregues (P27, P28); CEP sem faixa no complemento (P17); próxima abertura real depois de fechar (P22); produto/categoria pausada (P14, P15).

## 3. Suítes completas e reteste no navegador

Rode tudo e compare por nome. Refaça no navegador A2, A3, A4, A6, B1, B4, B5, C3, C4, D2, E1, F3/F4 (cartão de retirada), F6, H7 (entregues), K3, M1–M5, J2/J6. Atualize `docs/teste-e2e/relatorio.md`.

## Ao terminar

Para cada item: o que era, o que mudou, como foi testado e o que ficou sem verificar; lista das decisões pendentes minhas.
