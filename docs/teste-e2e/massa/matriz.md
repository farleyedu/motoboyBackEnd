# Matriz caminho de teste → loja

Gerada por `gerar-matriz.mjs` a partir dos `plano.json` (2750 caminhos). Não edite à mão: ajuste as regras no gerador e rode de novo.

- **loja**: onde testar. "não depende de massa" = tela que não precisa de dado (login, termos...).
- **precisa de você**: o caminho tem passo do dono; diz o quê (654 caminhos).

## Resumo por loja

| Loja | Caminhos |
|---|---|
| Forno da Serra Pizzaria (Santa Mônica) | 1120 |
| Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | 791 |
| Casa Umuarama Bistrô & Bar (Umuarama) | 352 |
| Cantina Nonna Lúcia — Centro | 179 |
| Adega Esquina 24 (Lagoinha) | 115 |
| Panela Mineira Marmitaria (Centro) | 83 |
| Empório Vila Nova (recém-criada, implantação) | 36 |
| Kaigan Sushi (Morada da Colina) | 21 |
| Pão da Praça Padaria e Café (Martins) | 20 |
| Açaí do Parque (Tibery) | 13 |
| Tapiocaria Mandacaru (suspensa/bloqueada) | 11 |
| não depende de massa | 5 |
| Pastel da Feira (em teste, vencendo) | 3 |
| Espetinho do Gaúcho (cobrança atrasada) | 1 |

## acesso

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `ent-login-ok` Entrar com e-mail e senha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-email-maiusculo` E-mail com maiúsculas e espaços | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-vazio` Campos vazios | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-senha-errada` Senha errada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-sem-rede` Servidor fora do ar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-loja-suspensa` Usuário de loja suspensa | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `ent-duas-lojas` Usuário com duas lojas | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `ent-lembrar` "Lembrar de mim" desligado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-ja-logado` Abrir o login já estando dentro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-voltar-destino` Voltar para onde estava depois de entrar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-duas-abas` Entrar em duas abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-integracao` Login chama o servidor certo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-visual` Tela de login em notebook, celular e teclado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-esqueci` Pedir link de redefinição | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-esqueci-inexistente` E-mail que não é cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-esqueci-invalido` E-mail vazio ou sem @ | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-esqueci-erro` Falha ao registrar pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-convite` Primeiro acesso por convite | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-redefinir` Redefinir senha pelo link | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-regras` Senha curta e diferente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-link-sem-token` Link sem token, usado ou vencido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-token-sai-url` Token sai da barra e recarregar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-salva-sem-entrar` Senha salva mas login recusado | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `sen-logado-abre-link` Abrir o link estando logado com outra conta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-duas-abas` Mesmo link em duas abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sen-whatsapp` Do pedido ao link no WhatsApp | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `sen-visual` Telas de senha no celular | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-sem-login` Página privada sem login | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-publicas` Rotas públicas abrem sem login | não depende de massa |  |  |
| `ses-social-estatico` Protótipo do Social exige login | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-ponto-no-caminho` Caminho com ponto passa como arquivo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-token-expira` Token de 1 hora vence com refresh | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-cookie-estragado` Cookie de token estragado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-sair` Sair | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-trocar-loja` Trocar de loja | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `ses-duas-abas` Sair numa aba com outra aberta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-loja-outra-aba` Trocar de loja com outra aba aberta | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `ses-integracao` Renovação do token no servidor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ses-erro-page` Página de erro do login | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-abrir` Abrir a Ajuda no assistente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-abrir-chamado` Abrir chamado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-texto-curto` Texto com menos de 5 letras | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-anexos` Prints no chamado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-erro-envio` Envio do chamado falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-responder` Responder um chamado e "Não resolveu" | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-resolvidos` Abas abertos e resolvidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-chat-vivo` Resposta da Zippy chega com a tela aberta | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aju-cobranca` Chamado com cobrança pendente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-permissao` Chamado de outra loja | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `aju-integracao` Assistente fora do ar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aju-visual` Ajuda no padrão de Configurações | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pub-termos` Termos de Uso | não depende de massa |  |  |
| `pub-privacidade` Política de privacidade | não depende de massa |  |  |
| `pub-regra` Marca e dona corretas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pub-limite` Âncora e texto longo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pub-erro` Endereço errado | não depende de massa |  |  |
| `pub-permissao` Logado ou não, igual | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pub-estado` Voltar do navegador | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pub-concorrencia` Termos abertos enquanto entra | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pub-integracao` Links dos termos fora do painel | não depende de massa |  |  |
| `pub-visual` Leitura no celular e tema | Forno da Serra Pizzaria (Santa Mônica) |  |  |

## caixa

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `abrir-com-troco` Abrir com troco digitado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-sugestao-do-ultimo` Abrir aceitando o troco sugerido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-com-atalhos` Abrir usando o botão de valor pronto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-acima-do-deixado` Abrir com mais do que ficou exige "peguei do cofre" | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-abaixo-do-deixado` Abrir com menos do que ficou não pede cofre | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-loja-fechada` Loja fechada trava a abertura | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-pendente-de-ontem` Fechamento antigo sem aprovação trava o caixa de hoje | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-fundo-zero` Abrir com gaveta vazia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-fundo-invalido` Letras e sinal de menos no fundo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-fundo-formatos` Milhar, centavo e valor enorme | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `abrir-falha-servidor` Servidor recusa ou internet cai ao abrir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-clique-duplo` Clique duplo e Enter repetido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-falha-na-carga` Falha ao carregar o dia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-sem-permissao` Operador sem permissão de lançar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-sem-modulo` Módulo desligado, sem loja ou sem papel | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `abrir-recarregar` Recarregar antes e depois de abrir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-virada-do-dia` Depois da meia-noite o dia continua o da operação | Adega Esquina 24 (Lagoinha) | passo do dono (ver o caminho) |  |
| `abrir-duas-abas` Abrir em duas abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-pedidos-esperando` Lista "Já chegaram" na abertura | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-visual` Abertura em notebook, celular e teclado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-dinheiro-troco` Venda no dinheiro com troco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-pix-debito-credito` Venda em Pix, Débito e Crédito | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-teclado` Venda só no teclado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-retirada-paga` Retirada já paga vai para o quadro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-retirada-paga-depois` Retirada para pagar depois | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-entrega-paga` Entrega já paga criada no Caixa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-entrega-cobrar-na-porta` Entrega com cobrança na porta e troco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-troco-menor-que-total` Troco para menor que o total na entrega | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-com-opcoes` Produto com opções obrigatórias | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-opcoes-sem-grupos` Produto com opção obrigatória que a tela não mostra | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-dividida` Venda nova dividida em duas formas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-dividida-regras` Regras da divisão | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-entrega-total-diferente` Total do servidor diferente do cupom | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-valor-curto` Recebido menor que o total | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-quantidades-e-limites` Carrinho vazio, zerar item e muitas linhas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-busca` Busca com acento e sem resultado | Açaí do Parque (Tibery) |  |  |
| `venda-cardapio-vazio` Loja sem cardápio ou leitura falhando | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-entrega-campos` Entrega sem dados ou fora da área | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-falha-e-repetir` Rede cai ao finalizar e tenta de novo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-dividida-falha-no-meio` Falha depois de criar o pedido na venda dividida | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-entrega-falha-pagamento` Entrega criada mas pagamento recusado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-clique-duplo` Clique duplo e Enter segurado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-sem-lancar` Sem permissão de lançar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-caixa-atrasado` Venda nova bloqueada com expediente vencido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-recarregar` Cupom sobrevive a recarregar e trocar de tela | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `venda-cupom-de-ontem` Cupom esquecido do dia anterior | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-preco-muda` Produto muda ou é pausado com a tela aberta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-vira-pedido` Venda de balcão em Pedidos e Financeiro | Pão da Praça Padaria e Café (Martins) |  |  |
| `venda-impressao` Comanda sai na impressora | Forno da Serra Pizzaria (Santa Mônica) | impressora com o agente |  |
| `venda-pix-conta` Loja sem maquininha cadastrada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `venda-visual` Balcão em 14", celular e Modo Comando | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-concluido-cada-forma` Receber pedido concluído a receber | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-antes-de-entregar` Receber agora e continuar na fila | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-e-entregar` Receber e entregar num clique | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `so-marcar-entregue` Entregar sem receber | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-parcial` Receber só uma parte | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-sem-forma` Pedido sem forma exige escolha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-quem-nao-cobra` Pago online, iFood e com motoboy não se cobram | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `receber-filtros-de-hoje` Listas A entregar, A receber, Finalizado e Verificar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-centavos` Centavos e parcial de 0,01 | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-vazio-e-muitos` Sem pendências e mais de 200 pedidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-outro-ja-recebeu` Pedido recebido em outra tela | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-cancelado-no-meio` Pedido cancelado com o cupom aberto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-falha` Servidor cai ao receber | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-ok-entrega-falha` Recebe mas não marca entregue | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrega-ok-receber-falha` Entrega mas o pagamento falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-permissao` Sem lançar não recebe nem entrega | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-recarregar` Recarregar com pedido selecionado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-de-ontem` Pedido em aberto de ontem recebido hoje | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `receber-pix-online-chega` Pix online confirma com a tela aberta | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `receber-nota-e-mapa` Detalhe do pedido com endereço e mapa | Empório Vila Nova (recém-criada, implantação) |  |  |
| `receber-visual` Cartões de pedido e cupom | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sangria` Sangria para o cofre | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `suprimento` Suprimento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pagar-avulso` Pagamento em dinheiro vira despesa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `devolucao` Devolução a cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quitar-diaria` Pagar diária que já está a pagar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quitar-compra` Compra se paga inteira | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `mais-que-a-gaveta` Retirar mais do que há | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `movimento-zero-e-texto` Zero, vazio, negativo e centavo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `motivos-da-loja` Motivos personalizados | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-saldo-oculto` Operador sem ver saldo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-links-por-papel` Links que o operador alcança | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-sem-permissao` Sem lançar não abre a janela | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-bloqueio-atraso` Movimentos travados com caixa atrasado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-recarregar` Cancelar a janela e recarregar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-falha` Falha ao registrar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-resposta-perdida` Servidor grava mas a releitura falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-concorrencia` Duas telas tiram o mesmo dinheiro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-financeiro` Pagamento refletido em Compras e Equipe | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-visual` Janela de movimento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-rota` Montar e enviar rota | Forno da Serra Pizzaria (Santa Mônica) | celular com o app ZippyBoy |  |
| `ordenar-rota` Subir, descer e tirar parada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acompanhar-na-rua` Coluna Na rua | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acerto-dinheiro-exato` Acerto que bate | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acerto-com-diferenca` Acerto com falta ou sobra | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acerto-parcial` Deixar pedido fora do lote | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acerto-cartao-conferir` Cartão precisa de conferência | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acerto-sem-forma` Pedido sem forma no acerto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acerto-so-digital` Só Pix e iFood | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `rota-regras` O que não entra na rota | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acerto-valor-limite` Vazio, zero e texto no acerto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `motoboys-vazio` Sem motoboy e nada para acertar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acerto-desatualizado` Já acertado em outra tela | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-concorrencia` Outro atribui o pedido antes | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acerto-falha` Falha ao confirmar acerto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-falha` Falha ao enviar rota | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `motoboys-sem-conexao` Tempo real cai | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `motoboys-sem-atribuir` Sem permissão de atribuir | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `acerto-sem-lancar` Sem lançar não confirma acerto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acerto-recarregar` Montagem lembrada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chegada-do-motoboy` Motoboy voltou à loja | Forno da Serra Pizzaria (Santa Mônica) | provedor fiscal de homologação |  |
| `entrega-ifood-rota` Pedido do iFood na rota própria | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `motoboys-visual` Três colunas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-resumo` Aba Vendas bate com o dia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `selecionar-lancamento` Abrir um lançamento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-filtros` Filtros por tipo e forma | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `saldo-corrente` Saldo corrente só em dinheiro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `corrigir-forma-da-linha` Trocar a forma de um recebimento errado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `desfazer-lancamento` Desfazer um recebimento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `correcao-do-operador` Operador pede e gerente decide | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `corrigir-fundo` Errou o fundo na abertura | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-vazio` Dia sem lançamentos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-muitas` Fita grande | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-saldo-oculto` Operador sem saldo na aba Vendas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-sozinha-atualiza` Venda feita em outra tela | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-recarregar` Aba lembrada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-falha` Detalhe do pedido não carrega | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vendas-integracoes` Online e iFood não contam na gaveta | Forno da Serra Pizzaria (Santa Mônica) | maquininha | precisa do merchant iFood na loja (ver revezamento) |
| `vendas-visual` Lista por hora | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `fechar-batendo` Fechamento que bate | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `contagem-as-cegas` Esperado só depois de contar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `recontagem` Recontar depois de ver o esperado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `diferenca-exige-motivo` Falta ou sobra pede motivo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `digital-vazio-nao-e-zero` Cada forma digitada ou "Não houve" | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vai-para-o-gerente` Operador fora da tolerância | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `divergencia-digital-envia` Maquininha diferente vai ao gerente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `troco-e-cofre` Quanto fica e quanto vai ao cofre | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gaveta-vazia` Contado zero pede confirmação | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `contagem-limites` Quantidade enorme, letras e moedas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pendencias-antes-de-fechar` Aviso de acerto e pedidos sem pagamento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `em-aberto-vai-para-amanha` Pedidos em aberto citados na revisão | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `esperado-mudou` Venda nova durante a conferência | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `contagem-desatualizada` Duas contagens ao mesmo tempo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `fechar-duas-abas` Fechar já fechado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `fechar-falha` Rede cai ao ver resultado ou fechar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `fechar-rascunho` Sair e voltar no meio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rascunho-apos-venda` Voltar, vender e retomar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `regularizar-atrasado` Regularizar caixa de expediente anterior | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prorrogar-expediente` Prorrogar antes de vencer | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prorrogar-limites` Data passada e justificativa curta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aviso-fim-expediente` Aviso 60 min antes do fim | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `fechar-sem-lancar` Quem não pode lançar não fecha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `regularizar-sem-permissao` Ações do atraso por papel | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `fechar-maquininha-online` Online e iFood fora da conferência | Forno da Serra Pizzaria (Santa Mônica) | maquininha | precisa do merchant iFood na loja (ver revezamento) |
| `fechar-maquininha-fisica` Conferir com o relatório da maquininha | Forno da Serra Pizzaria (Santa Mônica) | maquininha |  |
| `fechar-visual` Três passos e recibo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aprovar` Gerente aprova o envio | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aprovar-com-correcao` Gerente reconta e corrige | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `devolver` Devolver ao operador | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aviso-de-aprovacao` Gerente avisado em qualquer tela | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `resumo-do-expediente` Resumo depois de fechar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `resumo-rever-e-som` Animação, som e Ver de novo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-turno` Abrir o 2º turno | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `desfazer-fechamento` Desfazer o fechamento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `desfazer-permissao` Operador não desfaz com diferença ou aprovado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-turno-esperando-gerente` Turno travado até aprovar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aprovar-pela-tela-abrir-de-novo` Aprovar dentro de "Abrir de novo" | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aprovar-na-abertura-com-falha` Aprovar pelo bloqueio da abertura com erro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `decidir-duas-vezes` Dois gerentes decidem | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aprovacao-falha` Falha ao aprovar ou devolver | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ajustar-contado` Ajuste sem apagar o original | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-do-mes` Histórico no Financeiro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-permissao` Operador não vê histórico | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `outra-loja` Dados de outra loja não vazam | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `historico-antigo` Fechamento sem conferência digital | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ajuste-limites` Ajuste sem motivo, zero ou igual | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `recarregar-resumo` Voltar no mesmo dia e no seguinte | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `financeiro-reflete` Quebra e sobra no Financeiro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aprovacao-visual` Tela de aprovação | Forno da Serra Pizzaria (Santa Mônica) |  |  |

