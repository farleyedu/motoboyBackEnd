# Fluxos de teste — Fase 1 (cobertura total)

Agrupados por módulo. Cada fluxo: passos curtos → **✔** check · **G?** reflete no gestão (quando muda
estado) · **erro** bloqueia (paro) / segue (registro e continuo). Visão: 🏪 loja · 🛠 gestão.
As anotações de cada fluxo vão no [`relatorio.md`](relatorio.md).

Ordem de execução: **A → B → C → D → E → F → G → H → I → J → K → L**, com o **grupo M (reflexo no gestão)**
checado junto dos fluxos que mudam estado, não só no fim.

---

## A. Acesso e criação da loja (🛠 gestão)

- **A1** — Entrar: gestor no painel, gerente no Chrome. ✔ ambos logados. erro: bloqueia.
- **A2** — Criar empresa. ✔ empresa listada. erro: bloqueia.
- **A3** — Criar loja (nome, tipo, empresa). ✔ loja em **IMPLANTAÇÃO**. **G?** aparece na lista de lojas. erro: bloqueia.
- **A4** — Criar loja com CNPJ/identificador repetido. ✔ recusa com `ESTABELECIMENTO_DUPLICADO`. erro: segue.
- **A5** — Ligar módulos dos 8 testes + Simulador (plano de teste). ✔ módulos ativos. **G?** refletem na loja. erro: bloqueia o módulo.
- **A6** — Criar gerente e gerar link de 1º acesso. ✔ link gerado. erro: bloqueia.
- **A7** — Gerente define senha (você) e entra no Chrome. ✔ gerente logado; item `gerente_senha` ok. erro: bloqueia.

## B. Prontidão e começar a operar

- **B1** 🏪 — Cadastro: tipo, endereço, coordenada, horário, raio, contato. ✔ cada item de prontidão vira `ok`. erro: bloqueia o item.
- **B2** 🏪 — Prontidão parcial: salvar sem horário. ✔ loja fica "fechada" (`SEM_HORARIO`); item pendente. erro: segue.
- **B3** 🏪 — Coordenada 0,0 / inválida. ✔ item `coordenada` não passa. erro: segue.
- **B4** 🏪 — Raio 0 e sem zonas. ✔ item `raio_entrega` pendente. erro: segue.
- **B5** 🛠 — Prontidão na visão gestão (`GET api/gestao/.../prontidao`). ✔ mostra infra ("Aguardando a Zippy") e percentual. **G?** bate com a visão da loja. erro: segue.
- **B6** 🏪 — "Começar a operar" com item faltando. ✔ 422 `PRONTIDAO_INCOMPLETA` com a lista. erro: segue.
- **B7** 🛠 — Gestor (super admin) tenta iniciar operação. ✔ 403. erro: segue.
- **B8** 🏪 — Prontidão 100% → gerente clica "Começar a operar". ✔ situação vira **TESTE** 15 dias; `diasTesteRestantes`. **G?** painel comercial da gestão mostra a loja em teste. erro: bloqueia operação.

## C. Abrir / fechar loja (🏪 + 🛠)

- **C1** — Abrir hoje. ✔ loja **aberta**; `podeAbrir`. **G?** gestão vê aberta. erro: bloqueia pedidos.
- **C2** — Abrir fora do horário. ✔ recusa `FORA_HORARIO` com próxima abertura. erro: segue.
- **C3** — Fechar agora. ✔ loja fecha; não mexe na grade. **G?** gestão vê fechada. erro: segue.
- **C4** — Exceção de horário (feriado/dia especial). ✔ respeita a exceção. erro: segue.

## D. Cardápio (🏪)

- **D1** — Criar categoria. ✔ categoria listada. erro: bloqueia produtos.
- **D2** — Editar / ativar-desativar / excluir categoria. ✔ muda status; esconde do cardápio. erro: segue.
- **D3** — Criar grupo de adicionais/complementos. ✔ grupo criado. erro: segue.
- **D4** — Criar produto (preço, imagem, grupo). ✔ `produto_vendavel` ok; aparece no cardápio. erro: bloqueia E/F de pedido.
- **D5** — Editar produto / trocar preço / imagem. ✔ reflete no cardápio. erro: segue.
- **D6** — Esgotar (disponibilidade) e reativar. ✔ some e volta do cardápio. erro: segue.
- **D7** — Desativar / excluir produto. ✔ sai do cardápio. erro: segue.
- **D8** — Snapshot do cardápio. ✔ snapshot coerente com o cadastro. erro: segue.

## E. Cardápio web (🏪 loja + cliente)

