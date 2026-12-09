# Prompt 11 — Segurança: dados do cliente liberados só pelo telefone (P36)

Copie tudo abaixo da linha em uma sessão nova. **Só rode quando decidir tratar o P36** (nos prompts 1–10 ele ficou fora do escopo). Pode rodar sozinho a qualquer momento depois do prompt 5.

---

Corrija uma falha de segurança no checkout público da Zippy, achada num teste de ponta a ponta (P36 em `motoboyBackEnd/docs/teste-e2e/relatorio.md`).

**O que acontece:** no checkout do cardápio web, digitar o telefone de quem falou com a loja na última 1 h mostra "WhatsApp confirmado" em qualquer navegador e abre uma sessão de 30 dias com nome e endereços do cliente (ver, editar, excluir) e permite fazer pedido em nome dele. Código: `Service/ClienteAcessoService.cs` (~25, usa `ObterDisplayPhoneParaServicoAsync`), `Controllers/ClienteAcessoController.cs`; no painel, o checkout em `zippy-admin/src/app/components/apps/cardapio/checkout/**`.

**O que fazer**
- Exigir prova de posse do número: código de uso único enviado pelo WhatsApp da loja (ou link mágico), com validade curta, limite de tentativas por telefone e por IP, e sessão ligada ao aparelho que confirmou.
- Até confirmar, o cliente pode montar o pedido, mas não vê nem altera dados salvos.
- Sessões já abertas pelo método antigo: proponha invalidar (eu decido).
- Testes: sem código não abre sessão; código errado/expirado recusa; limite de tentativas; código certo abre sessão só naquele aparelho.

## Regras

Responda em português. Escreva os testes (API e painel) e rode as suítes afetadas. Não faça commit nem publique sem eu pedir. Render: só leitura. Ao terminar, me resuma o que mudou e o que ficou para decidir.
