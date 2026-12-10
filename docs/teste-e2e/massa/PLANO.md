# Massa de lojas — Parada 1 (plano)

Base: `00_inventario.sql` rodado em 09/12/2026 no banco da Render (HML). Decisões em [DECISOES.md](DECISOES.md).
Matriz completa caminho → loja: [matriz.md](matriz.md) (gerada por `gerar-matriz.mjs`).

## 1. Lojas de hoje

| id | Loja | Empresa | Situação | Integrações / dados | Destino |
|---|---|---|---|---|---|
| `c8e5e622-ae35-43af-b196-653d48b3bc05` | ZippyGo Centro | ZippyGo LTDA → **Zippy Teste** | ativo, desde 09/2025 | WhatsApp próprio com erro (+55 34 98218-2421); 174 conversas, 51 reservas | **fica, intacta** |
| `97c5d396-a42c-47de-8f21-a38c3f79d118` | ZippyGo Restaurante | ZippyGo LTDA → **Zippy Teste** | ativo | iFood revogado (histórico); 127 pedidos, 13 motoboys, Simulador | **fica, intacta** |
| `a06a0737…` | Empresa01 | ZippyGo LTDA | ativo, plano teste | **merchant iFood ativo** (`7c0ef690…bcf8`), **Mercado Pago** (`mp_conta_loja`), 27 pedidos | sai — antes, soltar iFood e MP |
| `3e4edeb4…` | Lanchonete QA | Lanchonete QA | teste até 22/12 | **WhatsApp de teste** (+55 34 99821-8242, central) | sai — antes, mover o WhatsApp para a sucessora |
| `b8576348…` | empresa2 | ZippyGo LTDA | implantação | — | sai |
| `3fd838fb…` `e6ffcfd3…` `432b33fa…` `10d3f3e2…` | Barbearia Central, Brasil Motors, Clínica Saúde Total, Hotel Maravilha | ZippyGo LTDA | ativo (demonstração 11/2025) | — | sai |
| `8d99ef5c…` | Loja São João | Loja São João | teste até 16/12 | nota fiscal, mesas config | sai |
| `226be9bd…` | Amazon Nautica | Amazon Nautica | implantação | WhatsApp +55 34 9644-1001; **963 clientes, 1.077 conversas** | sai ⚠️ ver pergunta 1 |
| `44846622…` | Samurai Motors | Samurai Motors | ativo | WhatsApp com erro; 191 clientes, 209 conversas | sai ⚠️ ver pergunta 1 |
| `dd6a9ee1…` | Citrocar | Citrocar Auto Mecânica | ativo | 11 conversas, FAQ, agenda | sai ⚠️ ver pergunta 1 |
| `836564fe…` `6ec2668c…` | estabelecimento 2, establecimento 1 | nome teste | desativadas | — | sai |

Empresas que saem junto (ficam sem loja): nome teste, Citrocar Auto Mecânica, Samurai Motors, Amazon Nautica,
Loja São João, Lanchonete QA. **ZippyGo LTDA fica** (renomeada para Zippy Teste em `10_empresas.sql`).

### Usuários
- **Ficam** (ligados às lojas que ficam): Farley (1, super admin), Nata (3), Maria Atendente (8), João Motoboy (21),
  Marco (23), Felipe (24), Natã Delfino (25), Luis (26). Felipe e Luis **perdem só os vínculos** com lojas que saem
  (`usuario_estabelecimentos`), nada nas lojas que ficam muda.
- **Saem**: Admin (2), Gerente Garagem (4), Carlos Gerente (5, 10, 11, 12), Gerente (6), Adilson (7), Ana (9),
  eduardo (13), Claudelino (14, 15), Rodrigo (16), Daniel (17), Kelly (18), Leandro (19), Júnior (20), John Doe (22),
  Marcos (27), Gerente QA (28). Exceção automática: quem for autor em tabela da plataforma (CRM, catálogo global,
  curadoria) não é apagado; o script lista e mantém.

### Motoboys
- **Ficam**: 9–22, 24, 26 (vínculo com ZippyGo Restaurante); 25 Felipe fica e perde o vínculo com Empresa01.
- **Saem**: 1–8 e 23 (sem vínculo nenhum), 27–28 (Lanchonete QA).

## 2. O que o inventário mudou no `apagar`

- Quase tudo aponta para a loja com **NO ACTION** (mesas, gestão, caixa, motoboy, impressão, delivery…), e
  `pedido`, `pagamento*`, `assinatura*`, `comercial_cobranca`, `compra_extra` e `solicitacao_compra` com **RESTRICT**.
  Então o script apaga **de baixo para cima**, na ordem das chaves, e nunca confia no CASCADE.
