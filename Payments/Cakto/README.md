# Cakto (apartado)

Porta para os sistemas do dono cobrarem pela Cakto: `api/apps/cakto`, header `X-Cakto-Chave`.
Não usa banco, lojas nem serviços de pagamento da Zippy. Para tirar daqui, leve esta pasta e a linha `AddCakto` do `Program.cs`.

## Ligar

No painel da Cakto, em Integrações > Cakto API, crie duas chaves:

1. Do servidor: escopos `payments`, `write`, `read`, `orders`, `offers`.
2. Do navegador (só para cartão): leitura, escrita e tokenização de cartão. Só o `client_id` dela é usado.

Variáveis na Zippy (sem as três primeiras a porta responde 404):

| Variável | O que é |
|---|---|
| `Payments__Cakto__Chave` | senha inventada por você, com 32 caracteres ou mais |
| `Payments__Cakto__ClientId` | chave do servidor |
| `Payments__Cakto__ClientSecret` | segredo da chave do servidor |
| `Payments__Cakto__SdkClientId` | client_id da chave do navegador; vazio = só Pix |

No servidor dos apps (`mensagens-do-dia`): `CAKTO_CHAVE` (a mesma senha), `CAKTO_OFERTA_COMPLETO`, `CAKTO_OFERTA_SIMPLES`
(id de cada oferta, com o mesmo preço anunciado) e `CAKTO_API` (só se for diferente de `ZIPPY_API`).

Webhook na Cakto (opcional, só acelera a confirmação): `<servidor dos apps>/api/pagamento/cakto/aviso`.

## Limites

- A Cakto não tem ambiente de teste: homologar com uma oferta de valor baixo e reembolsar pelo painel.
- Cartão sem 3DS: o risco de chargeback fica com quem vende.
