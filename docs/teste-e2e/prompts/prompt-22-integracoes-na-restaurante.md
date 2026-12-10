# Prompt 22: trazer as integrações de teste para a ZippyGo Restaurante

Copie tudo o que está abaixo da linha para uma sessão nova. Rode **antes** de apagar as lojas de verdade (`05_apagar.sql` com `gravar = 'sim'`): sem isso, apagar a loja de origem apaga junto a credencial.

---

Mova pelo painel da Zippy as contas de integração de teste que estão em lojas que vão ser apagadas para a loja **ZippyGo Restaurante**. Ao final, nenhuma conta de teste pode ficar numa loja que sai, e a Restaurante precisa estar conectada de verdade a cada uma.

**Repositórios.** A raiz é a pasta que contém os três: `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`, conforme a máquina.
- API: `motoboyBackEnd`, em ASP.NET com PostgreSQL.
- Painel: `zippy-admin`, em Next.js. Está publicado em https://zippy-admin-one.vercel.app.

## Antes de começar

1. Leia `motoboyBackEnd/docs/banco/BANCO.md`. Ele explica as integrações e as armadilhas do banco.
2. Leia `motoboyBackEnd/docs/teste-e2e/massa/DECISOES.md`.
3. Leia a tela **Gestão > Testes** do painel, como pede a regra da casa para testar no navegador.

## Regras

- Responda em português.
- **Não altere código, não faça commit e não publique nada.** Este trabalho é só operação no painel.
- **Login.** Use o navegador embutido. Quem digita a senha é o Farley, que é super admin: peça para ele entrar e espere. Logins de terceiros também ficam com ele: Mercado Pago, portal do iFood e Meta.
- **Não apague loja, conta, pedido nem conversa.** "Remover" só vale para a conexão desfeita (revogada) que estiver atrapalhando, como no passo B.3, e só depois do ok do Farley no chat.
- **Mensagens.** Não envie mensagem pelo WhatsApp nem crie pedido de teste.
  - Exceção: se o painel oferecer "verificar" ou "testar conexão" sem mandar mensagem a ninguém, pode usar.
  - Se alguma verificação mandar mensagem, só para o número de teste da própria Zippy e com ok antes.
- **Banco.** Você não tem acesso ao banco. Quando precisar conferir no banco, escreva a consulta e peça ao Farley para rodar no DBeaver.
- **Botão que muda ou apaga algo.** Antes de clicar, diga no chat o que vai fazer e em qual loja. Exemplos: Transferir, Mover, Desconectar, Remover.

## Lojas (pelo id: os nomes podem mudar)

| Loja | Id | Papel |
|---|---|---|
| **ZippyGo Restaurante** | `97c5d396-a42c-47de-8f21-a38c3f79d118` | **destino**. Fica. |
| ZippyGo Centro | `c8e5e622-ae35-43af-b196-653d48b3bc05` | fica. **Não mexa**: tem um WhatsApp próprio, que está em erro, e ele continua lá. |
| Lanchonete QA | `3e4edeb4-…` | sai. Tem o **WhatsApp de teste** (central). |
| Empresa01 | `a06a0737-…` | sai. Tem o **iFood autorizado** e o **Mercado Pago**. |

## O que mover

Este é o inventário de 09/12/2026. Confira no painel antes de mexer, porque pode ter mudado.

### A. WhatsApp de teste: Lanchonete QA → Restaurante

- O canal é `a0f5396f…`, número **+55 34 99821-8242**, marcado como central e teste.
- O painel tem a ação **Mover** canal: na tela de WhatsApp ou Atendimento da loja, ou na Gestão. No backend é `POST …/canais/{canalId}/mover` com `destino`. Só a Gestão (super admin) pode usar.

Passos:
1. Confira se a Restaurante já tem algum canal. Se tiver, anote qual é e pergunte ao Farley antes de seguir.
2. Mova o canal para a Restaurante.
3. Ao mover, o sistema **tira os serviços do canal**: menu, cardápio, atendente, agendamento. Reative na Restaurante os mesmos que estavam ligados na Lanchonete QA. Por isso, anote quais eram **antes** de mover.
4. Use "Verificar" no canal. Ele deve aparecer ativo na Restaurante e sumir da Lanchonete QA.