## cardapio

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `entrar-carrega` Abrir o Cardápio com produtos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-sem-loja` Sem loja selecionada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-modulo-desligado` Módulo Cardápio desligado na loja | Empório Vila Nova (recém-criada, implantação) |  | loja sem o módulo |
| `entrar-sem-visualizar` Papel sem permissão de ver o Cardápio | Empório Vila Nova (recém-criada, implantação) |  | loja sem o módulo |
| `entrar-so-leitura` Papel que só vê (sem criar/editar) | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-erro-carga` Servidor falha ao carregar o cardápio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-troca-loja` Trocar de loja com a tela aberta | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `entrar-outra-loja-url` Dado de outra loja não aparece | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `entrar-recarregar` Recarregar com filtro e categoria escolhidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-lento` Resposta lenta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-visual-notebook` Tela em notebook 14" a 90% e no celular | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-dois-gerentes` Outro gerente muda o cardápio com a tela aberta | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `entrar-cardapio-web-botao` Botão Cardápio web | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `cat-criar` Criar categoria | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-editar` Editar categoria | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-pausar` Pausar categoria tira do cardápio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-nome-vazio` Categoria sem nome | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-nome-longo-emoji` Nome longo, acento e emoji | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-nome-repetido` Duas categorias com o mesmo nome | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-excluir-vazia` Excluir categoria vazia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-excluir-com-produtos` Excluir categoria que tem produtos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-sem-excluir` Papel sem permissão de excluir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-erro-salvar` Servidor recusa salvar categoria | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-duplo-clique` Clique duplo em Salvar categoria | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-recarregar-modal` Recarregar com o modal de categoria aberto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-excluir-concorrente` Categoria excluída por outro gerente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cat-ordem-web` Categoria nova aparece no cardápio web e no WhatsApp | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `cat-visual-trilho` Trilho com 20 categorias | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-criar` Cadastrar produto completo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-criar-cadastrar-outro` Cadastrar outro em seguida | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-novo-na-categoria` Novo produto já vem na categoria aberta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-sem-categoria` Novo produto sem nenhuma categoria | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-editar` Editar preço do produto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-falta-nome-preco` Faltando nome ou preço | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-preco-zero` Preço zero, centavo e enorme | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-preco-letras` Preço com letras ou só vírgula | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-preco-antigo` Preço antigo menor que o atual | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-nome-repetido` Nome igual a produto existente | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `prod-foto-upload` Enviar foto do produto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-foto-invalida` Arquivo que não é imagem e foto enorme | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-foto-link` Colar link de imagem | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-pausado` Salvar produto pausado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-oculto-web` Produto fora do cardápio web | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-completo` % completo do cadastro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-previa` Prévia web, WhatsApp e comanda | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-equipe` Aba Para a equipe (apelidos, tempo, instruções) | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-equipe-falha` Produto salva mas a parte da equipe falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-erro-salvar` Servidor recusa o produto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-sessao-expira` Sessão expira no meio do cadastro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-duplo-clique` Clique duplo em Salvar produto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-fechar-sem-salvar` Fechar o formulário com dados digitados | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-editar-concorrente` Dois gerentes editam o mesmo produto | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `prod-excluido-concorrente` Produto excluído por outro com o painel aberto | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `prod-excluir` Excluir produto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-excluir-com-pedidos` Excluir produto que já tem pedidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-clube-eco-selo` Clube, selo eco e selo de desconto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-visual-chips` Formulário sem chips em fileira | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `prod-ifood-novo-igual` Nome igual a item do iFood liga ao salvar | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ad-criar` Criar adicional | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-gratis` Adicional grátis e preço vazio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-ligar-produtos` Escolher em quais produtos o adicional aparece | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-todos-nenhum` Todos / Nenhum no seletor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-falha-meio` Falha no meio de ligar a vários produtos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-excluir-usado` Excluir adicional usado em produtos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-pausado` Adicional pausado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-permissao` Sem permissão de gerenciar adicionais | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-recarregar` Recarregar com seletor aberto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-concorrencia` Outro gerente editou o produto enquanto ligo o adicional | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ad-busca-200` Seletor com 200 produtos e busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `moto-marcar` Marcar produto para atenção do motoboy | Forno da Serra Pizzaria (Santa Mônica) | celular com o app ZippyBoy |  |
| `moto-erro` Falha ao carregar a atenção do motoboy | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `moto-permissao` Atenção do motoboy pede Cardapio:editar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-visual` Cartões de adicionais | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ad-integracao-web` Adicional cobrado certo no pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-marcar` Marcar "acabou" e voltar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-canais` Produto que acabou some dos canais | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `acabou-ifood` Produto que acabou e está ligado ao iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `acabou-filtros` Filtros À venda, Acabou e Sem foto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-pausado` Pausado não conta como "acabou" | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pausar-voltar` Pausar e voltar ao cardápio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-busy` Tocar em dois cartões ao mesmo tempo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-erro` Falha ao marcar acabou | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-permissao` Atendente sem permissão de editar marca acabou? | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-amanha` "Acabou" de ontem continua hoje | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acabou-concorrente` Duas abas marcam acabou/à venda | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `busca` Busca sem acento, por descrição e vazia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `visao-lista` Grade e lista | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-banner` Itens do iFood sem vínculo | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-vincular-existente` Vincular item do iFood a produto existente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-criar-do-item` Criar produto a partir do item do iFood | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-preco-diferente` Preço diferente do iFood | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-ja-usado` Item já ligado a outro produto | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-nome-existe` Criar do iFood com nome que já existe | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-desvincular` Desvincular item no produto | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-parecido` Nome parecido sugere itens | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-desligado` Loja sem iFood | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-busca-pagina` Lista do iFood: busca e páginas | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-vazio` Tudo vinculado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-erro-lista` Falha ao listar itens do iFood | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-permissao` Sem permissão: só ver a lista | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-novo-item-chega` Item novo chega do iFood com a tela aberta | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-visual` Modal-modelo do iFood | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `cat-loja-abrir` Catálogo: produtos da loja | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-url-invalida` URL com aba ou produto inválidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-sem-financeiro` Catálogo sem módulo Financeiro | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `cat-operador` Operador de caixa não vê o Catálogo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-sem-lancar` Gerente sem permissão de lançar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-novo-zero` Criar produto do zero no catálogo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-novo-validacoes` Validações do produto novo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-importar-global` Importar do catálogo global | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-kit` Importar kit sem repetir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-estoque-nao-muda` Importar não mexe no estoque | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-finalidade` Mudar finalidade do produto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-depara-compra` De-para de compra: exceções | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-depara-desfazer` Desfazer vínculo e sugerir ao Zippy | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-depara-venda` De-para de venda | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-depara-mes` De-para em mês passado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-erro` Falha ao carregar o catálogo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-concorrencia` Mesmo nome de cupom vinculado em duas abas | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cat-integracao-compra` Compra conferida usa o de-para | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-visual` Catálogo: abas, chips e escuro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cat-fichas` Fichas técnicas em leitura | Adega Esquina 24 (Lagoinha) |  |  |
| `cur-so-zippy` Curadoria só para a Zippy | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cur-aprovar` Aprovar caso globalmente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-motivo-obrigatorio` Motivo obrigatório fora dos critérios e ao rejeitar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-corrigir` Corrigir vínculo exige produto global | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-lote` Decisão em lote | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-desfazer` Desfazer e reabrir | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-erro` Falha ao abrir ou decidir | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-concorrencia` Dois curadores no mesmo caso | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-integracao-lojas` Aprovação vale para outras lojas | Forno da Serra Pizzaria (Santa Mônica) | provedor fiscal de homologação |  |
| `cur-fila` Fila ordenada por prioridade | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cur-visual` Curadoria na moldura de Configurações | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `entrar-aviso-categoria` Ponto de aviso na categoria com produto que acabou | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrar-vazio` Loja nova sem nada no cardápio | Empório Vila Nova (recém-criada, implantação) |  |  |
| `prod-permissao-excluir` Excluir produto sem permissão de excluir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-pedido-chega` Pedido do iFood chega com o produto ligado | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |

## chats

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `abrir-central` Abrir a tela de Chats | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `doca-troca-familia` Trocar entre Clientes e Motoboys | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `link-conversa` Abrir pelo link ?conversa= | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `uma-familia-so` Loja sem módulo Delivery | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `nada-de-outras-familias` Nada de Comercial, Suporte ou Assistente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `link-conversa-inexistente` Link com id que não existe | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sem-conexao-ao-abrir` Abrir sem acesso à API | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sessao-expirada` Sessão expirada na central | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sem-acesso-nenhum` Conta sem WhatsApp e sem Delivery | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `so-whatsapp` Só WhatsApp:visualizar | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `so-delivery` Só Delivery e link de cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `outra-loja-pela-url` Conversa de outra loja pela URL | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `link-loja-sem-vinculo` ?loja= de loja que não é minha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `lembrar-conversa` Voltar na conversa lembrada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `trocar-de-loja` Trocar de loja com rascunho | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `duas-abas` Central aberta em duas abas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `tempo-real-reconecta` Queda e volta da conexão ao vivo | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `visual-notebook-celular` Moldura em notebook e celular | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `tema-claro-escuro` Tema claro e escuro | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `paleta-ctrl-k` Paleta Ctrl K | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modo-comando-troca` Chat no Modo Comando e de volta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `esperando-voce` Cliente escreveu e aparece em "Esperando você" | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `anel-de-tempo` Cores do anel por espera | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ordem-dos-grupos` Ordem dos grupos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `proxima-da-fila` Ir para a próxima (Alt ↓) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `busca-nome-telefone` Buscar por nome, telefone ou mensagem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `busca-sem-resultado` Busca sem resultado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `filtro-periodo` Filtro por data | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `novo-cliente` Criar cliente novo pela fila | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `novo-cliente-validacao` Validação do novo cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `novo-cliente-telefone-repetido` Telefone que já existe, sem o 9º dígito e com +55 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `novo-cliente-duplo-clique` Duplo clique em Criar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `novo-cliente-sem-permissao` Sem enviar_mensagem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nome-estranho` Sem nome, emoji, nome enorme, número internacional | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `lista-longa` Mais de 150 conversas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `contador-e-titulo-da-aba` Título da aba, contador e som | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `som-desligar` Desligar o som | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nao-lidas-e-novas` Divisor "Novas" ao abrir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rascunho-na-fila` Rascunho e carrinho aparecem na fila | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `duas-pessoas-contador` Conversa do colega não conta como minha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mensagem-nova-reordena` Fila reordena ao vivo sem roubar o foco | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `numero-desconhecido` Primeira mensagem de número nunca visto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `fila-so-visualizar` Só visualizar lê tudo e não escreve | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `fila-carregando-vazia` Fila carregando e loja sem conversa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `assumir-do-robo` Assumir do robô e responder | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `enviar-enter` Enter envia, Shift+Enter quebra linha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `texto-longo-emoji` Texto enorme, emoji, link e HTML | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `receber-midias` Áudio, foto, vídeo, arquivo, figurinha, local e contato | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `midia-indisponivel` Mídia que não baixa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `midia-protegida` Mídia de cliente não abre sem login | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `enviar-arquivo-foto` Enviar foto e PDF pelo menu +, colando e arrastando | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `arquivo-grande` Arquivo grande, vazio ou de tipo estranho | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `gravar-audio` Gravar, ouvir, descartar e enviar áudio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `microfone-negado` Microfone bloqueado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `falha-e-reenvio` Falha de envio e Tentar de novo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `responder-citando` Responder citando e cancelar a citação | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `reagir-copiar` Reagir com 👍 e copiar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `janela-aberta-relogio` Tempo restante da janela de 24 h | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `janela-vencida` Janela de 24 h vencida | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `janela-vence-na-tela` Janela vence com a tela aberta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nunca-escreveu` Cliente que nunca escreveu | Empório Vila Nova (recém-criada, implantação) |  |  |
| `enviar-modelo` Enviar modelo aprovado com variáveis | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `modelo-sem-aprovados` Sem modelo aprovado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-reprovado` Modelo que deixou de ser aprovado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `whatsapp-desconectado` WhatsApp desconectado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `motivo-com-desconto` Motivo de bloqueio que não é desconexão | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `respostas-rapidas` Resposta rápida com "/" e variáveis | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `resposta-rapida-sem-dado` Variável sem valor | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `resposta-rapida-nova` Resposta criada em Configurações aparece no chat | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `virar-pedido` "Virar pedido" a partir da mensagem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `virar-pedido-ambiguo` Ambíguo, pausado, quantidade absurda e item inexistente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `virar-pedido-sem-produto` Só aparece com produto certo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `usar-endereco` "Usar endereço" da mensagem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `endereco-aproximado` Endereço que o mapa não acha direito | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `usar-localizacao` Localização compartilhada como endereço | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `buscar-na-conversa` Buscar na conversa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `carregar-antigas` Histórico com centenas de mensagens | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `quem-falou` Destacar quem falou | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `editar-nome` Editar nome e copiar telefone no cabeçalho | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `outra-pessoa-atendendo` Conversa de outro atendente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `dois-assumem` Duas pessoas assumem ao mesmo tempo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rascunho-sobrevive` Rascunho não é apagado por atualização | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mensagens-erro-carregar` Falha ao carregar mensagens | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `recarregar-conversa` Recarregar no meio do atendimento | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sem-permissao-assumir` Sem assumir, devolver e encerrar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `proximos-passos-layout` Próximos passos acima do campo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `teclado-acessibilidade` Só pelo teclado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `criar-entrega` Pedido de entrega pagando na entrega | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `criar-retirada` Pedido de retirada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `criar-e-cobrar` Criar e cobrar Pix | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `opcoes-grupo-obrigatorio` Grupo obrigatório, mínimo e máximo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `editar-linha` Editar linha, quantidade, observação e limpar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-busca` Busca e categorias | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `produto-pausado` Produto pausado antes e durante a montagem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cardapio-vazio-erro` Cardápio falha ou está vazio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sem-endereco` Sem endereço ou sem ponto no mapa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `novo-endereco` Incluir endereço na hora do pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `fora-da-area` Fora da área e loja fechada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sem-area-ou-pino` Loja sem área de entrega ou sem localização | Empório Vila Nova (recém-criada, implantação) |  |  |
| `falta-modalidade-pagamento` Obrigar saída e momento do pagamento | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `troco` Troco vazio, inválido, pequeno e enorme | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `troco-some-na-retirada` Troco só na entrega paga na entrega | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `observacao-limite` Observação longa com emoji | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `taxa-do-servidor` Taxa calculada pelo servidor | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `duplo-clique-criar` Duplo clique e reenvio após falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `erro-do-servidor` Servidor recusa o pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `campo-ocupado` Confirmação não sobrescreve o que eu digitava | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pagar-agora-janela-fechada` Janela fechada não permite cobrar agora | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `editar-pedido` Alterar um pedido pelo Histórico | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `editar-pago-online` Editar pedido já pago online | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `editar-enquanto-muda` Pedido muda enquanto edito | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `carrinho-persiste` Carrinho persiste por conversa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `carrinho-antigo` Carrinho antigo com preço mudado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `permissao-pedido` Conta sem permissão de criar ou editar pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pedido-visual` Comanda longa em coluna estreita | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-do-pedido` Cobrar Pix de um pedido pelo menu + | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `pix-avulso` Cobrança avulsa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-validades` Validades de 15, 30, 60 min e 24 h | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-valor-limite` Zero, centavo, acima do saldo e enorme | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-parcial` Pagar parte e cobrar o resto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta Meta |  |
| `pix-pedido-cancelado` Pedido cancelado não pode ser cobrado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-pedido-ja-recebido` Pedido já recebido em dinheiro no Caixa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-aberto-bloqueia` Pedido com cobrança aberta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-baixa-automatica` Pagamento cai e atualiza tudo sozinho | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, conta de pagamento de teste (MP/InfinitePay) |  |
| `link-infinitepay` Link de pagamento InfinitePay | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `provedor-recusa` Provedor recusa a cobrança | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `falha-no-envio` Criada mas não saiu no WhatsApp | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `duplo-clique-cobrar` Duplo clique em Enviar cobrança | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `acoes-do-cartao` Reenviar, copiar link e código | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cancelar-cobranca` Cancelar cobrança aberta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `reemitir-vencida` Pix vencido e nova cobrança | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `devolver-valor` Devolver um Pix pago | Kaigan Sushi (Morada da Colina) |  |  |
| `devolver-sem-permissao` Quem não pode devolver nem pedir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cobrar-sem-permissao` Menu + sem permissão de cobrar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cobrar-pelo-agora-sem-janela` "Cobrar Pix" em Agora com robô ou janela fechada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `criar-e-cobrar-trocando` Trocar de conversa logo após "Criar e cobrar" | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `paga-enquanto-cancelo` Cliente paga no momento do cancelamento | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta de pagamento de teste (MP/InfinitePay) |  |
| `cobranca-recarregar` Recarregar durante a cobrança | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `gaveta-pix-visual` Gaveta de cobrança em coluna estreita | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agora-pedido-vivo` Aba Agora com o pedido da conversa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `varios-abertos` Mais de um pedido aberto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `marcar-pronto` Marcar pronto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pronto-404` Um 404 não pode esconder o botão para os outros | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ifood-acoes` Pedido iFood na conversa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  | precisa do merchant iFood na loja (ver revezamento) |
| `mapa-na-rua` Pedido na rua com mapa e previsão | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `enviar-previsao` Passo "Enviar previsão" | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `previsao-duplo-clique` Duplo clique em "Enviar previsão" | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `despachar-um` Despachar o pedido da conversa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular com o app ZippyBoy, provedor fiscal de homologação |  |
| `despachar-rota` Rota com vários pedidos e ordem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `travas-do-despacho` Rota vazia, sem motoboy e motoboy impedido | Kaigan Sushi (Morada da Colina) |  | Japonês tem Social com 0 crédito; Açaí não tem Social |
| `conferencias` Alertas que não travam | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `quatro-rotas` Até 4 rotas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sem-motoboy-sem-app` Todos offline ou loja sem app | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `loja-sem-ponto` Loja ou pedido sem coordenada | Empório Vila Nova (recém-criada, implantação) |  |  |
| `mapbox-fora` Mapbox fora do ar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `despacho-falha` Servidor recusa o despacho | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `despacho-duplo` Duplo clique em Despachar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `despacho-conflito` Outro despacha enquanto monto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `auto-atribuicao` Loja com atribuição automática | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `recusa-do-motoboy` Motoboy recusa a oferta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular com o app ZippyBoy |  |
| `aviso-aos-clientes` Avisar os clientes da rota | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `marcar-entregue` Marcar entregue e tirar da fila | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `travado-na-fila` Pedido travado pela loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `entrega-sem-permissao` Sem atribuir_motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `entrega-recarregar` Rascunho da rota persiste | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrega-visual` Mapa e colunas da Entrega | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `historico` Histórico: comprovante, caminho e prateleira | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `historico-vazio` Cliente sem pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `repetir-pedido` Repetir pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cancelar-pedido` Cancelar pedido com motivo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cancelar-pago` Cancelar pedido já pago | Kaigan Sushi (Morada da Colina) |  |  |
| `reabrir-reimprimir` Reabrir encerrado e reimprimir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | impressora com o agente |  |
| `status-encerrado-auto` Encerrado sem entrega | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-dados` Aba Cliente com números | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `enderecos-crud` Incluir, editar, principal e excluir endereço | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `trocar-endereco-pedido` Trocar endereço do pedido aberto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `trocar-endereco-pago` Troca que muda taxa em pedido pago | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `trocar-endereco-bloqueios` Fora da área, já saiu e retirada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `permissao-cliente` Mexer no cadastro sem permissão de Clientes | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `falar-com-motoboy` Conversa 1 a 1 com motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular com o app ZippyBoy |  |
| `grupo` Grupo da loja com menção | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `atalhos` Atalhos de um toque | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `atalho-duplo-clique` Duplo clique em atalho | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `anexo-validacao` Tipo, tamanho e duração do anexo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `foto-com-legenda` Foto com legenda e descartar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `citar-reagir-copiar` Responder, reagir, tirar reação e copiar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `buscar` Buscar na conversa do motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `grupos-da-fila` Na rua, voltando, na loja, fora do turno | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `fila-atualiza` Estado do motoboy muda ao vivo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `na-rua-agora` Entrega atual e próximas paradas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `mandar-pedido` Mandar pedido ao motoboy aberto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `mandar-bloqueios` Offline, sem crédito ou sem motoboy aberto | Kaigan Sushi (Morada da Colina) |  | Japonês tem Social com 0 crédito; Açaí não tem Social |
| `mandar-concorrente` Mesmo pedido para dois motoboys | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `mandar-sem-permissao` Sem atribuir_motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `vinculo-aceitar-recusar` Aceitar e recusar solicitação | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular com o app ZippyBoy |  |
| `convidar` Convidar motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `desvincular` Encerrar vínculo com motivo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `desvincular-com-entrega` Desvincular quem está com entrega | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `creditos-e-limite` Créditos do turno e vínculos no limite | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `situacao-da-loja` Loja em implantação ou teste | Empório Vila Nova (recém-criada, implantação) |  |  |
| `vinculos-permissao` Sem gestao_motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `vinculo-erro` Falha ao carregar vínculos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rascunho-motoboy` Rascunho por motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `motoboy-ao-lado` Falar com o motoboy de dentro da conversa do cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `motoboys-visual` Foto ausente e nomes longos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `devolver-robo` Devolver ao robô | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `encerrar-conversa` Encerrar com confirmação no botão | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `encerrar-e-proxima` Cliente agradeceu: encerrar e ir para a próxima | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `agradeceu-com-pendencia` Agradeceu mas há pedido ou Pix | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `retomar` Retomar atendimento | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-volta` Cliente escreve numa encerrada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `passar` Passar para outra pessoa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `passar-sem-ninguem` Loja sem outro atendente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `passar-erro` Falha ao passar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `arquivar` Arquivar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `arquivar-volta` Arquivada e o cliente escreve de novo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nova-conversa` Nova conversa do mesmo cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `encerrar-erro` Falha ao encerrar ou devolver | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `encerrar-sem-permissao` Sem encerrar, reabrir e arquivar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `encerrar-enquanto-outro` Colega encerra enquanto digito | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `encerrar-visual` Barras de estado do rodapé | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |

