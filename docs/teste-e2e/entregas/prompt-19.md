# Entrega do prompt 19 — Gestão: ficha da loja e acabamentos (P30 · M1 · M2 · M5)

09/12/2026. Sem commit e sem push. `relatorio.md` e `resultados.json` não foram editados (é do prompt 20).

## Respostas do dono

| Pergunta | Resposta |
|---|---|
| 1. Mostrar aberta/fechada na ficha e na lista (M1)? | **Sim** |
| 2. Mostrar os últimos pedidos com número, valor e situação (M2/M5)? | **Sim** |
| 3. A Gestão vê nome/telefone do cliente final (M5)? | **Sim** (contrário à recomendação do prompt) |

Nada ficou como "decidido: não mostra". O prompt 20 deve cobrar os três, **com** nome e telefone.

## O que mudou

**API (`motoboyBackEnd`)**
- `GET /api/gestao/central/carteira`: cada loja traz `funcionamento` (`aberta`, `fechaAs`, `motivo`, `proximaAbertura`), com a mesma regra do painel da loja (`HorarioOperacaoRepository.FuncionamentoDasLojasAsync`, em lote).
- Rota nova `GET /api/gestao/central/lojas/{id}/pedidos` (só super admin, `no-store`): 10 últimos pedidos com número, situação, valor, cliente, telefone e hora. Sem simulador e sem rascunho; cancelado aparece como cancelado.
- Não há migração de banco.

**Painel (`zippy-admin`)**
- Ficha: selo "Aberta até 23:00" / "Fechada · abre amanhã às 18:00" (ou "pedidos pausados" / "sem horário cadastrado"); bloco "Últimos pedidos" na aba Resumo.
- Lista de lojas: "Aberta até …" / "Fechada" ao lado da etapa. Loja bloqueada não mostra.
- Ao voltar para a janela com a ficha aberta, pedidos e aberta/fechada são lidos de novo.
- **A.** `/apps/gestao/lojas` redireciona para `/apps/gestao/carteira`.
- **B.** Janela estreita: a causa era o `grid-column: 2 / span 2` das abas sem coluna da direita (Cadastro, Plano, Motoboys, Canais), que criava colunas extras e espremia a primeira. A correção está em `gx.tsx` / `G.module.css`, então vale para todas as fichas que usam `Sheet` sem a coluna da direita.
- **C.** A aba Motoboys não foi alterada.

## Testes e resultado

| O quê | Resultado |
|---|---|
| `dotnet build` | 0 erros |
| `dotnet test` (horário, expediente e os 3 de carteira/ficha) | 31 aprovados, **4 ignorados**, 0 falhas |
| `npm run typecheck` | só `TS6053` em `.next/types` (cache do `next dev` que estava rodando); nenhum erro de código |
| `npx eslint src/features/gestao` | 0 erros, 12 avisos |
| `npx vitest run src/features/gestao` | 522 aprovados |
| `next build` (numa cópia, para não mexer no `.next` do `next dev`) | passou |
| `/apps/gestao/lojas` no `next dev` | 307 para `/apps/gestao/carteira` |
| Layout a 555 px | reproduzido e corrigido numa montagem com o CSS da ficha, **não na ficha real** |

**Não rodaram** os testes de banco novos (`Tests/Integration/AssinaturaDatabaseTests.GestaoFicha.cs`) nem o da carteira: não há `TEST_DELIVERY_DATABASE` neste computador. O SQL novo ainda não foi executado contra um PostgreSQL.

## O que só o navegador prova (precisa da API nova no ar)

1. Gestão > Lojas e ficha da Lanchonete QA: aberta/fechada bate com o painel da loja (fechar agora e voltar).
2. Últimos pedidos: número, valor, situação, cliente e hora batem com o painel da loja.
3. Ficha real em janela estreita (~555 px), nas abas Resumo e Motoboys.

## Falhas que não são minhas

Nenhuma nos testes rodados.
