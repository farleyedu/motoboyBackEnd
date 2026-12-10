# Prompt 21 — Massa de teste: apagar lojas antigas e criar lojas por cenário

Cole tudo abaixo numa sessão nova.

---

## Objetivo

Vários testes da tela Gestão > Testes estão parados por falta de massa. Quero um script que:

1. apague todas as lojas que existem, **menos a ZippyGo Centro e a ZippyGo Restaurante**;
2. crie lojas novas, cada uma cobrindo cenários diferentes, com dados que façam total sentido;
3. possa ser rodado de novo, para eu navegar, modificar, quebrar e voltar ao estado inicial.

## Leia antes de propor qualquer coisa

- `zippy-admin/testes/modulos.json` e **todos** os `zippy-admin/testes/*/plano.json` (o campo `preparo` diz a massa que cada módulo exige; os caminhos dizem os casos) e os `resultados.json` (o que travou e por quê). O que foi anotado pela tela fica na tabela `teste_resultado`.
- `motoboyBackEnd/docs/teste-e2e/` (`README.md`, `fluxos.md`, `relatorio.md`, `entregas/`).
- O esquema em `motoboyBackEnd/Migrations/` e o seed que já existe, `Migrations/Delivery/20260927_90_seed_uberlandia.sql` (ids determinísticos, com rollback): siga esse padrão no que for bom.
- Os serviços que criam empresa, loja, usuário, cardápio e pedido, e o Simulador (`zippy-admin/src/features/simulador`). Prefira criar pelas regras do sistema; use SQL direto só para o que a API não permite (histórico com data antiga, por exemplo).

## Como trabalhar (duas paradas obrigatórias)

**Parada 1 — plano.** Antes de escrever o script, me entregue:
- a lista das lojas que existem hoje, com id, empresa, situação, integrações ligadas, e marcando quais ficam e quais saem;
- o catálogo de lojas novas (cenário, cardápio, módulos, usuários, dados);
- a matriz **caminho de teste → loja onde testar**. Todo caminho dos `plano.json` aparece uma vez: numa loja, ou como "não depende de massa", ou como "precisa de mim" (celular, hardware, conta externa), dizendo o quê.

Espere o meu ok.

**Parada 2 — apagar.** Rode primeiro em simulação (transação com `ROLLBACK`), mostre quantas linhas sairiam de cada tabela e o que sobra. Só apague de verdade depois do meu ok sobre esses números.

## Apagar: regras

- O banco é o da Render, o mesmo que o sistema usa. **Faça backup antes** e prove que ele restaura.
- Identifique as duas lojas que ficam **pelo id**, não pelo nome. Se houver nome parecido ou duplicado, pergunte.
- As duas lojas que ficam não podem ser alteradas: nem dados, nem usuários, nem integrações.
- Levante as dependências pelo catálogo do banco: há chaves com `CASCADE`, `RESTRICT` e `SET NULL`, e pode haver colunas de loja **sem** chave estrangeira. Não pode sobrar órfão.
- Usuários, empresas e motoboys só saem se não tiverem nenhum vínculo com as lojas que ficam. Super admin nunca sai.
- Não apague cadastros globais (tipos, módulos, permissões, planos, catálogo global) nem os resultados dos testes (`teste_resultado`).
- Antes de apagar uma loja, solte as integrações dela pelo caminho do sistema (WhatsApp de teste, hoje na Lanchonete QA; merchant do iFood; Mercado Pago; InfinitePay), sem perder as credenciais.
- A Lanchonete QA sai junto. Os planos de teste citam ela: crie uma sucessora e atualize as referências.

## Criar: o que significa "fazer sentido"

Cada loja é um negócio crível de Uberlândia, e tudo nela combina entre si:

- nome, identidade, tipo, endereço real de bairro, pino no mapa e área de entrega coerentes (taxa cresce com a distância; pedido mínimo e prazo compatíveis com o ticket);
- horários do ramo, com exceções (feriado) e pelo menos uma loja que vira a meia-noite;
- **cardápio pensado para o ramo**, sem "Produto 1": categorias na ordem em que o cliente pede, descrições que dão vontade, preços de mercado, adicionais e obrigatórios que existem de verdade, itens esgotados, um sem foto, combos;
- fotos próprias, geradas ou de licença livre, que correspondam ao prato; sem marcas reais;
- insumos, custos e fichas técnicas que fechem com o preço de venda (margem plausível);
- equipe com papéis e salários plausíveis, motoboys com escala compatível com o movimento;
- clientes com endereços dentro da área (e alguns fora) e hábitos: assíduo, sumido, novo, com cancelamento, com observação;
- histórico dos últimos 90 dias, com picos no almoço ou jantar e no fim de semana, e todos os estados de pedido;
- caixa, financeiro, repasses e estoque que **batem** com os pedidos. As datas são relativas ao dia em que o script roda, para "hoje" sempre ter movimento.