### B. iFood: merchant `7c0ef690-b675-4cef-9819-7085fcbbbcf8` (Empresa01) → Restaurante

- O painel tem **Transferir** conexão em Configurações/Gestão > iFood. No backend é `POST /api/…/ifood/connections/{merchantId}/transfer` com `estabelecimentoId`, e a lista de destinos vem de `GET …/transfer-targets`. Só super admin.
- Atenção: a Restaurante já tem uma conexão **revogada** com **outro** merchant, `7c0ef690-…bcf7`, terminado em **7**. O merchant a mover termina em **8**.

Recusas que podem aparecer:
1. **"Esta loja já tem uma conexão ativa com o iFood"**: confira se a conexão terminada em 7 está mesmo desfeita.
2. **"Ainda há pedidos abertos ou eventos sem tratamento"**: veja quais são e pergunte ao Farley. Não conclua nem cancele pedido por conta própria.
3. **A transferência recusa por causa da conexão revogada em 7**: proponha removê-la e só remova com o ok do Farley. Se ela tiver histórico, o sistema não apaga, só mantém desconectada, e isso é aceitável.

Depois, confira:
- a conexão terminada em 8 aparece **autorizada** na Restaurante, e a Empresa01 fica sem conexão ativa;
- "Verificar" ou "recheck" passa.

### C. Mercado Pago: Empresa01 → Restaurante

- **Não existe "mover"** para o Mercado Pago. A conta liga à loja por OAuth: o botão **Conectar** abre o login do Mercado Pago, e o Farley entra.

Passos:
1. Na **Empresa01**, abra Integrações > Mercado Pago. Anote qual conta está ligada (apelido ou e-mail que o painel mostra) e as **preferências de pagamento**, como Pix e cartão.
2. Na Empresa01, use **Desconectar**, com o ok do Farley. Assim a mesma conta do Mercado Pago não fica em duas lojas.
3. Na **Restaurante**, clique em **Conectar** e deixe o Farley fazer o login do Mercado Pago com a **mesma conta de teste**.
4. Refaça na Restaurante as mesmas preferências de pagamento e rode **Verificar**.

**Não faça cobrança nem pagamento de teste.**

### D. InfinitePay

Segundo o inventário, não há conta InfinitePay em nenhuma loja. Só confirme que continua assim. Se aparecer uma, pare e pergunte.

## Conferência final (o Farley roda no DBeaver)

Peça para rodar com Ctrl+Enter e colar o resultado. Tudo deve estar na Restaurante (`97c5d396`). Nenhuma linha pode trazer uma loja que sai.

```sql
ROLLBACK;
SELECT 'whatsapp' AS tipo, left(id_estabelecimento::text, 8) AS loja, numero_e164 AS conta, teste::text || '/' || central::text AS extra
  FROM canal_whatsapp WHERE teste OR central
UNION ALL
SELECT 'ifood', left(estabelecimento_id::text, 8), merchant_id::text, status FROM ifood_connections
UNION ALL
SELECT 'mercado pago', left(id_estabelecimento::text, 8), 'conta', NULL FROM mp_conta_loja
UNION ALL
SELECT 'infinitepay', left(id_estabelecimento::text, 8), 'conta', NULL FROM infinitepay_conta_loja
ORDER BY 1, 2;
```

Esperado:
- `whatsapp`: `97c5d396`, `+5534998218242`. O canal próprio da Centro (`c8e5e622`) pode aparecer se estiver marcado como central; nesse caso, só anote.
- `ifood`: `…bcf8` **authorized** em `97c5d396`. A conexão `…bcf7` fica revogada na `97c5d396` ou é removida.
- `mercado pago`: uma linha só, em `97c5d396`.
- `infinitepay`: nenhuma linha.

## Entrega

Responda no chat com uma tabela: integração | de onde saiu | estado na Restaurante | como foi conferido.

Inclua também:
- os serviços reativados no WhatsApp e as preferências refeitas no Mercado Pago;
- o resultado da consulta acima.

Por último, diga se o `05_apagar.sql` já pode rodar gravando: no modo de gravar ele se recusa a rodar enquanto sobrar conta de teste em loja que sai.
