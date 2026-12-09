# Prompt 9 — Pedidos, atendimento e clientes (P24, P27–P29, P31, P34, P35)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 6**, depois que o prompt 5 terminou.

---

Corrija os problemas de pedidos, atendimento e clientes da Zippy achados num teste de ponta a ponta. O detalhe de cada um está em `motoboyBackEnd/docs/teste-e2e/relatorio.md` (números P__ abaixo); leia antes. Leia também `docs/teste-e2e/entregas/prompt-3.md` e `prompt-4.md`: eles já mexeram no quadro de Pedidos ("Marcar pronto", editar), no Modo Comando e no Chat. **O P25 ("pronto" no pedido de entrega) foi resolvido no prompt 3**; só confira.

**Repositórios** (raiz = `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`, conforme a máquina): API `motoboyBackEnd` · painel `zippy-admin`.

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 10. Não rode `dotnet build`. No painel pode rodar `npx tsc --noEmit`; não rode `next build`.
- Outra sessão (prompt 6: criar empresa e loja na Gestão) está editando ao mesmo tempo. **Não edite**: `Repository/GestaoRepository.cs`, `Service/GestaoService.cs`, `Controllers/Gestao*.cs`, `Repository/CrmRepository.cs`, `Service/CrmAssociacaoRegras.cs`, `zippy-admin/src/features/gestao/**`, `zippy-admin/src/app/components/apps/gestao/**`.
- **Suas áreas:** `zippy-admin/src/features/pedidos/**`, `zippy-admin/src/features/delivery/**`, `zippy-admin/src/features/chat/**`, `zippy-admin/src/app/(DashboardLayout)/apps/clientes/**`, `Service/AtendimentoRules.cs`, `Repository/AtendimentoRepository.cs` (só o que for destes itens), a consulta que alimenta os números do Modo Comando.
- As linhas citadas são de 09/12/2026; confira antes de editar.
- Não faça commit nem publique. Banco da Render: só leitura.

## A. Retirada com cara de entrega (P24)

A retirada do Caixa (#204) aparece com "ENTREGA ATÉ" um minuto depois da criação ("0 min"), bairro "Centro" e as etapas de motoboy e rota. Cartão próprio de retirada: prazo de preparo (não de entrega), sem bairro e sem etapas de motoboy, no quadro de Pedidos e no Modo Comando. Descubra de onde vem o "Centro" (endereço da loja usado como destino?) e o prazo de 1 min.

## B. Contadores errados (P27, P28)

- **P27:** quadro de Pedidos mostra "cancelados 0" com #205 cancelado no Histórico (`features/pedidos/v2/Board.tsx:105`; o Histórico, `HistoryView.tsx:51`, conta certo). Usar a mesma fonte/regra do dia.
- **P28:** Modo Comando (`/dashboards/dashboard2`) mostra "HOJE 0 ENTREGUES" com 2 concluídos (`delivery/components/command/BaseSidebar.tsx:86`, `CommandListHead.tsx`). Contar entregas sem motoboy cadastrado (saída manual). **Pergunte** se retirada entra; se não entrar, o rótulo deve deixar isso claro.

## C. Endereço do cliente na tela Clientes (P29)

Trocar o número 300 por 310 criou um segundo endereço ("2 salvos") e não há como apagar o antigo. O Chat > aba Cliente já edita e exclui endereço: reaproveite a mesma chamada na tela Clientes (editar e excluir um endereço específico, com confirmação na exclusão).

## D. Acabamento (P31, P34, P35)

- **P31:** cartão do pedido sobrepõe "min restantes" ao preço (1280×800); "Montar rota" mostra o motoboy só como "Motoboy" (usar nome completo/apelido); depois de "Começar a operar" a fase continua "Implantação" até recarregar (atualizar o estado da loja após a ação).
- **P34:** Chat conta "1" pendente por uma conversa **sem mensagem** de cliente **excluído**. Não contar conversa vazia; esconder a de cliente excluído (`features/chat/base/Fila.tsx`/`Doca.tsx`, confira a regra no servidor também).
- **P35:** cabeçalho da conversa assumida corta nome ("Cli") e telefone ("+55 34") em 1280×800; frases prontas ao motoboy sem acento (`AtendimentoRules.cs` ~327, "O cliente nao esta atendendo" e as vizinhas) e textos do Simulador sem acento; "Teste do robô" mostra os botões duas vezes e o código interno ("menu:2_servicos").
- **J2/J6 (do relatório):** asteriscos do WhatsApp aparecem crus no painel (renderizar `*negrito*`); aviso "saiu para entrega" usa "Cliente" em vez do nome quando o nome existe.

## Ao terminar

Escreva `motoboyBackEnd/docs/teste-e2e/entregas/prompt-9.md` com cada arquivo mudado, **o que o prompt 10 precisa testar** em casos concretos (ex.: retirada sem etapas de motoboy; "cancelados" igual ao Histórico; editar endereço não duplica; conversa vazia de excluído não conta) e as pendências/decisões. Depois me resuma em poucas linhas.