## cliente-final

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `publicar-nome` publicar nome | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-ligar` publicar ligar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-desligar` publicar desligar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-retirada` publicar retirada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-sem-online` publicar sem online | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-nome-vazio` publicar nome vazio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-nome-80` publicar nome 80 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-falha` publicar falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-delivery-falha` publicar delivery falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-sem-login` publicar sem login | Pão da Praça Padaria e Café (Martins) | passo do dono (ver o caminho) | loja sem o módulo |
| `publicar-reload` publicar reload | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-troca-loja` publicar troca loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-catalogo` publicar catalogo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `publicar-mobile` publicar mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `catalogo-aberto` catalogo aberto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-buscar` catalogo buscar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-categorias` catalogo categorias | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-ofertas` catalogo ofertas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-favoritos` catalogo favoritos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `produto-adicionais` produto adicionais | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `produto-obrigatorio` produto obrigatorio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `produto-max-adicionais` produto max adicionais | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `produto-mesma-linha` produto mesma linha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `produto-modalidade` produto modalidade | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `sacola-loja-fechada` sacola loja fechada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `sacola-quantidade` sacola quantidade | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sacola-limpar` sacola limpar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sacola-max100` sacola max100 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sacola-obs300` sacola obs300 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-vazio` catalogo vazio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-rede` catalogo rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `sacola-preco-alterado` sacola preco alterado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `catalogo-id-invalido` catalogo id invalido | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `sacola-reload` sacola reload | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `sacola-expira` sacola expira | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `sacola-produto-removido` sacola produto removido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `sacola-cotacao-adicional` sacola cotacao adicional | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `catalogo-mobile` catalogo mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-whatsapp` cliente whatsapp | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `cliente-link-qr` cliente link qr | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp, celular para ler QR |  |
| `cliente-telefone-ddi` cliente telefone ddi | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-telefone-invalido` cliente telefone invalido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-nome` cliente nome | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-sessao-expirada` cliente sessao expirada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta de pagamento de teste (MP/InfinitePay) |  |
| `cliente-429` cliente 429 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `cliente-sem-token` cliente sem token | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-outra-conta` cliente outra conta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `cliente-reabrir` cliente reabrir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cliente-logout` cliente logout | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `cliente-troca-sessao` cliente troca sessao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `cliente-whatsapp-real` cliente whatsapp real | Cantina Nonna Lúcia — Centro | celular de teste no WhatsApp, conta de pagamento de teste (MP/InfinitePay) | com a Cantina — Santa Mônica como a segunda loja |
| `cliente-entrada` cliente entrada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-escolher` endereco escolher | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-novo` endereco novo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-cep` endereco cep | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-gps` endereco gps | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `endereco-pin` endereco pin | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-exato` endereco exato | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-sem-ponto` endereco sem ponto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-retirada` endereco retirada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-fora-raio` endereco fora raio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `cotacao-minimo` cotacao minimo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `cotacao-frete-gratis` cotacao frete gratis | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cotacao-pausada` cotacao pausada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `endereco-cep-uf` endereco cep uf | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-obs500` endereco obs500 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-gps-negado` endereco gps negado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cotacao-rede` cotacao rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-sessao-recusa` endereco sessao recusa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `endereco-cancelar-edicao` endereco cancelar edicao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-cep-corrida` endereco cep corrida | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-cotacao-corrida` endereco cotacao corrida | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `endereco-pedido-mapa` endereco pedido mapa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `endereco-mapa-mobile` endereco mapa mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pedido-presencial-pix` pedido presencial pix | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-presencial-cartao` pedido presencial cartao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-presencial-dinheiro` pedido presencial dinheiro | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-confirmar-codigo` pedido confirmar codigo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `pedido-codigo-vencido` pedido codigo vencido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `pedido-sem-link-whatsapp` pedido sem link whatsapp | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pedido-trocar-numero` pedido trocar numero | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `pedido-sacola-subtrair` pedido sacola subtrair | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-carrinho-vazio` pedido carrinho vazio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pedido-rede` pedido rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-credencial-recusada` pedido credencial recusada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-outra-loja` pedido outra loja | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `pedido-retomar` pedido retomar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pedido-pendente-expirado` pedido pendente expirado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-duplo-clique` pedido duplo clique | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pedido-idempotencia-alteracao` pedido idempotencia alteracao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-aceite-loja` pedido aceite loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pedido-erros-topo` pedido erros topo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pag-opcoes-mp` pag opcoes mp | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta de pagamento de teste (MP/InfinitePay) |  |
| `pag-opcoes-ip` pag opcoes ip | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta de pagamento de teste (MP/InfinitePay) |  |
| `pag-opcoes-mistas` pag opcoes mistas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-pix-gerar` pag pix gerar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular para ler QR |  |
| `pag-cartao` pag cartao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-link` pag link | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta de pagamento de teste (MP/InfinitePay) |  |
| `pag-link-seguro` pag link seguro | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-link-vencido` pag link vencido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-processando` pag processando | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-voltar-sacola` pag voltar sacola | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-cartao-recusado` pag cartao recusado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-pix-retry` pag pix retry | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-config-falha` pag config falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pix-publico` pix publico | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular para ler QR |  |
| `pix-copiar` pix copiar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-status-pago` pix status pago | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular para ler QR |  |
| `pix-status-finais` pix status finais | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pix-contagem` pix contagem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pix-token-invalido` pix token invalido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pix-limite-consulta` pix limite consulta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pix-sem-login-token` pix sem login token | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pix-reload-pago` pix reload pago | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pix-versao-antiga` pix versao antiga | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pag-caixa` pag caixa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pix-mobile` pix mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `historico-lista` historico lista | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `historico-retomar` historico retomar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `historico-retirada` historico retirada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `historico-entregue` historico entregue | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `historico-encerrado-auto` historico encerrado auto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `historico-cancelado-reembolso` historico cancelado reembolso | Kaigan Sushi (Morada da Colina) | passo do dono (ver o caminho) |  |
| `historico-recusado` historico recusado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `historico-sem-total` historico sem total | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `historico-sete-dias` historico sete dias | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `historico-rede` historico rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rastreio-aberto` rastreio aberto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rastreio-sem-gps` rastreio sem gps | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rastreio-final` rastreio final | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rastreio-expirado` rastreio expirado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rastreio-rede` rastreio rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rastreio-token` rastreio token | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rastreio-aba` rastreio aba | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rastreio-resposta-atrasada` rastreio resposta atrasada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rastreio-app` rastreio app | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rastreio-mobile` rastreio mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `exp-link-legado` exp link legado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `exp-painel` exp painel | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `exp-prologo` exp prologo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `exp-localizacao-global` exp localizacao global | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `exp-isolamento` exp isolamento | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `exp-oferta` exp oferta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `exp-sem-localizacao` exp sem localizacao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `exp-rede` exp rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `exp-publica` exp publica | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `exp-aba-oculta` exp aba oculta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `exp-duas-abas` exp duas abas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `exp-sem-escrita-real` exp sem escrita real | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `exp-responsiva` exp responsiva | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |

