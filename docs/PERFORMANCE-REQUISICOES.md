# Requisições e consultas do motoboy — 12/10/2026

As duas fases foram implementadas e verificadas localmente. A Fase 2 começou depois da aprovação da Fase 1 nos testes. Nenhum deploy, push ou acesso ao PostgreSQL de produção foi realizado nesta tarefa. As duas migrations novas foram mostradas na conversa antes de serem criadas e executadas apenas em esquemas temporários no PostgreSQL local.

## Mudanças por item

| Item | Mudança e arquivos | Como validar | Limites e riscos |
| --- | --- | --- | --- |
| 1 — Presença | `appsettings.json`, `appsettings.Development.json`, `Options/DeliveryTrackingOptions.cs` e `Repository/OperationalSessionRepository.cs`: heartbeat 240 s, presença 720 s, frescor GPS 120 s, JWT operacional 3.600 s. GPS novo aceito também renova presença. No app: `OperationalSessionContext.tsx`, `operationalRequests.ts`, `trackingService.ts`, teto 300 s. `20261012_01_presence_window.sql` corrige presença infinita legada. | Testes `PresenceWindowDatabaseTests`, `OperationalSessionServiceTests`, retomada nativa/web e Jest `operationalRequests.test.js`. Presença vence sem fechar turno/fila; heartbeat/GPS a renovam; encerramento explícito remove o motoboy imediatamente. Retorno ao primeiro plano já usa `restore()` e heartbeat forçado. | Web e nativo passam a aparecer offline após 12 minutos sem sinal aceito. O turno continua aberto para retomada; simulador conserva sua política. Duplicatas de GPS não atualizam artificialmente o ponto. O rollback deve acompanhar a reversão do código. |
| 2 — Autenticação | `Service/AuthDecisionCache.cs`, `Service/Interface/IAuthDecisionCache.cs`, `Options/AuthCacheOptions.cs`, `JwtAuthenticationMiddleware.cs`, `Program.cs`, configurações e invalidadores em `AuthService`, `MotoboyLoginSessions`, `OperationalSessionRepository`, `GestaoRepository`. Resultados positivos por 20 s; `AuthCache:TtlSeconds=0` desliga. Chave inclui usuário, loja, empresa, sessões, epoch, motoboy, uso do token e contexto/permissões relevantes. | Unitários verificam acerto, expiração, ausência de cache negativo, configuração zero, invalidação por escopo e corrida com consulta anterior à revogação. Integração verifica pausa da empresa, encerramento, troca de login, logout e acesso sem vínculo com o cache ligado. | Cache local à instância. Escalar a API para várias instâncias exige distribuir a invalidação. Alterações diretas no banco, fora dos mutadores da API, podem esperar até o TTL. Validação criptográfica do JWT e leitura das permissões do vínculo continuam fora do cache de decisões. |
| 2a — Contatos | `AtendimentoRepository`, `IAtendimentoRepository`, `AtendimentoService`, `MotoboyTrackingV2Controller`, `AtendimentoDtos`. `?paged=true` devolve `contacts`, `hasMore`, `cursor`, `totalContacts`, `onlineContacts`; primeira página 15, demais 10. Cursor usa online/nome/id, validado por loja. Sem parâmetros, lista antiga com teto de 200. App: `communicationApi.ts`, `usePagedContacts.ts`, `CommunicationScreen.tsx`, suporte à rolagem em `Kit.tsx`. | Integração percorre 250 contatos, nomes repetidos, busca e cursor de outra loja. Jest verifica deduplicação, troca de conta e tela inativa. Bundle real verifica 35 contatos em três páginas, busca remota e totais incluindo contatos ainda não carregados. | A presença pode mudar enquanto as páginas são percorridas; o app deduplica por id. A contagem e a busca são da loja/consulta atual. Os totais vêm na mesma consulta, sem acrescentar uma ida ao banco. |
| 2b — Histórico | `ClientCommunicationRepository`, `ClientCommunicationController` e `communicationApi.ts`: histórico limitado à conversa do pedido; padrão de 20 mensagens; cursor data/id para buscar mais antigas. | `CommunicationClientHistorySearchMediaReactionsAndCursorStayInTenant`: outra conversa do mesmo cliente fica fora, cursor preserva mensagens com horários iguais e outra loja não acessa o histórico. | Conversas de outros pedidos deixam de compor o histórico do pedido atual, conforme solicitado. |
| 2c — Custo por consulta | `ClientCommunicationService`, `AtendimentoRepository`, `IAtendimentoRepository`, `CommunicationRepository`: autorização com `EXISTS` em `delivery_route_stops`, sem montar fila. Exclui ofertas não aceitas, pedidos encerrados, outro motoboy e outra loja. Nome, histórico, metadados, reações e lote de anexos respeitam apenas suas dependências; consultas independentes se sobrepõem. Metadados dos anexos vêm em lote, sem carregar seus bytes. | Testes `ClientChatCostDatabaseTests` e `CommunicationMediaTests`: autorização antes do transporte; 20 anexos; autoria preservada; proteção por loja; oferta pendente bloqueada. | Consultas paralelas usam conexões do pool. Os endpoints continuam validando fila, canal e contexto; a consulta leve exige o esquema de ofertas já utilizado pelo projeto. |
| 2d — Reações | `Migrations/Delivery/20261012_02_wa_reaction_index.sql` e rollback: índice parcial em `payload->'message'->'reaction'->>'message_id'` para eventos de reação, com `recebido_em DESC`. | `ReactionIndexDatabaseTests`: aplicação repetida, `EXPLAIN` usando o índice com 5.000 eventos locais e rollback. | `CREATE INDEX` comum é compatível com a transação do migrador e pode bloquear escritas durante sua criação. Planejar a aplicação em produção. |
| 2e — Atividade | `useAppForeground.ts`, `ChatNotices.tsx`, `CommunicationScreen.tsx`, `useChatOutbox.ts`, `ClientConversation.tsx`: reservas da central/avisos/fila de envio a cada 60 s, suspendidas sem foco ou no background. Aba web oculta também pausa. Retorno provoca atualização imediata. A central aproveita a fila já sincronizada e não refaz a consulta ao digitar busca de contato. | Jest `activity-polling.test.js`: background, retorno, perda de foco, preservação do envio, intervalo de 60 s e aba web oculta. Bundle real confirma retirada e retomada dos timers. Teste antigo `StyledText` corrigido para aguardar montagem/desmontagem no React 19; antes sua snapshot era `null`. | Envio já solicitado pode terminar; o armazenamento da fila e os identificadores de idempotência foram preservados. `ClientConversation` conserva o SignalR e a reserva de 30 s já existentes, por instrução explícita; apenas pausa no background foi acrescentada ali. |

