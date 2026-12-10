# O banco da Zippy — guia

Leia isto antes de escrever SQL que apaga, altera em massa ou popula dados. O detalhe tabela por tabela (colunas, chaves, gatilhos, tamanho) fica no **[MAPA-GERADO.md](MAPA-GERADO.md)**, gerado do banco real.

## Como atualizar o mapa

1. No DBeaver, abra [extrair-mapa.sql](extrair-mapa.sql) e rode com **Ctrl+Enter**. Ele só lê.
2. Clique na célula `mapa`, abra o painel de valor (**F7**) e use "Salvar em arquivo..." como `docs/banco/mapa-banco.json`.
3. Rode o gerador:

   ```powershell
   node docs/banco/gerar-mapa.mjs
   ```

   Ele reescreve o `MAPA-GERADO.md`.

## Ambiente

| Item | Como é |
|---|---|
| Banco | PostgreSQL HML no **Railway** (`*.proxy.rlwy.net`, visto no DBeaver). A API fica em `zippy-api.onrender.com`. |
| Acesso | O Claude **não** tem acesso direto ao banco: `appsettings` só tem o placeholder `__DB_HOST__` e não há `psql`. Quem roda SQL é o Farley, no **DBeaver**. Por isso todo script deve devolver **uma tabela ou uma célula só** e terminar em `ROLLBACK` quando altera algo. |
| Schema | Tudo em `public`. As tabelas centrais (`empresas`, `estabelecimentos`, `usuario`, `pedido`, `clientes`, `conversas`, `motoboy`) são anteriores às migrations; o resto nasce em `Migrations/`. |
| Migrations | `Services/DeliveryMigrationHostedService.cs` roda `Migrations/Delivery`, `Negocio` e `Inteligencia` em ordem, uma vez por versão. O ledger fica em `delivery_tracking_schema_versions`. Arquivos `_verify.sql` e `_preflight.sql` são pulados. Se um falha, ele fica pendente e os outros seguem. |
| Ids | Quase tudo é `uuid`. Exceções: `usuario.id` e `motoboy.id` são inteiros; `empresas` tem `id` uuid e `id_int`. Seeds usam ids determinísticos `md5('zippy-seed-…:'||chave)::uuid`, como em `Migrations/Delivery/20260927_90_seed_uberlandia.sql`. |

## Como as tabelas se ligam à loja

- A loja é `estabelecimentos.id`; a empresa é `empresas.id`, que fica em `estabelecimentos.id_empresa`.
- A coluna que liga uma tabela à loja **não tem nome único**. Aparecem `id_estabelecimento`, `estabelecimento_id`, `id_loja`, `loja_id` e `recipient_estabelecimento_id`. Procure por todas.
- **Cerca de 70 colunas de vínculo não têm chave estrangeira**: outboxes `delivery_*`, `acompanhamento_*.loja_id`, `crm_*`, `pedido_evento`, `mensagem_envio`, `motoboy.id_estabelecimento`, `teste_resultado.loja`. O banco não impede que fiquem órfãs, então o script precisa limpá-las. A lista exata está no mapa, em "Colunas de vínculo SEM chave estrangeira".
- Usuário com loja:
  - `usuario_estabelecimentos` liga `id_usuario` a `id_estabelecimento`, com `ativo`, `status` e `tipo_acesso`;
  - `usuario_empresas` liga o usuário à empresa;
  - `usuario.ultimo_estabelecimento_acessado` aponta para a última loja aberta e precisa ser limpo quando ela sai.
- Motoboy com loja: `motoboy_estabelecimento` (`motoboy_id`, `estabelecimento_id`, `ativo`) e o legado `motoboy.id_estabelecimento`. `motoboy.canonical_motoboy_id` é **NOT NULL** e aponta para a própria tabela: o motoboy aponta para si mesmo, ou um duplicado aponta para o principal.
- Integrações (credenciais) ficam em `canal_whatsapp`, `ifood_connections`, `mp_conta_loja`, `infinitepay_conta_loja` e `pagamento_provedor_loja`. As três primeiras de credencial são **CASCADE** a partir da loja: apagar a loja apaga a credencial.
- Tabelas globais que **não se apagam**: `gestao_catalogo_global` (sua coluna `criado_por_loja` é NO ACTION), as de curadoria do catálogo e `teste_resultado`.

## Proteções do próprio banco (já pegaram a gente)

