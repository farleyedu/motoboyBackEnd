# Prompt 2 — Caixa: tempo limite, dinheiro fora da gaveta e resumo (P46, P23, P40)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 1**.

---

Corrija os problemas do Caixa da Zippy achados num teste de ponta a ponta. A investigação completa está em `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\prompt-correcao-v2.md`, itens 4, 5 e 10; leia antes.

**Repositórios:** API `C:\Users\farle\TI\Zippy\motoboyBackEnd` (ASP.NET + PostgreSQL) · painel `C:\Users\farle\TI\Zippy\zippy-admin` (Next.js).

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 5. Não rode `dotnet build` (outra sessão trabalha na mesma pasta da API ao mesmo tempo). No painel pode rodar `npx tsc --noEmit`; não rode `next build`.
- Outra sessão (prompt 1, cardápio público) está editando ao mesmo tempo. **Não edite**: `Controllers/PublicCardapio*.cs`, `Service/Cardapio*.cs`, `DTOs/Cardapio/**`, `Automation/**`, `zippy-admin/src/app/cardapio/**`, `zippy-admin/src/app/components/apps/cardapio/**`, `zippy-admin/src/features/gestao/**`. Se precisar mudar algo ali, não mude: anote na entrega.
- **Suas áreas:** `Controllers/GestaoCaixaController.cs`, `GestaoLogica/Caixa/**`, `zippy-admin/src/features/zippy-gestao/caixa/**`, `zippy-admin/src/utils/axios.ts`. Não mexa em `Service/PedidoCoreService.cs` nem em `Repository/PedidoQueueRepository*.cs` (são do prompt 3/4, na rodada seguinte): se precisar, anote.
- As linhas citadas são de 07/12/2026; confira antes de editar.
- Não faça commit nem publique. Banco da Render: só consultas de leitura, e só se tiver acesso.

## A. Venda paga no balcão sem o dinheiro na gaveta (P46, P23)

**Causa.** `GestaoCaixaController.Balcao` (~183-218): cria o pedido já "Pago" (`CreateBalcaoAsync`, transação própria) e só depois lança o adiantamento (`RegistrarAdiantamentoDoBalcao(..., ct)`, `CaixaService.Antecipado.cs:85`, outra transação). O painel desiste aos 10 s (`axios.ts`, `timeout: 10000`), a conexão cai, o `ct` cancela o segundo passo. Repetir com a mesma chave acerta porque os dois passos são idempotentes. `ReceberAntecipado`, no mesmo arquivo, já faz pedido + lançamento na mesma transação.

**O que fazer**
- API: depois que o pedido existe, nada é cancelável pelo cliente (`CancellationToken.None` no lançamento e na releitura). Avalie gravar os dois na mesma transação; se o custo for grande (o pedido nasce fora do `GestaoLogica`), fique no mínimo e explique.
- API: rede de segurança que acha pedido de balcão `Pago`, não concluído, sem acontecimento `adiantamento`/`venda`, e lança o adiantamento (ao carregar o dia ou num trabalhador). Antes, consulte (leitura) se #210, #211 ou outros estão nessa situação e **me pergunte** antes de acertar dado antigo.
- Painel (`axios.ts`): tempo limite maior para gravações, não para leituras. Crie uma função reutilizável para gravação com chave de idempotência: em tempo esgotado ou rede caída, repetir sozinho com a mesma chave (1-2 vezes) antes de dar erro; mensagens diferentes para "o servidor demorou, conferindo" e "sem conexão". **O prompt 4 vai usar essa função no Chat**: documente o uso na entrega.
- Caixa (`CaixaPdv.tsx`): usar essa função na venda; deu certo → limpar o cupom e mostrar o resultado. O pagamento dividido (~455-470) faz três chamadas seguidas (`venderBalcao`, `concluirPedido`, `receber`): o mesmo tratamento em cada passo.
- Adicionais no Caixa: tocar no produto não ofereceu o adicional cadastrado (P23). Veja se é defeito e corrija se for simples; senão anote.

**Lentidão (INVESTIGAR, medir antes de mexer).** Criar pedido e lançar venda levam 10-25 s na Render. Coloque log com o tempo de cada etapa do `Balcao` (e do recebimento) para medir quando eu publicar. Suspeitos lidos: `CarregarDia` duas vezes por venda; `ReceberAntecipado` consulta `information_schema` e `to_regclass` a cada chamada. O que for do Caixa e claramente desnecessário (releitura duplicada) pode corrigir; o resto anote com a medida esperada. Envio de WhatsApp dentro da requisição de pedido é do prompt 3: só anote.

**Mesmo padrão em outras rotas de dinheiro (INVESTIGAR).** Na leitura só o `Balcao` grava em dois passos. Confirme olhando os controladores do Caixa/Gestão.

## B. Resumo do Caixa não fecha (P40)

- `CaixaPdv.tsx` ~916-917: `entradasDin`/`saidasDin` sem `contaNaForma`; o pedido pago antes da entrega entra duas vezes (linha `adiant` + `venda` com destino `adiantamento`). Usar `entradasEmDinheiro` e `retiradasEDevolucoes` (`caixaModelo.ts:304-308`); a conta fundo + entradas − saídas = gaveta tem de fechar. Atenção: `entradasEmDinheiro` inclui suprimento; se separar o suprimento numa linha própria, a conta continua fechando.
- ~930 "Maquininha": soma só `tipo === 'venda'`; cartão/Pix pago antes da entrega dá R$ 0,00. Usar `somaDaForma` para `pix`, `deb`, `cre`. Revisar "iFood · recebível" do mesmo jeito.
- `resumoExpediente.ts` (~82, fechamento): entradas = só `venda` em dinheiro; pedido pago e ainda não entregue fica fora, e venda com destino `outro`/pendência entra. Usar a regra `naGaveta` com `venda`, `adiant` e `corr`, e fechar fundo + entradas + suprimentos − sangrias − pagamentos − devoluções = esperado.

## C. Situação "Pronto" no Caixa (parte do P41)

O Caixa mostrou "Na cozinha" para um pedido que o Chat mostrava "Pronto". Veja em `caixa/estadoDoPedido.ts` e na consulta de pedidos em aberto do Caixa (`GestaoLogica/Caixa`) se `pedido.pronto_em` é lido; se não, ler e mostrar "Pronto".

## D. Outros do Caixa (INVESTIGAR)

- Devolução não pergunta o pedido e não abate "Vendido hoje" (`vendidoHoje`, `CaixaPdv.tsx:579`, só soma `venda`; devolução é `canc`). Descubra o que a tela promete e o que o servidor faz; proponha e, se for claro, corrija.
- Entregador externo (saída manual com nome digitado) com dinheiro não aparece em Caixa > Motoboys: `MotoboysDoDia` (`CaixaService.Acertos.cs:90`) agrupa por id de motoboy. Descubra onde esse dinheiro fica hoje e proponha como acertar; **me pergunte** antes de mudar a regra.

## Ao terminar

Escreva `C:\Users\farle\TI\Zippy\motoboyBackEnd\docs\teste-e2e\entregas\prompt-2.md` com:
- Cada arquivo mudado e o que mudou; como usar a função de gravação com repetição.
- **O que o prompt 5 precisa testar**, em casos concretos (por exemplo: cancelar o `ct` depois do pedido criado → adiantamento lançado; tabela de casos do resumo: pago antes e entregue, pago antes e não entregue, venda direta, misto com cartão).
- Pendências, medidas a colher e decisões.
Depois me resuma em poucas linhas.