## clientes

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `lista-abrir` Abrir a lista de clientes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lista-paginas` Mais de 25 clientes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lista-vazia` Loja sem clientes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lista-sem-permissao` Sem permissão de ver clientes | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `lista-so-ver` Papel que só vê | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `lista-outra-loja` Clientes de outra loja não aparecem | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `lista-erro` Falha ao carregar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lista-recarregar` Recarregar na página 3 com busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lista-cliente-novo-chega` Cliente novo pede pelo WhatsApp com a lista aberta | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `lista-tags` Etiquetas Excluído e Teste | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lista-integracao-whatsapp` Cliente do WhatsApp entra sozinho | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `lista-visual` Lista em notebook, celular e tema escuro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-nome` Buscar por nome, telefone, e-mail ou bairro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-nada` Busca sem resultado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-acento-emoji` Busca com acento, espaços e emoji | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-telefone-formatos` Telefone com e sem 9º dígito e +55 | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-digitar-rapido` Digitar rápido e apagar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-excluidos` Mostrar excluídos com busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-erro` Internet cai durante a busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-pagina` Buscar estando na página 3 | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-permissao` Busca com papel só de ver | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-integracao` Cliente do iFood aparece na busca? | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `busca-visual` Campo de busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-feliz` Cadastrar cliente pelo telefone | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-existente` Telefone que já é cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-existente-excluido` Telefone de cliente excluído | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-telefone-invalido` Telefone inválido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-nome-vazio` Sem nome e nome longo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-ponto-aproximado` Endereço com ponto aproximado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-sem-endereco` Cadastrar sem endereço | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-cep` CEP preenche a rua | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-erro-servidor` Servidor recusa o cadastro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-erro-busca` Falha ao conferir o telefone | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-duplo` Clique duplo em Cadastrar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-dois-ao-mesmo-tempo` Duas abas cadastram o mesmo telefone | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `novo-fechar` Fechar no meio do cadastro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-permissao` Sem permissão de criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-visual` Modal Novo cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-abrir` Abrir a ficha do cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-total` Total gasto conta só compras | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-selo` Selos Novo, Volta sempre e Sumiu | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-filtro-celula` Filtrar pedidos por dia/hora e mês | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-sem-pedidos` Cliente sem pedidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-muitos-pedidos` Cliente com 200 pedidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-pedido` Abrir um pedido da ficha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-imprimir` Imprimir pedido pela ficha | Forno da Serra Pizzaria (Santa Mônica) | impressora com o agente |  |
| `ficha-erro-pedidos` Falha ao carregar pedidos ou endereços | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-recarregar` Recarregar com a ficha aberta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-pedido-novo` Cliente faz pedido com a ficha aberta | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `ficha-permissao-chat` Sem permissão de WhatsApp | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-visual` Ficha em notebook e escuro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-feliz` Editar cadastro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-validacoes` Validações da edição | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-telefone-duplicado` Trocar o telefone para o de outro cliente | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `editar-endereco` Endereços do cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-ponto` Ponto aproximado na edição | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-teste` Marcar como cliente de teste | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `editar-erro` Servidor recusa a edição | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-duplo` Clique duplo em Salvar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-concorrente` Duas pessoas editam o mesmo cliente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `editar-cancelar` Cancelar a edição | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-permissao` Sem permissão de editar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-visual` Formulário de edição | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conversa-abrir` Conversar com o cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conversa-sem-pedido` Cliente sem pedido não tem Conversar | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `conversa-erro` Conversa não encontrada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conversa-quadro` Quadro da conversa na ficha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conversa-whatsapp-real` Mensagem chega no WhatsApp do cliente | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `conversa-permissao` Sem módulo de chat | Adega Esquina 24 (Lagoinha) |  | loja sem o módulo |
| `conversa-duplo` Clique duplo em Conversar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conversa-voltar` Voltar do chat | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conversa-limite` Cliente com vários pedidos e várias conversas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conversa-visual` Botão Conversar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `excluir-feliz` Excluir cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `excluir-historico` Excluir mantém pedidos e conversas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `excluir-volta-pedir` Cliente excluído pede de novo pelo WhatsApp | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `excluir-ultimo-pagina` Excluir o último da última página | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `excluir-reativar` Reativar cliente excluído | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `excluir-erro` Falha ao excluir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `excluir-permissao` Quem pode excluir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `excluir-concorrente` Excluído por outro com a ficha aberta | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `excluir-visual` Confirmação de excluir | Forno da Serra Pizzaria (Santa Mônica) |  |  |

## compras-estoque

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `compras-lista-abre` Abrir Compras no mês atual | Adega Esquina 24 (Lagoinha) |  |  |
| `compras-lista-filtros` Filtros Todas / Para conferir / Conferidas / A pagar | Adega Esquina 24 (Lagoinha) |  |  |
| `compras-lista-busca` Busca por fornecedor, item, produto e número do documento sem acento | Adega Esquina 24 (Lagoinha) |  |  |
| `compras-lista-vazia-filtro` Filtro sem resultado e período sem compra | Adega Esquina 24 (Lagoinha) |  |  |
| `compras-lista-periodo` Trocar mês, dia e voltar; recarregar mantém o período | Adega Esquina 24 (Lagoinha) |  |  |
| `compras-lista-servidor-fora` Servidor fora ao abrir a lista | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `compras-lista-permissao-operador` Operador de caixa e gerente sem permissão de lançar | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `compras-lista-outra-loja` Compra de outra loja pela URL | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `compras-lista-atualiza-sozinha` Compra registrada em outra aba aparece na lista | Adega Esquina 24 (Lagoinha) |  |  |
| `compras-lista-visual` Lista no notebook 14" a 90%, celular e tema claro | Adega Esquina 24 (Lagoinha) |  |  |
| `compras-lista-integracao-financeiro` Número "a pagar" bate com o Financeiro | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-foto` Nova compra por foto do cupom | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-xml` Nova compra por XML de NF-e | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-pdf` Nova compra por PDF | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-manual` Lançar compra à mão com 2 linhas | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-pix` Pagamento: Pix (conta de banco) | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-dinheiro` Pagamento: Dinheiro do caixa | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-boleto` Pagamento: Boleto com vencimento em 10 dias | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-cartao-1x` Pagamento: Cartão da empresa 1x | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-cartao-parcelado` Cartão em 3x: parcelas ao centavo, sobra na 1ª, uma por fatura | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-fatura-fechamento` Compra no dia do fechamento do cartão vai para a fatura seguinte | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-duplicada` Mesmo documento duas vezes | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-duplicada-mesmo-assim` "É outra compra": exige motivo e registra sem proteção | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-manual-documento-repetido` Compra à mão com número de documento já usado pelo mesmo fornecedor | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-manual-validacao` Compra à mão: campos no limite | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-arquivo-invalido` Arquivo vazio, de outro tipo ou foto escura | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-cupom-200-itens` Cupom com muitos itens | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-leitura-falha-servidor` Leitura do servidor fora (503), falhou (502), formato (422), sem permissão (403) | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-registro-falha` Registrar sem servidor não finge que gravou | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `nova-compra-duplo-clique` Duplo clique em "Registrar compra" | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-sem-conta` Loja sem contas de pagamento cadastradas | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-sem-permissao` Sem permissão de lançar e 403 na leitura | Adega Esquina 24 (Lagoinha) | passo do dono (ver o caminho) |  |
| `nova-compra-fechar-no-meio` Fechar o modal durante a leitura e reabrir | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-mes-fechado` Compra com data de mês já fechado | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-mesma-nota-duas-pessoas` Duas pessoas registram a mesma nota ao mesmo tempo | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-vai-ao-financeiro` Compra registrada aparece no Financeiro e não no Estoque | Adega Esquina 24 (Lagoinha) |  |  |
| `nova-compra-visual` Modal de nova compra: escolha de pagamento e tamanhos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `conferir-abre` Abrir a compra e ver as 3 regiões | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-entrada-estoque` Confirmar entrada de um item reconhecido | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-consumo-direto` Destino "consumo direto" e "não controlar" | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-recebeu-menos` Chegou menos do que o cupom | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-conversao` Conversão de unidade (1 PCT = 6 un) | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-divergencia` Divergência: 3 saídas e confirmar travado | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-desconhecido-criar` Produto desconhecido: procurar ou criar | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-trocar-vinculo` Trocar vínculo vale na hora e não confirma entrada | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-comunidade` Sugestão da comunidade avisa curadoria | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-lote-reconhecidos` "Confirmar os N reconhecidos" de uma vez | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-lote-marcados` Selecionar vários (M) e confirmar, deixar em espera ou "sem estoque" | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-em-espera` Em espera e voltar para a fila | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-ultimo-item` Conferir o último item conclui a compra | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-corrigir-quantidade` Corrigir quantidade de item conferido (nada se apaga) | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-quantidade-limite` Quantidade recebida 0, negativa, vazia, com vírgula | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-compra-sem-itens` Compra com 1 item e id inexistente | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-erro-servidor` Erro ao confirmar e rede caindo no lote | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-duplo-clique` Enter duas vezes / duplo clique no confirmar | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-sem-permissao` Gerente sem permissão de lançar vê mas não confirma | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `conferir-espera-recarregar` Recarregar mantém conferidos; espera e destino? | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-mes-passado` Compra de mês passado e mês fechado | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-duas-pessoas` Duas pessoas conferem o mesmo item | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-estoque-recebe` Entrada confirmada chega ao Estoque e ao custo médio | Adega Esquina 24 (Lagoinha) |  |  |
| `conferir-foto-original` Foto original, atalhos e celular | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-abre` Abrir Estoque: números do topo e lista de itens | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-saida-perda` Registrar saída: perda | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-saida-consumo` Registrar saída: consumo interno | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-baixar-vendas` Baixar as vendas do dia pela ficha técnica | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-baixa-sem-ficha` Pedido sem ficha e já baixado ficam de fora | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-nivel-minimo` Nível abaixo / perto / ok / sem mínimo e O que comprar | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-motivos` Motivos de saída da loja: criar, desativar | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-correcao-movimento` Corrigir movimento: estorno ou ajuste | Kaigan Sushi (Morada da Colina) |  |  |
| `estoque-saida-limite` Saída com 0, negativa, maior que o saldo, vírgula | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-baixa-dias` Baixar vendas: dia sem venda, virada do mês, futuro | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-baixa-previa-velha` Prévia desatualizada ou já baixada por outro | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-servidor-fora` Servidor fora ao abrir o Estoque | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-operador` Operador de caixa no Estoque | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `estoque-recarregar` Aba e item na URL sobrevivem ao recarregar | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-tempo-real` Saldo atualiza quando outro registra | Adega Esquina 24 (Lagoinha) |  |  |
| `estoque-baixa-ficha-tecnica` Baixa usa a ficha técnica do Cardápio e pedidos concluídos | Adega Esquina 24 (Lagoinha) |  | precisa do merchant iFood na loja (ver revezamento) |
| `estoque-visual` Estoque no notebook, celular e escolhas | Adega Esquina 24 (Lagoinha) |  |  |
| `inventario-fechar` Contagem com divergência | Adega Esquina 24 (Lagoinha) |  |  |
| `inventario-sem-diferenca` Contagem sem diferença não publica nada | Adega Esquina 24 (Lagoinha) |  |  |
| `inventario-explicar` Explicar divergência | Kaigan Sushi (Morada da Colina) |  |  |
| `inventario-limite` Contagem com 0, negativo, vazio, vírgula e 200 itens | Adega Esquina 24 (Lagoinha) |  |  |
| `inventario-erro` Falha ao fechar a contagem e tentar de novo | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `inventario-sem-permissao` Contagem às cegas e sem permissão de contar | Adega Esquina 24 (Lagoinha) |  |  |
| `inventario-rascunho` Rascunho salvo volta depois de recarregar | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `inventario-movimento-durante` Venda ou saída durante a contagem | Adega Esquina 24 (Lagoinha) | segunda pessoa/aparelho |  |
| `inventario-visual` Contagem no celular | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-fixa-paga` Nova despesa fixa já paga | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-variavel` Nova despesa Variável | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-servico` Nova despesa Serviço | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-extraordinaria` Nova despesa Extraordinária | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-vai-vencer` Despesa "Vai vencer" | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-cartao-parcelada` Despesa no cartão em 3x | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-paga-nao-parcela` Despesa já paga não se parcela | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-duplicada-documento` Mesmo documento bloqueia; parecida pede confirmação | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-fixa-repetir` Fixa "repetir todo mês" cria a conta fixa junto | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-geracao-automatica` Abrir Despesas no mês atual gera as fixas que faltam | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-limite` Valor 0, 3 casas, data futura, mês fechado, texto longo | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-erro-registro` Falha ao registrar despesa fixa repetida | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `despesa-permissao` Quem pode lançar, corrigir e abrir Despesas | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `despesa-outro-mes` Registrar com mês de referência anterior leva para aquele mês | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-duas-abas` Duas pessoas lançam a mesma conta | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-no-financeiro` Despesa paga e a pagar no Financeiro e na Inteligência | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-visual` Despesas: abas e escolhas | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-pagar` Marcar despesa a pagar como paga | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-pagar-parcela` Pagar só a parcela 2/3; fatura não se paga aqui | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-ajustar` Ajustar valor e estornar | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-ajustar-limite` Ajuste com 0, motivo curto e vencida | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-pagar-erro` Falha ao pagar ou estornar | Kaigan Sushi (Morada da Colina) |  |  |
| `despesa-corrigir-permissao` Sem permissão de corrigir | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `despesa-mes-fechado-corrigir` Pagar ou corrigir despesa de mês fechado | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-pagar-duas-pessoas` Duas pessoas marcam a mesma despesa como paga | Adega Esquina 24 (Lagoinha) |  |  |
| `despesa-pagar-financeiro` Pagamento e estorno refletem no saldo da conta | Kaigan Sushi (Morada da Colina) |  |  |
| `despesa-detalhe-visual` Detalhe da despesa: recibo e linha do tempo | Kaigan Sushi (Morada da Colina) |  |  |
| `equip-cadastrar` Cadastrar equipamento e abrir a página dele | Adega Esquina 24 (Lagoinha) |  |  |
| `equip-manutencao` Registrar manutenção com peças e mão de obra | Adega Esquina 24 (Lagoinha) |  |  |
| `equip-manutencao-destinos` Peças: estoque simples e bem durável | Adega Esquina 24 (Lagoinha) |  |  |
| `fixa-editar-arquivar` Editar, arquivar e reativar conta fixa | Adega Esquina 24 (Lagoinha) |  |  |
| `fixa-limite` Conta fixa com dia 0, 31, 32 e valor vazio | Adega Esquina 24 (Lagoinha) |  |  |
| `equip-erro` Equipamento inexistente e falha ao salvar | Adega Esquina 24 (Lagoinha) |  |  |
| `equip-permissao` Equipamento de outra loja e sem permissão | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `equip-arquivado` Equipamento arquivado e conta fixa arquivada | Adega Esquina 24 (Lagoinha) |  |  |
| `fixa-mudada-por-outro` Conta fixa editada em duas abas | Adega Esquina 24 (Lagoinha) |  |  |
| `equip-visual` Cartões de equipamento e escolha no modal de manutenção | Adega Esquina 24 (Lagoinha) |  |  |
| `inventario-depois-da-baixa` Contagem depois de baixar as vendas do dia | Adega Esquina 24 (Lagoinha) |  |  |
| `equip-financeiro` Manutenção no Financeiro e na Inteligência | Adega Esquina 24 (Lagoinha) |  |  |

## configuracoes

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `ultima-area` ultima area | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `primeira-area` primeira area | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `busca-taxas` busca taxas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `busca-virada` busca virada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `prontidao-links` prontidao links | Empório Vila Nova (recém-criada, implantação) |  |  |
| `prontidao-obrigatoria` prontidao obrigatoria | Empório Vila Nova (recém-criada, implantação) |  |  |
| `prontidao-recomendada` prontidao recomendada | Empório Vila Nova (recém-criada, implantação) |  |  |
| `prontidao-iniciar` prontidao iniciar | Empório Vila Nova (recém-criada, implantação) | passo do dono (ver o caminho) |  |
| `modulos-doca` modulos doca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp | precisa do merchant iFood na loja (ver revezamento) |
| `busca-vazia` busca vazia | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `busca-acento` busca acento | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `prontidao-carga` prontidao carga | Empório Vila Nova (recém-criada, implantação) |  |  |
| `prontidao-mudou` prontidao mudou | Empório Vila Nova (recém-criada, implantação) | passo do dono (ver o caminho) |  |
| `sem-loja` sem loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `iniciar-sem-editar` iniciar sem editar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rota-modulo-off` rota modulo off | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ultima-area-off` ultima area off | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `troca-loja-doca` troca loja doca | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) | com a Cantina — Santa Mônica como a segunda loja |
| `prontidao-duplo` prontidao duplo | Empório Vila Nova (recém-criada, implantação) | passo do dono (ver o caminho) |  |
| `prontidao-comercial` prontidao comercial | Empório Vila Nova (recém-criada, implantação) | passo do dono (ver o caminho) |  |
| `doca-teclado` doca teclado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nome-contato` nome contato | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cep-valido` cep valido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `localizar-pino` localizar pino | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `horario-semana` horario semana | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `feriado-fechado` feriado fechado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `feriado-aberto` feriado aberto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `marca-redes` marca redes | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `abrir-agora` abrir agora | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `estender` estender | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `fechar-agora` fechar agora | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cancelar-fechamento` cancelar fechamento | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `completude` completude | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `dados-travados` dados travados | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `virada-opcoes` virada opcoes | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `virada-nao-fecha` virada nao fecha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `virada-legado` virada legado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nome-vazio` nome vazio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cep-incompleto` cep incompleto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `feriado-invalido` feriado invalido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `horario-todos-fechados` horario todos fechados | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `horarios-carga` horarios carga | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `loja-save-parcial` loja save parcial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `cep-sem-servico` cep sem servico | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `virada-reload-falha` virada reload falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `loja-so-leitura` loja so leitura | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `virada-sem-permissao` virada sem permissao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `loja-desfazer` loja desfazer | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `loja-foco-url` loja foco url | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `loja-edicao-dupla` loja edicao dupla | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `loja-cep-corrida` loja cep corrida | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `loja-vitrine` loja vitrine | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `virada-caixa` virada caixa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `loja-tabs` loja tabs | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `zona-criar` zona criar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `zona-editar` zona editar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `zona-remover` zona remover | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `taxa-fora` taxa fora | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `frete-gratis` frete gratis | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `pedido-minimo` pedido minimo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `retirada` retirada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `transferencia-tres` transferencia tres | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `simular-endereco` simular endereco | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `receber-pedidos-off` receber pedidos off | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `aceite-rota` aceite rota | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `reordenar-recusar` reordenar recusar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `retorno-loja` retorno loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `aviso-obrigatorio` aviso obrigatorio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ifood-aceite-futuro` ifood aceite futuro | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  | precisa do merchant iFood na loja (ver revezamento) |
| `zona-raio` zona raio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `zona-taxa` zona taxa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `zona-nome` zona nome | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `aviso-variavel` aviso variavel | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `delivery-parcial` delivery parcial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `delivery-duplo` delivery duplo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `simular-impreciso` simular impreciso | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `delivery-sem-editar` delivery sem editar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `delivery-desfazer` delivery desfazer | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `delivery-reload` delivery reload | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `zona-duas-abas` zona duas abas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `delivery-mapa` delivery mapa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `delivery-app` delivery app | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `delivery-rail` delivery rail | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `meta-conectar` meta conectar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta Meta |  |
| `manual-conectar` manual conectar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `meta-pin` meta pin | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `canal-selecionar` canal selecionar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `canal-diagnostico` canal diagnostico | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `canal-reconectar` canal reconectar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `canal-desconectar` canal desconectar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `modo-canal` modo canal | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `textos-salvar` textos salvar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `resposta-criar` resposta criar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `resposta-editar` resposta editar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `resposta-excluir` resposta excluir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-criar` modelo criar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta Meta |  |
| `modelo-sincronizar` modelo sincronizar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta Meta |  |
| `textos-padrao` textos padrao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `atalho-normaliza` atalho normaliza | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-sem-numero` modelo sem numero | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-troca-canal` modelo troca canal | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `atend-em-breve` atend em breve | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `saudacao-1000` saudacao 1000 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `reply-campos` reply campos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `reply-variavel` reply variavel | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `meta-pin-invalido` meta pin invalido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `meta-popup` meta popup | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta Meta |  |
| `meta-tentativa-vencida` meta tentativa vencida | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `manual-webhook` manual webhook | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `manual-timeout` manual timeout | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `atend-canais-falha` atend canais falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-sem-resposta` modelo sem resposta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `reply-save-falha` reply save falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `atend-editar` atend editar | Pão da Praça Padaria e Café (Martins) | celular de teste no WhatsApp | loja sem o módulo |
| `atend-conectar` atend conectar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `atend-rascunho` atend rascunho | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-descartar` modelo descartar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `reply-concorrente` reply concorrente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `canal-troca` canal troca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `reply-chat` reply chat | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `whatsapp-real` whatsapp real | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `atend-phone` atend phone | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-criar` faq criar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-editar` faq editar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-excluir` faq excluir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-ordenar` faq ordenar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-ativar` faq ativar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-criar` servico criar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-editar` servico editar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-sob-consulta` servico sob consulta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-excluir` servico excluir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-regras` agenda regras | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-faixa` agenda faixa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-copiar` agenda copiar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-excecao` agenda excecao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-busca` faq busca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-simulador` faq simulador | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `palavra-duplicada` palavra duplicada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-avancado` servico avancado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-informativa` agenda informativa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-exigir` agenda exigir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-campos` faq campos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-duracao` servico duracao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-preco` servico preco | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-limites` agenda limites | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-ordem-parcial` faq ordem parcial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-copia-parcial` agenda copia parcial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-carregar` agenda carregar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-salvar` servico salvar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-so-consulta` agenda so consulta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `faq-servico-modulos` faq servico modulos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `agenda-editor-completo` agenda editor completo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `faq-desfazer` faq desfazer | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-rascunho-refresh` agenda rascunho refresh | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-dupla` agenda dupla | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `faq-robo` faq robo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp |  |
| `servico-agenda` servico agenda | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `agenda-faq-mobile` agenda faq mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `equipe-abas` equipe abas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `equipe-convidar` equipe convidar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-permissao` equipe permissao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-revogar` equipe revogar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-preset` equipe preset | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `equipe-aprovar-moto` equipe aprovar moto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-recusar-moto` equipe recusar moto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-auto-grant` equipe auto grant | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-cnh` equipe cnh | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-creditos` equipe creditos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `equipe-41` equipe 41 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-vazia` equipe vazia | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `equipe-perm-carga` equipe perm carga | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `equipe-perm-parcial` equipe perm parcial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-sem-acesso` equipe sem acesso | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-recarregar` equipe recarregar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `equipe-vinculo-removido` equipe vinculo removido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-impressao` equipe impressao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rem-regra-padrao` rem regra padrao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-entrega` rem entrega | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-km` rem km | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-hora` rem hora | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-turno` rem turno | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-diaria` rem diaria | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-semana` rem semana | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-quinzena` rem quinzena | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-mes` rem mes | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-heranca` rem heranca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-rate` rem rate | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-31` rem 31 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rem-carga` rem carga | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-salvar` rem salvar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-sem-gestao` rem sem gestao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rem-desfazer` rem desfazer | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-padrao-mudou` rem padrao mudou | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rem-acerto` rem acerto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `equipe-rem-mobile` equipe rem mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `integ-resumo` integ resumo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `integ-atencao` integ atencao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `mp-oauth` mp oauth | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta de pagamento de teste (MP/InfinitePay) |  |
| `mp-trocar` mp trocar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mp-meios` mp meios | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ip-conta` ip conta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta de pagamento de teste (MP/InfinitePay) |  |
| `ip-provedor` ip provedor | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ip-link` ip link | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ifood-conectar` ifood conectar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | merchant iFood de teste | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-desconectar` ifood desconectar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-atualizar` ifood atualizar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | merchant iFood de teste | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-entrega-zippy` ifood entrega zippy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-aplicar-off` ifood aplicar off | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-multi-loja` ifood multi loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | merchant iFood de teste, provedor fiscal de homologação | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-merchant` ifood merchant | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  | precisa do merchant iFood na loja (ver revezamento) |
| `mp-popup-bloqueado` mp popup bloqueado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `mp-oauth-cancelar` mp oauth cancelar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mp-transacoes-falha` mp transacoes falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ip-403` ip 403 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ifood-falha` ifood falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  | precisa do merchant iFood na loja (ver revezamento) |
| `integ-modulos` integ modulos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-sem-permissao` ifood sem permissao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `mp-outra-aba` mp outra aba | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mp-meios-duas-abas` mp meios duas abas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `pagamento-caixa` pagamento caixa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `print-estacao` print estacao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | impressora com o agente |  |
| `print-modelo` print modelo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-regra` print regra | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-auto-sem-regra` print auto sem regra | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-origens` print origens | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular de teste no WhatsApp | precisa do merchant iFood na loja (ver revezamento) |
| `print-status` print status | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-papel-vias` print papel vias | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `print-ip-invalido` print ip invalido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-draft-offline` print draft offline | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-job-falha` print job falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `print-delegado` print delegado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-rascunho` print rascunho | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-revisao` print revisao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-hardware` print hardware | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | impressora com o agente, provedor fiscal de homologação |  |
| `nf-regime` nf regime | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-conexao` nf conexao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-teste` nf teste | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-ambiente` nf ambiente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nf-modos` nf modos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-canais` nf canais | Casa Umuarama Bistrô & Bar (Umuarama) |  | precisa do merchant iFood na loja (ver revezamento) |
| `nf-formas-espera` nf formas espera | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-sem-regime` nf sem regime | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nf-save-parcial` nf save parcial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-teste-falha` nf teste falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-operador` nf operador | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-recarregar` nf recarregar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-duas-abas` nf duas abas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-pedido-teste` nf pedido teste | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `integ-modais` integ modais | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `aparencia` aparencia | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `painel-mapa` painel mapa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `painel-sons` painel sons | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `painel-faixas` painel faixas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `painel-sem-mapa` painel sem mapa | Panela Mineira Marmitaria (Centro) | passo do dono (ver o caminho) | loja sem o módulo |
| `painel-abertos` painel abertos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `painel-sete-dias` painel sete dias | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `painel-save-falha` painel save falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `painel-janela-sem-editar` painel janela sem editar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `painel-local` painel local | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `painel-janela-dupla` painel janela dupla | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `painel-janela-mapa` painel janela mapa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `financeiro-planejado` financeiro planejado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `financeiro-sem-loja` financeiro sem loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-painel` ass painel | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-escolher-teste` ass escolher teste | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-trocar` ass trocar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-extra` ass extra | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-solicitar` ass solicitar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-recusar` ass recusar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-cancelar-retomar` ass cancelar retomar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-cartao-desligar` ass cartao desligar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-implantacao` ass implantacao | Empório Vila Nova (recém-criada, implantação) | passo do dono (ver o caminho) |  |
| `ass-teste-completo` ass teste completo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `ass-troca-teste` ass troca teste | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-cobranca-status` ass cobranca status | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-extra-vigencia` ass extra vigencia | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-suspensa` ass suspensa | Tapiocaria Mandacaru (suspensa/bloqueada) | passo do dono (ver o caminho) |  |
| `ass-sem-cobranca` ass sem cobranca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-expiracao` ass expiracao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `ass-carga` ass carga | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-compra-falha` ass compra falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-pagar-sem-fatura` ass pagar sem fatura | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-nao-gerente` ass nao gerente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-link-direto` ass link direto | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) | com a Cantina — Santa Mônica como a segunda loja |
| `ass-dupla-compra` ass dupla compra | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-pagamento` ass pagamento | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `ass-painel-mobile` ass painel mobile | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `config-tipo-loja` config tipo loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `delivery-diff-etapa` delivery diff etapa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `delivery-preparo-previa` delivery preparo previa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `delivery-zona-retry` delivery zona retry | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `delivery-avisos-indisponiveis` delivery avisos indisponiveis | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `meta-escolha-inicial` meta escolha inicial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `meta-diagnostico-segredos` meta diagnostico segredos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `modelo-nome-tecnico` modelo nome tecnico | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-variaveis-exemplos` modelo variaveis exemplos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-botoes-categoria` modelo botoes categoria | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `modelo-validacao-servidor` modelo validacao servidor | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | conta Meta |  |
| `modelo-202` modelo 202 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `modelo-aprovado-indisponivel` modelo aprovado indisponivel | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `modelo-rejeitado` modelo rejeitado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `modelo-excluir` modelo excluir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `modelo-sem-gerenciar` modelo sem gerenciar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `modelo-avisos-aprovados` modelo avisos aprovados | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `agenda-arrasto` agenda arrasto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-remover-dia-unico` agenda remover dia unico | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-heranca` agenda heranca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-bloqueio-parcial` agenda bloqueio parcial | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-antecedencia` agenda antecedencia | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-completo-invalido` agenda completo invalido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `agenda-completo-filtros` agenda completo filtros | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-veiculo-marcas` servico veiculo marcas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-preservar-avancado` servico preservar avancado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `servico-demo` servico demo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `equipe-hierarquia` equipe hierarquia | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-pix-mascarado` equipe pix mascarado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-perfil-41` equipe perfil 41 | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `equipe-avisar-app` equipe avisar app | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rem-excecao` rem excecao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-voltar-padrao` rem voltar padrao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-retroativo` rem retroativo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rem-periodo` rem periodo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `rem-periodo-incompleto` rem periodo incompleto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `rem-gerar-acerto` rem gerar acerto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `rem-pagar-acerto` rem pagar acerto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `mp-expiracao` mp expiracao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mp-autorizacao-substituida` mp autorizacao substituida | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mp-sinal-nao-confirma` mp sinal nao confirma | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `mp-cancelar-antes-resposta` mp cancelar antes resposta | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ip-tag` ip tag | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ip-chave-preservada` ip chave preservada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ip-nao-validada` ip nao validada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ip-pix-exclusivo` ip pix exclusivo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ifood-cnpj` ifood cnpj | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | merchant iFood de teste | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-diagnostico` ifood diagnostico | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `print-parear-agente` print parear agente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-estacao-nome` print estacao nome | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-remover-dirty` print remover dirty | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-remover-estacao` print remover estacao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-regra-duplicar` print regra duplicar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-reimpressao-auto-off` print reimpressao auto off | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-modelo-copia` print modelo copia | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-modelo-referenciado` print modelo referenciado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-ultimo-modelo` print ultimo modelo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-rodape-fonte` print rodape fonte | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-cozinha-sem-preco` print cozinha sem preco | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-atividade-filtros` print atividade filtros | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-cancelar-job` print cancelar job | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-descartar-aviso` print descartar aviso | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `print-retry-reprint` print retry reprint | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-duas-abas` print duas abas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-resultado-rede` print resultado rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `print-estacao-revogada` print estacao revogada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-passos-provedor` nf passos provedor | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nf-chave-diff` nf chave diff | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nf-automatico-sem-canal` nf automatico sem canal | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `nf-legado-espera` nf legado espera | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `nf-mock-desligado` nf mock desligado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | provedor fiscal de homologação |  |
| `ass-devendo` ass devendo | Tapiocaria Mandacaru (suspensa/bloqueada) | passo do dono (ver o caminho) |  |
| `ass-encerrada` ass encerrada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-anual-mensal` ass anual mensal | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-extra-30-dias` ass extra 30 dias | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-extra-quantidade` ass extra quantidade | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-extra-recomendacao` ass extra recomendacao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-pix-copiar` ass pix copiar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | celular para ler QR |  |
| `ass-pix-falha` ass pix falha | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-link-meios` ass link meios | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-link-abrir` ass link abrir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-link-invalido` ass link invalido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-cartao-autorizacao` ass cartao autorizacao | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-cartao-recusado` ass cartao recusado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-cartao-analise` ass cartao analise | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-pagamento-sem-rede` ass pagamento sem rede | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-previsao-troca` ass previsao troca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-downgrade` ass downgrade | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ass-desfazer-troca` ass desfazer troca | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `ass-servidor-antigo` ass servidor antigo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |

## equipe

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `entrar-abrir` Abrir Equipe e remuneração | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-sem-financeiro` Sem Financeiro:visualizar | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `entrar-sem-loja` Sem loja selecionada | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-vazio` Loja sem ninguém cadastrado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-erro-livro` Falha ao ler o Financeiro | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-erro-equipe` Falha ao ler a equipe | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-periodo` Período global mexe na semana e nos totais | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-outra-loja` Colaborador de outra loja pela URL | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `entrar-recarregar` Recarregar na aba Pagamentos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-concorrencia` Outro gerente paga com a tela aberta | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `entrar-integracao` Link "Ver no Financeiro" | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `entrar-visual` Equipe em notebook, celular e escuro | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-nova-fixa` Cadastrar colaborador fixo com escala | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-tipos` Um colaborador de cada vínculo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-validacao` Cadastro sem nome ou sem valor | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-nome-repetido` Nome igual a alguém da equipe | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-acesso` Ligar ao usuário do Zippy | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-editar` Editar regras do colaborador | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-editar-escala` Mudar dias da escala padrão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-nao-encontrada` Link de pessoa que não existe | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-erro` Servidor recusa o cadastro | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-duplo` Clique duplo em Cadastrar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-permissao` Quem pode cadastrar e mudar regras | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-estado` Fechar o cadastro no meio | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pessoa-visual` Escolhas do cadastro sem chips | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-ver` Escala da semana | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-avulsa` Jornada avulsa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-avulsa-hora` Avulsa por hora e por entrega | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-avulsa-bloqueios` Bloqueios da jornada avulsa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-madrugada` Turno que passa da meia-noite | Adega Esquina 24 (Lagoinha) |  |  |
| `escala-noturno` Adicional noturno | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-nova-pessoa-avulsa` Cadastrar eventual de dentro da avulsa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-trocar` Trocar o turno de pessoa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-troca-falha` Troca falha no meio | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-cancelar` Cancelar um turno previsto | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-permissao` Sem permissão de lançar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `escala-concorrencia` Duas abas criam turno para a mesma pessoa e dia | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `escala-integracao-motoboy` Entregas do motoboy apuradas sozinhas | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `escala-visual` Grade com 15 pessoas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-fechar` Fechar o dia | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-falta` Falta com e sem atestado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-entregas` Entregas do motoboy no fechamento | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-futuros` Turno que ainda não começou | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-sem-turnos` Dia sem turnos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-falha-parcial` Um turno falha no fechamento | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-duplicado` Duas pessoas fecham o mesmo dia | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `dia-ontem` Esqueci de fechar ontem | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-mes-fechado` Fechar dia de mês já fechado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-integracao` Despesa no Financeiro bate com a equipe | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `dia-visual` Papel do fechamento | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `corrigir-valor` Corrigir turno já lançado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `corrigir-voltar-previsto` Voltar realizado para previsto ou falta | Kaigan Sushi (Morada da Colina) |  |  |
| `corrigir-ja-pago` Corrigir turno que já foi pago | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `corrigir-mes-fechado` Corrigir turno de mês fechado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `corrigir-zero` Valores extremos na correção | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `corrigir-erro` Falha ao salvar correção | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `corrigir-concorrencia` Corrigir o que outro acabou de corrigir | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `corrigir-permissao` Sem permissão de corrigir | Kaigan Sushi (Morada da Colina) |  |  |
| `corrigir-integracao` Correção aparece no Financeiro | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `corrigir-visual` Modal do turno | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-lote` Pagar a equipe em lote | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-individual` Pagar uma pessoa abatendo adiantamento | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-parcial` Pagar só parte dos turnos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-sem-conta` Sem conta de caixa ou banco | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-adiantar` Adiantamento | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-adiantar-maior` Adiantamento maior que o devido | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-descontar` Desconto num item | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-duplo` Clique duplo ao pagar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-dois` Duas pessoas pagam o mesmo colaborador | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `pagar-erro` Falha ao pagar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-permissao` Sem permissão de lançar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-mes-anterior` Pagar o que é de outro mês | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pagar-pix` Forma de pagamento Pix da pessoa | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `pagar-visual` Escolha de conta e recibo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `hist-estornar` Estornar pagamento | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `hist-ja-estornado` Estornar duas vezes | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `hist-linha` Linha do tempo da pessoa | Kaigan Sushi (Morada da Colina) |  |  |
| `hist-totais` Pago ignora estornados | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `hist-periodo` Pagamentos do mês passado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `hist-limite` Muitos pagamentos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `hist-permissao` Estornar pede podeCorrigir | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `hist-concorrencia` Estorno feito no Financeiro | Kaigan Sushi (Morada da Colina) |  |  |
| `hist-integracao` Recibo de pagamento | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `hist-visual` Abas Contexto/Recibo/Pagar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |

## financeiro

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `carteiras` carteiras | Cantina Nonna Lúcia — Centro |  |  |
| `abrir-caixa` abrir caixa | Cantina Nonna Lúcia — Centro |  |  |
| `abrir-banco` abrir banco | Cantina Nonna Lúcia — Centro |  |  |
| `funil` funil | Cantina Nonna Lúcia — Centro |  |  |
| `fatura-positiva` fatura positiva | Cantina Nonna Lúcia — Centro |  |  |
| `recebivel-nao-disponivel` recebivel nao disponivel | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `filtros-mov` filtros mov | Cantina Nonna Lúcia — Centro |  |  |
| `periodo-dia` periodo dia | Cantina Nonna Lúcia — Centro |  |  |
| `fluxo-transferencias` fluxo transferencias | Cantina Nonna Lúcia — Centro |  |  |
| `marcas-dia` marcas dia | Cantina Nonna Lúcia — Centro |  |  |
| `gastos-pagos` gastos pagos | Cantina Nonna Lúcia — Centro |  |  |
| `sem-vendas` sem vendas | Cantina Nonna Lúcia — Centro |  |  |
| `centavos` centavos | Cantina Nonna Lúcia — Centro |  |  |
| `saldo-negativo` saldo negativo | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `carga-fin` carga fin | Cantina Nonna Lúcia — Centro |  |  |
| `carga-a-pagar` carga a pagar | Cantina Nonna Lúcia — Centro |  |  |
| `carga-resumo` carga resumo | Cantina Nonna Lúcia — Centro |  |  |
| `fin-acesso` fin acesso | Açaí do Parque (Tibery) | passo do dono (ver o caminho) | loja sem o módulo |
| `fin-recarregar` fin recarregar | Cantina Nonna Lúcia — Centro |  |  |
| `fin-periodo-corrida` fin periodo corrida | Cantina Nonna Lúcia — Centro |  |  |
| `fin-origem` fin origem | Cantina Nonna Lúcia — Centro |  |  |
| `fin-layout` fin layout | Cantina Nonna Lúcia — Centro |  |  |
| `paguei-pix` paguei pix | Cantina Nonna Lúcia — Centro |  |  |
| `paguei-dinheiro` paguei dinheiro | Cantina Nonna Lúcia — Centro |  |  |
| `paguei-debito` paguei debito | Cantina Nonna Lúcia — Centro |  |  |
| `paguei-cartao` paguei cartao | Cantina Nonna Lúcia — Centro |  |  |
| `conta-parcelada` conta parcelada | Cantina Nonna Lúcia — Centro |  |  |
| `conta-recorrente` conta recorrente | Cantina Nonna Lúcia — Centro |  |  |
| `recebi-venda` recebi venda | Cantina Nonna Lúcia — Centro |  |  |
| `recebi-reembolso` recebi reembolso | Kaigan Sushi (Morada da Colina) |  |  |
| `recebi-rendimento` recebi rendimento | Cantina Nonna Lúcia — Centro |  |  |
| `socio-aporte` socio aporte | Cantina Nonna Lúcia — Centro |  |  |
| `socio-retirada` socio retirada | Cantina Nonna Lúcia — Centro |  |  |
| `socio-prolabore` socio prolabore | Cantina Nonna Lúcia — Centro |  |  |
| `ajuste-saldo` ajuste saldo | Cantina Nonna Lúcia — Centro |  |  |
| `ajuste-igual` ajuste igual | Cantina Nonna Lúcia — Centro |  |  |
| `categoria-obrigatoria` categoria obrigatoria | Cantina Nonna Lúcia — Centro |  |  |
| `duplicado-pagamento` duplicado pagamento | Cantina Nonna Lúcia — Centro |  |  |
| `data-futura` data futura | Cantina Nonna Lúcia — Centro |  |  |
| `mes-referencia` mes referencia | Cantina Nonna Lúcia — Centro |  |  |
| `valor-invalido` valor invalido | Cantina Nonna Lúcia — Centro |  |  |
| `saldo-insuficiente` saldo insuficiente | Cantina Nonna Lúcia — Centro |  |  |
| `parcelas` parcelas | Cantina Nonna Lúcia — Centro |  |  |
| `leitura-boleto` leitura boleto | Cantina Nonna Lúcia — Centro |  |  |
| `lancar-rede` lancar rede | Cantina Nonna Lúcia — Centro |  |  |
| `mes-fechado` mes fechado | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `lancar-sem-permissao` lancar sem permissao | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `lancar-cancelar` lancar cancelar | Cantina Nonna Lúcia — Centro |  |  |
| `lancar-duplo` lancar duplo | Cantina Nonna Lúcia — Centro |  |  |
| `lancar-caixa` lancar caixa | Cantina Nonna Lúcia — Centro |  |  |
| `lancar-gaveta` lancar gaveta | Cantina Nonna Lúcia — Centro |  |  |
| `transf-banco-caixa` transf banco caixa | Cantina Nonna Lúcia — Centro |  |  |
| `transf-caixa-banco` transf caixa banco | Cantina Nonna Lúcia — Centro |  |  |
| `transf-inverter` transf inverter | Cantina Nonna Lúcia — Centro |  |  |
| `transf-mesma` transf mesma | Cantina Nonna Lúcia — Centro |  |  |
| `transf-sem-receita` transf sem receita | Cantina Nonna Lúcia — Centro |  |  |
| `transf-tudo` transf tudo | Cantina Nonna Lúcia — Centro |  |  |
| `transf-saldo` transf saldo | Cantina Nonna Lúcia — Centro |  |  |
| `transf-zero` transf zero | Cantina Nonna Lúcia — Centro |  |  |
| `transf-data` transf data | Cantina Nonna Lúcia — Centro |  |  |
| `transf-rede` transf rede | Cantina Nonna Lúcia — Centro |  |  |
| `transf-consulta` transf consulta | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `transf-reload` transf reload | Cantina Nonna Lúcia — Centro |  |  |
| `transf-duas-sessoes` transf duas sessoes | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `transf-caixa` transf caixa | Cantina Nonna Lúcia — Centro |  |  |
| `transf-layout` transf layout | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-conta` pagar conta | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-din` pagar din | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-juros` pagar juros | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-desconto` pagar desconto | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-fatura` pagar fatura | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-fatura-sem-ajuste` pagar fatura sem ajuste | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-parcial-indisponivel` pagar parcial indisponivel | Cantina Nonna Lúcia — Centro |  |  |
| `vencimento-antigo` vencimento antigo | Cantina Nonna Lúcia — Centro |  |  |
| `parcelas-mes` parcelas mes | Cantina Nonna Lúcia — Centro |  |  |
| `corrigir-historico` corrigir historico | Cantina Nonna Lúcia — Centro |  |  |
| `estornar` estornar | Kaigan Sushi (Morada da Colina) |  |  |
| `estornar-correção` estornar correção | Cantina Nonna Lúcia — Centro |  |  |
| `corrigir-motivo` corrigir motivo | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-saldo` pagar saldo | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-ajuste-parcial` pagar ajuste parcial | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `pagar-ja-paga` pagar ja paga | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `estorno-repetido` estorno repetido | Kaigan Sushi (Morada da Colina) |  |  |
| `corrigir-consulta` corrigir consulta | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `pagar-recarregar` pagar recarregar | Cantina Nonna Lúcia — Centro |  |  |
| `corrigir-duplo` corrigir duplo | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `pagar-despesa-origem` pagar despesa origem | Cantina Nonna Lúcia — Centro |  |  |
| `pagar-gaveta` pagar gaveta | Cantina Nonna Lúcia — Centro |  |  |
| `ing-criar` ing criar | Cantina Nonna Lúcia — Centro |  |  |
| `ing-sem-preco` ing sem preco | Cantina Nonna Lúcia — Centro |  |  |
| `ing-com-preco` ing com preco | Cantina Nonna Lúcia — Centro |  |  |
| `ing-litro` ing litro | Cantina Nonna Lúcia — Centro |  |  |
| `ing-gratuito` ing gratuito | Cantina Nonna Lúcia — Centro |  |  |
| `ing-editar` ing editar | Cantina Nonna Lúcia — Centro |  |  |
| `ing-inativar` ing inativar | Cantina Nonna Lúcia — Centro |  |  |
| `ing-busca` ing busca | Cantina Nonna Lúcia — Centro |  |  |
| `ing-historico` ing historico | Cantina Nonna Lúcia — Centro |  |  |
| `ing-sem-custo-nao-zero` ing sem custo nao zero | Cantina Nonna Lúcia — Centro |  |  |
| `ing-gratuito-motivo` ing gratuito motivo | Cantina Nonna Lúcia — Centro |  |  |
| `ing-campos` ing campos | Cantina Nonna Lúcia — Centro |  |  |
| `ing-preco-formato` ing preco formato | Cantina Nonna Lúcia — Centro |  |  |
| `ing-paginacao` ing paginacao | Cantina Nonna Lúcia — Centro |  |  |
| `ing-lista-falha` ing lista falha | Cantina Nonna Lúcia — Centro |  |  |
| `ing-historico-falha` ing historico falha | Cantina Nonna Lúcia — Centro |  |  |
| `ing-editar-conflito` ing editar conflito | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `ing-sem-custo` ing sem custo | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `ing-reload` ing reload | Cantina Nonna Lúcia — Centro |  |  |
| `ing-busca-corrida` ing busca corrida | Cantina Nonna Lúcia — Centro |  |  |
| `ing-ficha` ing ficha | Cantina Nonna Lúcia — Centro |  |  |
| `ing-mobile` ing mobile | Cantina Nonna Lúcia — Centro |  |  |
| `prod-buscar` prod buscar | Cantina Nonna Lúcia — Centro |  |  |
| `prod-adicionar` prod adicionar | Cantina Nonna Lúcia — Centro |  |  |
| `prod-remover` prod remover | Cantina Nonna Lúcia — Centro |  |  |
| `prod-modalidades` prod modalidades | Cantina Nonna Lúcia — Centro |  |  |
| `prod-duplicado` prod duplicado | Cantina Nonna Lúcia — Centro |  |  |
| `prod-modalidade-vazia` prod modalidade vazia | Cantina Nonna Lúcia — Centro |  |  |
| `prod-quantidade` prod quantidade | Cantina Nonna Lúcia — Centro |  |  |
| `prod-sem-ingredientes` prod sem ingredientes | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `prod-ficha-falha` prod ficha falha | Cantina Nonna Lúcia — Centro |  |  |
| `prod-seletor-falha` prod seletor falha | Cantina Nonna Lúcia — Centro |  |  |
| `prod-salvar-falha` prod salvar falha | Cantina Nonna Lúcia — Centro |  |  |
| `prod-sem-editar` prod sem editar | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `prod-trocar-rascunho` prod trocar rascunho | Cantina Nonna Lúcia — Centro |  |  |
| `prod-duas-sessoes` prod duas sessoes | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `prod-cardapio` prod cardapio | Cantina Nonna Lúcia — Centro |  |  |
| `intel-resumo` intel resumo | Cantina Nonna Lúcia — Centro |  |  |
| `intel-resumo-falha` intel resumo falha | Cantina Nonna Lúcia — Centro |  |  |
| `intel-compras-futuro` intel compras futuro | Cantina Nonna Lúcia — Centro |  |  |
| `intel-fin-futuro` intel fin futuro | Cantina Nonna Lúcia — Centro |  |  |
| `intel-doca` intel doca | Cantina Nonna Lúcia — Centro |  |  |
| `fin-troca-loja` fin troca loja | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `fin-uniao-id` fin uniao id | Cantina Nonna Lúcia — Centro |  |  |
| `fin-sem-fonte-demo` fin sem fonte demo | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `fin-vencimento-proximo` fin vencimento proximo | Cantina Nonna Lúcia — Centro |  |  |
| `fin-envelope` fin envelope | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `fin-conciliacao-venda` fin conciliacao venda | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `fin-estorno-venda` fin estorno venda | Kaigan Sushi (Morada da Colina) | passo do dono (ver o caminho) |  |
| `fin-ajuste-acumulado` fin ajuste acumulado | Cantina Nonna Lúcia — Centro |  |  |
| `fin-compra-fatura-virada` fin compra fatura virada | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `intel-modulo-off` intel modulo off | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `ing-envelope-falha` ing envelope falha | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `ing-unidade-embalagem` ing unidade embalagem | Cantina Nonna Lúcia — Centro |  |  |
| `ing-compra-estoque` ing compra estoque | Cantina Nonna Lúcia — Centro | provedor fiscal de homologação |  |
| `prod-troca-loja` prod troca loja | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |
| `prod-consumo-estoque` prod consumo estoque | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) |  |