## Verificação realizada

- `dotnet build APIBack.csproj --no-restore`: passou; execução final incremental sem avisos ou erros. A compilação completa também passou, com avisos antigos de nullable/analisadores.
- `dotnet test APIBack.csproj --no-build --no-restore`, sem variável de banco: **1.029 passaram; 77 integrações foram ignoradas** por exigir PostgreSQL. Relatório `obj/performance-validation/unit-no-database.trx`.
- Suite direcionada com PostgreSQL 16 local em WSL, host `127.0.0.1`, usuário temporário e esquemas isolados: **1.048 passaram; zero ignorados**. São 1.029 testes unitários e 19 integrações relevantes. Relatório `obj/performance-validation/performance-local-final.trx`. As outras integrações não fazem parte dessa execução direcionada.
- `npx tsc --noEmit`: passou. Também foram verificados os conteúdos preparados para os commits parciais, preservando o restante da edição visual do app.
- `npx jest --runInBand --watchAll=false --modulePathIgnorePatterns=.expo`: **10 testes passaram**, quatro suites e uma snapshot. A exclusão impede que arquivos de builds antigos em `.expo` colidam com o pacote principal.
- Testes de domínio de sessão, sincronização, fila de mensagens, rascunhos, avisos e anexos passaram. Incluem reprodução com um toque e preservação da gravação após falha de envio.
- Exportação web atual passou. Chromium com APIs simuladas: **10 cenários de conversa/áudio** e **4 de paginação/atividade**, nos temas claro/escuro e larguras 320/390 px. Sem exceções de página ou acesso à API publicada.
- Teste e relatório de contatos: [`contacts-activity-tests.cjs`](../../zippygo-motoboy/docs/validacao-performance/contacts-activity-tests.cjs), [`contacts-activity-results.json`](../../zippygo-motoboy/docs/validacao-performance/contacts-activity-results.json). Prints temporários removidos após inspeção.

Não foi medida a carga no Render nem instalado um novo APK com estas melhorias no Android. O aparelho continua com o APK de vínculos/áudio da validação anterior. A validação física da frequência de requisições, bateria e retomada em Android/iPhone permanece para a próxima publicação.

## Redução prevista por gatilho