- **Cerca de 70 colunas de loja sem chave** (ex.: `delivery_realtime_outbox`, `delivery_turno_*`, `pedido_evento`,
  `mensagem_envio`, `motoboy.id_estabelecimento`, `crm_contrato`, `checkout_pagamentos`). Entram na limpeza pelo id.
  `teste_resultado.loja` **não** é apagada: as anotações ficam, e a Lanchonete QA vira a Brasa Burger lá dentro.
- `garagem_veiculo` já tem 7 linhas órfãs (`00000000…`): não são de nenhuma loja; fora do escopo, só aviso.
- **CASCADE apagaria credencial**: `canal_whatsapp`, `mp_conta_loja`, `infinitepay_conta_loja`. Por isso a ordem é
  **criar a sucessora → mover as contas → apagar**.
- O `ifood_connections` da Empresa01 tem NO ACTION: precisa ser transferido antes (Gestão > iFood, caminho do sistema).

## 3. Catálogo — Grupo Triângulo (Uberlândia)

Datas relativas ao dia em que o script roda. "Desde" é a data da loja na Zippy; histórico completo nos últimos
90 dias e por amostra antes, sempre batendo com caixa e financeiro.

| Código | Loja | Bairro | Desde | Cenário / o que o cardápio exige | Módulos que **não** tem |
|---|---|---|---|---|---|
| `pizzaria` | Forno da Serra Pizzaria | Santa Mônica | 05/2023 | tamanhos, meio a meio, borda, adicionais pagos, ~70 itens; movimento alto, 3 zonas, 6 motoboys em escala, iFood, InfinitePay, Social com créditos, >50 clientes, conversas para paginar | Mesas |
| `burger` | Brasa Burger Artesanal | Saraiva | 09/2023 | ponto da carne obrigatório, combos, molhos mín. 1 máx. 2; cardápio web publicado com Pix online (Mercado Pago); **WhatsApp de teste**; sucessora da Lanchonete QA | Mesas, Social |
| `marmitaria` | Panela Mineira Marmitaria | Centro | 02/2024 | cardápio do dia, marmita P/M/G, escolha de guarnições; só almoço 10h30–14h30, pedido mínimo R$ 25 | Mapa, Mesas, Social |
| `acai` | Açaí do Parque | Tibery | 11/2024 | monte o seu, 25 complementos grátis e pagos; pico 14h–18h; itens esgotados | Financeiro, Social, Mesas |
| `bistro` | Casa Umuarama Bistrô & Bar | Umuarama | 03/2024 | entrada, prato, bebida, sobremesa; cozinha e bar separados; Mesas completo: 2 andares, 2 áreas, 14 mesas, balcão, escada, reservas, garçom, cozinha, bar; equipe completa (fixo, diarista, hora, turno, motoboy) | Social |
| `japones` | Kaigan Sushi | Morada da Colina | 07/2025 | combinados, peças, variações; ticket médio R$ 140, raio 4 km; reembolso e disputa (MP); Social com 0 crédito | Mesas |
| `padaria` | Pão da Praça Padaria e Café | Martins | 01/2024 | balcão, por unidade e por peso; abre 6h; quase só retirada e Caixa | Delivery, Cardápio web, Mapa, Mesas, Social |
| `adega` | Adega Esquina 24 | Lagoinha | 06/2024 | bebidas, kits, restrição de idade; 18h–3h (vira a meia-noite); estoque forte, mínimo, compras, fichas | WhatsApp, Mesas, Social |
| `cantina1` / `cantina2` | Cantina Nonna Lúcia — Centro / — Santa Mônica | Centro / Santa Mônica | 04/2023 e 10/2025 | mesmo cardápio, preços diferentes; gerente com 2 lojas; isolamento; financeiro com meses fechados | Mesas, Social |
| `emporio` | Empório Vila Nova | Jardim Karaíba | hoje − 2 dias | **recém-criada**: sem cardápio, sem pino, sem horário; implantação e prontidão incompleta | Cardápio (e telas vazias) |
| `pastelaria` | Pastel da Feira | Brasil | hoje − 13 dias | **em teste**, vence em 2 dias; cardápio pequeno (8 itens) | Mesas, Social |
| `espetinho` | Espetinho do Gaúcho | Roosevelt | 08/2023 | cardápio simples; **cobrança atrasada** há 12 dias | Mesas, Social |
| `tapiocaria` | Tapiocaria Mandacaru | Presidente Roosevelt | 10/2023 | **suspensa/bloqueada** por falta de pagamento, com usuário (recusa no login) | — |
| `churrascaria` | Pampa Grill (histórico) | Tubalina | 2023→2024 | **desativada** em 2024: loja que saiu, para a Gestão ter churn | tudo desligado |

