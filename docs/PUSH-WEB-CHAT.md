# Push web do chat do motoboy — 21/12/2026

O web (PWA) do motoboy passa a receber avisos de mensagens da loja com o app fechado, pela mesma inscrição Web Push e a mesma chave VAPID das ofertas. Sem migration e sem variável nova.

## Como funciona

- A inscrição web (`PUT /api/v2/motoboys/me/session/offer/web-push`) já era gravada em `delivery_chat_push_subscription` com token `web:<sha256 do endpoint>`, e o chat já criava linhas na `delivery_chat_push_outbox` para esse token. Mas o `ChatPushWorker` (Expo) ignora `web:%`, então elas nunca saíam.
- Novo `Services/WebChatPushWorker.cs`: lê essas linhas com **a mesma consulta** do worker Expo (`ChatPushWorker.ClaimAsync(source, web: true, ct)`): sessão ativa, vínculo ativo, loja em teste/ativa, mensagem não lida, não enviada por ele, criada há menos de 5 minutos, respeita "silenciar" e "alertas de menção". Antes de enviar, confere de novo com `CanPublishAsync`.
- Envio `aes128gcm` com a chave VAPID de `Delivery:WebPush:*`, TTL 300 s, urgência alta. Sem nova tentativa automática (igual ao Expo, para não duplicar alerta). 404/410 do provedor apaga a inscrição daquela sessão.
- O registro web agora aceita `muted` e `mentionAlerts` (opcionais; sem eles, fica o padrão antigo: não silenciado, menções ligadas). Ao trocar a inscrição de turno/pessoa, avisos de chat ainda na fila para o dono anterior são descartados, como no registro Expo.

## Contrato do aviso (corpo cifrado)

```json
{ "modo": "chat", "chatMessageId": "uuid", "channel": "store|group|private", "threadKey": "store:5",
  "recipientSessionId": "uuid", "estabelecimentoId": "uuid", "mentioned": false, "sound": true, "vibration": true }
```

Não leva o texto da mensagem nem o nome de quem enviou: pode haver dado de cliente, e a tela bloqueada é vista por qualquer um. `sound`/`vibration` saem com as preferências e o silenciar aplicados. Detalhes do lado do app: [zippygo-motoboy/docs/PUSH-WEB-AVISOS.md](../../zippygo-motoboy/docs/PUSH-WEB-AVISOS.md).

## Publicação

**Aqui a ordem é ao contrário do costume: web primeiro, API depois.**

1. Publicar o **web** (service worker novo). Com a API antiga ele funciona igual: nenhum aviso de chat é enviado, e os campos novos do registro (`muted`, `mentionAlerts`) são ignorados pela API antiga.
2. Esperar os motoboys abrirem o app pelo menos uma vez (o navegador só troca o service worker quando o app abre; algumas horas ou um dia de turnos bastam).
3. Publicar **esta API**.

Motivo: o service worker antigo não conhece `modo: 'chat'` e descartaria o aviso **sem mostrar nada**. No iPhone isso conta contra a inscrição e pode desligar os avisos de oferta daquele aparelho. Um turno aberto antes da troca e nunca reaberto ainda pode receber alguns desses avisos mudos; o risco é pequeno e some quando o app é aberto.

## Testes

- `dotnet test Tests/APIBack.Tests.csproj --filter "FullyQualifiedName~WebOfferPush|FullyQualifiedName~WebChatPush|FullyQualifiedName~CommunicationPush"`: 13 aprovados (unitários: contrato sem texto, preferências, padrões do registro, endpoints), 3 ignorados.
- Os 3 ignorados são de banco (`WebChatPushGoesOnlyToWebWorkerOnceWithoutTextAndNeverToReadOrOtherTurn`, o teste de oferta web e o de chat Expo). Eles **não rodaram**: não havia `TEST_DELIVERY_DATABASE` apontando para um PostgreSQL de teste isolado. O novo teste cobre: só o worker web pega o token `web:`, envio único cifrado sem o texto, mensagem lida não gera aviso, e inscrição movida para outro turno bloqueia o envio.
- Nenhum push real foi enviado.
