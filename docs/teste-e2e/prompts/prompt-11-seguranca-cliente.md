# Prompt 11 — Link do cardápio que já identifica o cliente (P36)

Copie tudo abaixo da linha em uma sessão nova. Pode rodar sozinho a qualquer momento depois do prompt 5 (mexe no cardápio público e no atendimento; não rode junto com o 1, 3 ou 8).

---

Troque a forma como o cardápio web identifica o cliente da Zippy: hoje basta digitar um telefone; passe a identificar pelo link que o robô manda no WhatsApp. O objetivo é **ficar mais fácil para o cliente** e, de quebra, fechar um risco de privacidade (P36 em `motoboyBackEnd/docs/teste-e2e/relatorio.md`).

**Repositórios** (raiz = `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`): API `motoboyBackEnd` · painel e cardápio `zippy-admin`.

## Como é hoje (lido no código em 09/12/2026)

- `Service/ClienteAcessoService.cs` `AuthenticateAsync`: o checkout manda o telefone; se esse número mandou mensagem para a loja na última 1 h (`FalouRecentemente`), abre uma sessão de **30 dias** com nome, telefone e endereços salvos. `Controllers/ClienteAcessoController.cs` permite **editar e apagar** endereços com essa sessão, e `CardapioPublicService.cs` (~423) exige a sessão para criar pedido.
- `CardapioPedidoWebService.IdentificarClienteRecenteAsync` (~81) devolve nome e logradouro pelo mesmo critério, sem sessão.
- O robô manda o link do cardápio sem nada do cliente: `Atendimento/Motor/ExecutorDeAtendimento.cs` `MontarUrlDoCardapio` (~235, usado em ~151) monta `/cardapio/{loja}`.
- Front: `zippy-admin/src/app/components/apps/cardapio/checkout/**` e `zippy-admin/src/features/clientes/enderecosApi.ts`.

**O risco (médio, não crítico):** quem conhece a pessoa e sabe que ela falou com a loja na última hora digita o número dela e vê/altera os endereços e pede em nome dela, por 30 dias. Cartão não é exposto. Ataque em massa é inviável (limite por IP + precisa acertar quem falou na última hora). Por isso a correção **não pode** trocar facilidade por segurança: o dono quer o fluxo simples.

## O que fazer

1. **Link com código.** Toda vez que o robô manda o link do cardápio numa conversa, gera um código novo daquele cliente naquela loja: `/cardapio/{loja}?c=<código>`. O telefone **não** vai no link: o código é aleatório (32 bytes), guardado só o hash, e o servidor sabe de quem é. Ao abrir o link, o cardápio troca o código por uma sessão e já mostra "Olá, Ana" com os endereços — o cliente **não digita nada**.
   - **Validade de 24 h, pode abrir mais de uma vez** nesse prazo (o cliente abre no navegador do WhatsApp, fecha, abre no Chrome, volta à noite). Não use "uso único": quebraria esse uso normal.
   - **Mesmo aparelho depois:** a sessão fica no aparelho por 7 dias; abrir o link velho (ou o cardápio sem código) nesse aparelho continua identificado.
   - **Link vencido (outro aparelho ou depois de 24 h):** o cardápio abre normal para navegar e montar a sacola; na hora de se identificar mostra "Este link venceu. Toque para receber um novo no seu WhatsApp" — **um toque**, sem digitar o número, porque o código vencido ainda diz de quem é. O link novo vai só para o WhatsApp do dono (respeitando a janela de 24 h do WhatsApp; fora dela, "mande um oi para a loja e o link chega"). Código vencido há mais de 30 dias: trate como desconhecido.
   - O link é gerado por conversa (não mais um só por loja): ajuste `MontarUrlDoCardapio` para receber o cliente/conversa. Cliente novo (sem cadastro ainda): crie o cadastro mínimo pelo telefone da conversa ou deixe o código ligado à conversa, o que for mais simples e seguro; explique.
   - Encaminhar o link para outra pessoa dá acesso a ela por até 24 h: aceitável (foi o dono do número que mandou).
2. **Quem chega sem o link e digita o telefone:** não abre mais os dados. O robô manda, para aquele WhatsApp, a mensagem "Toque aqui para continuar seu pedido: <link com código>" (respeitando a janela de 24 h do WhatsApp; fora dela, use o fluxo atual de "mande uma mensagem para a loja" e o robô responde com o link). Na tela: "Mandamos um link no seu WhatsApp".
   - Não revele se o número tem cadastro (mesma resposta para todos).
   - Limite de envios por telefone (ex.: 3 por 10 min), além do limite por IP que já existe.
3. **`IdentificarClienteRecenteAsync`:** deixa de devolver nome e endereço sem sessão.
4. **Sessão:** 7 dias em vez de 30 (constante com nome). Sessões antigas criadas pelo método do telefone: proponha invalidar todas na publicação (eu decido).
5. **Pedido em nome do cliente:** continua exigindo a sessão (como hoje). Confira que o telefone do pedido é o da sessão (`RequireAsync` já confere).

## Pronto quando

- Clicar no link do robô abre o cardápio já identificado, sem digitar telefone; reabrir em 24 h funciona; no mesmo aparelho continua identificado por 7 dias; link vencido em outro aparelho oferece "receber um novo" com um toque, e o novo chega só no WhatsApp do dono.
- Digitar o telefone de outra pessoa não mostra nome nem endereço, e o dono do número recebe o link no WhatsApp.
- Testes (API e painel): código válido → sessão (e de novo dentro de 24 h); código vencido → não abre dados, mas reenviar manda o link novo ao telefone certo; código de outra loja ou inventado → recusa; telefone digitado → só envia o link, mesma resposta com e sem cadastro; limite por telefone; identificação sem sessão não devolve dados; sessão expira em 7 dias.

## Regras

Responda em português. Escreva os testes e rode as suítes afetadas (PostgreSQL portátil em `obj/delivery-validation/postgres/bin` para os de banco). Não faça commit nem publique sem eu pedir. Render: só leitura. Ao terminar, me resuma o que mudou, como o cliente vê o fluxo agora e o que ficou para decidir.
