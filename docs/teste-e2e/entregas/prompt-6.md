# Entrega — Prompt 6: Gestão, criar empresa e loja (P1–P9, P11)

Data: 09/12/2026. Sem commit e sem publicar. Não rodei `dotnet build` nem testes (regra do prompt); no painel, `npx tsc --noEmit` passou sem erro.

## Arquivos alterados

### API (`motoboyBackEnd`)

| Arquivo | O que mudou | Item |
|---|---|---|
| `Service/GestaoCriacaoException.cs` (novo) | Exceção que diz **em que etapa** a criação caiu (`inserir_empresa`, `gerente`, `pacote_comercial`, `slug`, `modulos`, `inserir_loja`, `plano_de_teste`, `servicos_padrao`), com SqlState, tabela, coluna e constraint do Postgres. Também traz a mensagem de duplicado em português. | P1, P6 |
| `Repository/GestaoRepository.cs` | Cada etapa da criação passa por `EtapaAsync(...)`. Em `GarantirGerenteAsync`, `ORDER BY ... created_at` virou `data_criacao` (ver P1). Plano de teste inválido agora dá 400 com mensagem, em vez de 500. | P1 |
| `Controllers/GestaoEmpresasController.cs` | `WhatsappException` com o status dela. Duplicado dá 409 `EMPRESA_DUPLICADA`. Falha dá 500 `EMPRESA_CRIACAO_FALHOU`, com `details.etapa` e "Nada foi gravado". | P1, P2, P6 |
| `Controllers/GestaoEstabelecimentosController.cs` | Duplicado dá 409 `ESTABELECIMENTO_DUPLICADO`. Empresa inexistente dá 404 `EMPRESA_NAO_ENCONTRADA`. Falha dá 500 `ESTABELECIMENTO_CRIACAO_FALHOU` com a etapa. | P1, P6 |
| `Service/GestaoService.cs` | A rota de empresa nova agora honra o bloco `whatsapp` da loja inicial (antes era ignorado). `proprio` é aceito como sinônimo de `proprio_depois`. | P2 |
| `Service/CrmAssociacaoRegras.cs` | Acentos nas mensagens de CNPJ existente. | P8 |
| `Repository/CrmRepository.cs` | A loja criada pelo CRM grava `cnpj_loja`, só com 14 dígitos e se nenhuma outra loja usa o CNPJ. Grava também `telefone`, que vem do lead. | P11, P7 |
| `Acompanhamento/Implantacao/ImplantacaoModelos.cs`, `ImplantacaoPostgresStore.cs`, `ImplantacaoService.cs` | `ImplantacaoDto` ganhou `Contato` (opcional, último parâmetro). O nome é `quem_decide`, ou o `nome_contato` da oportunidade se não houver; o telefone é o da oportunidade. Isso fica fora das minhas áreas, mas é o P7. | P7 |

### Painel (`zippy-admin`)

| Arquivo | O que mudou | Item |
|---|---|---|
| `app/components/apps/gestao/shared/organizationUtils.ts` | O modo "o cliente conecta depois" vai como `proprio_depois`. Loja nova nasce com os módulos sugeridos do tipo (restaurante = Turbo), não só com `['Usuarios']`. | P2, P4 |
| `app/components/apps/gestao/types.ts` | O tipo de `WhatsappDaLojaNova.modo` aceita `proprio_depois` (ajuste pequeno, fora das áreas listadas). | P2 |
| `features/gestao/carteira/NovaLojaModal.tsx` | Na lista de empresas, `flexShrink: 0` e `minHeight` impedem que ela encolha a 0. Ao lado do botão aparece o aviso de erro do servidor ou dos campos que faltam, e a tela rola até o erro ou até o primeiro campo inválido. | P3, P5 |
| `features/gestao/acompanhamento/fichas/Implantacao.tsx`, `useImplantacao.tsx`, `implantacaoApi.ts` | O formulário "Criar o usuário do dono" vem preenchido com o nome e o WhatsApp do lead ("veio do lead"). Nome, WhatsApp e e-mail ficam marcados com `*`, e o texto ao lado do botão diz o que falta. | P7, P9 |
| `features/gestao/acompanhamento/types.ts`, `api.ts`, `passagem/PassagemDialog.tsx` | Quando a passagem recusa porque o CNPJ já é de uma empresa, a tela busca os candidatos (`GET /api/crm/oportunidades/{id}/candidatos-associacao`). Mostra "É a X: ligar o contrato a ela", que manda `empresaId`, ou a dica para corrigir o CNPJ. Fora das áreas listadas, mas é o P8. | P8 |