| Proteção | Onde | Efeito |
|---|---|---|
| **Livro imutável**: `gestao_bloqueia_alteracao()` e `gestao_bloqueia_exclusao()` | Gatilhos `*_imutavel` e `*_sem_delete` em cerca de 30 tabelas: `gestao_acontecimentos`, `gestao_lancamentos`, `gestao_liquidacoes`, `gestao_movimentos_estoque`, `gestao_meses_fechados`, caixa, turnos, ponto, pessoas, documentos, `mesa_andar`, `mesa_anotacao`… | `UPDATE`/`DELETE`/`TRUNCATE` dão erro P0001. O certo, para o sistema, é registrar ajuste ou estorno. Para apagar massa, desligue os gatilhos **dentro da transação** (`ALTER TABLE … DISABLE TRIGGER`) e religue antes do `COMMIT`. |
| **Mês fechado**: `gestao_bloqueia_mes_fechado()` | `BEFORE INSERT` em `gestao_lancamentos`, `gestao_liquidacoes` e `gestao_movimentos_estoque` | Não aceita inserir num mês que está em `gestao_meses_fechados` sem correção (P0002). **Ao popular histórico, insira os lançamentos antes de fechar o mês.** |
| **Auditoria de pagamento**: `fn_pagamento_auditoria_imutavel()` | Tabela de auditoria do Mercado Pago (`20261031_01_mercadopago_nucleo.sql`) | Não aceita alterar nem apagar. |
| **Ciclo de chaves no iFood** | `ifood_disputes.response_operation_id` → `ifood_outbound_commands`, e `ifood_outbound_commands.target_dispute_id` → `ifood_disputes` | Apagar "de baixo para cima" entra em laço infinito. Anule uma das pontas antes. |
| **SET NULL em coluna NOT NULL** | `profissionais.id_estabelecimento` (`fk_profissionais_estabelecimento`) | A chave diz SET NULL, mas a coluna não aceita NULL. Apagar a loja direto falharia; é preciso apagar a linha. |
| **RESTRICT** | `pedido`, `pagamento*`, `assinatura*`, `comercial_cobranca`, `compra_extra`, `solicitacao_compra`, `acompanhamento` → loja; `clientes` → `conversas` → `mensagens` | Precisam ser apagados antes do pai. |

## Tabelas que disparam envio (conferir antes de popular)

Workers leem estas filas e mandam mensagem, push ou cobrança de verdade:

- `delivery_chat_push_outbox`, `delivery_offer_push_outbox`, `delivery_realtime_outbox`;
- `pagamento_outbox`, `pedido_notificacao`, `filamorta`, `mesa_push_aparelho`;
- `acompanhamento_aviso*`, `comercial_aviso`, a fila do Social (`Social/Fila/WorkerService.cs`).

Massa de teste **não insere pendentes** nessas tabelas. Se precisar de histórico, grave como já enviado, e só com telefones `+55 34 90000-xxxx`, que não são entregáveis.

## Erros que já cometi (não repetir)