| Gatilho com app aberto | Antes | Agora |
| --- | --- | --- |
| Heartbeat periódico | 144/h, intervalo 25 s | 15/h, intervalo 240 s |
| Avisos globais | 180/h, intervalo 20 s | 60/h, intervalo 60 s; nenhum ciclo no background |
| Busca da central | 450/h, intervalo 8 s | 60/h, intervalo 60 s; apenas com foco/primeiro plano |
| Reserva da fila de envio | 240 ciclos/h, intervalo 15 s | 60 ciclos/h, intervalo 60 s; apenas com foco/primeiro plano |
| Metadados de 20 anexos | até 20 consultas e conteúdo dos arquivos | uma consulta com somente descritores |

São frequências teóricas dos gatilhos, não uma medição de requisições totais. GPS, eventos em tempo real, retomadas e ações do usuário continuam gerando tráfego. Uma fila de envio vazia não faz uma requisição por ciclo.

## Commits e publicação

Os itens foram separados por assunto, em cada repositório, com complementos de testes/contagens também separados. O commit do usuário `008ee34` já incluiu parte da presença enquanto o trabalho estava em andamento; ele foi preservado.

| Item | Backend | App |
| --- | --- | --- |
| Presença | `5ca6a98`, `9f9e0c0` e ajustes já em `008ee34` | `3c1842b` |
| Cache | `e5ee1e0`, `179a080` | — |
| Contatos | `642fe24`, `3494f57` | `d675567`, `8bf9083`; validação em `ae32f43` |
| Histórico | `cd997c9` | `7d7ab2e` |
| Consultas/anexos | `7f27c81`, `9d51988` | — |
| Índice | `45e630a` | — |
| Atividade | — | `b2becaf` |

As alterações anteriores de telas, cadastro, áudio e configuração Android que ainda estavam pendentes no app foram preservadas fora dos commits de performance. A integração visual foi validada com o estado atual do workspace. O aviso WhatsApp em `SqlMessageRepository.NotifyMotoboysAsync` e a assinatura existente de `ClientConversation` não foram refeitos.

Ordem de publicação, a ser executada separadamente:

1. Revisar os commits da API e as duas migrations mostradas, incluindo rollbacks.
2. Publicar **backend antes do app**, com o esquema anterior já aplicado e as migrations `20261012_01_presence_window.sql` e `20261012_02_wa_reaction_index.sql`.
3. Confirmar presença/configuração e cache na instância única. O intervalo é entregue pela API; o app antigo ainda limita seu batimento a 60 s.
4. Publicar a versão web e gerar/instalar o APK contendo os novos tetos de intervalo e a paginação, junto com as mudanças visuais anteriores que devam entrar na versão.
5. Validar no Android/iPhone: voltar de Maps/bloqueio de tela; doze minutos sem sinal; encerramento explícito; troca de aparelho; conta sem vínculo; rolagem/busca; mensagens e anexos em tempo real.

---

# Compilação, testes, subida e imagem — 11/12/2026

Medido na máquina do dono (Windows 11, 8 núcleos, SDK 10.0.404), em cópias do repositório numa pasta temporária. Banco: PostgreSQL 18 local, descartável. Nada foi lido nem gravado no banco de produção.

## Antes e depois

| Medida | Antes | Depois |
| --- | --- | --- |
| Build frio, solução (2 rodadas) | 138,5 s / 89,2 s | 107,9 s / 87,7 s |
| Build frio, só a API | 89 a 139 s | 63,2 s |
| Incremental da API (mudando `Program.cs`) | 52,1 s / 36,5 s | 31,4 s / 25,9 s |
| Incremental mudando só um teste | 36 a 52 s (mesmo projeto) | 13,1 s |
| Build sem mudança | 3,6 s | 5,0 s (agora são 2 projetos) |
| `dotnet test --no-build`, sem banco | 24,3 s | 20,9 s |
| `dotnet test` depois de mudar um arquivo | 46,3 s | 43,3 s |
| `bin` (Debug) | 539 MB | 253 MB da API + 266 MB dos testes |
| `dotnet publish` sem RID | 549 MB | 261 MB |
| Publicação do `Dockerfile` (linux-x64) | 549 MB (era sem RID) | 72 MB |
| Subida local, banco sem atraso | 4,04 s | 3,28 s |
| Subida local, ~30 ms por consulta | 15,66 s | 2,76 s |
| Subida local, ~65 ms por consulta | 29,72 s | 3,73 s |
| Linhas de log por requisição | 8,7 | 1,5 a 1,7 |

Como ler:

