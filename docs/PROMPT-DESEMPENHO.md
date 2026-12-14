# Prompt: correções pendentes e desempenho da API

Cole numa sessão nova, na pasta `motoboyBackEnd`.

---

Corrija os pontos abaixo e depois **investigue a fundo** o desempenho da API: compilação, testes, subida e
requisições. Meça antes de mexer e meça depois. Não aceite "deve ter melhorado".

Repos: `motoboyBackEnd` (API .NET 8, branch `master`) e `zippy-admin` (painel, branch `main`). Outras sessões editam os
mesmos repos: **nunca** `git add -A`, adicione só os arquivos que você mexeu. A API é publicada no Render pelo dono.

## 1. Teste quebrado: `EnderecoController`

`Tests/Unit/ModulosPorRotaTests.Todo_controller_tem_modulo_na_tabela_ou_esta_aberto_de_proposito` falha:

```
Rotas sem modulo definido (ModulosPorRota) nem liberacao explicita:
EnderecoController: /api/endereco
```

O controller entrou no commit `680c032` ("ajuste caixa", 03/12). Descubra quem usa `/api/endereco` (painel, app do
motoboy, cardápio público) e decida: ou ganha um módulo em `ModulosPorRota`, ou é liberado de propósito, com o motivo.
**Não libere só para o teste passar.** Se a rota expõe dado de cliente, ela precisa de módulo.

## 2. Testes dentro do projeto da API

`APIBack.csproj` traz xunit, Moq e Microsoft.NET.Test.Sdk, e a pasta `Tests/` compila junto com a API. Resultado:
todo build da API compila os testes, todo `dotnet test` compila a API inteira, e os pacotes de teste podem ir parar na
imagem do Render.

- Crie `Tests/APIBack.Tests.csproj` (ou `APIBack.Tests/`), referenciando `APIBack.csproj`, e ponha no `APIBack.sln`.
- Tire os pacotes de teste do `APIBack.csproj` e exclua `Tests/**` da compilação da API.
- Use `InternalsVisibleTo` se algum teste precisar de coisa `internal`.
- Confira o `Dockerfile`: a imagem publicada não pode levar testes nem pacotes de teste.
- Os testes de integração que usam banco (`Tests/Integration`, como `TesteRecadoDatabaseTests`) hoje são pulados sem
  banco. Documente no README como rodá-los, com a variável de conexão que eles esperam.
- Todos os testes que passavam antes têm que passar depois, com a mesma contagem.

## 3. Investigação a fundo do desempenho

Comece pelo que já existe: `docs/PERFORMANCE-REQUISICOES.md`.

### 3a. Compilação e testes (máquina do dono, Windows)

Meça com `dotnet build -bl` (binlog) e `dotnet build -clp:PerformanceSummary`, frio (sem `bin`/`obj`) e incremental
(mudando um arquivo). Procure:

- quais alvos e pacotes custam mais (SkiaSharp, AWSSDK, Anthropic, EPPlus, Swashbuckle);
- se algo força build completo toda vez (arquivo gerado, `EmbeddedResource`, globs pegando `bin`, `obj`, `TestResults`,
  `tools`, `imagens` ou arquivos soltos como `*.exe`, `tmp1.txt`, `replacements.txt`);
- `bin/` tem 1,1 GB (Debug e Release com uns 535 MB cada): descubra o que ocupa tanto espaço;
- analisadores e geradores de código rodando em todo build; `TreatWarningsAsErrors`, `Nullable`, `AnalysisLevel`;
- `dotnet build-server`, `UseSharedCompilation` e build paralelo (`-m`);
- se o antivírus (Defender) está verificando `bin`, `obj` e `~/.nuget/packages`. **Não mude configurações do Windows**:
  diga ao dono o que excluir e como medir a diferença.

### 3b. Subida da API (cold start no Render)

A API demora até 60 s para acordar. Separe o que é o Render ligando o container do que é o código subindo:

- tempo de `Program.cs` até aceitar requisição: serviços registrados, migrations ou verificações no início, conexões
  abertas na subida, `HostedService`/`BackgroundService` que travam o start, cache aquecido no início;
- ReadyToRun, `TieredPGO`, `TieredCompilation`, `InvariantGlobalization`, imagem base do Docker e tamanho da imagem;
- se algo carrega arquivo grande, fonte (SkiaSharp) ou cliente externo (S3, Anthropic, WhatsApp) sem precisar.

### 3c. Requisições e banco (Postgres com Dapper/Npgsql)

- As rotas mais lentas e as mais chamadas (painel, cardápio público, app do motoboy, Hubs do SignalR).
- Consultas N+1, `SELECT *`, falta de índice (rode `EXPLAIN ANALYZE` nas piores, **só leitura**), paginação ausente.
- Pool de conexões do Npgsql, conexões que não fecham, `async` bloqueado com `.Result`/`.Wait()`.
- Serialização JSON, compressão de resposta, cache de dados que mudam pouco (cardápio, configurações da loja).
- Log do Serilog em excesso em rota quente.

## Regras

- **Meça antes e depois** e registre os números numa tabela em `docs/PERFORMANCE-REQUISICOES.md` (seção nova com a
  data): build frio, build incremental, `dotnet test`, subida local, tamanho da imagem e as rotas medidas.
- Mude uma coisa por vez. O que não melhorar de forma mensurável, desfaça.
- Nada de mudança de comportamento disfarçada de otimização. Regra de negócio, permissão e formato de resposta não mudam.
- Nada de escrita no banco de produção. Índice novo vai em migration (`Migrations/Delivery/`, com rollback em
  `rollback/`), e o dono decide quando aplicar.
- O que for grande demais para esta sessão vai numa lista no fim do doc, com o ganho estimado e o risco.

## Pronto quando

- `ModulosPorRotaTests` passa, com a decisão sobre `/api/endereco` explicada no commit.
- Os testes estão num projeto separado, a API compila sem eles e a imagem do Docker não os leva.
- A tabela antes/depois está no doc, junto com a lista do que fazer em seguida, em ordem de ganho.
- O dono recebeu, em texto curto, o que ele mesmo precisa fazer (exclusões do Defender, publicar no Render, aplicar
  migrations de índice).
- Commits pequenos, um por assunto, com push no `master`.