| # | Erro | Causa | Como fazer |
|---|---|---|---|
| 1 | `cannot execute CREATE TABLE in a read-only transaction` (25006) | `BEGIN READ ONLY` com tabela temporária ou função `pg_temp` | Em script só de leitura, nada de temp table ou função: tudo em CTE e expressões. |
| 2 | `current transaction is aborted…` (25P02) | O DBeaver mantém a transação que falhou na sessão | Todo script começa com `ROLLBACK;`. Se acontecer, clique em Rollback ou reconecte. |
| 3 | Dezenas de abas de resultado | Alt+X abre uma aba por comando | O script devolve **um** resultado: uma célula `jsonb_pretty(...)` ou uma tabela `secao/item/valor` montada no fim. |
| 4 | `DELETE em gestao_liquidacoes nao e permitido` | Livro imutável | Desligue os gatilhos que dão `RAISE EXCEPTION` em DELETE/UPDATE só durante a transação e religue no fim. |
| 5 | `profundidade demais em ifood_disputes` | Ciclo de chaves estrangeiras | A recursão leva o caminho já visitado; se a tabela filha já está no caminho, **anula** em vez de descer. Anule uma coluna que não seja a da loja, para a linha ainda ser achada e apagada pelo passo da loja. |
| 6 | `não dá para anular profissionais.id_estabelecimento` | SET NULL declarado numa coluna NOT NULL | Quando nenhuma coluna da chave aceita NULL, apague a linha (recursivo) em vez de anular. |
| 7 | `null value in column "canonical_motoboy_id"` (23502) | `motoboy.canonical_motoboy_id` é NOT NULL e aponta para o **próprio** motoboy (ou para o principal de um duplicado) | Nunca anule. Apague o motoboy junto com os duplicados dele num `DELETE` só; mantenha-o se for o principal de um motoboy que fica. |
| 8 | O DBeaver mostrou só `set_config = nao` em vez do relatório | Com Alt+X ele mostra o **primeiro** comando que devolve linhas | Num script, só o relatório final pode devolver linhas: use `SET LOCAL x.y = '…'`, nunca `SELECT set_config(...)`. |
| 9 | `cannot ALTER TABLE "pedido" because it has pending trigger events` (55006) | Chaves DEFERRABLE deixam conferência pendente; com ela pendente não se religa gatilho | Rode `SET CONSTRAINTS ALL IMMEDIATE;` antes de `ENABLE TRIGGER`. |
| 10 | `Linhas das lojas que ficam mudaram: conversas.id_estabelecimento 199->199` | Um apagamento fora da loja mexeu numa conversa da loja que fica (mesma contagem, conteúdo diferente). A foto só dizia a tabela. | A foto guarda as linhas como jsonb pela PK; a simulação mostra **qual coluna** mudou e só aborta quando grava de verdade. |
| 11 | `invalid reference to FROM-clause entry for table "p"` (42P01) | `FROM t p, unnest(p.x) k JOIN y ON y.c = p.c`: o JOIN se liga antes da vírgula e não enxerga `p` | Nunca misture vírgula e JOIN: use `FROM t p CROSS JOIN LATERAL unnest(p.x) k JOIN y ON …`. |
| 12 | Conversa e pedido da loja que fica perderam atendente ou motoboy (SET NULL) | O usuário ou motoboy que saía ainda era citado em dado da loja que fica | Depois de apagar os dados das lojas que saem, quem ainda é citado por chave **fica** (`pg_temp.massa_citado_por`). |
| 13 | Comparar uuid com texto | Colunas de vínculo sem chave às vezes são `text`/`varchar` | Compare sempre como `col::text IN (SELECT id::text …)`. |
| 14 | Fetch na API pelo navegador deu 401 | O Bearer token fica em memória, não em cookie | Para ler ids no painel, leia do DOM (links) ou peça ao Farley. |

## Regras para scripts de massa

- **Testar antes de entregar.**
  1. Há um PostgreSQL 18 local em `C:\Users\farley.silva\AppData\Local\Programs\pgsql18\bin`. Suba um cluster descartável no scratchpad: `initdb`, depois `pg_ctl -o "-p 55432"`.
  2. Crie um esquema mínimo com as armadilhas desta página.
  3. Rode o script com `psql -v ON_ERROR_STOP=1` até passar.

  Só então entregue ao Farley.

- Pasta `docs/teste-e2e/massa/`, com arquivos numerados (`00_`, `05_`, `10_`…). As decisões ficam em `DECISOES.md`.
- Quando um script altera algo, termina em `ROLLBACK` e tem uma chave `massa.gravar` para valer de verdade.
- Antes de apagar:
  - fotografe as lojas que ficam (contagem e md5 do conteúdo das linhas) e aborte se algo mudar;
  - recuse apagar se ainda houver conta de integração de teste na loja que sai.
- Ids determinísticos, para o script ser idempotente.
- Nada de telefone, CNPJ, CPF ou e-mail real. E-mails de teste usam `@grupotriangulo.test`. A senha vem de `ZIPPY_SENHA_TESTE`, nunca do repositório.
- O super admin (usuario id 1, Farley) nunca sai: travado pelo id e pela marca; o script aborta se ele sumir.

- `'public.tabela'::regclass` com literal falha mesmo com `WHERE to_regclass(...) IS NOT NULL` (o cast é resolvido no planejamento). Use `to_regclass('public.tabela')`.
- `delivery_route_stops`: só uma parada `en_route` por motoboy (`ux_delivery_route_stop_en_route_per_motoboy`).
- `motoboy`: a placa é `placa_moto`; não existe `placa`. A coluna é anterior às migrations, então um banco local montado só com elas não a tem: confira com `docs/teste-e2e/massa/rodar/0_conferir_colunas.sql`.
- `pedido`: não existe `created_at`/`updated_at`, e o tipo das colunas de horário, valor e coordenada varia entre bancos. Grave com `jsonb_populate_record(NULL::pedido, ...)`.
- `pedido`: colunas de horário podem ser `varchar(5)` (só `HH:MI`). Corte o valor no limite da coluna antes de gravar.
- Enums de conversa: `estado_conversa_enum` é aberto, em_atendimento, fechado_agente, fechado_automaticamente, arquivada. `mensagens.autor_tipo` é cliente, humano, robo, sistema ou motoboy.