Fiquei longe das áreas do prompt 9. Os outros arquivos modificados no `git status` (`Program.cs`, `TrackingRepository.cs`, `AtendimentoRules.cs`, `PedidoCoreService.cs`, `features/pedidos|delivery|chat/**` etc.) são de outra sessão.

## P1: a causa do 500

**Situação: a causa não ficou provada.** Não tenho acesso ao banco nem ao log da Render: as connection strings do repo são placeholders e o repo não tem dump do schema de produção.

O que levantei no código:

- As duas rotas falham juntas, e os dois caminhos passam por `GestaoRepository.InserirEstabelecimentoAsync`. Com empresa sem gerente, passam também por `GarantirGerenteAsync`.
- O caminho do CRM, que cria loja e funciona, **não** passa por nenhum dos dois.
- **Suspeito principal, já corrigido.** `GarantirGerenteAsync`, do commit `4205b78` de 21/10/2026, ordena as lojas por `estabelecimentos.created_at`. Todo o resto do código que funciona em produção usa `estabelecimentos.data_criacao`, e nenhuma migration do repo cria `created_at` nessa tabela. Se a coluna não existir, isso dá `42703 undefined_column` em toda empresa nova sem gerente, que é exatamente o cenário do teste.
- **Segundo suspeito.** `LigarServicosPadraoAsync` com `modulos.Union(teste)`, do commit `db74b07` de 01/12/2026, só existe no caminho da Gestão.
- Hipóteses descartadas:
  - `USUARIOS` existe no `modulo_enum` (migration 20261207_04).
  - `tipo-restaurante` passa pelo `LenientGuidConverter`.
  - `modulos_exigidos` é `TEXT[]`.
  - `situacao_comercial` tem DEFAULT.

**Como fechar a prova** (leitura só):

```sql
-- 1) A coluna existe?
SELECT column_name FROM information_schema.columns
 WHERE table_name = 'estabelecimentos' AND column_name IN ('created_at', 'data_criacao');
```

- No log da Render, procure `Erro ao criar empresa de gestao` e `Erro ao criar estabelecimento` no horário do teste. A linha seguinte traz a `PostgresException` com o SqlState.
- Depois do deploy desta entrega, basta tentar criar de novo. Se ainda der 500, a resposta traz `code` `EMPRESA_CRIACAO_FALHOU` / `ESTABELECIMENTO_CRIACAO_FALHOU` e `details.etapa`, `details.sqlState`, `details.tabela`, `details.coluna`, que apontam a causa sem precisar do log.

## Casos para o prompt 10 testar

