# Prompt 18: encerrar expediente (P45 · F9)

Feito em 09/12/2026. Sem commit.

## O que `closeDay` faz no servidor
`POST /api/v2/delivery/pedidos/encerrar-expediente` (permissão Delivery `atribuir_motoboy`): fecha a loja para o dia e
encerra, sem marcar como entregue, todo pedido ainda aberto (saem das filas; os motoboys continuam online).
**Não toca no Caixa.** Nova rota `GET .../encerrar-expediente/resumo` conta pedidos abertos e motoboys em rota.

## O que mudou
- Painel da loja: botão **"Encerrar expediente"** ao lado de "Fechar agora"; a confirmação (Modal do Zippy) lista
  pedidos abertos, motoboys em rota e o Caixa. O painel de opções saiu do MUI para o padrão Zippy.
- Simulador: ficar online depois de offline cria uma tentativa nova (fim do "attemptId já encerrado").
- API: resumo, fechamento da loja dentro do encerramento e teste unitário.

## Caixa travado de 07/12
Não precisa de decisão nova: sai por **Caixa > "Conferir e regularizar"** (conta o dinheiro e fecha com motivo; nada é
apagado). Encerrar o expediente não faz isso por você. Com a loja já fechada o botão de encerrar não aparece.
Não fechei Caixa nenhum.

## Testes (resultado real)
- API: encerramento (junto do prompt 17, 57/57); `Atrasado` e `Horario` **64/64**; `dotnet build` sem erro.
- Painel: Vitest de `delivery`, `simulador`, `store-operation`: 388 testes passaram; o arquivo
  `encerrarExpediente.test.tsx` falhava por um mock incompleto, corrigido e rodado de novo sozinho: 2/2.

## Só o navegador prova (depois de publicar API e painel)
Tocar "Encerrar expediente" na Lanchonete QA e ver a loja fechada; regularizar o Caixa de 07/12 e vender no balcão;
no Simulador, offline e online sem recarregar.
