# Prompt 5 — Testes, compilação e fechamento

Copie tudo abaixo da linha em uma sessão nova. Roda **sozinho**, depois que os prompts 1 a 4 terminaram.

---

Quatro sessões corrigiram, sem testes, os problemas achados num teste de ponta a ponta da Zippy. Sua tarefa é provar que as correções funcionam, consertar o que quebrou e fechar o que ficou pendente.

**Repositórios:** API `C:\Users\farle\TI\Zippy\motoboyBackEnd` (ASP.NET + PostgreSQL) · painel e cardápio `C:\Users\farle\TI\Zippy\zippy-admin` (Next.js) · app do motoboy `C:\Users\farle\TI\Zippy\zippygo-motoboy`.

**Leia primeiro**
- `motoboyBackEnd/docs/teste-e2e/prompt-correcao-v2.md` (o que cada item exigia e quando está pronto).
- `motoboyBackEnd/docs/teste-e2e/entregas/prompt-1.md` a `prompt-4.md` (o que cada sessão mudou, o que pediu para testar e o que deixou pendente).
- `git status` e `git diff` nos três repositórios: confira se o que as entregas dizem bate com o que está no disco.

## Regras

- Responda em português.
- Não faça commit nem publique sem eu pedir. Não altere dados da Render; consultas só de leitura.
- **Fora do escopo:** P36 (acesso aos dados do cliente pelo telefone).
- Testes de banco: PostgreSQL portátil em `motoboyBackEnd/obj/delivery-validation/postgres/bin`, cluster na pasta temporária da sessão, `max_wal_size=96MB`, `wal_level=minimal`, `fsync=off`; apague o cluster ao terminar (o disco C: tem pouco espaço). A suíte completa leva 11-18 min e já tinha ~164 falhas antigas: compare **por nome de teste** com a linha de base antes das mudanças (rode a base num `git stash`/worktree só se precisar, sem perder as mudanças).
- Painel: o dono pode estar com `next dev` rodando; para `next build`, compile uma cópia na pasta temporária (junção para `node_modules`, `webpack.cache = false`), sem sobrescrever o `.next`.

## 1. Compilar

- API: `dotnet build`. Painel: `npx tsc --noEmit`, lint, e `next build` na cópia. App: checagem de tipos.
- Corrija erros de compilação. Se a correção mudar o comportamento que uma entrega descreveu, diga.

## 2. Testes que cada item precisa ter

Para cada caso, o teste deve falhar com o código antigo e passar com o novo. Quando der, confirme isso rodando o teste contra a versão anterior (por exemplo numa worktree do commit `e531c67` na API e `4013453` no painel); quando não der, diga.

**API**
- Retirada (P37): aceitar retirada cria pedido com `Modalidade = retirada`, grava `id_pedido`, taxa 0 e total igual ao do cliente; entrega continua com taxa; retirada não é autoatribuída; falha na criação desfaz o aceite. Ajustar `CardapioPedidoWebServiceTests` (~208, ~645).
- Pronto: marcar pronto uma retirada envia o aviso uma vez (clique duplo não repete; falha do WhatsApp não derruba a marcação); entrega não envia; status público mostra pronto.
- Mensagens (P38): `{itens}` a partir de `pedido_item` com adicional e observação; JSON legado formatado; retirada com "Retirada no balcão".
- Slug (P43): resolvedor acha a loja, devolve 404 para inexistente, Implantação, Bloqueado e sem módulo.
- WhatsApp (P44): loja sem canal não recebe o número de teste de outra loja; número de teste da própria loja continua; snapshot traz `recebePedidoOnline`. Revisar `WabaPhoneAdaptadorTests`.
- Caixa (P46): cancelar o `ct` depois do pedido criado no `Balcao` ainda deixa o adiantamento lançado; repetir a mesma chave não duplica pedido nem lançamento; a rede de segurança lança o que faltou e só uma vez.
- Chat: criação com a mesma `Idempotency-Key` devolve o mesmo pedido.
- Oferta (P20/P41): aceite com ganhos e `expectedVersion` certo passa; expiração mantém `pronto_em` e é registrada como "sem resposta".

**Painel**
- Caixa (P40): tabela de casos em `caixa.test.ts`/`resumoExpediente.test.ts` — pago antes e entregue, pago antes e não entregue, venda direta, misto com cartão — sempre fundo + entradas − saídas = gaveta; maquininha mostra cartão pago antes da entrega.
- Gravação com repetição (`axios.ts`): tempo esgotado → repete com a mesma chave → sucesso limpa o cupom/rascunho; erro do servidor não repete.
- Cardápio: slug resolve para o GUID; slug inexistente mostra "não encontrado"; nenhuma rota pública mostra o mock; loja sem canal mostra a faixa e bloqueia finalizar.
- Simulador: `acceptOffer` envia oferta, versão e pedidos.
- Modo Comando: filtro e contagem por modalidade com pedidos próprios; pedido próprio com `prontoEm` no grupo "Prontos"; expiração escrita como "sem resposta".
- Chat: conversa lembrada carrega depois de recarregar; edição travada enquanto o resultado da criação é incerto.

## 3. Suítes completas

Rode API (unitários + integração), painel e app. Compare com a linha de base por nome; toda falha nova é sua para resolver ou explicar.

## 4. Fechar o que faltou

- Tudo o que as entregas marcaram como "não mexi porque era do outro prompt": faça agora.
- **Uma regra só de "pronto".** Os prompts 2 (Caixa), 3 (quadro de Pedidos) e 4 (Modo Comando) passaram a ler `pronto_em` cada um na sua tela. Confira que os quatro lugares (com o Chat) usam a mesma regra; se divergirem, unifique e teste.
- Itens pendentes de decisão minha: liste e pergunte (retiradas antigas sem pedido, lojas sem canal, canal configurando/com erro contar como "sem canal", vendas de balcão sem adiantamento, encerrar expediente, cancelamento pelo cliente, slug antigo, nome da loja nas mensagens, devolução ligada ao pedido, entregador externo).
- Medidas de lentidão: diga quais logs foram colocados e o que eu preciso fazer para colher os números depois de publicar.

## 5. Reteste no navegador

Com o painel local (`.claude/launch.json`) e a API que eu indicar, refaça os fluxos E6, E9, E7 e o link do cardápio (P43), F3 com venda paga (P46) e o resumo do Caixa (P40), H2 e os que estavam bloqueados pelo P20 (H4–H6, H8, F8), o Chat recarregado (P42) e os filtros do Modo Comando (P41). Se precisar da API publicada, me peça antes. Atualize `docs/teste-e2e/relatorio.md` com o resultado de cada fluxo.

## Ao terminar

Para cada item (P20, P23, P37, P38, P39, P40, P41, P42, P43, P44, P45, P46 e o item 10): o que era, o que mudou, qual teste prova e o que ficou sem verificar.