### Usuários por papel (senha de teste vem de variável `ZIPPY_SENHA_TESTE`, nunca no repositório)
- Pizzaria: gerente, só visualizar, operador de caixa (lançar), operador só visualizar, sem `atribuir_motoboy`,
  sem `integracao_ifood`, atendente, sem WhatsApp:visualizar, sem Delivery.
- Bistrô: gerente, garçom, cozinha, bar, sem Mesas; dono (perfil financeiro).
- Cantina: gerente das duas unidades; financeiro só ver; lança mas não corrige.
- Burger: dono, gerente, atendente. Tapiocaria: gerente (login recusado). Demais: dono + gerente.
- E-mails em `@grupotriangulo.test` (não entregável).

## 4. Matriz (resumo)

2.750 caminhos, 654 com passo do dono (impressora, maquininha, celular/WhatsApp, ZippyBoy, merchant iFood,
segunda pessoa…). Detalhe em [matriz.md](matriz.md).

| Loja | Caminhos |
|---|---|
| Forno da Serra Pizzaria | 1.120 |
| Brasa Burger | 791 |
| Bistrô | 352 |
| Cantina (duas lojas) | 179 |
| Adega | 115 |
| Marmitaria | 83 |
| Empório (implantação) | 36 |
| Kaigan Sushi | 21 |
| Padaria | 20 |
| Açaí | 13 |
| Tapiocaria (suspensa) | 11 |
| não depende de massa | 5 |
| Pastelaria (em teste) | 3 |
| Espetinho (devendo) | 1 |

A matriz é uma primeira passada por regra; reviso caso a caso depois do seu ok no catálogo.

## 5. Contas em revezamento (provisório: 1 de cada)

| Conta | Começa em | Ordem para trocar o mínimo |
|---|---|---|
| WhatsApp de teste | Brasa Burger | chats, cliente-final, ponta-a-ponta → Pizzaria (clientes, pedidos) |
| merchant iFood | Forno da Serra | pedidos, modo-comando, cardápio (de-para) → Burger (ponta-a-ponta L) |
| Mercado Pago | Brasa Burger | cliente-final, chats (Pix) → Kaigan (reembolso, disputa) |
| InfinitePay | Forno da Serra | caixa, chats |

Comando `integracao_mover` (script `40_integracao_mover.sql`): mostra onde a conta está, move, recusa deixar a
mesma conta em duas lojas e deixa a loja de origem **desconectada de verdade** (status desligado, sem "ativo").

## 6. Segurança dos dados falsos

- Telefones de cliente, equipe e motoboy no formato `+55 34 90000-xxxx` (faixa sem uso); nenhum `99xxx`.
  O seed antigo usa `+55 34 99123-xxxx`, que **pode existir**: não reaproveitar.
- Antes de popular, conferir quem lê `pedido_notificacao`, `pagamento_outbox`, `comercial_aviso`,
  `delivery_*_push_outbox`, `acompanhamento_*aviso` e `filamorta`; o histórico entra **já marcado como enviado/lido**.
- Pagamentos do histórico só como registro; nenhuma chamada a provedor, nota fiscal ou cobrança real.

## 7. Perguntas

1. **Amazon Nautica, Samurai Motors e Citrocar** têm CNPJ, site e e-mail com cara de empresa real, e a Amazon tem
   963 clientes e 1.077 conversas. Saem mesmo?
2. Quantas contas você tem de cada (WhatsApp de teste, merchant iFood, Mercado Pago, InfinitePay, celulares, ZippyBoy)?
3. O catálogo e as datas estão bons? Alguma loja a mais ou a menos?

## 20_lojas.sql e 30_brasa_burger.sql (10/12/2026)

Ordem: `05_apagar` → `10_empresas` → `20_lojas` → `30_brasa_burger`. Cada um termina em ROLLBACK; troque por COMMIT para gravar.

Lojas além do catálogo acima, e o que olhar na Gestão:

| Loja | Situação |
|---|---|
| Forno Mineiro Pizzaria | em dia, sem iFood |
| Burger do Cerrado | contratou e ainda não pagou a primeira cobrança |
| Marmita da Vovó | 3 dias em atraso |
| Açaí Tropical | plano 1, em dia |
| Sushi Hanami | cancelou há pouco, loja ainda ativa |
| Lanche do Trevo | teste vencido há 10 dias, sem plano |
| Frango na Brasa do Zé | Frota, sem cardápio web |
| Doceria Jardim | em implantação, com cobrança aberta |

Ainda não semeado: cardápio das outras lojas, motoboys, pedidos, caixa, financeiro e mesas.
