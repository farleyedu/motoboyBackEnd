# Relatório — Fase 1 (cobertura total)

Status: ⬜ não feito · ✅ ok · ⚠️ ok com ressalva · ❌ erro · ⛔ não testável agora.
Coluna **G** = reflete no gestão (✅/⚠️/❌/—).

| ID | Fluxo | Status | G | Resumo |
|----|---|---|---|---|
| A1 | Entrar (gestor+gerente) | ⚠️ | — | Gestor ok (Chrome). Gerente entra no A7, no painel embutido |
| A2 | Criar empresa | ⚠️ | — | Gestão > Nova loja dá 500 (P1). Pelo Acompanhamento funciona |
| A3 | Criar loja | ⚠️ | ✅ | "Lanchonete QA" criada em Implantação pelo Acompanhamento. Nova loja segue quebrada (P1-P3) |
| A4 | Loja duplicada | ⚠️ | — | CNPJ repetido recusado; mensagem sem saída (P8) |
| A5 | Ligar módulos+Simulador | ✅ | ✅ | 12 vieram do teste; Simulador ligado (13). Módulos aparecem na loja |
| A6 | Gerente + link 1º acesso | ⚠️ | — | Criado, link até 14/12. WhatsApp obrigatório sem aviso (P9) |
| A7 | Gerente define senha + entra | ✅ | — | Senha digitada pelo Farley; gerente entrou no painel embutido |
| B1 | Cadastro (prontidão) | ✅ | — | CEP preencheu o endereço, pino pelo endereço, horário, taxa fixa e raio salvos (P10-P12) |
| B2 | Sem horário | ✅ | — | Sem horário a loja ficou "Fechada" e o item continuou pendente |
| B3 | Coordenada 0,0 | ⛔ | — | Pela tela a coordenada só vem do pino no mapa; não há como digitar 0,0 |
| B4 | Raio 0 sem zonas | ✅ | — | Raio 0 sem zonas ficou pendente, mas a tela Delivery mostra "ok" (P10) |
| B5 | Prontidão visão gestão | ⚠️ | ⚠️ | Gestão diz "faltam 2" (lista própria) com a loja dizendo "falta 1"; não mostra percentual (P18) |
| B6 | Operar com item faltando | ✅ | — | "Começar a operar" desativado enquanto falta item; o 422 não é provocável pela tela |
| B7 | Super admin tenta iniciar | ✅ | — | A ficha da Gestão não oferece iniciar a operação; o 403 não é provocável pela tela |
| B8 | Começar a operar (gerente) | ✅ | ✅ | Gerente iniciou; Teste até 22/12 na loja e na ficha da Gestão |
| C1 | Abrir hoje | ✅ | ⚠️ | "Abrir até 23:00" abriu a loja. A Gestão não mostra aberta/fechada. Reabrir levou uns 15 s |
| C2 | Abrir fora do horário | ⚠️ | — | Não recusa fora do horário: oferece abrir antecipado até a hora escolhida (plano esperava FORA_HORARIO) |
| C3 | Fechar agora | ⚠️ | ⚠️ | Fecha e o cardápio web mostra "fechado"; o aviso do topo diz "abre às 14:28", contradizendo "amanhã 18:00" (P22). Gestão não mostra |
| C4 | Exceção de horário | ⚠️ | — | "Fechada o dia todo" para amanhã respeitada no cardápio web ("quarta às 18:00"). O painel só atualizou o status depois de recarregar. Exceção removida depois |
| D1 | Criar categoria | ✅ | — | Categoria "Lanches" criada |
| D2 | Editar/status/excluir categoria | ⚠️ | — | Renomear ok; pausar esconde do cardápio (P15). Excluir mostra aviso claro ("tem 1 produto, não dá para desfazer"); a exclusão em si não foi confirmada (aguarda ok) |
| D3 | Grupo de adicionais | ✅ | — | Adicional "Bacon extra" R$ 4 ligado ao produto. Não existe "grupo", só adicional avulso |
| D4 | Criar produto | ✅ | — | "X-Burger QA" R$ 25 com foto por link (P14) |
| D5 | Editar produto/preço/imagem | ✅ | — | Preço 25 → 27 salvo e mostrado no produto. Imagem não foi trocada |
| D6 | Esgotar e reativar | ✅ | — | "Acabou" e volta funcionaram |
| D7 | Desativar/excluir produto | ⚠️ | — | Pausar/reativar ok. Exclusão definitiva não executada (aguarda ok) |
| D8 | Snapshot | ✅ | — | Conferido pelo cardápio público: preço atual, adicional e só categorias ativas |
| E1 | Nome público + publicar | ⚠️ | — | Publicou, mas o link só abre depois de "Começar a operar" (P16) |
| E2 | Catálogo público | ✅ | — | Catálogo público certo, preço novo, adicional, categoria pausada oculta |
| E3 | Cotação dentro do raio | ✅ | — | Entrega web com taxa R$ 6, total R$ 37. |
| E4 | Cotação fora/abaixo do mínimo | ✅ | — | Fora do raio bloqueia; pedido mínimo bloqueia (revertido para R$ 0). |
| E5 | Pedido web entrega | ✅ | ⚠️ | Pedido web de entrega em dinheiro (#206). Ver P36. |
| E6 | Pedido web retirada | ❌ | ❌ | Retirada é enviada e aceita, mas NÃO vira pedido na loja. Ver P37. |
| E7 | Loja sem WhatsApp | ❌ | — | Loja sem número conectado segue "aberta" e manda o cliente a um número que hoje é de outra loja. Ver P44. |
| E8 | Aceitar/recusar pedido web | ✅ | ⚠️ | Aceitar entrega cria o pedido; recusar mostra o motivo ao cliente e a loja é informada do aviso. |
| E9 | Pronto para retirada | ❌ | — | Não há botão "pronto para retirada" em nenhuma tela. Ver P37. |
| E10 | Pagamento online | ⛔ | — | Sem pagamento online configurado. |
| E11 | Novo código/telefone/cancelar | ⚠️ | — | Trocar número no checkout funciona; cliente não cancela pedido aguardando aceite; tela de novo código não alcançada. |
| E12 | Reembolso | ⛔ | — | Depende de pagamento online (E10). |
| F1 | Pedido manual entrega | ✅ | ⚠️ | #203 criado: 31 + 6 de taxa = R$ 37, troco para 50 (P17) |
| F2 | Manual sem raio/coordenada | ⛔ | — | A loja já tem coordenada e raio; não desfiz o cadastro para provocar |
| F3 | Balcão/retirada (Caixa) | ⚠️ | ✅ | #204 retirada pelo Caixa (fundo R$ 100, dinheiro 30, troco 3). Ressalvas no P23 e P24 |
| F4 | Ciclo de status | ⚠️ | ✅ | Entrega vai direto para "Preparando" e não há passo "pronto"; retirada tem "Retirado" (P25) |
| F5 | Editar pedido | ⚠️ | — | Editar existe só em Chats > Histórico (testado no #207: 2 itens, R$ 60, deixa aviso em rascunho). Não há no quadro de Pedidos (P26). |
| F6 | Cancelar pedido | ⚠️ | ⚠️ | #205 cancelado com motivo e aparece no Histórico; o quadro mostra "cancelados 0" (P27) e a Gestão conta o cancelado como pedido do teste (P30) |
| F7 | Cancelar concluído | ⚠️ | — | Pedido concluído não oferece cancelar (não há como estornar pela tela) |
| F8 | Travar/destravar | ⛔ | — | A trava só aparece com o pedido em rota com motoboy, e o aceite falha (P20) |
| F9 | Encerrar/reabrir expediente | ❌ | — | Não há botão de encerrar expediente em nenhuma tela (só o automático). Ver P45. |
| G1 | Vínculo por solicitação | ⛔ | — | Exige conta de motoboy de teste real; não convidei motoboys cadastrados de verdade |
| G2 | Vínculo por convite | ⛔ | — | Exige conta de motoboy de teste real; não convidei motoboys cadastrados de verdade |
| G3 | Encerrar vínculo | ⛔ | — | Exige conta de motoboy de teste real; não convidei motoboys cadastrados de verdade |
| G4 | Perfil/veículo/documentos | ⛔ | — | Exige conta de motoboy de teste real; não convidei motoboys cadastrados de verdade |
| G5 | Turno abrir/trocar/encerrar | ⚠️ | — | Offline/online funciona; ficar online logo após sair dá erro de sessão encerrada até recarregar. Ver P45. |
| G6 | Remuneração padrão | ✅ | — | R$ 5 por entrega salvo; é obrigatório para despachar (P19) |
| G7 | Exceção + voltar ao padrão | ✅ | — | Exceção mensal R$ 1500 salva e "Voltar ao padrão" funcionou, com confirmação |
| G8 | Modalidade com rota ativa | ✅ | — | Com oferta ativa, a troca de modalidade é bloqueada com mensagem clara. |
| H1 | Atribuir/despachar | ✅ | — | Oferta criada depois de definir a remuneração; pedido fica "Aguardando motoboy" |
| H2 | Motoboy aceita | ❌ | — | Aceite no Simulador sempre recusado (P20); repetido com um segundo motoboy novo. |
| H3 | Recusa/expira | ✅ | — | Oferta expirou em 2 min e o pedido voltou a Pendente. Recusa manual não testada |
| H4 | Vagas esgotadas | ⛔ | — | Depende do aceite da oferta (P20) |
| H5 | Fila: reordenar | ⛔ | — | Depende do aceite da oferta (P20) |
| H6 | Concluir atual/chegou/retomar | ⛔ | — | Depende do aceite da oferta (P20) |
| H7 | Saiu→entregue→concluir | ⚠️ | ✅ | Feito pelo caminho manual "Saiu para entrega" (entregador "Entregador QA") até "Entregue"; a tela de Delivery segue com "0 entregues" (P28) |
| H8 | Transferir entre motoboys | ⛔ | — | Depende do aceite da oferta (P20) |
| I1 | Pedido+motoboy no mapa | ✅ | — | Motoboy simulado aparece no mapa |
| I2 | Posição atualiza | ✅ | — | Posição atualizou ao publicar localização ("0,1 km"). Gestão não tem onde ver |
| I3 | Vários motoboys | ✅ | — | Dois motoboys simulados no mapa, cada um no seu ponto. |
| I4 | Presença expira/offline | ✅ | — | "Online, sem GPS no momento / última localização há 7 min" |
| J1 | Canal de teste recebendo | ✅ | — | Número de teste movido de "ZippyGo Restaurante" para "Lanchonete QA", diagnóstico ok (P21) |
| J2 | Cliente manda mensagem | ✅ | — | Mensagem do cliente chega; robô responde. Asteriscos do WhatsApp aparecem crus no painel. |
| J3 | Responder cliente | ✅ | — | Assumir e responder. |
| J4 | Respostas rápidas | ✅ | — | Resposta rápida preenche variáveis quando há pedido; sem pedido vão cruas. |
| J5 | Conversa do pedido | ✅ | — | Conversa ligada ao pedido. |
| J6 | Aviso de despacho | ✅ | — | Aviso "saiu para entrega" enviado (usa "Cliente" em vez do nome). |
| J7 | Mensagens com motoboy/grupo | ⚠️ | — | Loja → motoboy, motoboy → loja e grupo chegaram (Simulador). Não vi marca de lida na mensagem da loja |
| K1 | Criar cliente | ✅ | — | "Cliente QA" criado |
| K2 | Editar/nome | ✅ | — | Nome editado e salvo |
| K3 | Endereços CRUD | ⚠️ | — | Chats > aba Cliente adiciona, edita e exclui endereços; a tela Clientes não (P29). |
| K4 | Excluir cliente | ✅ | — | Exclusão reversível ("Mostrar excluídos") |
| K5 | Cliente dos pedidos + histórico | ⚠️ | ❌ | Histórico do cliente mostra #203 R$ 37, mas motoboy "—" apesar do entregador informado. A Gestão não tem visão de clientes |
| L1 | Transferir merchant + toggles | ⛔ | — | Estado diferente do plano: o merchant aparece desconectado em "ZippyGo Restaurante" e o único ativo está em "Empresa01". Não movi (P33) |
| L2 | Pedido novo importa | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| L3 | Comandos (confirmar→despachar) | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| L4 | Entrega Zippy no iFood | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| L5 | Retirada TAKEOUT | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| L6 | Cancelamento oficial em rota | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| L7 | Pagamento na entrega | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| L8 | Eventos reprocessar/dispensar | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| L9 | Alertas de atraso | ⛔ | — | Depende do L1 e de pedido criado no sandbox do iFood |
| M1 | Situação da loja bate | ⚠️ | ⚠️ | Situação e fim do teste (22/12) batem; a Gestão não mostra aberta/fechada (P30) |
| M2 | Pedidos refletem | ⚠️ | ⚠️ | Gestão mostra só a quantidade ("3 pedidos no teste", inclui o cancelado), sem o estado de cada um |
| M3 | Motoboy em rota reflete | ❌ | ❌ | Gestão: "Vinculados 0/10, nenhum motoboy", com motoboy simulado ativo na loja (P30) |
| M4 | Contagem do dia bate | ⚠️ | ⚠️ | "2 pedidos no teste / na semana" bateu; coluna USO da lista de Lojas fica "—" (P30) |
| M5 | Cliente/valores batem | ❌ | ❌ | Gestão não mostra valores nem clientes (P30) |
| M6 | Defasagem gestão × loja | ⚠️ | ⚠️ | Sem atraso perceptível no que a Gestão mostra; o problema é o que ela não mostra |

---

<!-- Modelo por fluxo (copio ao executar):

## ID — Título
- **Status:** ⬜/✅/⚠️/❌/⛔   **Reflete no gestão:** ✅/⚠️/❌/—
- **O que testei:**
- **Resultado:**
- **Erro (código / mensagem):**
- **Evidência:**
- **Visão loja / visão gestão:**
- **Decisão:** segui / parei
-->

---

## A1 — Entrar
- **Status:** ⚠️ **Reflete no gestão:** —
- **Resultado:** gestor logado no Chrome (a extensão só conectou depois de relogar). Papéis invertidos em relação ao plano: gestor no Chrome, gerente no embutido. O gerente só existe depois da criação da loja.

## A2 / A3 — Criar empresa e loja
- **Status:** ❌ **Reflete no gestão:** —
- **Onde:** Gestão > Lojas > Nova loja, conta super admin, painel da Vercel + API da Render, 07/12/2026. Janela 1422×588.
- **Tentativas** (loja "Lanchonete QA", Uberlândia, Restaurante / Delivery):

| # | Empresa | Responsável | CNPJ | Módulos | WhatsApp | Resposta |
|---|---|---|---|---|---|---|
| 1-2 | nova | Gerente QA | 11222333000181 | 10 | o próprio | 500 "Erro ao criar empresa." |
| 3 | nova | Gerente QA | vazio | 10 | o próprio | 500 "Erro ao criar empresa." |
| 4 | nova | vazio | vazio | Pedidos | o próprio | `POST /api/gestao/empresas` → 500 |
| 5 | existente "nome teste" | — | — | Pedidos | o próprio | `POST /api/gestao/estabelecimentos` → 422 `WA_CAMPO_INVALIDO` |
| 6 | existente "nome teste" | — | — | 10 | teste compartilhado | `POST /api/gestao/estabelecimentos` → 500 "Erro ao criar estabelecimento." |

- **Nada ficou gravado:** a carteira continua com 14 lojas e sem "Lanchonete QA".
- **Decisão:** parei (pré-requisito). Nenhum código foi alterado.

---

# Problemas a resolver (para o próximo agente)

Só registrados, **nenhum corrigido**. Versões lidas: API `e531c67`, painel `4013453` (os dois repositórios locais estão 1 commit atrás do remoto, em assunto de caixa).

## P1 — BLOQUEADOR: nenhuma loja pode ser criada (500)
- **O que acontece:** as duas rotas de criação devolvem 500 (tentativas 1-4 e 6).
- **O que precisa ser feito:** descobrir a exceção real e corrigir. Depois, repetir A2 e A3.
- **O que já está descartado:** CNPJ, responsável/e-mail e quantidade de módulos (falha no cadastro mínimo). O modo de WhatsApp não é a causa na rota de empresa (ela nem valida o bloco).
- **Onde está (dedução):** as duas rotas compartilham, na mesma transação, `InserirEstabelecimentoAsync` e `GarantirGerenteAsync` (`Repository/GestaoRepository.cs`). Como nada é gravado, a falha deve estar nesse trecho.
- **Hipótese descartada:** migração do plano de teste faltando. O caminho do Acompanhamento (`CrmRepository`) chama o mesmo `PlanoDeTeste.AplicarNaCriacaoAsync` e funcionou.
- **Suspeitos que restam** (o caminho que funciona não os executa): `LigarServicosPadraoAsync`, `GarantirGerenteAsync` na mesma transação, e o que o INSERT da Gestão tem a mais (`motoboys_base`, `plano_comercial`, slug por `GarantirSlugDisponivelAsync`). Nenhum confirmado.
- **Como confirmar:** log da Render ("Erro ao criar empresa de gestao" / "Erro ao criar estabelecimento"). Não vi o log nem consultei o banco (acesso bloqueado pelas permissões da sessão).
- **Contorno usado no teste:** Gestão > Acompanhamento > Novo lead > ficha > "Teste sem compromisso".
- **Lacuna de teste:** nenhum teste em `Tests/Integration` chama a criação de loja do `GestaoRepository`.

## P2 — BLOQUEADOR: opção padrão de WhatsApp é recusada em empresa existente
- **O que acontece:** 422 "Modo do WhatsApp invalido." com a opção que vem marcada ("O cliente conecta o próprio").
- **Causa (confirmada no código e na resposta):** o painel envia `whatsapp.modo = "proprio"` (`zippy-admin/src/features/gestao/cadastro/cadastroRules.ts` e `whatsappDaLojaNova` em `organizationUtils.ts`); a API só aceita `proprio_depois`, `zippy` ou `central` (`Service/GestaoService.cs`, `PrepararWhatsappAsync`).
- **O que precisa ser feito:** alinhar o valor entre painel e API.
- **Relacionado:** na rota de empresa nova a API **ignora** o bloco `whatsapp`; escolher "Número da Zippy" ou "teste compartilhado" ali provavelmente não faz nada (não testado, P1 impede).

## P3 — ALTO: não dá para escolher a empresa existente
- **O que acontece:** em "Empresa que já existe", a busca não mostra nenhuma opção nem a mensagem de vazio.
- **Causa (medida na tela):** o container das empresas (`NovaLojaModal.tsx`, div com `maxHeight: 132`) fica com **altura 0** (conteúdo de 32 px, `flex-shrink: 1`) na janela de 588 px de altura. Só selecionei por script.
- **O que precisa ser feito:** impedir que o container encolha. Conferir em telas baixas (notebook).

## P4 — MÉDIO: "O tipo sugere os módulos" não sugere
- **O que acontece:** Restaurante / Delivery vem marcado e nenhum módulo ligado; trocar de tipo e voltar também não marcou.
- **Causa provável (lida no código):** o formulário nasce com `modulosAtivos: ['Usuarios']`; `applySuggestedModulesForEstablishmentType` só aplica a sugestão se a lista estiver vazia ou igual à sugestão anterior, o que nunca ocorre.
- **O que precisa ser feito:** nascer já com a sugestão do tipo padrão.

## P5 — MÉDIO: erros ficam fora da vista no formulário
- **O que acontece:** o erro do servidor aparece no topo e as validações ("Ligue pelo menos um módulo.") no meio; com a tela rolada até o botão, o clique parece não fazer nada.
- **O que precisa ser feito:** rolar até o erro ou mostrá-lo junto do botão.

## P6 — BAIXO: erro genérico no cadastro de empresa
- `GestaoEmpresasController.Criar` não trata registro duplicado (o de loja devolve `ESTABELECIMENTO_DUPLICADO`) nem dá código no 500. (Lido no código, não provocado.)

---

## P7 — MÉDIO: contato do lead some quando vira loja
- **O que acontece:** o lead foi criado com contato "Gerente QA, dono" e WhatsApp; a ficha da loja mostra "Sem contato · Responsável" e o dono precisa ser digitado de novo.
- **O que precisa ser feito:** levar contato e WhatsApp do lead para a loja e pré-preencher o usuário do dono. (Causa não investigada.)

## P8 — MÉDIO: CNPJ repetido sem saída
- **O que acontece:** "Ja existe a empresa Lanchonete QA com este CNPJ. Confirme que e ela para ligar o contrato." Não há botão nem campo para confirmar; a mensagem está sem acentos.
- **O que precisa ser feito:** oferecer a confirmação (ou trocar o texto).

## P9 — BAIXO: campos obrigatórios sem indicação
- **O que acontece:** em "Criar o usuário do dono", o botão fica desativado sem o WhatsApp e nada diz que ele é obrigatório.
- **O que precisa ser feito:** marcar o campo ou dizer o que falta.

---

## P10 — MÉDIO: Delivery mostra "Zona de entrega ✓" sem entrega configurada
- **O que acontece:** com raio 0 e nenhuma zona, a tela de Delivery exibe o indicador verde; "Para operar" diz que o raio está pendente.
- **O que precisa ser feito:** o indicador seguir a mesma regra da prontidão.

## P11 — MÉDIO: CNPJ informado na criação aparece como não cadastrado
- **O que acontece:** a loja criada pelo Acompanhamento com CNPJ mostra "CNPJ da loja ainda não foi cadastrado" em "Para operar".
- **O que precisa ser feito:** gravar o CNPJ na loja no caminho do CRM (ou ler o da empresa). (Causa não investigada.)

## P12 — BAIXO: percentuais de cadastro divergentes
- **O que acontece:** o cabeçalho mostrava "Cadastro 17%" enquanto a página mostrava 33% e depois 50%.
- **O que precisa ser feito:** um cálculo só, atualizado ao salvar.

## P13 — MÉDIO: "Quando o plano começar" assusta o lojista
- **O que acontece:** a lista diz "Sai Cardápio, Sai Pedidos…" para todos os módulos.
- **O que precisa ser feito:** explicar o que muda de fato, ou não listar como saída o que depende só de contratar.

## P14 — MÉDIO: produto "já está à venda no cardápio web" antes de publicar
- **O que acontece:** ao criar o produto a tela diz que ele já está à venda no cardápio web, que ainda não foi publicado; a prévia mostra "Não foi possível carregar o cardápio agora".
- **O que precisa ser feito:** dizer que aparece depois de publicar; prévia com estado próprio de "ainda não publicado".

---

## P15 — MÉDIO: categoria pausada não aparece como pausada no painel
- **O que acontece:** a lista de categorias e o formulário de produto não marcam a categoria pausada; ao criar produto nela a tela diz "já está à venda no balcão, no WhatsApp e no cardápio web", e ele não aparece em lugar nenhum.
- **O que precisa ser feito:** selo de "pausada" e mensagem coerente.

## P16 — MÉDIO: "Publicado, clientes já podem pedir" antes de a loja operar
- **O que acontece:** em Implantação o link público responde "Cardapio indisponivel no momento." (sem acentos, texto quase invisível), enquanto o painel diz que os clientes já podem pedir.
- **Causa (lida):** `PublicCardapioSnapshotController` recusa lojas em Implantação.
- **O que precisa ser feito:** dizer no painel que o link abre ao começar a operar.

## P17 — MÉDIO: CEP escreve a faixa de numeração no Complemento
- **O que acontece:** no Novo pedido, o CEP 38400-128 preenche Complemento com "até 568/569".
- **O que precisa ser feito:** não usar o campo de faixa do CEP como complemento. Conferir as outras telas que usam CEP.

## P18 — MÉDIO: loja e Gestão usam listas de prontidão diferentes
- **O que acontece:** itens e contagem diferem (Gestão: 5 de 7 com "Pedido de teste"; loja: falta 1). Depois de operar, a ficha ainda diz "nada é cobrado na implantação".
- **O que precisa ser feito:** uma fonte só de prontidão.

## P19 — ALTO: remuneração é "recomendada", mas bloqueia o despacho
- **O que acontece:** "Para operar" lista a remuneração como recomendada e a tela Remuneração diz que sem ela só fica sem registro; ao despachar: "Defina a remuneração padrão da loja ou a deste motoboy antes de atribuir entregas."
- **O que precisa ser feito:** torná-la obrigatória na prontidão (ou não bloquear o despacho). Numa loja nova a primeira entrega trava com o cliente esperando.

## P20 — BLOQUEADOR do Simulador: aceitar rota sempre falha
- **O que acontece:** "Confira novamente os pedidos e os ganhos da oferta antes de aceitar.", em todas as tentativas, com remuneração por entrega e com exceção mensal. Como o despacho exige remuneração (P19), o Simulador nunca consegue aceitar.
- **Causa (lida no código):** `motoboyApi.acceptOffer` (painel) faz `POST /queue/offer/accept` sem corpo; `PedidoQueueRepository.Oferta.cs:166` exige `expectedVersion` quando a oferta tem ganhos.
- **O que precisa ser feito:** o painel enviar `expectedOfferId`, `expectedVersion` e os pedidos.
- **App ZippyBoy (conferido no código, não executado):** `src/ui/OfferPrompt.tsx:53` já envia os três. `hooks/useFetchPedidos.ts:88` expõe um aceite sem argumentos que não achei sendo usado; vale remover.

## P21 — BAIXO: item "WhatsApp recebendo mensagens" fica ok sem a loja ter recebido nada
- **O que acontece:** ao mover o número de teste, o item vira ok na hora; o "recebeu 04/12" é da loja anterior.
- **O que precisa ser feito:** contar só recebimento posterior à troca.

---

## P22 — MÉDIO: loja fechada pelo painel mostra horário de reabertura errado
- **O que acontece:** depois de "Fechar agora" (14:28), o aviso do topo diz "Loja fechada · abre às 14:28"; o cardápio web diz "Abrimos amanhã às 18:00".
- **O que precisa ser feito:** o aviso usar a próxima abertura real. (Causa não investigada.)

## P23 — ALTO: Caixa mantém a venda já enviada no cupom
- **O que acontece:** o envio levou mais de 20 s e a venda continuou no cupom, mesmo depois de recarregar. Clicar de novo não duplicou e aí limpou. O atendente tende a achar que não enviou.
- **Também:** tocar no produto não ofereceu o adicional cadastrado.
- **O que precisa ser feito:** estado de "enviando" claro e cupom limpo assim que o pedido for criado; oferecer os adicionais no Caixa. (Causa não investigada.)

## P24 — MÉDIO: retirada tratada como entrega
- **O que acontece:** a retirada do Caixa (#204) aparece com "ENTREGA ATÉ" um minuto depois da criação ("0 min"), bairro "Centro" e as etapas de motoboy e rota.
- **O que precisa ser feito:** cartão próprio de retirada, com prazo de preparo e sem etapas de motoboy.

## P25 — MÉDIO: não há "pronto" para pedido de entrega
- **O que acontece:** o pedido de entrega nasce em "Preparando"; não há botão de pronto (arrastar não faz nada) e a tela Cozinha é só de mesas.
- **O que precisa ser feito:** decidir se a loja precisa marcar pronto e, se sim, oferecer o passo.

## P26 — MÉDIO: editar pedido só pelo Chat (o texto abaixo foi corrigido no fim: a edição existe)
- **O que acontece:** item errado ou endereço errado só se resolve cancelando e refazendo.
- **O que precisa ser feito:** editar itens, endereço e pagamento antes de o pedido sair, recalculando total e taxa.

## P27 — BAIXO: contador "cancelados" fica em 0
- **O que acontece:** com #205 cancelado e visível no Histórico, o quadro mostra "cancelados 0".
- **O que precisa ser feito:** contar os cancelados do dia.

## P28 — ALTO: tela de Delivery mostra "0 entregues" no dia
- **O que acontece:** com 2 pedidos concluídos hoje (saída manual e retirada), `/dashboards/dashboard2` mostra "HOJE 0 ENTREGUES".
- **O que precisa ser feito:** contar as entregas sem motoboy cadastrado (decidir se retirada entra) ou renomear o indicador.

## P29 — MÉDIO: endereço do cliente não se edita na tela Clientes (só pelo Chat)
- **O que acontece:** trocar o número 300 por 310 criou um segundo endereço ("2 salvos"); o antigo continua e não há botão para apagar. Risco de entregar no endereço errado.
- **O que precisa ser feito:** editar e excluir endereço específico.

## P30 — ALTO: a Gestão enxerga pouco do que a loja faz
- **O que acontece:** a ficha mostra fase, fim do teste e quantidade de pedidos. Não mostra aberta/fechada, estado dos pedidos, valores nem clientes; "Vinculados 0/10, nenhum motoboy" com motoboy simulado ativo (pode ser que simulado não conte, não confirmado); coluna USO da lista de Lojas fica "—".
- **O que precisa ser feito:** decidir o que a Gestão precisa ver para acompanhar uma loja em teste e mostrar.

## P31 — BAIXO: ajustes de texto e layout
- Cartão do pedido sobrepõe "min restantes" ao preço (janela 1280×800).
- "Montar rota" mostra o motoboy só como "Motoboy" (primeiro nome).
- Cardápio público: "Observacao" sem acento; aviso de loja fechada com contraste muito baixo.
- Depois de "Começar a operar", a fase continuou "Implantação" até recarregar.

---

## P32 — MÉDIO: cliente só vê a taxa de entrega depois de conversar no WhatsApp
- **O que acontece:** no checkout do cardápio web, antes de qualquer cotação é preciso informar o WhatsApp e ter mandado mensagem para a loja; a página promete "Compra sem cadastro" e "Entrega calculada no endereço".
- **O que precisa ser feito:** decidir se é intencional (segurança). Se for, avisar antes; se não, cotar a entrega sem a verificação.

## P33 — MÉDIO: conexões do iFood desfeitas aparecem como conectadas
- **O que acontece:** Gestão > Plataforma diz "3 loja(s) conectadas · 2 com problema"; as duas "com problema" são conexões desfeitas, que seguem na lista com "Conferir agora", "Desconectar" e a chave "Entrega Zippy". O alerta "iFood pede atenção" fica permanente.
- **Também:** na loja sem merchant, a tela iFood diz "Sem vínculo" com sete selos verdes (Integração, Eventos, Importação…).
- **O que precisa ser feito:** separar desconectadas do alerta e da contagem; os selos verdes só quando houver vínculo.

## P34 — MÉDIO: chat conta como pendente uma conversa vazia de cliente excluído
- **O que acontece:** o Chat mostra "1" por causa de uma conversa sem nenhuma mensagem, de um cliente já excluído ("Cliente Dois Editado").
- **O que precisa ser feito:** não contar conversa sem mensagem; esconder a de cliente excluído.

## P35 — BAIXO: outros ajustes do atendimento
- Cabeçalho da conversa assumida corta o nome para "Cli" e o telefone para "+55 34" (janela 1280×800).
- Frases prontas ao motoboy e textos do Simulador sem acento ("O cliente nao esta atendendo").
- "Teste do robô" mostra os botões duas vezes (texto entre colchetes e botões) e um código interno ("menu:2_servicos").
- Calendário do teste na ficha da Gestão diz "0/0, nenhum dia com horário ainda" no dia 1, com pedidos já feitos e horário cadastrado.

---

## P36 — MÉDIO (privacidade): checkout público libera os dados do cliente só pelo telefone
*Reclassificado em 09/12: expõe nome e endereços (não cartão) e só a quem conhece a pessoa e sabe que ela falou com a loja na última hora. Correção no `prompts/prompt-11-seguranca-cliente.md` (link do robô já identifica).*
**O que acontece:** digitar o telefone de quem falou com a loja na última 1h mostra "WhatsApp confirmado" em qualquer navegador e abre sessão de 30 dias com nome e endereços (ver/editar/excluir) e pedido em nome dele (`Service/ClienteAcessoService.cs`, `Controllers/ClienteAcessoController.cs`).
**O que precisa ser feito:** exigir prova de posse do número (código ou link enviado ao WhatsApp).
**Status (09/12/2026): corrigido no código e ainda não publicado.**
- O robô manda o link do cardápio com um código novo a cada envio (`?c=`). O código vale 24 h e o servidor guarda só o hash.
- A sessão vale 7 dias.
- Link vencido: um toque manda um link novo ao WhatsApp do dono.
- Quem digita o telefone não vê nenhum dado: o link vai para aquele WhatsApp, com limite de 3 envios a cada 10 min.
- A identificação por telefone (`IdentificarClienteRecenteAsync`) e a rota `autenticar` foram removidas.
- Decidido em 09/12/2026: não rodar `Migrations/Delivery/manual/20261229_encerrar_sessoes_pelo_telefone.sql`. As sessões abertas só com o telefone vencem sozinhas no prazo antigo de 30 dias.
- API e front precisam ser publicados juntos.

## P37 — CRÍTICO: pedido web de RETIRADA aceito desaparece
**O que acontece:** a loja aceita, o cliente vê "Pedido aceito / Em preparo / avisamos quando estiver pronto", mas nenhum pedido é criado: não aparece em Pedidos, Histórico, Caixa nem Chats, e não entra no faturamento. Causa: `Service/CardapioPedidoWebService.cs` `AceitarAsync` só cria o pedido dentro de `if (EhEntrega(pedido))`. `avisarProntoParaRetirada` existe em `zippy-admin/src/features/delivery/operations/cardapioPedidosApi.ts` mas nenhuma tela a chama.
**O que precisa ser feito:** criar o pedido real (modalidade Retirada) também no aceite de retirada e expor o botão "pronto para retirada".

## P38 — ALTO: confirmação ao cliente leva JSON cru nos itens
**O que acontece:** pedido criado pelo chat envia `[{"nome":"X-Burger QA","quantidade":1,...}]` ao cliente (`Repository/AtendimentoRepository.cs` ~328, `values["itens"] = row.Items`).
**O que precisa ser feito:** formatar os itens (e o endereço) em texto.

## P39 — ALTO: chat diz "não foi possível conectar" mas o pedido foi criado
**O que acontece:** após mais de 10 s aparece o erro, o #207 existe e o rascunho continua montado (risco de pedido duplicado).
**O que precisa ser feito:** aumentar o tempo limite / idempotência e limpar o rascunho.

## P40 — ALTO: resumo do Caixa não fecha
**O que acontece:** Fundo 100 + Entradas 131 − Saídas 60 = 171, gaveta 144 (débito contado como entrada em dinheiro); "Maquininha R$ 0,00" apesar de venda no débito. Devolução não pergunta o pedido e não abate "Vendido hoje". Motoboy externo com dinheiro não aparece no acerto. P23 reconfirmado (cupom não limpa após finalizar venda).
**O que precisa ser feito:** separar formas de pagamento no resumo, ligar devolução ao pedido, incluir motoboy externo no acerto.

## P41 — MÉDIO: Modo Comando mostra estado errado
**O que acontece:** contadores dos filtros errados (Entrega 0 com 4 entregas); ao ofertar rota, mapa diz "Em rota" com motoboy "Sem contato"; oferta expirada volta o pedido de Pronto para Preparando e diz "Recusado"; Caixa mostra #207 "Na cozinha" enquanto o Chat mostra "Pronto".
**O que precisa ser feito:** corrigir contadores e preservar o estado de pronto.

## P42 — MÉDIO: conversa fica em "Carregando a conversa" e outros ajustes do Chat
**O que acontece:** conversa lembrada não carrega após recarregar até trocar de conversa; sem modelo aprovado não dá para contatar cliente novo; checkout não pergunta sobre avisos e o pedido web nasce com aviso de entrega desligado; geocodificação falha para endereços comuns; quadro Finalizados mostra 0 cancelados com 1 cancelado no Histórico.
**O que precisa ser feito:** corrigir o carregamento e revisar os demais.

## Correções a registros anteriores
- P25: "Marcar pronto" existe em Chats > Agora (tela larga); falta no quadro de Pedidos.
- P26: Chats > Histórico > "Editar" funciona (testado). Falta o mesmo no quadro de Pedidos e no Modo Comando.
- P29: Chats > aba Cliente adiciona/edita/exclui endereços; a limitação é só na tela Clientes.
- #206 concluído por "Entregue" no quadro; reflexo na gestão NÃO conferido.

## P43 — CRÍTICO: "Copiar link do cardápio" leva a um cardápio FALSO
**O que acontece:** a ficha da loja na Gestão copia `/cardapio/<apelido>` (`zippy-admin/src/features/gestao/loja/LojaAbas.tsx:43`). A página pública só trata como loja real o código interno (`isGuid`, `CardapioWeb.tsx:198`); com apelido abre a demonstração "Predileta Paes" ("Fluxo ainda mockado. Nenhum pedido enviado"). Quem receber esse link vê produtos e preços inventados.
**O que precisa ser feito:** resolver o apelido para a loja (ou copiar o link com o código) e nunca mostrar demonstração em rota pública.

## P44 — GRAVE: loja sem WhatsApp conectado continua aceitando começar pedido
**O que acontece:** "ZippyGo Restaurante" sem número conectado aparece "Aberto para pedidos"; no checkout, o link/QR aponta para o número antigo do cadastro (+55 34 9821-8242), que hoje entrega para a "Lanchonete QA". O cliente nunca é confirmado e a mensagem cai em outra loja. `CARDAPIO_SEM_WHATSAPP` não chega a aparecer.
**O que precisa ser feito:** usar só o número do canal conectado; sem canal, avisar na entrada que a loja não recebe pedido online.

## P45 — MÉDIO: expediente
**O que acontece:** `closeDay` (encerrar expediente) existe em `operatorApi.ts` mas nenhuma tela chama. No Simulador, ficar online logo após ficar offline dá "O attemptId pertence a uma sessão já encerrada" até recarregar.
**O que precisa ser feito:** expor o botão de encerrar expediente (ou retirar do escopo) e gerar nova tentativa ao reconectar.

## P46 — ALTO: venda paga some do Caixa quando o tempo limite estoura
**O que acontece:** retirada paga no balcão: aparece "Sem conexão com o servidor", o pedido fica "Pago" e o dinheiro não entra na gaveta até clicar de novo ou entregar (#210 e #211). Causa em `Controllers/GestaoCaixaController.cs` (`Balcao`) + `timeout: 10000` em `zippy-admin/src/utils/axios.ts`.
**O que precisa ser feito:** ver `prompt-correcao.md`, item 4.

## Reteste e causas confirmadas (07/12/2026, noite)
- **P40 corrigido:** a gaveta está certa; o erro é a linha "Entradas" (conta duas vezes o pedido pago antes da entrega, `CaixaPdv.tsx` ~916). Débito NÃO é somado como dinheiro, como eu havia escrito.
- **P23/P39:** clicar de novo no Caixa não duplica (mesma chave). O risco de duplicar é limpar o cupom e refazer a venda.
- **P44 corrigido:** o número vem do atalho para o número de teste (`SqlWabaPhoneRepository.cs` ~61-78), não do cadastro antigo.
- **P20:** só o Simulador falha (não envia versão da oferta); o app do motoboy envia.
- Pedidos de teste novos: #210 e #211.

## Dados de teste criados na Render (07/12/2026)
- Loja/empresa "Lanchonete QA" (CNPJ fictício 11222333000181), em Implantação, com o usuário gerente.qa@example.com.
- Lead "QA Duplicada" (usado na A4), ficou em Conversa.
- Categorias "Lanches" e "Temporaria QA" (pausada), produtos "X-Burger QA" e "Descartavel QA", adicional "Bacon extra".
- Pedidos #203, #204 e #205 (cancelado), motoboy simulado "Motoboy QA Um" (MOTO-027), remuneração R$ 5 por entrega e exceção mensal de R$ 1500 para ele.
- Clientes "Cliente QA" (34900000001) e "Cliente Dois Editado" (excluído).
- Caixa de 07/12 aberto com fundo de R$ 100.
- Loja fechada e reaberta pelo painel (aberta até 22:00 em 07/12); exceção de 08/12 criada e removida.
- Resposta rápida "Saiu QA editada"; uma mensagem ao motoboy simulado e uma no grupo; conversa do "Cliente QA" reaberta e assumida.
- Número de teste +55 34 9821-8242 saiu de "ZippyGo Restaurante" e fica na "Lanchonete QA" (decisão do Farley).

---

## Veredito (07/12/2026)

95 fluxos: 39 ✅, 27 ⚠️, 7 ❌, 22 ⛔, 0 ⬜. O iFood (L1–L9) ficou sem teste.

### Visão loja
- **Funciona:** prontidão e "Começar a operar"; abrir/fechar/feriado; cardápio; pedido web de entrega (cotação, aceitar, recusar); pedido manual e balcão; WhatsApp (receber, responder, respostas rápidas, avisos); clientes; mapa e Modo Comando; sangria, suprimento e fechamento cego do caixa.
- **Falhou:** retirada web some (P37); aceite de rota no Simulador (P20); itens em código para o cliente (P38); erro falso com pedido criado (P39); venda que não limpa o cupom (P23); resumo do caixa (P40).
- **Melhorias:** estados do Modo Comando (P41); carregamento do chat (P42); lentidão do Caixa; editar pedido e endereço também fora do Chat (P26, P29); retirada com cara de entrega (P24).
- **Senti falta:** botão "pronto para retirada"; encerrar expediente; cliente cancelar pedido que aguarda aceite; estornar pedido concluído.

### Visão gestão
- **Funciona:** criar loja pelo Acompanhamento; módulos; fase e prazo do teste; contagem de pedidos; mover o número de WhatsApp.
- **Falhou:** "Nova loja" dá 500 (P1); link do cardápio leva a loja falsa (P43); motoboys da loja aparecem como 0 (P30).
- **Senti falta:** loja aberta ou fechada, estado e valor dos pedidos.

### Loja pequena pode operar?
**Ainda não.** Dá para um piloto assistido só com pedido de entrega, com "Retirada no balcão" desligada, link do cardápio enviado com o código da loja e despacho por "Saiu para entrega".

Antes de colocar a loja do amigo:
1. P37 (retirada some), P36 (dados do cliente expostos), P43 e P44 (link e número errados).
2. P38 (itens em código), P46, P39 e P23 (tempo limite), P40 (resumo do caixa).
3. Provar aceite e rota com o app ZippyBoy num celular real (o Simulador falha por defeito próprio, P20).

Por decisão do Farley, o número de WhatsApp de teste fica na "Lanchonete QA". Dados novos: pedidos #206–#209, 2 pedidos web de retirada (1 aceito, 1 recusado), motoboy simulado "João Silva", caixa do 2º turno aberto.

---

## Reteste de 09/12 (em andamento)

Ambiente: produção (painel `zippy-admin-one.vercel.app`, API na Render). Versões: API `25af0c2`, painel `b3e806d`, app `6731f08` (4 commits locais sem push). Gestão no navegador embutido, loja (Gerente QA, Lanchonete QA) no Chrome. Deploy da Render/Vercel não confirmado daqui.

| ID | Status | Resumo do reteste |
|----|---|---|
| M1 | ⚠️ | "Em teste" e "Teste acaba 22/12" batem. A ficha da Gestão ainda não mostra aberta/fechada. |
| M2 | ⚠️ | Só a contagem ("8 pedidos no teste"), sem o estado de cada pedido. |
| M3 | ⚠️ | A aba Motoboys agora lista os 2 do Simulador ("não conta como vinculado", 0 entregas na semana). Motoboy em rota não conferido (sem despacho ativo). |
| M4 | ✅ | 8 pedidos no teste, 8 na semana e 8 em 7 dias na lista de Lojas: batem. |
| M5 | ❌ | A Gestão não mostra valor de pedido nem cliente (P30 continua). |
| E6 | ❌ | Retirada web chega em "Aguardando aceite" e é aceita, mas depois não aparece em Pedidos, no Caixa nem no histórico do cliente (P37 continua). |
| E9 | ⛔ | Depende do E6: sem pedido de retirada na loja, não há onde marcar "pronto". O backend tem a rota `pronto-retirada` e o painel tem `avisarProntoParaRetirada`, mas nenhuma tela chama. |
| E7 | ❌ | Reteste na "ZippyGo Restaurante" (sem número): cardápio segue "Aberto para pedidos" e o checkout abre sem aviso algum (P44). Número usado pelo link não conferido (exigiria enviar WhatsApp). |
| H2 | ❌ | Reproduzido: pedido #212 enviado ao João (oferta chega), mas Aceitar volta 409 `OFFER_EARNINGS_CHANGED` ("Confira novamente os pedidos e os ganhos…"), mesmo recarregando. Simulador manda `queue.version` desatualizado (RouteReceiveModal.tsx:244) ou a versão muda a cada leitura. H3–H8 e F8 seguem ⛔. |
| F9 | ❌ | Opções da loja só têm "Fechar agora" e "Alterar horário". `closeDay` continua sem uso em nenhuma tela (P45). |

### Defeitos novos
- **P47 — Checkout do cardápio web não avança sozinho depois da confirmação por WhatsApp.** O cliente monta o pedido no computador, pede o link, confirma no celular, e a tela do computador continua em "Mandamos um link no seu WhatsApp". Recarregar não reconhece o cliente (pede o WhatsApp de novo, preenchido mas não verificado) e a escolha de Retirar volta para Entrega. A sacola, que a tela diz ficar "guardada", só existe no navegador do computador. Hoje o cliente é levado a refazer o pedido no celular.

### Não retestado nesta rodada
A2, A3, A4, A6 (criar empresa, loja e gerente gravam dado real e mandam link por WhatsApp; esperam dado de teste do Farley). E7, F9, H2 e os demais ⛔ ainda por fazer.

### Observações
- `/apps/gestao/lojas` dá 404; a lista de lojas está em `/apps/gestao/carteira`.
- A ficha da loja na Gestão, em janela estreita, fica com botões sobrepostos.
- O Caixa de 07/12 continua aberto ("passou do fim do expediente há 36 h"), e isso bloqueia venda de balcão hoje.

Passagem para quem for investigar e corrigir (evidências, pistas no código, como provar a correção): `entregas/reteste-09-12-handoff.md`.