- Os tempos de build variam muito entre rodadas (o frio foi de 138 a 89 s sem mudar nada). Ganho claro: build só da API, incremental e mudança só em teste. Build da solução inteira e `dotnet test` completo ficaram praticamente iguais.
- "Subida" é do `dotnet APIBack.dll` até a primeira resposta HTTP, mediana de 5 vezes, com as 215 migrations já registradas como aplicadas (um boot normal). O atraso até o banco foi simulado por um proxy local; o valor por consulta é o observado (diferença de tempo dividida pelas 430 consultas).
- Tamanho da imagem Docker não foi medido (não há Docker na máquina). A tabela traz o tamanho da publicação, que é a camada que muda; a base `aspnet:8.0` com `ffmpeg` continua igual.
- Rotas: só `GET /api/auth/me` sem token foi chamada (para contar log). Não há no repositório o esquema base do banco (`pedido`, `estabelecimentos` etc.), então **nenhuma rota com dados nem `EXPLAIN ANALYZE` foi medida**. A vazão dessa rota oscilou de 1.350 a 2.120 req/s sem relação com as mudanças: sem conclusão.

## O que mudou

1. Testes em `Tests/APIBack.Tests.csproj` (rodar com `dotnet test APIBack.sln`). Mesma contagem de antes, mais 1 caso de rota e 1 teste de migrations.
2. `Dockerfile` publica só `linux-x64`; `.dockerignore` novo.
3. Boot: as migrations aplicadas são lidas uma vez, não com 2 consultas por arquivo.
4. Log: uma linha por requisição.
5. `Directory.Build.targets`: não copia os `.pdb` nativos do SkiaSharp.

## Testes

- Sem banco: 4.172 passam, 606 ignorados, 1 falha que já existia (`ChamadosHttpTests.StoreAndManagementCanReplyWithImagesOnlyOrTextOnly`, 403 em vez de 200).
- Com `TEST_DELIVERY_DATABASE` num banco vazio: antes 172 a 176 falhas em 4.800; depois da separação 166 em 4.802. A lista muda um pouco entre rodadas (testes instáveis; os 4 que só apareceram no "depois" passam isolados). A maior parte é `IfoodIntegrationException` ("Não foi possível obter acesso ao iFood") e tabelas ou colunas ausentes no banco de teste. Isso já acontecia e não foi corrigido.

## Investigado e deixado como está

- O compilador (`Csc`) é quase todo o build: 129 de 138 s. Sem analisadores o frio cai uns 10 a 20 s e o incremental uns 5 s; ficaram ligados porque são os avisos do dia a dia.
- Arquivos soltos (`npp...exe`, `tmp1.txt`, `replacements.txt`) não entram no build, mas estão no Git, assim como `.codex-publish-check/` (572 arquivos de uma publicação antiga).
- Compressão: o Cloudflare na frente do Render já entrega `br`.
- Para olhar depois, sem medição: o repositório tem 31 usos de `SELECT *`; `PedidoRepository` (linhas 169 a 178) bloqueia `async` com `GetAwaiter().GetResult()`; há `new NpgsqlConnection(...)` fora do `NpgsqlDataSource` (um segundo pool).
- Em produção `/swagger/v1/swagger.json` responde 500. Localmente a causa é rota duplicada `POST api/v2/chamados` (`Abrir` e `AbrirComImagens`).

## Próximos passos, em ordem de ganho

| # | O que | Ganho esperado | Risco |
| --- | --- | --- | --- |
| 1 | Publicar no Render | Boot menor (proporcional à distância até o banco) e imagem uns 480 MB menor | Baixo; conferir no log do primeiro deploy |
| 2 | Rodar `docs/banco/diagnostico-desempenho.sql` no DBeaver e criar índices em cima do resultado | Desconhecido até medir; é onde estão as rotas lentas | Índice bloqueia escrita enquanto é criado |
| 3 | Excluir `bin`, `obj` e o cache do NuGet da verificação do Defender | Não medido | Reduz a proteção dessas pastas |
| 4 | Testar `PublishReadyToRun` no Render | Local: 4,3 s para 3,8 s (com ruído) | Publicação passa de 72 para 141 MB |
| 5 | Tirar `.codex-publish-check/` e os arquivos soltos do Git | Clone e contexto de build menores | Baixo |
| 6 | Desligar analisadores no build local | 10 a 20 s no build frio | Perde avisos no terminal |
| 7 | Montar um esquema base de teste e corrigir as falhas de integração | Testes de banco voltam a valer | Trabalho grande |

## Defender: como medir (nada foi alterado)

Num PowerShell, na pasta `motoboyBackEnd`, meça antes e depois de adicionar as exclusões em Segurança do Windows (pastas `bin`, `obj`, `Tests\bin`, `Tests\obj` e `%USERPROFILE%\.nuget\packages`):

```powershell
dotnet build-server shutdown; Remove-Item -Recurse -Force bin, obj, Tests\bin, Tests\obj -ErrorAction SilentlyContinue; dotnet restore APIBack.sln; (Measure-Command { dotnet build APIBack.sln --no-restore }).TotalSeconds
```