## gestao

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `central-redirecionar` central redirecionar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-indicadores` hoje indicadores | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-adiar` hoje adiar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-reabrir` hoje reabrir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-responsavel` hoje responsavel | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-implantacao` hoje implantacao | Empório Vila Nova (recém-criada, implantação) |  |  |
| `hoje-teste-vencido` hoje teste vencido | Pastel da Feira (em teste, vencendo) |  |  |
| `hoje-divida` hoje divida | Espetinho do Gaúcho (cobrança atrasada) |  |  |
| `hoje-saude-servidor` hoje saude servidor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-contrato-antigo` hoje contrato antigo | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `hoje-contas` hoje contas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-gerente` hoje gerente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-vazio` hoje vazio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-carga` hoje carga | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-acao-falha` hoje acao falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `central-so-zippy` central so zippy | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `central-superadmin-loja` central superadmin loja | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `hoje-adiar-reload` hoje adiar reload | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `hoje-dois-operadores` hoje dois operadores | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `hoje-link-dinheiro` hoje link dinheiro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `central-layout` central layout | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-listar` empresa listar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-criar` empresa criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-editar` empresa editar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-pausar` empresa pausar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-desativar` empresa desativar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-inativa-pausa` empresa inativa pausa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-busca-acento` empresa busca acento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-form-invalido` empresa form invalido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-listar` loja listar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-editar` loja editar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-empresa-existente` loja empresa existente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-nova-empresa` loja nova empresa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-link-copiar` loja link copiar | Empório Vila Nova (recém-criada, implantação) |  |  |
| `loja-modulo-dependencia` loja modulo dependencia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-whatsapp-modos` loja whatsapp modos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-obrigatorios` loja obrigatorios | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-responsavel` loja responsavel | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `carteira-filtro` carteira filtro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `carteira-proximo-passo` carteira proximo passo | Empório Vila Nova (recém-criada, implantação) |  |  |
| `loja-link-direto` loja link direto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-nota` loja nota | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-ficha-falha` loja ficha falha | Empório Vila Nova (recém-criada, implantação) |  |  |
| `loja-criacao-falha` loja criacao falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-gerente` empresa gerente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `loja-criar-so-zippy` loja criar so zippy | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `loja-filtro-reload` loja filtro reload | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `empresa-edicao-dupla` empresa edicao dupla | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `loja-painel-retorno` loja painel retorno | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cadastro-chips` cadastro chips | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-quadro` acomp quadro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-link` acomp link | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lead-criar` lead criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lead-parecido` lead parecido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lead-mesma-loja` lead mesma loja | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lead-outra-loja` lead outra loja | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `lead-obrigatorio` lead obrigatorio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lead-409` lead 409 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `proposta-rascunho` proposta rascunho | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `proposta-preco-tabela` proposta preco tabela | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `proposta-zero` proposta zero | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `proposta-estados` proposta estados | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `proposta-enviar` proposta enviar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `proposta-versao` proposta versao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `proposta-data` proposta data | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atividade-agendar` atividade agendar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atividade-concluir` atividade concluir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atividade-reagendar` atividade reagendar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atividade-prioridade` atividade prioridade | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-sinalizar` quadro sinalizar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `audio-revisar` audio revisar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `audio-ambiguidade` audio ambiguidade | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `audio-evidencias` audio evidencias | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `audio-texto-vazio` audio texto vazio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `audio-servico` audio servico | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `audio-rejeitar` audio rejeitar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `intel-amostra-pequena` intel amostra pequena | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `intel-sem-dados` intel sem dados | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-acesso` acomp acesso | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acomp-reload` acomp reload | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `lead-duplo` lead duplo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `atividade-conflito` atividade conflito | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `proposta-whatsapp` proposta whatsapp | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acomp-quadro-mobile` acomp quadro mobile | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-status` ficha status | Empório Vila Nova (recém-criada, implantação) |  |  |
| `ficha-bloqueio-prioridade` ficha bloqueio prioridade | Tapiocaria Mandacaru (suspensa/bloqueada) |  |  |
| `ficha-responder-prioridade` ficha responder prioridade | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-falha-paga` ficha falha paga | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-atraso-soma` ficha atraso soma | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-combinado` ficha combinado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-historico` ficha historico | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-bloquear` ficha bloquear | Tapiocaria Mandacaru (suspensa/bloqueada) | passo do dono (ver o caminho) |  |
| `ficha-implantacao-passo` ficha implantacao passo | Empório Vila Nova (recém-criada, implantação) |  |  |
| `ficha-implantacao-travado` ficha implantacao travado | Empório Vila Nova (recém-criada, implantação) |  |  |
| `ficha-implantacao-espera` ficha implantacao espera | Empório Vila Nova (recém-criada, implantação) |  |  |
| `ficha-teste-15` ficha teste 15 | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-conversa-avulso` ficha conversa avulso | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-conversa-contato` ficha conversa contato | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-contato-duplicado` ficha contato duplicado | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-conversa-canal` ficha conversa canal | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-conversa-reenvio` ficha conversa reenvio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-conversa-modelo` ficha conversa modelo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-modulo-manter` ficha modulo manter | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-mapa` ficha modulo mapa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-desfazer` ficha modulo desfazer | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-motivo` ficha modulo motivo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-cortesia` ficha modulo cortesia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-cobrado` ficha modulo cobrado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-extra-desconto` ficha extra desconto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-extra-invalido` ficha extra invalido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-extra-remover` ficha extra remover | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-parcial` ficha modulo parcial | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-modulo-link-falha` ficha modulo link falha | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-plano-grupos` ficha plano grupos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-plano-prevista` ficha plano prevista | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-plano-pago-fora` ficha plano pago fora | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-plano-isentar` ficha plano isentar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-plano-isencao-prazo` ficha plano isencao prazo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-plano-vencimento` ficha plano vencimento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-plano-encerrar-teste` ficha plano encerrar teste | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-plano-mudar` ficha plano mudar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-cliente-bloqueado` ficha cliente bloqueado | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-trocar-loja` ficha trocar loja | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-cobranca-conflito` ficha cobranca conflito | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-modulo-painel` ficha modulo painel | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-tres-abas` ficha tres abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `planos-redirecionar` planos redirecionar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `catalogo-criar` catalogo criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `catalogo-editar` catalogo editar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `catalogo-extra` catalogo extra | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `catalogo-anual-zero` catalogo anual zero | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `catalogo-mrr` catalogo mrr | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `catalogo-recomendacao` catalogo recomendacao | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `catalogo-avulso-falha` catalogo avulso falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-mes` dinheiro mes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-conta-criar` dinheiro conta criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-conta-editar` dinheiro conta editar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-conta-pagar` dinheiro conta pagar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-conta-cancelar` dinheiro conta cancelar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-mes-futuro` dinheiro mes futuro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-assinatura-antiga` dinheiro assinatura antiga | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `dinheiro-contas-falha` dinheiro contas falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-criar` assinatura criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-alterar` assinatura alterar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-bloquear` assinatura bloquear | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-sem-situacao` assinatura sem situacao | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-cancelar-retomar` assinatura cancelar retomar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `liberacao-cortesia` liberacao cortesia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `liberacao-preco` liberacao preco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-conta-zero` dinheiro conta zero | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-cliente` dinheiro cliente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `dinheiro-reload` dinheiro reload | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-previsao-corrida` assinatura previsao corrida | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `dinheiro-pagar-duplo` dinheiro pagar duplo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `assinatura-loja` assinatura loja | Pastel da Feira (em teste, vencendo) | passo do dono (ver o caminho) |  |
| `dinheiro-layout` dinheiro layout | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `usuarios-redirecionar` usuarios redirecionar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pessoas-lista` pessoas lista | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pessoas-sem-vinculo` pessoas sem vinculo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pessoas-nunca-entrou` pessoas nunca entrou | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pessoas-inatividade` pessoas inatividade | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pessoas-gerente-empresa` pessoas gerente empresa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `convite-loja` convite loja | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `convite-empresa` convite empresa | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) | com a Cantina — Santa Mônica como a segunda loja |
| `convite-permissoes` convite permissoes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `convite-obrigatorio` convite obrigatorio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `convite-servidor` convite servidor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `vinculo-confirmar` vinculo confirmar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `vinculo-solicitar` vinculo solicitar | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `vinculo-revogar` vinculo revogar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `chamados-listar` chamados listar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chamados-sla` chamados sla | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chamados-responder` chamados responder | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `chamados-vazio` chamados vazio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chamados-resolver` chamados resolver | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `chamados-carga` chamados carga | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chamados-envio-falha` chamados envio falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pessoas-central` pessoas central | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `chamados-reload` chamados reload | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chamados-ao-vivo` chamados ao vivo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `convite-whatsapp-email` convite whatsapp email | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `chamados-ajuda` chamados ajuda | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pessoas-chamados-layout` pessoas chamados layout | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-resumo` pag resumo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-ambiente` pag ambiente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-ativar-sandbox` pag ativar sandbox | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pag-lojas-conectar` pag lojas conectar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pag-alertas` pag alertas | Kaigan Sushi (Morada da Colina) |  |  |
| `pag-carga-parcial` pag carga parcial | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-infinitepay` pag infinitepay | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pag-infinitepay-tag` pag infinitepay tag | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-infinitepay-chave` pag infinitepay chave | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `plataforma-cards` plataforma cards | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `plataforma-sem-dados` plataforma sem dados | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `meta-app` meta app | Forno da Serra Pizzaria (Santa Mônica) | conta Meta, provedor fiscal de homologação |  |
| `meta-app-obrigatorio` meta app obrigatorio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `wa-diagnosticar` wa diagnosticar | Forno da Serra Pizzaria (Santa Mônica) | conta Meta |  |
| `wa-principal` wa principal | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `wa-ativar-diagnostico` wa ativar diagnostico | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `wa-duplicado` wa duplicado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `wa-destino` wa destino | Forno da Serra Pizzaria (Santa Mônica) | provedor fiscal de homologação |  |
| `ifood-config` ifood config | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-conectar` ifood conectar | Forno da Serra Pizzaria (Santa Mônica) | merchant iFood de teste | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-merchant-invalido` ifood merchant invalido | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-entrega` ifood entrega | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-transferir` ifood transferir | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) | com a Cantina — Santa Mônica como a segunda loja; precisa do merchant iFood na loja (ver revezamento) |
| `ifood-revogar` ifood revogar | Forno da Serra Pizzaria (Santa Mônica) | merchant iFood de teste | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-diagnostico` ifood diagnostico | Forno da Serra Pizzaria (Santa Mônica) | merchant iFood de teste | precisa do merchant iFood na loja (ver revezamento) |
| `experience-localizacao` experience localizacao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `experience-coordenadas` experience coordenadas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `experience-carga` experience carga | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `experience-so-gestao` experience so gestao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ifood-so-gestao` ifood so gestao | Forno da Serra Pizzaria (Santa Mônica) | merchant iFood de teste | precisa do merchant iFood na loja (ver revezamento) |
| `pag-ambiente-reload` pag ambiente reload | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-ambiente-corrida` pag ambiente corrida | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `experience-publica` experience publica | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ifood-pedido` ifood pedido | Cantina Nonna Lúcia — Centro | merchant iFood de teste | com a Cantina — Santa Mônica como a segunda loja; precisa do merchant iFood na loja (ver revezamento) |
| `integracoes-layout` integracoes layout | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-redirecionar` ia redirecionar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-abrir` ia abrir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-ordenar` ia ordenar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-cadeia-vazia` ia cadeia vazia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-nunca-pago` ia nunca pago | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-modelo-desligado` ia modelo desligado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-limite-diario` ia limite diario | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-adicionar` ia adicionar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-provedor-url` ia provedor url | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-headers` ia headers | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-chave-salvar` ia chave salvar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-chave-servidor` ia chave servidor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-chave-formato` ia chave formato | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-chave-sem-cifra` ia chave sem cifra | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-chave-recusada` ia chave recusada | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-chave-modelo-503` ia chave modelo 503 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-chave-apagar` ia chave apagar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-testar-item` ia testar item | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-fallback` ia fallback | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-falha-corrigir` ia falha corrigir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-religar` ia religar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-modelos-busca` ia modelos busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-uso-periodo` ia uso periodo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-uso-sem-preco` ia uso sem preco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-uso-top20` ia uso top20 | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-preco-editar` ia preco editar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-carga-falha` ia carga falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-salvar-rede` ia salvar rede | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-cliente` ia cliente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-rascunho-reload` ia rascunho reload | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-409` ia 409 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-diagnostico-modelo` ia diagnostico modelo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ia-grafico-acessivel` ia grafico acessivel | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-queda-forte` hoje queda forte | Empório Vila Nova (recém-criada, implantação) |  |  |
| `hoje-sem-saude` hoje sem saude | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `hoje-dispensar` hoje dispensar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-passagem` acomp passagem | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-passagem-sem-catalogo` acomp passagem sem catalogo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-passagem-409` acomp passagem 409 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acomp-passagem-422` acomp passagem 422 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acomp-receita-risco` acomp receita risco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-semana-unica` acomp semana unica | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-sino` acomp sino | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-regra-previa` acomp regra previa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-regra-minmax` acomp regra minmax | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-regra-filtrar` acomp regra filtrar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-regra-impacto` acomp regra impacto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-regra-versao` acomp regra versao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acomp-equipe-passar` acomp equipe passar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-equipe-assumir` acomp equipe assumir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `acomp-equipe-lotes` acomp equipe lotes | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `acomp-equipe-cobrar` acomp equipe cobrar | Forno da Serra Pizzaria (Santa Mônica) | provedor fiscal de homologação |  |
| `cancelamento-ofertas` cancelamento ofertas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelamento-pausa-divida` cancelamento pausa divida | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelamento-registrar` cancelamento registrar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelamento-retorno-falha` cancelamento retorno falha | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `cancelamento-saida` cancelamento saida | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-dados-parciais` ficha dados parciais | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-combinado-criar` ficha combinado criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-combinado-vazio` ficha combinado vazio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-janela-whatsapp` ficha janela whatsapp | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-janela-mudou` ficha janela mudou | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-whatsapp-pessoal` ficha whatsapp pessoal | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `ficha-msg-sem-rede` ficha msg sem rede | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-msg-troca-destino` ficha msg troca destino | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-remover-contato` ficha remover contato | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-ordem` ficha modulo ordem | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-extra-teste` ficha extra teste | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-modulo-status` ficha modulo status | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-cobranca-mandar` ficha cobranca mandar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-encerrar-sem-lista` ficha encerrar sem lista | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-encerrar-confirmar` ficha encerrar confirmar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-encerrar-sem-plano` ficha encerrar sem plano | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ficha-mudar-fim-periodo` ficha mudar fim periodo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-mudar-igual` ficha mudar igual | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-mudar-corrida` ficha mudar corrida | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ficha-fim-teste-nao-bloqueia` ficha fim teste nao bloqueia | Pastel da Feira (em teste, vencendo) |  |  |
| `ficha-operando-sem-dado` ficha operando sem dado | Adega Esquina 24 (Lagoinha) |  |  |
| `ficha-historico-marcos` ficha historico marcos | Empório Vila Nova (recém-criada, implantação) |  |  |
| `assinatura-filtros` assinatura filtros | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-excedente` assinatura excedente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `liberacao-remover` liberacao remover | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `liberacao-aguardando` liberacao aguardando | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `assinatura-enviar` assinatura enviar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `assinatura-enviar-falha` assinatura enviar falha | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pag-app-salvar` pag app salvar | Forno da Serra Pizzaria (Santa Mônica) | conta de pagamento de teste (MP/InfinitePay) |  |
| `pag-conta-zippy` pag conta zippy | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pag-app-obrigatorios` pag app obrigatorios | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-transacoes-filtro` pag transacoes filtro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-paginacao` pag paginacao | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-webhook-reprocessar` pag webhook reprocessar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pag-conciliar` pag conciliar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pag-politicas` pag politicas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pag-politicas-rascunho` pag politicas rascunho | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-uso-falha` ia uso falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-uso-tabela` ia uso tabela | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ia-sem-simulacao` ia sem simulacao | Forno da Serra Pizzaria (Santa Mônica) | provedor fiscal de homologação |  |
| `ia-envelope-422` ia envelope 422 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |

## mesas

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `cfg-abrir` Abrir Configurações › Mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-ligar` Ligar o Mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-desligar` Desligar o Mesas e conferir as telas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-capitulo-url` Capítulo pela URL | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-em-construcao` Capítulos ainda não feitos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-modo-direto` Pedido do cliente vai direto | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `cfg-modo-garcom` Todo pedido do celular passa pelo garçom | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `cfg-regra-criar` Criar regra por preço | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-regra-limite-preco` Preço exatamente igual ao da regra | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-regra-ordem` Ordem das regras | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-regra-apagar` Apagar todas as regras | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-regra-sem-condicao` Regra sem estação, categoria nem preço | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-escalonar` Limites do tempo para subir a aprovação | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-escalonar-quem` Quem recebe o pedido parado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-escalonar-real` Pedido sem resposta sobe | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `cfg-estacao-sem-bar` Loja sem bar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-estacao-religar` Religar cozinha ou bar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-sem-painel` Estação sem painel | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-estacao-nome` Nome da estação vazio ou longo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-estacao-tempo` Tempo esperado da estação | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-estacao-extra` Ligar estação extra (forno) | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-estacao-desligar-com-fila` Desligar estação com pedido na fila | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-categoria-rota` Mandar categoria para uma estação | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `cfg-excecao` Exceção por produto e duas etapas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-excecao-remover` Remover exceção | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-sem-cardapio` Loja sem cardápio | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-cardapio-falha` Cardápio não carrega | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-retirada-modo` Escolher quem leva o prato | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-retirada-depende` Quem leva por estação e por prato | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-retirada-escolha-cliente` Cliente pode escolher buscar | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `cfg-ponto` Marcar o ponto de retirada na planta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-ponto-sem-planta` Marcar ponto sem planta publicada | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-ponto-removido-planta` Balcão do ponto apagado na planta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-entrega-sozinha` Fechar a entrega sozinho | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `cfg-painel-tv` Modo da tela do painel | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-salvar-erro` Falha ao salvar configuração | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-carregar-erro` Falha ao carregar configurações | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-sem-modulo` Loja sem o módulo Mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  | loja sem o módulo |
| `cfg-sem-permissao` Garçom tenta configurar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-duas-abas` Duas pessoas mudando configuração | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-cliques-seguidos` Cliques rápidos no contador | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-excecao-duas-gravacoes` Exceção grava em duas chamadas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `cfg-visual` Configurações em tela menor e tema | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-entrada` Abrir Montar o salão sem rascunho local | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-ideia` Começar de uma ideia | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-foto` Opção de foto ou planta do arquiteto | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-modelo` Usar um modelo pronto | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-modelos-todos` Cada modelo passa na conferência | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-trocar-rascunho` Trocar rascunho com mudanças | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-continuar` Reabrir de onde parei | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-por-mesa` Pôr uma mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-por-varias` Pôr várias mesas onde não cabem | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-colisao` Soltar mesa em cima de outra | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-porta-fora-parede` Porta e janela só na parede | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-porta-ajustes` Ajustar porta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-contorno` Puxar cantos e desenhar parede | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-area` Criar, renomear e colorir área | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-numero-repetido` Número de mesa repetido | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-renumerar` Renumerar mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-selecao-teclado` Atalhos de seleção | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-desfazer` Voltar e refazer | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-andar-novo` Criar, renomear e tirar andar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-conferencia` Lista do que conferir | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-andar-sem-escada` Segundo andar sem escada | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-ver-como-garcom` Ver como o garçom vê | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-salvar` Salvar rascunho no servidor | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-salvar-offline` Salvar sem conexão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-abrir-sem-servidor` Abrir o editor com servidor fora | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-um-falha` Só a leitura da publicada falha | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-publicar` Usar no salão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-publicar-sem-porta` Publicar sem porta de entrada ou sem mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-publicar-com-erros` Publicar com problemas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-publicar-sem-mudanca` Publicar sem mudanças | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-publicar-mesa-aberta` Tirar mesa que está em uso | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-publicar-renumera-aberta` Mudar lugar e número de mesa aberta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-publicar-offline` Conexão cai ao publicar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-conflito-publicada` Outro gestor publicou enquanto eu editava | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-conflito-rascunho` Dois salvando o mesmo rascunho | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-duas-abas-local` Duas abas no mesmo navegador | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-sem-loja` Sem estabelecimento escolhido | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-troca-loja` Rascunho é por loja | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-permissao` Quem monta o salão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pl-chega-no-app` Planta nova no celular do garçom | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `pl-visual` Editor em notebook | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-abrir` Abrir o Salão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-carregando` Carregamento | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-sem-planta` Loja sem planta publicada | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-erro` Falha ao carregar o salão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-erro-planta` Falha só na planta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-permissao` Usuário sem Mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-menu-perfil` Menu por perfil | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-visoes` Mapa, Lista e Cartões | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-lista-grupos` Agrupar a lista | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-andares` Trocar de andar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-um-andar` Loja de um andar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-zoom` Zoom do mapa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-busca` Buscar mesa ou cliente | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-filtros` Filtros | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-filtro-troca-andar` Filtro de área ao trocar de andar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-filtro-alerta` Só mesas com alerta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-ocupacao` Ocupação acima de 85% | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-tempo-cor` Cor do tempo de mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-alertas-tecla` Passar pelos alertas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-painel-alertas` Mais de 12 alertas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-painel-resolver` Resolver pelo painel | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-painel-garcom` Atendimentos por garçom | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-painel-recolher` Recolher painel e atalhos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-atalho-no-campo` Atalhos não disparam digitando | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-escolher-mesa` Modo de escolher mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-escolher-outro-andar` Escolha em outro andar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-preferencias-loja` Preferências ao trocar de loja | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `sal-tempo-real` Salão atualiza sozinho | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `sal-duas-janelas` Mudança em outra janela | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-offline` Cair a rede com o salão aberto | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-muitas-mesas` Salão grande em notebook | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `sal-contadores` Contadores do menu | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir` Abrir uma mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir-pessoas-limite` Pessoas além da capacidade | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir-sem-garcom` Nenhum garçom com ponto aberto | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir-ponto-ao-vivo` Garçom bate o ponto com a tela aberta | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `m-abrir-conta-pessoa` Conta por pessoa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir-qr` Botão QR no fluxo de abrir | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir-depois` Botões depois de abrir | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-reserva-chegou` Abrir mesa reservada | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-reserva-outro` Outro grupo na mesa reservada | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-reserva-sem-responder` Abrir sem responder se é a reserva | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-painel` Painel da mesa ocupada | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-navegar` Ir para outra mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-url-invalida` Mesa inexistente na URL | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-falha-itens` Falha ao ler pedidos da mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-incluir-pessoa` Incluir pessoa com alergia | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-pessoas-nome-igual` Duas pessoas com o mesmo primeiro nome | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `m-pessoa-celular` Cliente entra pelo celular | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp, celular para ler QR |  |
| `m-juntar` Juntar duas mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-juntar-regras` Condições para juntar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-juntar-garcons` Juntar mesas de garçons diferentes | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-juntar-capacidade` Indicador de lugares | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-separar` Separar mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-transferir-mesa` Transferir para outra mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-transferir-sem-motivo` Transferir exige motivo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-transferir-limite` Destinos oferecidos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-transferir-garcom` Passar para outro garçom | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-garcom-avisado` Garçom recebe a mesa | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `m-chamar` Abrir um chamado pela web | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-chamado-tratar` Atender, passar e concluir chamado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-chamado-celular` Chamado vindo do cliente | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `m-chamado-duplo` Duplo clique em Concluir | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-agora` Ordem do bloco Agora | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-aprovar` Aprovar pedido na mesa | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `m-levar` Entregar itens prontos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-cobrar-cozinha` Cobrar atraso | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-acao-sem-web` Ações que ainda não existem na web | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-versao-velha` Mesa mudada por outra pessoa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir-dois` Dois abrem a mesma mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-abrir-offline` Abrir mesa sem rede | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-permissao` Ações com usuário só de ver | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `m-visual` Painel da mesa cheio | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-abrir` Quadro de pedidos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-vazio` Quadro sem pedidos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-busca` Buscar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-agrupar` Agrupar por mesa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-mostrar` Filtro Mostrar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-atraso` Quando o pedido é atrasado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-parado` Novo parado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-prontos-esperando` Contador de prontos esperando | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-pediram-ajuda` Contador de ajuda | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-aprovar` Aprovar no quadro | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `p-recusar` Recusar com motivo | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `p-avisar-atraso` Avisar a mesa do atraso | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `p-cobrar` Cobrar a cozinha | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-avisar-pronto` Avisar de novo que está pronto | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `p-chamar-garcom` Chamar o garçom | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `p-cortesia` Dar cortesia em pedido atrasado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-trocar-estacao` Trocar de estação | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-passar-garcom` Passar para outro garçom | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-entregue` Marcar entregue | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-cancelar` Cancelar item com motivo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-cancelar-garcom` Quem pode cancelar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-menu-gestor` Opções só de gestor | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-multi` Selecionar vários | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-multi-aprovar` Aprovar em lote misturado | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `p-lote-falha-parcial` Falha em parte do lote | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-erro-acao` Ação sem rede | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-erro-carregar` Falha ao carregar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-historico` Ver o histórico | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-concorrencia` Dois mexendo no mesmo item | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-duplo-clique` Duplo clique na ação principal | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `p-chega-sozinho` Pedido do cliente chega ao quadro | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `p-visual` Quadro cheio | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-abrir` Painel da cozinha | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-vazio` Colunas vazias | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-abas` Trocar e lembrar a estação | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-comecar` Começar e terminar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-item` Marcar item a item | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-arrastar` Arrastar entre colunas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-cores` Cor por tempo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-entrada-principal` Principal espera a entrada | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `c-alergia` Alergia e observação | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-cobranca-expira` Aviso de cobrança e recado | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-quem-faz` Quem faz | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-saiu` Quem pode marcar saída | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-entregue-cliente` Cliente busca no balcão | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `c-voltar-passo` Voltar para Novos ou Preparando | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-voltar-ultimo` Voltar o último | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-voltar-limite` Histórico de 20 passos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-quem-leva` Trocar quem leva | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-um-por-item` Um por item | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-total` Total para fazer | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-cancelar` Cancelar item na cozinha | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-cancelar-perm` Cozinha não cancela | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-acesso` Quem entra | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-so-bar` Usuário só do bar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-ver-mesa` Ver a mesa no salão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-som` Som de novo e atraso | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `c-painel-tv` Tela do painel | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-painel-sem-rede` Sem conexão no painel | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-desatualizado` Falha de atualização fora do painel | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-tudo-pronto-falha` Tudo pronto com falha parcial | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-concorrencia` Duas telas de cozinha | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-cancelado-enquanto` Cancelado enquanto prepara | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `c-pedido-chega` Pedido novo ao vivo | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `c-saiu-para-garcom` Pronto avisa o garçom | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `c-visual` Cozinha cheia em TV e notebook | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-abrir` Central de pendências | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-vazio` Nada pendente | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-secoes` Prioridade e tempo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-filtros` Filtrar por grupo e garçom | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-atender` Atender chamado pela central | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `pe-aprovar` Aprovar pela central | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `pe-abrir-mesa` Abrir a mesa da pendência | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-fallback` Central indisponível | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-erro` Falha ao agir | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-duplo` Dois atendem a mesma pendência | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-abrir` Alertas por gravidade | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-vazio` Sem alertas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-silenciar` Silenciar 10 minutos | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-silencio-volta` Fim do silêncio | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-autorizar` Autorizar pedido do garçom | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `al-negar` Negar exige motivo | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `al-sem-pedidos` Sem autorizações | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-limites` Quando avisar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-limites-efeito` Limite novo vale no salão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-limites-cliques` Cliques rápidos nos limites | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-limites-erro` Quem muda os limites | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-autorizar-permissao` Garçom não se autoautoriza | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `al-autorizar-offline` Autorizar sem rede | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `pe-chamado-garcom-atende` Atendido no app some aqui | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) |  |
| `pe-visual` Pendências em coluna estreita | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-pedir-conta` Pedir a conta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-conta-celular` Cliente pede a conta | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `e-conta-numeros` Números da conta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-sem-caixa` Conta indisponível | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-caixa` Ir ao Caixa pelo menu | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-encerrar` Encerrar mesa paga | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-encerrar-saldo` Encerrar com saldo exige motivo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-encerrar-falha-conta` Encerrar quando a conta não carregou | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-encerrar-cozinha` Encerrar com item em preparo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-encerrar-chamado` Encerrar com chamado aberto | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-limpar` Marcar como limpa | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-limpeza-regras` Mesa em limpeza não abre | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-juntas` Encerrar mesas juntas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-encerrar-offline` Encerrar sem rede | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-encerrar-concorrencia` Pedido novo enquanto encerra | Casa Umuarama Bistrô & Bar (Umuarama) | celular de teste no WhatsApp |  |
| `e-pagar-e-encerrar` Caixa recebe enquanto encerra | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-permissao` Quem encerra com saldo | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-valor-limite` Saldo de centavos e conta alta | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-celular-depois` Celular do cliente após encerrar | Casa Umuarama Bistrô & Bar (Umuarama) | celular para ler QR |  |
| `e-provisorias` Telas de gestão em construção | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-provisorias-permissao` Quem entra nas telas de gestão | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `e-visual` Modal de encerrar | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |

## modo-comando

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `entrar` entrar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `minimizar` minimizar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-nao-restaurante` loja nao restaurante | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido` novo pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `loja-vazia` loja vazia | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `carga-falha` carga falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sem-visualizar` sem visualizar | Pão da Praça Padaria e Café (Martins) | passo do dono (ver o caminho) | loja sem o módulo |
| `sem-criar` sem criar | Pão da Praça Padaria e Café (Martins) | passo do dono (ver o caminho) | loja sem o módulo |
| `sem-atribuir-topo` sem atribuir topo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `foco-reload` foco reload | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `trocar-loja` trocar loja | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `troca-loja-lenta` troca loja lenta | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `janela-expediente` janela expediente | Adega Esquina 24 (Lagoinha) | passo do dono (ver o caminho) |  |
| `capa-responsiva` capa responsiva | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `buscar-campos` buscar campos | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `filtros-fase` filtros fase | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `filtros-origem` filtros origem | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `filtros-modalidade` filtros modalidade | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atalhos-filtros` atalhos filtros | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `estilo-mapa` estilo mapa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `mapa-denso` mapa denso | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sem-coordenada` sem coordenada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-pin` ifood pin | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `raio` raio | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `contagem-filtros` contagem filtros | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atraso-relogio` atraso relogio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `busca-acentos` busca acentos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pins-sobrepostos` pins sobrepostos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sem-centro` sem centro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `mapa-sem-rede` mapa sem rede | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pedido-outra-loja` pedido outra loja | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) | com a Cantina — Santa Mônica como a segunda loja |
| `filtros-troca` filtros troca | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `escape-foco` escape foco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pedido-finalizado-fora` pedido finalizado fora | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ifood-localizacao` ifood localizacao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `lista-mobile` lista mobile | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-um` rota um | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-varios` rota varios | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-pedido` rota pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-camadas` rota camadas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-limpar` rota limpar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-ocupado` rota ocupado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-offline` rota offline | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-alheia` rota alheia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-ifood` rota ifood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `rota-ancoras` rota ancoras | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-ancora-unica` rota ancora unica | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-busca` rota busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-vazia` rota vazia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-sem-outros` rota sem outros | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-resumo` rota resumo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-recusada` rota recusada | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-reordenar-falha` rota reordenar falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-trava-falha` rota trava falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-notificacao-falha` rota notificacao falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-duplo-clique` rota duplo clique | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-sem-permissao` rota sem permissao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-reload` rota reload | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-pedido-tomado` rota pedido tomado | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-motoboy-offline` rota motoboy offline | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-aceite` rota aceite | Forno da Serra Pizzaria (Santa Mônica) | celular com o app ZippyBoy |  |
| `rota-recusa` rota recusa | Forno da Serra Pizzaria (Santa Mônica) | celular com o app ZippyBoy |  |
| `rota-direta` rota direta | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-mobile` rota mobile | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-fila` editar fila | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `travar-destravar` travar destravar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `transferir-direto` transferir direto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `transferir-aprovar` transferir aprovar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `transferir-rejeitar` transferir rejeitar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `devolver-fila` devolver fila | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `seguir-gps` seguir gps | Forno da Serra Pizzaria (Santa Mônica) | celular para ler QR |  |
| `trajetoria` trajetoria | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `entrega-atual-fixa` entrega atual fixa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `trava-remocao` trava remocao | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `retomar-fila` retomar fila | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `retorno-loja` retorno loja | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `status-retorno` status retorno | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `fila-ifood` fila ifood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `gps-ausente` gps ausente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `transferir-sem-destino` transferir sem destino | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `editar-parcial` editar parcial | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `transferir-falha` transferir falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aprovar-falha` aprovar falha | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `fila-leitura` fila leitura | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `fila-recarregar` fila recarregar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `fila-versao` fila versao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `transferir-duas-decisoes` transferir duas decisoes | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-recente` gps recente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `fila-app-edicao` fila app edicao | Forno da Serra Pizzaria (Santa Mônica) | celular com o app ZippyBoy |  |
| `fila-longa` fila longa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-atual` concluir atual | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-retirada` concluir retirada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-manual` concluir manual | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelar-pedido` cancelar pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `reabrir-pedido` reabrir pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-fila-fora-ordem` concluir fila fora ordem | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-bloqueada` concluir bloqueada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-ifood` concluir ifood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `encerrado-auto` encerrado auto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pagamento-detalhe` pagamento detalhe | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `codigo-entrega` codigo entrega | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `motivo-vazio` motivo vazio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `itens-detalhe` itens detalhe | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-reordenar-falha` concluir reordenar falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-duplo` concluir duplo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-falha` historico falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `desfecho-sem-editar` desfecho sem editar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `desfecho-recarregar` desfecho recarregar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-app-painel` concluir app painel | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `desfecho-caixa` desfecho caixa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `detalhe-mobile` detalhe mobile | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abrir-atencao` abrir atencao | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-atencao` historico atencao | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `selecionar-todos` selecionar todos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-mapa` atencao mapa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-motivo` atencao motivo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-destino` atencao destino | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-devolucao` atencao devolucao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `atencao-acao-bloqueada` atencao acao bloqueada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `notificacao-carga` notificacao carga | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `notificacao-novo` notificacao novo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `notificacao-entregue` notificacao entregue | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `notificacao-muitas` notificacao muitas | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `atencao-sem-gps` atencao sem gps | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-conflito` atencao conflito | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `atencao-parcial` atencao parcial | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `atencao-rede` atencao rede | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-sem-acao` atencao sem acao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `notificacao-preferencia` notificacao preferencia | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `notificacao-loja` notificacao loja | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) | com a Cantina — Santa Mônica como a segunda loja |
| `atencao-dois-gerentes` atencao dois gerentes | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `motoboy-desconecta` motoboy desconecta | Forno da Serra Pizzaria (Santa Mônica) | celular com o app ZippyBoy |  |
| `realtime-reconectar` realtime reconectar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `avisos-sobrepostos` avisos sobrepostos | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `chat-cliente` chat cliente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chat-motoboy` chat motoboy | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chat-ifood` chat ifood | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp | precisa do merchant iFood na loja (ver revezamento) |
| `chat-familias` chat familias | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chat-montagem` chat montagem | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chat-sem-familia` chat sem familia | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `chat-falha` chat falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chat-sem-whatsapp` chat sem whatsapp | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `chat-esc` chat esc | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `chat-pedido-troca` chat pedido troca | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `chat-whatsapp` chat whatsapp | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `chat-zippyboy` chat zippyboy | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `chat-tema` chat tema | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aguardando-visibilidade` aguardando visibilidade | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-acesso` aguardando acesso | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-nove` aguardando nove | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-urgencia` aguardando urgencia | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-aceitar` aguardando aceitar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-recusar` aguardando recusar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-loja-fechada` aguardando loja fechada | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-rede` aguardando rede | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aguardando-409` aguardando 409 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-troca-loja` aguardando troca loja | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-avisos-aceite` aguardando avisos aceite | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `manual-sem-raio` manual sem raio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `manual-sem-localizacao-loja` manual sem localizacao loja | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `manual-cardapio-adicionais` manual cardapio adicionais | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `manual-produto-esgotado` manual produto esgotado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `manual-quantidade` manual quantidade | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `manual-idempotencia` manual idempotencia | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `pin-selecionado` pin selecionado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pin-zoom-maximo` pin zoom maximo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pin-lista-alertas` pin lista alertas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-retirada-mesa` ifood retirada mesa | Casa Umuarama Bistrô & Bar (Umuarama) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `camera-troca-foco` camera troca foco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `camera-trajetoria-falha` camera trajetoria falha | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-trajeto-loja` rota trajeto loja | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-mais-25-pontos` rota mais 25 pontos | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `rota-sem-transito` rota sem transito | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-directions-indisponivel` rota directions indisponivel | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `fila-offline-identidade` fila offline identidade | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-sem-data` gps sem data | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-heartbeat` gps heartbeat | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-contato-12` gps contato 12 | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-nova-sessao` gps nova sessao | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-evento-antigo` gps evento antigo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-cem-motoboys` gps cem motoboys | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `gps-plataforma-push` gps plataforma push | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aguardando-motoboy-fase` aguardando motoboy fase | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-conclusao-oficial` ifood conclusao oficial | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `tracking-deduplicar` tracking deduplicar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `tracking-pendente` tracking pendente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `tracking-mais-seis` tracking mais seis | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `tracking-datas` tracking datas | Forno da Serra Pizzaria (Santa Mônica) | provedor fiscal de homologação |  |
| `tracking-tentativas` tracking tentativas | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `tracking-ifood-falha` tracking ifood falha | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `atencao-coletado` atencao coletado | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `atencao-prioridade` atencao prioridade | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-lote-incompativel` atencao lote incompativel | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `atencao-evento-antigo` atencao evento antigo | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `atencao-outra-loja` atencao outra loja | Cantina Nonna Lúcia — Centro | passo do dono (ver o caminho) | com a Cantina — Santa Mônica como a segunda loja |