1. **Empresa mínima.** `POST /api/gestao/empresas` com nome, cidade e loja inicial restaurante. Esperado: 201, loja gravada com os módulos Turbo, gerente padrão criado e link no fim.
2. **Loja numa empresa existente** pela Carteira. Esperado: 201.
3. **WhatsApp `proprio`.** Em `POST /api/gestao/empresas` e `POST /api/gestao/estabelecimentos`, `whatsapp: { modo: "proprio" }` e `{ modo: "proprio_depois" }` são aceitos. `modo: "zippy"` com ID inválido dá 4xx com o código do `WhatsappException` (antes, na rota de empresa, o bloco era ignorado).
4. **Duplicado.** Repetir o CNPJ de uma empresa dá 409 `EMPRESA_DUPLICADA`, com mensagem em português e `details.restricao`. Repetir o slug ou o CNPJ de loja dá 409 `ESTABELECIMENTO_DUPLICADO`.
5. **Erro com etapa.** Forçar uma falha, por exemplo `planoTeste.modo = "xyz"`, dá 400 com a mensagem. Uma falha de banco dá 500 com `details.etapa` preenchido. Em nenhum dos casos sobra empresa ou loja meio gravada.
6. **Empresa inexistente.** `POST /api/gestao/estabelecimentos` com um `idEmpresa` aleatório dá 404 `EMPRESA_NAO_ENCONTRADA`.
7. **P11.** Fechar um lead com CNPJ de 14 dígitos pelo Acompanhamento (passagem "Nova loja"). Na prontidão da loja **não** aparece "CNPJ da loja ainda não foi cadastrado", e `estabelecimentos.cnpj_loja` e `telefone` estão preenchidos. Com o CNPJ já usado por outra loja, a loja nasce sem `cnpj_loja`, sem erro.
8. **P7.** No checklist, "Criar o usuário do dono" vem com o nome (`quem_decide`) e o WhatsApp do lead. Apagar o WhatsApp faz o botão dizer "Falta: WhatsApp".
9. **P8.** Passagem com o CNPJ de uma empresa já cadastrada: aparece "É a X: ligar o contrato a ela", e clicar repete a passagem com `empresaId`, ligando o contrato à empresa existente. As mensagens saem com acento.
10. **P3.** O modal "Nova loja", em "Empresa que já existe", a 1280×800 e a 1366×600 mostra a lista de empresas com altura (antes encolhia a 0). **Não conferi no navegador**: sem API local logada.
11. **P5.** Criar com erro do servidor: o rodapé diz "Não foi possível criar: veja o aviso no topo" e a tela rola até o aviso. Sem nome da loja, a tela rola até o campo.
12. **Teste que vai quebrar.** `src/app/components/apps/gestao/shared/whatsappDaLoja.test.ts:14` espera `{ modo: 'proprio' }` e agora o valor é `{ modo: 'proprio_depois' }`. Atualizar o teste (não editei, regra do prompt).
13. **Testes de prompt 10 na API.** Se algum teste monta `ImplantacaoDto` ou compara as mensagens de `CrmAssociacaoRegras`, conferir. Procurei e não achei teste que compare essas mensagens; o novo parâmetro de `ImplantacaoDto` é opcional.

## Pendências e decisões

- **P1 depende do deploy, ou de uma consulta no banco, para fechar.** Ver a consulta acima.
- **Acerto de dados da "Lanchonete QA"**, a loja criada pelo CRM antes da correção do P11. Não executei:

```sql
UPDATE estabelecimentos e
   SET cnpj_loja = '11222333000181'
 WHERE e.nome_fantasia = 'Lanchonete QA'
   AND NULLIF(e.cnpj_loja, '') IS NULL
   AND NOT EXISTS (SELECT 1 FROM estabelecimentos o WHERE o.cnpj_loja = '11222333000181' AND o.id <> e.id);
```

- **"Sem contato · Responsável" na ficha nova.** `fichaNova/FichaNovaLoja.tsx:50` não passa `contato` para `EsquerdaDaFicha`, e `DadosDaFicha` não tem dados de contato. Agora a loja tem telefone e a implantação expõe `contato`, mas ligar isso na ficha nova pede um campo na API da ficha e mexe numa tela fora das minhas áreas. Fica para decidir.
- **`whatsapp_e164` da loja do CRM** continua recebendo o telefone do lead como foi digitado, sem normalizar para E.164 (comportamento antigo, não mexi).
- **Editei fora das áreas listadas**, por causa de P2, P7 e P8:
  - `gestao/types.ts`
  - `acompanhamento/types.ts`, `acompanhamento/api.ts`, `passagem/PassagemDialog.tsx`
  - `fichas/Implantacao.tsx`, `fichas/useImplantacao.tsx`, `fichas/implantacaoApi.ts`
  - `Acompanhamento/Implantacao/*`
