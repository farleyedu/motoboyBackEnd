# Prompt 1 — Cardápio público: link e WhatsApp (P43, P44)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 2**.

---

Corrija dois problemas do cardápio web público da Zippy, achados num teste de ponta a ponta. A investigação completa está em `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\prompt-correcao-v2.md`, itens 2 e 3; leia antes.

**Repositórios:** API `C:\Users\farle\TI\Zippy\motoboyBackEnd` (ASP.NET + PostgreSQL) · painel e cardápio `C:\Users\farle\TI\Zippy\zippy-admin` (Next.js).

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 5. Não rode `dotnet build` (outra sessão trabalha na mesma pasta da API ao mesmo tempo). No painel pode rodar `npx tsc --noEmit`; não rode `next build`.
- Outra sessão (prompt 2, Caixa) está editando ao mesmo tempo. **Não edite** nada destas áreas: `Controllers/GestaoCaixaController.cs`, `GestaoLogica/**`, `zippy-admin/src/features/zippy-gestao/**`, `zippy-admin/src/utils/axios.ts`. Se precisar mudar algo ali, não mude: anote na entrega.
- **Suas áreas:** `Controllers/PublicCardapioSnapshotController.cs`, `Controllers/PublicCardapioController.cs`, `Service/CardapioContractService.cs`, `Service/CardapioPublicService.cs` (só leitura, se não precisar), `DTOs/Cardapio/CardapioFrontendContractDtos.cs`, `Automation/Infra/SqlWabaPhoneRepository.cs`, `zippy-admin/src/app/cardapio/**`, `zippy-admin/src/app/components/apps/cardapio/**` (exceto `checkout/jornada.ts` e o acompanhamento do pedido, que o prompt 3 vai mexer depois), `zippy-admin/src/features/gestao/loja/LojaAbas.tsx`.
- As linhas citadas são de 07/12/2026; confira antes de editar.
- Não faça commit nem publique. Banco da Render: só consultas de leitura, e só se tiver acesso; senão deixe a consulta escrita na entrega.
- **Fora do escopo:** P36 (acesso aos dados do cliente pelo telefone). `Service/ClienteAcessoService.cs:25` usa a mesma função do item B; não mude a regra dele, só confira que continua funcionando.

## A. "Copiar link do cardápio" abre loja de demonstração (P43)

**Causa.** `LojaAbas.tsx:43` copia `/cardapio/<slug>`; `src/app/cardapio/[estabelecimentoId]/page.tsx` repassa o texto; `CardapioWeb.tsx:198` e `storage.ts:351` só carregam do servidor se for GUID, senão mostram o mock "Predileta Paes". A carga principal (`GET /api/cardapio/{id:guid}/publico`, `PublicCardapioSnapshotController.cs:26`) só aceita GUID, e a sacola/histórico do cliente usam o GUID como chave no aparelho.

**O que fazer**
- API: rota pública que resolve slug → id (por exemplo `GET api/cardapio/slug/{slug}`), com as mesmas barreiras do snapshot (Implantação, Bloqueado ou sem módulo CARDAPIOWEB = 404) e limite de taxa como as outras rotas públicas.
- Front: na página, se o parâmetro não for GUID, resolver no servidor e seguir com o GUID (renderizar ou redirecionar; escolha e explique). Não achou → "Cardápio não encontrado".
- Nenhuma rota pública mostra o mock, nem `src/app/cardapio/page.tsx` (sem id). O mock só pode ficar numa rota interna de demonstração, se alguma tela usar.
- Outros lugares que montam o link: `features/cardapioweb/PublicarCardapioWeb.tsx:86` e `features/configuracoes/loja/LojaScreen.tsx:363` usam o GUID (confira que continuam funcionando). `features/experience/ClientJourney.tsx:402` é o site-pitch, fictício: não mexa.
- Slug trocado depois de divulgado: o link antigo passa a dar "não encontrado". Diga se vale guardar slugs antigos; não implemente sem eu pedir.

## B. Loja sem WhatsApp manda o cliente para o número de outra loja (P44)

**Causa.** `SqlWabaPhoneRepository.ObterDisplayPhoneParaServicoAsync` (~61-79): loja sem canal cai em `ObterTesteUtilizavelAsync()` (~78), o número de teste principal de onde ele estiver. O webhook entrega cada número a uma única loja, então o cliente da outra loja nunca é confirmado. O caso legítimo (número de teste da própria loja) já é coberto pelo ramo `deTeste` (~69-72).

**Pergunte antes de remover.** Rode (leitura) e me mostre:
```sql
SELECT e.id, e.nome_fantasia, e.situacao_comercial
  FROM estabelecimentos e
 WHERE NOT EXISTS (SELECT 1 FROM canal_whatsapp c WHERE c.id_estabelecimento = e.id AND c.status <> 'inativo')
   AND e.situacao_comercial IN ('implantacao', 'teste', 'ativo')
 ORDER BY e.situacao_comercial, e.nome_fantasia;
```
Com o meu ok, remova o atalho (~74-78).

**Aviso logo na entrada**
- Snapshot público (`CardapioContractService.ObterSnapshotPublicoAsync`, DTO em `CardapioFrontendContractDtos.cs`): campo como `recebePedidoOnline`, pela mesma `ObterDisplayPhoneParaServicoAsync(loja, "cardapio_web")`. Se o snapshot tiver cache, esse campo não pode ficar velho por muito tempo.
- `CardapioWeb`: sem canal, faixa "Esta loja não está recebendo pedidos online agora" e finalizar desativado; o cardápio continua visível. O aviso `semLink` do checkout e a recusa `CARDAPIO_SEM_WHATSAPP` da API continuam como última barreira.
- Diga se canal em estado que não recebe (configurando, erro de webhook) também deveria contar como "sem canal"; não mude sem eu concordar.

## Ao terminar

Escreva `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\entregas\prompt-1.md` com:
- Cada arquivo mudado e o que mudou.
- **O que o prompt 5 precisa testar**, em casos concretos (entrada → resultado esperado), inclusive os testes atuais que podem quebrar (`Tests/Unit/WabaPhoneAdaptadorTests.cs`).
- Pendências e o que eu decidi (ou ainda falta decidir).
Depois me resuma em poucas linhas.
