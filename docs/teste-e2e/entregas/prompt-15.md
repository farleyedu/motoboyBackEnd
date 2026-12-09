# Prompt 15 — Checkout em outro aparelho (P47)

## Decisão

O desenho recomendado (token de espera e consulta ao servidor) foi seguido, com **uma mudança por segurança**: abrir o link no celular **não** libera a outra tela sozinho. O celular mostra "Continuar o pedido na outra tela?" com um código de 4 caracteres, e só o toque em **Liberar** entrega a sessão.

**Motivo:** se abrir o link já liberasse, quem digitasse o número de outra pessoa no computador receberia a sessão dela (nome e endereços) assim que ela tocasse no link, mesmo sem ter pedido nada. Com o "Liberar" e o código igual nas duas telas, o dono do WhatsApp decide, e "Não fui eu" encerra a espera.

As alternativas (QR que leva a sacola, ou tirar o QR do computador) não foram necessárias.

## Fluxo

1. No computador, "Receber link no WhatsApp" (`POST cliente/pedir-link`) agora devolve também `espera` (token aleatório de 32 bytes, guardado no servidor só pelo hash), `conferencia` (4 caracteres, sem 0/O/1/I/L) e `esperaExpiraEm` (1 h, o mesmo prazo do pedido de link pendente). Todo número recebe espera, para não revelar se há cadastro.
2. O computador guarda a espera no `localStorage` (vence sozinha), mostra o código e consulta `POST cliente/espera` a cada 3 s, por até 15 min. Depois disso aparece "Já liberei, continuar esperando". Fechar o checkout para a consulta.
3. No celular, ao abrir o link (`POST cliente/link`), a resposta traz `outraTelaAguardando` com o código da espera mais recente daquele número. O cardápio mostra o cartão "Liberar" / "Não fui eu" (`POST cliente/espera/liberar` ou `/recusar`, com a sessão aberta pelo link). Só libera a espera **daquele número** e **com aquele código**.
4. A próxima consulta do computador recebe `situacaoDaEspera: "confirmada"` com uma sessão nova (7 dias), **uma vez só**: o `UPDATE` que marca a entrega é atômico. Depois disso, ou se a espera venceu, foi recusada ou não existe, a resposta é `"encerrada"`, sem dado nenhum.
5. O computador grava a sessão e mostra "WhatsApp confirmado" sozinho. A sacola, a modalidade e o telefone não mudam.

Mesmo navegador: se o link abre em outra aba do computador que está esperando, o cartão "Liberar" não aparece (a espera é deste navegador), e a aba do checkout entra pela sessão guardada, como antes.

Recarregar: o checkout reabre sozinho na tela de espera, com o mesmo número e o mesmo código (se a sacola não estiver vazia). A escolha Entrega/Retirar fica no `sessionStorage` por loja e não volta para Entrega.

Textos: "Abra o link no celular e toque em Liberar. Esta tela continua sozinha, com sua sacola e a forma de receber. A sacola fica aqui, ela não vai para o celular." Saiu o "Sua sacola fica guardada".

## Arquivos

**API (`motoboyBackEnd`)**
- `Migrations/Delivery/20261230_01_cliente_esperas_link.sql`, com verificação `_02` e `rollback/…down.sql`: tabela `cliente_esperas_link_cardapio`. A migração roda no boot.
- `Repository/ClienteLinkCardapioRepository.cs` e a interface: criar, ver o código aguardando, liberar, recusar, obter e entregar (uma vez).
- `Service/ClienteAcessoService.cs`, `Service/Interface/IClienteAcessoService.cs`, `Service/ClienteLinkCardapioService.cs` (regras da conferência), `DTOs/Clientes/ClienteEnderecoDtos.cs`.
- `Controllers/ClienteAcessoController.cs`: `POST espera` (limite de 600 por IP a cada 10 min), `POST espera/liberar` e `POST espera/recusar` (30 por IP).

**Painel (`zippy-admin`)**
- `src/features/clientes/enderecosApi.ts`: tipos, `esperaStorage` e chamadas.
- `checkout/esperaDoLink.ts` (novo): laço de consulta com limite e parada.
- `checkout/useClienteAcesso.ts`: espera, consulta e retomada ao recarregar.
- `checkout/LiberarOutraTela.tsx` (novo): cartão do celular.
- `checkout/linkDoCardapio.ts`: guarda o código da outra tela ao trocar o link.
- `checkout/CheckoutDialog.tsx`: textos e código na tela de espera.
- `checkout/checkout.module.css`: `.conferencia` e `.liberar`.
- `cardapio/CardapioWeb.tsx`: cartão Liberar, modalidade guardada e reabertura do checkout.

## Testes (resultado real, 09/12/2026)

- API: `dotnet test --filter "ClienteAcessoTests|ClienteLinkCardapioTests|ClienteLinkCardapioDatabaseTests"`: **32 aprovados, 4 ignorados, 0 falhas**. Os 4 ignorados são de banco: sem `TEST_DELIVERY_DATABASE` neste computador. Os 2 novos de banco (liberar só pelo próprio número, entregar uma vez com 4 consultas simultâneas, vencida, recusada) **não rodaram**.
  - Novos de unidade: espera só pelo hash e pedir o link não libera; sessão só depois de liberada e uma vez; espera vencida, recusada ou inventada não entrega; abrir o link avisa mas não libera; liberar usa o telefone e o cliente da sessão, e sem sessão (só digitou o número) é recusado; formato do código de conferência.
- Painel: `npm run typecheck` ok. `npx eslint` nos arquivos tocados: 0 erros (4 avisos antigos). `npx vitest run src/app/components/apps/cardapio/checkout`: **129 aprovados**, sendo 9 novos em `esperaDoLink.test.tsx` (confirma e entrega uma vez, para ao fechar, encerrada, confirmada sem token não abre, falha de rede e limite de tempo, recarregar mantém, vencida some, cartão Liberar) e 2 novos em `linkDoCardapio.test.ts`.
- `npm run build` **não rodou**: há um servidor de desenvolvimento de outra sessão na pasta, e o build reescreve a `.next` dele. Rodar quando estiver livre.

## Falhas que não são minhas

Nenhuma nos filtros rodados.

## O que só o navegador prova

Repetir os passos 1–3 do handoff (seção 3.2) com o WhatsApp real:
1. No computador, escolher Retirar, informar o número e tocar "Receber link". O código de 4 caracteres aparece.
2. Pelo QR, pedir e tocar o link no celular. O cartão "Continuar o pedido na outra tela?" mostra o mesmo código. Tocar em Liberar.
3. Em até ~3 s, o computador mostra "WhatsApp confirmado", mantendo Retirar e a sacola.
4. Também conferir: recarregar o computador no passo 1 (o checkout reabre esperando, ainda em Retirar); "Não fui eu" (o computador volta a pedir o número com o aviso); e o link aberto em outra aba do mesmo computador (entra sem o cartão).

Depois de publicar a API, a migração `20261230_01` precisa ter rodado (confira com a `_02`).