## pedidos

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `novo-pedido-cardapio` Criar pedido de entrega pelo cardápio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-rascunho` Salvar rascunho e confirmar depois | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-texto-livre` Pedido digitado em texto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-cada-pagamento` Cada forma de pagamento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-adicionais` Grupos obrigatórios e máximo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-loja-sem-entrega` Entrega indisponível trava Criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-total-servidor` Total do servidor com taxa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-valor-com-milhar` Valor "1.234,56" no modo texto | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-valores-estranhos` Valor negativo, letras e troco menor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-sem-itens` Criar sem item nenhum | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-campos` Obrigatórios, textos longos e emoji | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-quantidade` Quantidade máxima e produto esgotado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-falha` Falha ao criar e repetir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-clique-duplo` Clique duplo em Criar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-cardapio-falha` Cardápio não carrega | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-permissao` Sem criar_pedido | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `novo-pedido-fecha-sem-querer` Fechar no meio do preenchimento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-abre-depois` O pedido criado abre em seguida | Empório Vila Nova (recém-criada, implantação) |  |  |
| `novo-pedido-dois-ao-mesmo-tempo` Produto esgota enquanto monta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `novo-pedido-aparece-fora` Pedido criado aparece no Caixa, Comando e cozinha | Forno da Serra Pizzaria (Santa Mônica) | impressora com o agente |  |
| `novo-pedido-aviso-cliente` Confirmação no WhatsApp | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `novo-pedido-visual` Janela de novo pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-colunas` Cada pedido na coluna certa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-filtro-canal` Filtrar por canal e modalidade | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `quadro-busca-ctrl-k` Buscar por número, nome e telefone | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `modo-gestor` Modo gestor e busca | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `finalizados-resumo` Faturado e contagem do dia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `gestor-encerrado` Encerrado automático no modo gestor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-canal-certo` Canal de cada origem | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `quadro-atraso` Prazo e atraso no card | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-vazio` Loja sem pedidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-cheio` Muitos pedidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-falha-de-carga` Estado do delivery não carrega | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-ao-vivo-caiu` Tempo real cai | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-sem-acesso` Sem Delivery.visualizar | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `quadro-troca-loja` Pedidos só da loja escolhida | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `quadro-filtros-recarregar` Filtros ao voltar para a tela | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `quadro-spotlight` "Mostrar só esses" e filtros | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-duas-pessoas` Mudança feita por outra pessoa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `quadro-pedido-novo-chega` Pedido do cardápio web e do WhatsApp chega | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp |  |
| `quadro-mesas-aba` Alternar Entrega e Mesas | Casa Umuarama Bistrô & Bar (Umuarama) |  |  |
| `quadro-visual` Quadro em 14", celular, claro e escuro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `confirmar-rascunho` Confirmar pedido em Novos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `aceitar-ifood` Aceitar pedido do iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `proximo-passo-ifood` Iniciar preparo e marcar pronto no iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `arrastar-confirmar` Arrastar rascunho para Preparando | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `arrastar-pulando` Pular ou voltar etapa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ifood-falta-preparo` Marcar pronto sem preparo iniciado | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `preparar-limite-8min` Aceite do iFood perto de vencer | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `preparar-clique-repetido` Clique repetido no mesmo card | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `preparar-falha` Falha ao confirmar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `preparar-sem-editar` Sem editar_pedido | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `preparar-sem-ifood` Sem permissão de operar iFood | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo; precisa do merchant iFood na loja (ver revezamento) |
| `preparar-recarregar-aguardando` Recarregar enquanto aguarda o iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `preparar-demora` iFood demora mais de 90 s | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `preparar-duas-abas` Duas pessoas confirmam | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `preparar-cancelado-pelo-cliente` Cancelamento chega enquanto opera | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `preparar-impressao` Comanda ao confirmar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `preparar-visual` Estados do card | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `montar-rota` Montar rota a partir do card | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `arrastar-para-rota` Arrastar entrega própria | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `saiu-sem-app` Marcar saída sem app do motoboy | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-pelo-card` Escolher motoboy no card de Prontos | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `despachar-pela-janela` Despachar de dentro do pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `retirada-no-balcao` Retirada confirmada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-motoboy-confirma` Com motoboy, só o app confirma a saída | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `retirada-so-finaliza` Retirada não vai para Na rua | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `retirada-um-clique` "Retirado" conclui sem perguntar nem cobrar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-offline` Nenhum motoboy online | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `rota-entregador-longo` Nome do entregador vazio ou longo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-falha-select` Falha ao atribuir pela janela do pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `saiu-falha` Falha ao marcar saída | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-sem-permissao` Sem atribuir_motoboy | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `rota-sem-editar` Sem editar_pedido no modal de rota | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `modal-recarregar` Fechar o modal no meio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-ja-atribuido` Outro atribui antes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `despachar-app-motoboy` Rota chega no app | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `despachar-ifood` Despachar iFood com logística própria e do iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `despachar-visual` Seletor de motoboy | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrega-manual-quadro` Marcar entregue na coluna Na rua | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `entrega-pelo-app` Motoboy conclui no app | Forno da Serra Pizzaria (Santa Mônica) | celular com o app ZippyBoy |  |
| `conclusao-manual-na-janela` Conclusão manual exige motivo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `nao-finaliza-com-motoboy` Pedido com motoboy não finaliza pelo painel | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `entregar-sem-pagar` Concluir não marca pago | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `motivo-so-espacos` Motivo só com espaços | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-falha` Falha ao concluir pelo quadro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-clique-duplo` Clique duplo ao concluir | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-sem-permissao` Usuário só leitura | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `concluir-estado-janela` A janela acompanha o novo estado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `encerramento-automatico` Pedido esquecido vira encerrado sem entrega | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `concluir-ja-concluido` Motoboy e atendente concluem juntos | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `entregue-no-financeiro` Efeito no Financeiro e no cliente | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `codigo-de-entrega` Código de entrega obrigatório | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `finalizados-visual` Coluna Finalizados | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ver-pedido` Abrir e conferir a nota | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelar-pedido` Cancelar pedido próprio | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `reimprimir` Reimprimir comanda | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `marcar-no-mapa` Ajustar localização do iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `abrir-conversa` Ir para a conversa | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ir-modo-comando` Ir para o Modo Comando | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelar-regras` Quando dá para cancelar | Forno da Serra Pizzaria (Santa Mônica) |  | precisa do merchant iFood na loja (ver revezamento) |
| `cancelar-pago` Cancelar pedido já pago | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelar-com-motoboy` Cancelar com motoboy a caminho | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `prazo-textos` Sem prazo, atrasado e entregue tarde | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `pedido-sem-dados` Sem telefone, itens, coordenada ou forma | Empório Vila Nova (recém-criada, implantação) |  |  |
| `nota-grande` 30 itens e observações longas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `detalhe-falha` Falha ao carregar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `cancelar-falha` Falha ao cancelar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `detalhe-permissoes` Botões por permissão | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `detalhe-esc` Esc fecha em camadas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `detalhe-muda-por-fora` Pedido muda com a janela aberta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `avisos-ao-cliente` Avisos ao cliente no pedido | Forno da Serra Pizzaria (Santa Mônica) | celular de teste no WhatsApp, provedor fiscal de homologação |  |
| `dados-ifood` Dados oficiais e retirada do iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `detalhe-visual` Janela do pedido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `avisos-abrir` Abrir a faixa de avisos | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `avisos-dispensar` Dispensar volta quando mudar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `avisos-janela-do-dia` Aviso antigo não polui | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `problema-no-card` Card com erro tem a ação certa | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `avisos-muitos` Mais de 6 pedidos num aviso | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `avisos-falha-consulta` Falha ao consultar avisos apaga a faixa | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `problema-tentar-de-novo` Tentar de novo e dispensar o erro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `avisos-sem-permissao` Quem não opera iFood | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `avisos-recarregar` Dispensados na sessão | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `aviso-resolvido-por-outro` Aviso resolvido em outro lugar | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `ifood-fora` Integração iFood parada | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) | precisa do merchant iFood na loja (ver revezamento) |
| `avisos-visual` Faixa e etiquetas | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `historico-hoje` Histórico do dia | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-dia-anterior` Navegar entre dias | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-por-hora` Filtrar por hora | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-numeros` KPIs batem | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-encerrado` Encerrado conta como cancelado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-virada` Noite e virada do dia | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `historico-vazio-e-200` Dia vazio e mais de 200 pedidos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-falha` Falha ao carregar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-permissao` Histórico só com acesso | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `historico-pedido-antigo-acoes` Abrir pedido antigo não permite mexer errado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-atualiza` Atualização a cada 15 s | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-troca-rapida` Trocar de dia rápido | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-bate-com-caixa` Histórico bate com Caixa e Financeiro | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `historico-visual` Gráfico e lista | Forno da Serra Pizzaria (Santa Mônica) |  |  |

## ponta-a-ponta

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `a1-entrar-gestor-no-painel-gerente-no-chrom` A1 · Entrar: gestor no painel, gerente no Chrome | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `a2-criar-empresa` A2 · Criar empresa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `a3-criar-loja-nome-tipo-empresa` A3 · Criar loja (nome, tipo, empresa) | Empório Vila Nova (recém-criada, implantação) |  |  |
| `a4-criar-loja-com-cnpj-identificador-repeti` A4 · Criar loja com CNPJ/identificador repetido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `a5-ligar-modulos-dos-8-testes-simulador-pla` A5 · Ligar módulos dos 8 testes + Simulador (plano de teste) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `a6-criar-gerente-e-gerar-link-de-1o-acesso` A6 · Criar gerente e gerar link de 1º acesso | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `a7-gerente-define-senha-voce-e-entra-no-chr` A7 · Gerente define senha (você) e entra no Chrome | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA | passo do dono (ver o caminho) |  |
| `b1-cadastro-tipo-endereco-coordenada-horari` B1 · Cadastro: tipo, endereço, coordenada, horário, raio, contato | Empório Vila Nova (recém-criada, implantação) |  |  |
| `b2-prontidao-parcial-salvar-sem-horario` B2 · Prontidão parcial: salvar sem horário | Empório Vila Nova (recém-criada, implantação) |  |  |
| `b3-coordenada-0-0-invalida` B3 · Coordenada 0,0 / inválida | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `b4-raio-0-e-sem-zonas` B4 · Raio 0 e sem zonas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `b5-prontidao-na-visao-gestao-get-api-gestao` B5 · Prontidão na visão gestão (GET api/gestao/.../prontidao) | Empório Vila Nova (recém-criada, implantação) |  |  |
| `b6-comecar-a-operar-com-item-faltando` B6 · "Começar a operar" com item faltando | Empório Vila Nova (recém-criada, implantação) |  |  |
| `b7-gestor-super-admin-tenta-iniciar-operaca` B7 · Gestor (super admin) tenta iniciar operação | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `b8-prontidao-100-gerente-clica-comecar-a-op` B8 · Prontidão 100% → gerente clica "Começar a operar" | Empório Vila Nova (recém-criada, implantação) |  |  |
| `c1-abrir-hoje` C1 · Abrir hoje | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `c2-abrir-fora-do-horario` C2 · Abrir fora do horário | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `c3-fechar-agora` C3 · Fechar agora | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `c4-excecao-de-horario-feriado-dia-especial` C4 · Exceção de horário (feriado/dia especial) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `d1-criar-categoria` D1 · Criar categoria | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `d2-editar-ativar-desativar-excluir-categori` D2 · Editar / ativar-desativar / excluir categoria | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `d3-criar-grupo-de-adicionais-complementos` D3 · Criar grupo de adicionais/complementos | Açaí do Parque (Tibery) |  |  |
| `d4-criar-produto-preco-imagem-grupo` D4 · Criar produto (preço, imagem, grupo) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `d5-editar-produto-trocar-preco-imagem` D5 · Editar produto / trocar preço / imagem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `d6-esgotar-disponibilidade-e-reativar` D6 · Esgotar (disponibilidade) e reativar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `d7-desativar-excluir-produto` D7 · Desativar / excluir produto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `d8-snapshot-do-cardapio` D8 · Snapshot do cardápio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e1-nome-publico-publicar` E1 · Nome público + publicar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e2-catalogo-publico-e-pagina-de-produto` E2 · Catálogo público e página de produto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e3-cotacao-endereco-dentro-do-raio` E3 · Cotação: endereço dentro do raio | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e4-cotacao-fora-do-raio-abaixo-do-minimo` E4 · Cotação: fora do raio / abaixo do mínimo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e5-pedido-de-entrega-pelo-cardapio-web` E5 · Pedido de entrega pelo cardápio web | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e6-pedido-de-retirada-pelo-cardapio-web` E6 · Pedido de retirada pelo cardápio web | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e7-pedido-com-loja-sem-whatsapp` E7 · Pedido com loja sem WhatsApp | Adega Esquina 24 (Lagoinha) |  | loja sem o módulo |
| `e8-loja-aceitar-recusar-o-pedido-web` E8 · Loja aceitar / recusar o pedido web | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e9-pronto-para-retirada` E9 · "Pronto para retirada" | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e10-pagamento-online-do-pedido-web` E10 · Pagamento online do pedido web | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e11-novo-codigo-trocar-telefone-cancelar-ped` E11 · Novo código / trocar telefone / cancelar pedido web | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `e12-reembolso-solicitar-aprovar-negar` E12 · Reembolso: solicitar, aprovar, negar | Kaigan Sushi (Morada da Colina) |  |  |
| `f1-pedido-manual-de-entrega-atendente` F1 · Pedido manual de entrega (atendente) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f2-pedido-manual-sem-raio-sem-coordenada` F2 · Pedido manual sem raio / sem coordenada | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f3-pedido-de-balcao-retirada-caixa` F3 · Pedido de balcão/retirada (Caixa) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f4-ciclo-de-status-aceitar-preparar-pronto` F4 · Ciclo de status: aceitar → preparar → pronto | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f5-editar-pedido-itens-endereco` F5 · Editar pedido (itens/endereço) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f6-cancelar-pedido` F6 · Cancelar pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f7-cancelar-pedido-ja-concluido` F7 · Cancelar pedido já concluído | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f8-travar-destravar-pedido` F8 · Travar / destravar pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `f9-encerrar-expediente-reabrir-encerrado` F9 · Encerrar expediente / reabrir encerrado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g1-vincular-motoboy-por-solicitacao-solicit` G1 · Vincular motoboy por solicitação: solicitar, gestão aprovar/recusar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g2-vincular-por-convite-gestao-convida-moto` G2 · Vincular por convite: gestão convida, motoboy aceita/recusa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g3-encerrar-vinculo` G3 · Encerrar vínculo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g4-perfil-veiculo-documentos-do-motoboy` G4 · Perfil / veículo / documentos do motoboy | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g5-turno-abrir-expediente-pre-requisito-de` G5 · Turno: abrir expediente (pré-requisito de despacho), trocar, encerrar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g6-remuneracao-padrao-da-loja` G6 · Remuneração padrão da loja | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g7-excecao-de-remuneracao-por-motoboy-volta` G7 · Exceção de remuneração por motoboy; voltar ao padrão | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `g8-trocar-modalidade-com-rota-ativa` G8 · Trocar modalidade com rota ativa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h1-atribuir-motoboy-ao-pedido-despachar` H1 · Atribuir motoboy ao pedido / despachar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h2-motoboy-aceita-a-oferta-simulador` H2 · Motoboy aceita a oferta (simulador) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h3-motoboy-recusa-oferta-expira-2-min` H3 · Motoboy recusa / oferta expira (~2 min) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h4-vagas-de-motoboy-esgotadas` H4 · Vagas de motoboy esgotadas | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h5-fila-com-varios-pedidos-reordenar` H5 · Fila com vários pedidos: reordenar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h6-concluir-o-atual-da-fila-chegou-na-loja` H6 · Concluir o atual da fila; "chegou na loja"; retomar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h7-saiu-para-entrega-entregue-concluir` H7 · Saiu para entrega → entregue → concluir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `h8-transferir-pedido-fila-entre-motoboys-ap` H8 · Transferir pedido/fila entre motoboys: aprovar/rejeitar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `i1-pedido-e-motoboy-aparecem-no-mapa` I1 · Pedido e motoboy aparecem no mapa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `i2-posicao-atualiza-mover-no-simulador` I2 · Posição atualiza (mover no simulador) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `i3-varios-motoboys-ao-mesmo-tempo` I3 · Vários motoboys ao mesmo tempo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `i4-presenca-expira-motoboy-offline` I4 · Presença expira / motoboy offline | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `j1-apontar-canal-de-teste-para-a-loja-gesta` J1 · Apontar canal de teste para a loja (gestão); canal "recebendo" | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `j2-cliente-manda-mensagem-chega-em-chats` J2 · Cliente manda mensagem → chega em Chats | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `j3-responder-o-cliente` J3 · Responder o cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `j4-respostas-rapidas-criar-editar-renderiza` J4 · Respostas rápidas: criar, editar, renderizar, usar, excluir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `j5-conversa-amarrada-ao-pedido-vincular` J5 · Conversa amarrada ao pedido / vincular | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `j6-aviso-de-despacho-ao-cliente` J6 · Aviso de despacho ao cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `j7-mensagens-com-o-motoboy-e-com-o-grupo-de` J7 · Mensagens com o motoboy e com o grupo de motoboys | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `k1-criar-cliente` K1 · Criar cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `k2-editar-cliente-trocar-nome` K2 · Editar cliente / trocar nome | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `k3-enderecos-criar-editar-excluir` K3 · Endereços: criar, editar, excluir | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `k4-excluir-cliente` K4 · Excluir cliente | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `k5-cliente-dos-pedidos-e5-f1-aparece-com-hi` K5 · Cliente dos pedidos (E5/F1) aparece com histórico e insights | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `l1-transferir-o-merchant-de-teste-para-a-lo` L1 · Transferir o merchant de teste para a loja; ligar toggles (polling, import, comandos, conclusão) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `l2-pedido-novo-no-sandbox-importa` L2 · Pedido novo no sandbox → importa | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  | precisa do merchant iFood na loja (ver revezamento) |
| `l3-comandos-confirmar-preparar-pronto-despa` L3 · Comandos: confirmar → preparar → pronto → despachar | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `l4-entrega-zippy-em-pedido-ifood-herda-a-fl` L4 · Entrega Zippy em pedido iFood (herda a flag, aceite não despacha) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  | precisa do merchant iFood na loja (ver revezamento) |
| `l5-retirada-takeout-pelo-painel` L5 · Retirada (TAKEOUT) pelo painel | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `l6-cancelamento-oficial-em-rota` L6 · Cancelamento oficial em rota | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `l7-pagamento-na-entrega-dinheiro-troco-mist` L7 · Pagamento na entrega (dinheiro/troco, misto) | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `l8-eventos-reprocessar-e-dispensar-anotacao` L8 · Eventos: reprocessar e dispensar (anotação); marcar conferido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `l9-alertas-de-atraso-3-e-6-min-e-polling-pa` L9 · Alertas de atraso (3 e 6 min) e polling parado | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `m1-situacao-da-loja-implantacao-teste-abert` M1 · Situação da loja (implantação → teste → aberta/fechada) bate | Empório Vila Nova (recém-criada, implantação) |  |  |
| `m2-cada-pedido-criado-aceito-concluido-canc` M2 · Cada pedido criado/aceito/concluído/cancelado aparece com o estado certo | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `m3-motoboy-em-expediente-e-em-rota-aparece` M3 · Motoboy em expediente e em rota aparece, com posição | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `m4-contagem-do-dia-pedidos-entregas-bate-co` M4 · Contagem do dia (pedidos, entregas) bate com o que fizemos | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `m5-cliente-e-valores-batem` M5 · Cliente e valores batem | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `m6-defasagem-atraso` M6 · Defasagem/atraso | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |

## simulador

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `hub-abrir` Abrir o hub com resumo e atalhos | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-resumo-bate` Números da Visão geral batem com as listas | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-sessao-encerrar` Encerrar uma sessão salva | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-limpar-logs` Limpar logs do simulador | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-vazio` Hub numa loja sem nada simulado | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-erro-servidor` Resumo não carrega | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-sem-permissao` Gerente sem Delivery.gestao_motoboy | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `hub-modulo-desligado` Loja sem o módulo Delivery no plano | Pão da Praça Padaria e Café (Martins) |  | loja sem o módulo |
| `hub-recarregar` Motoboys simulados seguem online ao navegar | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-duas-abas` Logs criados em outra aba aparecem | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-integracoes` Mostrar o estado das integrações reais | Panela Mineira Marmitaria (Centro) |  |  |
| `hub-visual` Hub em notebook a 90%, claro e escuro | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-cadastrar` Cadastrar cliente de teste e salvar | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-salvar-e-iniciar` Salvar e iniciar sessão do cliente | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-preencher-exemplo` Gerar cliente de exemplo | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-obrigatorios` Campos obrigatórios do cadastro | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-limites` Telefone sem 9º dígito, CEP curto, nome com acento | Açaí do Parque (Tibery) |  |  |
| `cli-cep-outra-cidade` Endereço de exemplo na cidade da loja | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-editar` Editar cliente existente | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-conversar` Enviar mensagem como cliente | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-envio-vazio` Mensagem em branco não sai | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-mensagens-rapidas` Limite de 20 mensagens rápidas | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-paginacao-busca` Busca sem acento e paginação | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-modo-humano` Conversa em modo humano não recebe automação | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-automacoes` Usar automações reais nos pedidos do cliente | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-desativar` Desativar cliente de teste | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-encerrar-sessao` Encerrar sessão e recarregar | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-pedido-ativo-desativar` Desativar cliente com pedido em andamento | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-sem-permissao-url` Editar cliente de outra loja pela URL | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `cli-erro-envio` Mensagem não enviada | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-erro-geocode` Endereço que o mapa não acha | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-duas-abas` Mesmo cliente em duas abas | Panela Mineira Marmitaria (Centro) |  |  |
| `cli-visual` Tela do cliente em coluna estreita | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-criar` Criar pedido simulado com produto do cardápio | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-cada-pagamento` Uma variação por forma de pagamento | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-totais` Soma de itens, avulso e taxa | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-validacao-ordem` Validação na ordem cliente, itens, endereço | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-dinheiro-limites` Valores estranhos no preço e no troco | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-exemplo` Preencher exemplo de pedido | Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA |  |  |
| `ped-sem-endereco-loja` Loja sem localização cadastrada | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-avancar-etapas` Avançar confirmar, preparo, saiu e entregue pela lista | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-cancelar-lista` Cancelar pelo botão da lista | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-aplicar-status` Aplicar status direto e reabrir | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-editar-bloqueado` Editar pedido que está em rota | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-remover-bloqueado` Remover pedido entregue | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-clonar-injetar` Clonar e injetar pedido | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-eventos` Registrar evento (atraso, observação) | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-trocar-motoboy` Alterar motoboy do pedido | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-anexar-cliente` Anexar cliente a pedido sem cliente | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-lista-filtros` Filtros e busca da lista | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-lista-vazia` Lista vazia | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-lista-200` Lista com muitos pedidos | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-erro-criar` Servidor recusa criar e clique duplo | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-url-inexistente` Pedido que não existe ou de outra loja | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `ped-pedido-real` Pedido real (não simulado) pelo simulador | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-form-sujo` Sair com formulário preenchido | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-duas-abas` Mesmo pedido avançado em duas abas | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-caixa` Pedido simulado entregue no Caixa e no fechamento | Panela Mineira Marmitaria (Centro) |  |  |
| `ped-visual` Formulário do pedido e modais | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-criar` Criar motoboy de teste | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-aleatorio-online` Criar motoboy aleatório já online | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-online-offline` Ficar online e offline | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-todos` Todos online / Todos offline | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-oferta-aceitar` Receber e aceitar rota | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-oferta-recusar` Recusar rota ou um pedido | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-coleta-entrega` Coletar, chegar e entregar | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-codigo-entrega` Pedido que pede código de entrega | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-seguir-rota` Seguir rota e publicar localização | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-ponto-nascer` Definir onde o motoboy nasce | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-remover-com-pedido` Remover motoboy com pedidos | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-ocupado-fora` Motoboy real em uso não pode ser simulado | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-recarregar` Recarregar com rota aceita | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-erro-salvar` Falha ao criar/salvar motoboy e foto inválida | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-duas-abas` Mesmo motoboy online em duas abas | Panela Mineira Marmitaria (Centro) |  |  |
| `mot-app-real` Mesma rota no app ZippyBoy | Panela Mineira Marmitaria (Centro) | celular com o app ZippyBoy |  |
| `mot-mapa-cores` Mapa geral e cores dos pinos | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-rodar-padrao` Rodar "Motoboy + Cliente + Pedido" | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-cada-cenario` Os cinco cenários prontos | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-velocidade` Velocidade divide o intervalo | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-sem-motoboy` Cenário sem motoboy de teste | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-cancelar` Cancelar no meio e recarregar | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-personalizado` Criar, editar e excluir cenário próprio | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-limite-passos` Cenário sem passos e com muitos passos | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-erro-real` Erro real no meio do cenário | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-permissao` Laboratório só com permissão | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-duas-execucoes` Dois cenários ao mesmo tempo | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-ia` Automação com IA respondendo | Panela Mineira Marmitaria (Centro) |  |  |
| `lab-visual` Canvas com raias e logs | Panela Mineira Marmitaria (Centro) |  |  |

## social

| Caminho | Loja | Precisa de você | Nota |
|---|---|---|---|
| `ent-painel` Abrir o painel do Social | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-sem-modulo` Loja sem o módulo Social | Açaí do Parque (Tibery) |  | loja sem o módulo |
| `ent-gerente` Gerente da loja com Social | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-sem-login` Sem login | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-trocar-loja` Trocar de loja com o Social aberto | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `ent-preferencias` Preferências do painel guardadas no navegador | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-chave-ia` Chave própria de IA | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-limites` Painel sem dados e com muitos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-erro` Arquivo do painel não carrega | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-abrir-editor` Do painel para o editor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-concorrencia` Painel em duas abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-integracao` Ajustes > Máquinas do painel | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ent-visual` Painel em notebook e celular | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-cortes` Abrir 2 cortes reais | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-vazio` Editor sem cortes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-exemplo` Abrir os cortes de exemplo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-outra-loja` Cortes de outra loja pela URL | Cantina Nonna Lúcia — Centro |  | com a Cantina — Santa Mônica como a segunda loja |
| `abr-ids-lixo` Ids estranhos na URL | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-erro-rede` Falha ao carregar e tentar de novo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-receita-antiga` Corte com receita antiga ou estragada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-recarregar` Recarregar com mudanças pendentes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-tema` Tema GTA 6 na primeira carga | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-concorrencia` Mesmos cortes em duas abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-integracao` Vídeo original vindo do R2 | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `abr-visual` Carregando e erro com o lêmure | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-layout` Mudar o layout e o recorte | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-legenda` Editar legenda: corrigir, dividir, juntar, destaque | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-censura` Censura de palavrões | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-texto` Título, gancho, final e pergunta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-marca` Marca d'água sem nome inventado | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-efeitos` Transições e efeitos | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-audio` Volumes no limite e música | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-tempo` Duração 30 s, 60 s e partes paradas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-loop` Loop e fim no meio da fala | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-linha` Linha do tempo: dividir, aparar, reordenar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-arrastar` Arrastar com ímã, Alt e velocidade da fala | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-desfazer` Desfazer e refazer | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-adicionar-arquivo` Adicionar imagem e áudio do PC | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-arquivo-grande` Arquivo acima de 25 MB | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-trecho-outro` Trecho de outro corte com tempos ruins | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-erro-envio` Envio de arquivo falha | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-permissao` Gerente editando o corte do dono | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-estado` Corte pronto passa a "Mudou, gere de novo" | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-concorrencia` Tocar enquanto arrasta | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-integracao` Biblioteca de sons e músicas do servidor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-teclado` Atalhos e foco | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `edi-visual` Editor em notebook 14" a 90% e tema | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-ia` Gerar narração com voz da IA | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-sem-credito` Sem crédito suficiente | Kaigan Sushi (Morada da Colina) |  | Japonês tem Social com 0 crédito; Açaí não tem Social |
| `voz-creditos-nao-lidos` Créditos que não deu para ler | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-pendente` Mudar texto volta a voz pendente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-encaixar` Fala longa em cima da call | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-gravar` Gravar a própria voz | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `voz-clone` Clonar a voz com autorização | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `voz-capa` Gerar capas com IA | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-ganchos` Nota e ganchos do começo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-roteiro-ia` Roteiro e encurtar pela IA | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-erro-gerar` Falha no meio da geração da voz | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-permissao` Quem pode gastar crédito | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-recarregar` Recarregar no meio da geração | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-duas-abas` Gastar crédito em duas abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `voz-visual` Faixa da narração | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-sozinho` Salvar sozinho | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-ctrl-s` Ctrl+S salva na hora | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-conflito` Duas abas mudando o mesmo corte (409) | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-offline` Sem internet guarda no PC | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-sair` Fechar a aba com mudança pendente | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-regra` Mudança que não muda nada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-limite` Muitas mudanças rápidas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-permissao` Sessão expira no meio da edição | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-integracao` Receita salva no servidor | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `sal-visual` Indicador de salvamento | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-conferencia` Conferência antes de gerar | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-navegador` Gerar MP4 no navegador | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-fila` Fila com vários cortes | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-recarregar` Recarregar com a fila andando | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-sem-webcodecs` Navegador sem WebCodecs | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-maquina` Gerar no PC (máquina) | Forno da Serra Pizzaria (Santa Mônica) | passo do dono (ver o caminho) |  |
| `ger-maquina-falha` Máquina falha ou é cancelada | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-sem-rotas` Loja sem máquinas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-duas-abas` Gerar o mesmo corte em duas abas | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-feliz-capa` Capa no MP4 e nome do arquivo | Forno da Serra Pizzaria (Santa Mônica) |  |  |
| `ger-visual` Barra de geração | Forno da Serra Pizzaria (Santa Mônica) |  |  |