## Caixa: fechar e decidir passavam de 30 s — 14/12/2026 (prompt 26)

No teste de 14/12 o fechamento estourou os 30 s do painel (`utils/axios.ts`) e gravou mesmo assim. A causa não era uma consulta lenta: era
o número de idas ao banco, cada uma pagando a volta de rede entre o Render e o banco. Medido com `GestaoCaixaIdasAoBancoDatabaseTests`
(PostgreSQL 18 local atrás de um proxy que soma 65 ms por volta, o que imita a distância; conta os comandos pelo `ActivitySource` do Npgsql).

| Ação | Antes (idas / ms) | Depois (idas / ms) |
| --- | --- | --- |
| Fechar (operador, bateu) | 96 / 9.695 | 85 / 7.289 |
| Aprovar (visto) | 34 / 3.486 | 30 / 2.227 |
| Fechar (vai ao gerente) | 70 / 7.369 | 63 / 5.558 |
| Aprovar recontando | 85 / 8.413 | 76 / 5.420 |

O que mudou:

- `AcontecimentoService.Fuso`: o fuso da loja era lido 10 vezes por fechamento; agora uma vez por requisição (o serviço é por requisição).
- `CaixaService.ContasDoCaixa`: as contas do caixa eram lidas a cada passo; agora uma vez por requisição.
- `CaixaService.CarregarDia`, `Fita` e `CalcularConferencia`: as leituras que não dependem umas das outras (calendário, maquininha,
  pedidos em aberto, fechamento, contagens, anteriores, correções, pendências) correm em paralelo, cada uma na sua conexão do pool.
- Painel (`caixaApi.ts`): fechar, decidir e desfazer usam o dia que a própria resposta traz, sem outra leitura do dia inteiro depois.
  No tempo estourado ou no "já foi fechado", o painel relê o dia e segue para a tela certa dizendo que gravou.

O limite de 30 s não mudou. O teste falha se alguma das quatro ações voltar a passar de 88 / 32 / 66 / 80 idas.

Ficou como está: `livro.Publicar` relê o acontecimento (5 comandos) depois de cada gravação. É o livro de todos os módulos; mexer nele
pede uma tarefa própria. O tamanho do pool em produção não foi conferido; com leituras em paralelo, cada abertura de dia usa até 9
conexões por alguns milissegundos.

## Caixa: venda em 20 s e fechamento em 8 a 12 s — 15/12/2026 (prompt 30)

Não é o Render frio: o serviço não hiberna e a CPU fica abaixo de 5% do limite. O tempo é a soma das idas ao banco, uma depois da outra,
do Render até o PostgreSQL do Railway (uns 65 a 93 ms cada). Em produção, antes: venda 6,0 a 9,7 s; ver o resultado 2,3 a 2,9 s; fechar
7,6 a 10,4 s. O painel ainda relia o dia inteiro depois de várias gravações.

Medido com `GestaoCaixaIdasAoBancoDatabaseTests` e 75 ms somados por ida (os "antes" batem com a produção):

| Ação | Antes (idas / ms) | Depois (idas / ms) |
| --- | --- | --- |
| Venda de balcão | 89 / 7.739 | 39 / 2.550 |
| Ver o resultado | 24 / 2.179 | 10 / 743 |
| Fechar (bateu) | 85 / 7.278 | 27 / 2.187 |
| Aprovar (visto) | 30 / 2.063 | 16 / 1.258 |
| Fechar (vai ao gerente) | 63 / 5.323 | 24 / 1.785 |
| Aprovar recontando | 77 / 5.661 | 26 / 2.068 |
| Operação | 19 / 1.785 | 10 / 557 |

O que mudou:

- Trava e leituras do mesmo passo vão num comando só (`QueryMultiple`): `CaixaService.Base.cs`, `VendaDoPedido.PublicarAsync`, `AcontecimentoService`.
- `SondaDeEsquema`: "esta tabela existe?" era perguntado a cada requisição; agora o "sim" fica guardado. O "não" continua sendo conferido.
- Leituras independentes em paralelo: loja, horário e produtos da venda; vínculo, usuário e loja na autenticação.
- Itens do pedido num INSERT só; pool com conexões mínimas prontas; resposta do preflight (CORS) guardada por 2 h.
- Painel: a gravação usa o dia que a resposta traz e não relê.

O teste falha se as idas voltarem a subir. O que resta é a distância: banco e API na mesma região e no mesmo provedor derrubariam cada ida
para 1 a 2 ms, sem mudar código.