## Cenários mínimos (melhore à vontade)

| Loja | O que o cardápio exige do sistema | Situação que ela testa |
|---|---|---|
| Pizzaria | tamanhos, meio a meio, borda, adicionais pagos, cardápio grande | operando, movimento alto, zonas de entrega, motoboys em rota |
| Hamburgueria artesanal | ponto da carne obrigatório, combos, mín. 1 e máx. 2 | cardápio web publicado com pagamento online; sucessora da Lanchonete QA |
| Marmitaria | cardápio do dia, marmita P/M/G, escolha de guarnições | só almoço, pedidos concentrados, pedido mínimo |
| Açaí e sorvetes | monte o seu, muitos complementos grátis e pagos | pico à tarde, item esgotado |
| Restaurante com salão e bar | entrada, prato, bebida, sobremesa; cozinha e bar separados | Mesas completo: planta em 2 andares, reservas, garçom |
| Japonês | combinados, peças, variações | ticket alto, raio pequeno, reembolso e disputa |
| Padaria/cafeteria | venda de balcão, itens por unidade e por peso | abre cedo, quase só retirada e Caixa, sem motoboy |
| Adega/conveniência | bebidas, kits, estoque forte, restrição de idade | atravessa a meia-noite, estoque mínimo e compras |
| Rede com 2 unidades | mesmo cardápio, preços diferentes | gerente com 2 lojas, isolamento entre lojas |
| Loja recém-criada | sem cardápio, sem pino, sem horário | implantação, prontidão incompleta, telas vazias |
| Loja em teste | cardápio pequeno | período de teste vencendo |
| Loja com pendência | cardápio simples | cobrança atrasada, bloqueada ou suspensa |

Além disso, distribua entre elas: loja sem cada módulo (Cardápio, Cardápio web, Financeiro, Delivery, Mapa, Mesas, WhatsApp, Social), loja com mais de 50 clientes, conversa e histórico para paginar, e usuários de cada papel citado nos `preparo` (gerente, só visualizar, operador de caixa, sem `atribuir_motoboy`, sem `integracao_ifood`, garçom, cozinha, bar).

## Integrações: poucas contas, em revezamento

Tenho um número limitado de contas (WhatsApp de teste, merchant do iFood, Mercado Pago, InfinitePay, celulares, app do motoboy). Pergunte quantas tenho de cada e então:

- diga, na matriz, qual loja usa o quê e em que ordem testar para trocar o mínimo possível;
- crie um comando que **move** uma conta de uma loja para outra, mostrando onde ela está, e que recusa deixar a mesma conta em duas;
- loja sem a conta no momento deve parecer desligada de verdade, nunca "conectada" de mentira.

## Segurança dos dados falsos

- Nenhuma mensagem pode sair para número inventado: telefones falsos não podem ser entregáveis, e confira robôs, avisos automáticos e tarefas agendadas antes de popular.
- CNPJ, CPF, e-mail e nomes são fictícios. Nada de cobrança, nota fiscal ou envio real.
- Senha das contas de teste vem de variável de ambiente; nunca no repositório.

## O script

- Comandos separados: `inventario`, `apagar` (simulação por padrão), `criar`, `recriar <loja>`, `integracao mover <conta> <loja>`, `conferir`.
- Idempotente, com ids determinísticos: rodar duas vezes não duplica nada.
- `recriar <loja>` volta só aquela loja ao estado inicial, sem tocar nas outras.
- `conferir` valida a coerência (caixa × pedidos, estoque × vendas, endereço × área, preço × custo, produto sem foto só onde é de propósito) e falha apontando o erro.

## Pronto quando

- sobraram as duas lojas intactas mais as novas, sem órfãos;
- `conferir` passa em todas;
- entrei como gerente em cada uma e o painel faz sentido (confira algumas no navegador);
- existe `docs/teste-e2e/massa-de-lojas.md` com cada loja, o que testar nela, os usuários e como recriar;
- os `plano.json` e a tela Gestão > Testes apontam a loja certa para cada caminho, sem apagar anotações antigas.