- **E1** — Nome público + publicar. ✔ `nome_publico`/`cardapioweb_publicado` ok; link abre. erro: bloqueia pedido web.
- **E2** — Catálogo público e página de produto. ✔ mostra o que foi cadastrado. erro: segue.
- **E3** — Cotação: endereço dentro do raio. ✔ calcula taxa. erro: segue.
- **E4** — Cotação: fora do raio / abaixo do mínimo. ✔ recusa com motivo neutro ao cliente. erro: segue.
- **E5** — Pedido de **entrega** pelo cardápio web. ✔ entra em Pedidos. **G?** gestão vê o pedido. erro: segue.
- **E6** — Pedido de **retirada** pelo cardápio web. ✔ entra como retirada (sem fila de motoboy). erro: segue.
- **E7** — Pedido com loja **sem WhatsApp**. ✔ recusa `CARDAPIO_SEM_WHATSAPP`. erro: segue.
- **E8** — Loja aceitar / recusar o pedido web. ✔ status muda; cliente vê. erro: segue.
- **E9** — "Pronto para retirada". ✔ status vira pronto; cliente avisado. erro: segue.
- **E10** — Pagamento online do pedido web. ✔ paga e concilia. erro: segue (depende de meio).
- **E11** — Novo código / trocar telefone / cancelar pedido web. ✔ cada ação funciona. erro: segue.
- **E12** — Reembolso: solicitar, aprovar, negar. ✔ fluxo de reembolso completo. erro: segue.

## F. Pedidos — loja (🏪 + 🛠)

- **F1** — Pedido manual de **entrega** (atendente). ✔ entra na fila. **G?** gestão vê. erro: segue.
- **F2** — Pedido manual sem raio / sem coordenada. ✔ 422 `RAIO_ENTREGA_NAO_CONFIGURADO`/`LOJA_SEM_COORDENADA`. erro: segue.
- **F3** — Pedido de **balcão/retirada** (Caixa). ✔ entra como retirada, fora da fila de motoboy. erro: segue.
- **F4** — Ciclo de status: aceitar → preparar → pronto. ✔ muda a cada passo. **G?** reflete. erro: segue.
- **F5** — Editar pedido (itens/endereço). ✔ salva e recalcula. erro: segue.
- **F6** — Cancelar pedido. ✔ cancela com motivo. **G?** gestão vê cancelado. erro: segue.
- **F7** — Cancelar pedido já concluído. ✔ regra de cancelar concluído. erro: segue.
- **F8** — Travar / destravar pedido. ✔ trava e solta. erro: segue.
- **F9** — Encerrar expediente / reabrir encerrado. ✔ encerra e reabre. erro: segue.

## G. Motoboys (🛠 gestão + 🏪 + simulador)

- **G1** — Vincular motoboy por **solicitação**: solicitar, gestão aprovar/recusar. ✔ vínculo criado. erro: bloqueia despacho.
- **G2** — Vincular por **convite**: gestão convida, motoboy aceita/recusa. ✔ vínculo por convite. erro: segue.
- **G3** — Encerrar vínculo. ✔ motoboy sai da loja. erro: segue.
- **G4** — Perfil / veículo / documentos do motoboy. ✔ salva e lista. erro: segue.
- **G5** — Turno: abrir expediente (pré-requisito de despacho), trocar, encerrar. ✔ turno aberto/fechado. **G?** gestão vê o motoboy em expediente. erro: bloqueia H.
- **G6** — Remuneração padrão da loja. ✔ `remuneracao_padrao` ok. erro: segue.
- **G7** — Exceção de remuneração por motoboy; voltar ao padrão. ✔ exceção vence o padrão; reset preserva histórico. erro: segue.
- **G8** — Trocar modalidade com rota ativa. ✔ bloqueia `PAY_MODE_ACTIVE_ROUTE`. erro: segue.

## H. Despacho, rota e entrega (🏪 + simulador + 🛠)

- **H1** — Atribuir motoboy ao pedido / despachar. ✔ oferta criada. erro: segue.
- **H2** — Motoboy **aceita** a oferta (simulador). ✔ pedido em rota. **G?** gestão vê em rota. erro: segue.
- **H3** — Motoboy **recusa** / oferta **expira** (~2 min). ✔ volta a Pendente. erro: segue.
- **H4** — Vagas de motoboy esgotadas. ✔ recusa `VAGAS_MOTOBOY_ESGOTADAS`. erro: segue.
- **H5** — Fila com vários pedidos: reordenar. ✔ ordem muda. erro: segue.
- **H6** — Concluir o atual da fila; "chegou na loja"; retomar. ✔ cada ação avança a fila. erro: segue.
- **H7** — Saiu para entrega → entregue → concluir. ✔ pedido concluído. **G?** gestão vê concluído. erro: segue.
- **H8** — Transferir pedido/fila entre motoboys: aprovar/rejeitar. ✔ transferência completa. erro: segue.

## I. Mapa de pedidos / Modo Comando (🏪 + 🛠)

- **I1** — Pedido e motoboy aparecem no mapa. ✔ mostram-se corretos. erro: segue.
- **I2** — Posição atualiza (mover no simulador). ✔ mapa acompanha. **G?** mesma posição no acompanhamento. erro: segue.
- **I3** — Vários motoboys ao mesmo tempo. ✔ cada um no seu ponto. erro: segue.
- **I4** — Presença expira / motoboy offline. ✔ marca desatualizado/offline. erro: segue.

## J. Atendimento / WhatsApp (🏪 + celular de teste)

- **J1** — Apontar canal de teste para a loja (gestão); canal "recebendo". ✔ canal ativo. erro: bloqueia J.
- **J2** — Cliente manda mensagem → chega em Chats. ✔ conversa abre. **G?** aparece no atendimento. erro: segue.
- **J3** — Responder o cliente. ✔ resposta entregue no celular. erro: segue.
- **J4** — Respostas rápidas: criar, editar, renderizar, usar, excluir. ✔ atalho funciona. erro: segue.
- **J5** — Conversa amarrada ao pedido / vincular. ✔ conversa ligada ao pedido. erro: segue.
- **J6** — Aviso de despacho ao cliente. ✔ cliente recebe "saiu/chegando". erro: segue.
- **J7** — Mensagens com o motoboy e com o grupo de motoboys. ✔ chega e marca lida. erro: segue.

## K. Clientes (🏪 + 🛠)

- **K1** — Criar cliente. ✔ cliente listado. erro: segue.
- **K2** — Editar cliente / trocar nome. ✔ salva. erro: segue.
- **K3** — Endereços: criar, editar, excluir. ✔ CRUD completo. erro: segue.
- **K4** — Excluir cliente. ✔ sai da lista. erro: segue.
- **K5** — Cliente dos pedidos (E5/F1) aparece com histórico e insights. ✔ consolida os pedidos certos. **G?** mesma visão na gestão. erro: segue.

## L. iFood (🛠 gestão + sandbox)

- **L1** — Transferir o merchant de teste para a loja; ligar toggles (polling, import, comandos, conclusão). ✔ loja ligada, serviço no ar. erro: bloqueia L.
- **L2** — Pedido novo no sandbox → importa. ✔ aparece "Sincronizado", sem "requer revisão". **G?** gestão vê o pedido iFood. erro: segue.
- **L3** — Comandos: confirmar → preparar → pronto → despachar. ✔ viram eventos na ordem; prematuro é bloqueado. erro: segue.
- **L4** — Entrega Zippy em pedido iFood (herda a flag, aceite não despacha). ✔ regra respeitada. erro: segue.
- **L5** — Retirada (TAKEOUT) pelo painel. ✔ código oficial, recebimento, recibo. erro: segue.
- **L6** — Cancelamento oficial em rota. ✔ aviso ao motoboy; fila atualiza. erro: segue.
- **L7** — Pagamento na entrega (dinheiro/troco, misto). ✔ saldo a cobrar e troco corretos. erro: segue.
- **L8** — Eventos: reprocessar e dispensar (anotação); marcar conferido. ✔ auditoria registra; volta a sincronizado. erro: segue.
- **L9** — Alertas de atraso (3 e 6 min) e polling parado. ✔ aviso amarelo/vermelho. erro: segue.

## M. Reflexo no gestão (🛠 — prioridade nº 1, checado ao longo)

Para cada ação marcada **G?** acima, confirmar na gestão (Acompanhamento, Hoje, Pessoas, Dinheiro):

- **M1** — Situação da loja (implantação → teste → aberta/fechada) bate.
- **M2** — Cada pedido criado/aceito/concluído/cancelado aparece com o estado certo.
- **M3** — Motoboy em expediente e em rota aparece, com posição.
- **M4** — Contagem do dia (pedidos, entregas) bate com o que fizemos.
- **M5** — Cliente e valores batem.
- **M6** — Defasagem/atraso: anotar qualquer diferença entre o que a loja fez e o que a gestão mostra.

---

## Viabilidade da loja pequena (anotar ao longo)

Perfil: ~5 pedidos/dia, 1–2 motoboys. Anotar qualquer passo obrigatório difícil, exigência que ela não
consiga cumprir, ou risco no dia a dia. Entra no veredito do relatório.
