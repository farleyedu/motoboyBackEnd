# Prompt 8 — Cardápio no painel, horário da loja e CEP (P14–P17, P22, P32)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 7**, depois que os prompts 6 e 9 terminaram.

---

Corrija os problemas de cardápio (no painel e no link público), de horário e de CEP da Zippy, achados num teste de ponta a ponta. O detalhe está em `motoboyBackEnd/docs/teste-e2e/relatorio.md`; leia antes, e também `docs/teste-e2e/entregas/prompt-1.md` e `prompt-3.md` (já mexeram no cardápio público e no checkout).

**Repositórios** (raiz = `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`): API `motoboyBackEnd` · painel e cardápio `zippy-admin`.

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 10. Não rode `dotnet build`. No painel pode rodar `npx tsc --noEmit`.
- Outra sessão (prompt 7: prontidão e Gestão) está editando ao mesmo tempo. **Não edite**: `Service/ProntidaoRegras.cs`, `Acompanhamento/**`, `Service/MotoboyWorkService.cs`, `zippy-admin/src/features/gestao/**`, `zippy-admin/src/features/configuracoes/**`.
- **Suas áreas:** `zippy-admin/src/app/components/apps/cardapio/**` (gestão do cardápio, prévia, checkout, cardápio público), `zippy-admin/src/app/(DashboardLayout)/apps/cardapio/**`, `zippy-admin/src/features/store-operation/**`, `Controllers/PublicCardapioSnapshotController.cs` (só textos), o formulário de endereço do Novo pedido (`delivery/components/CreateOrderDialog.tsx` e o helper de CEP que ele usa).
- As linhas citadas são de 09/12/2026; confira antes de editar.
- Não faça commit nem publique. Banco da Render: só leitura.

## A. Produto "já está à venda" antes de publicar (P14, P15)

- **P14:** ao salvar o produto, `ProdutoModal.tsx:474` diz "já está à venda" (no cardápio web) mesmo com o cardápio não publicado; a prévia mostra "Não foi possível carregar o cardápio agora". Dizer onde ele aparece de fato (balcão/WhatsApp agora; web depois de publicar) e dar à prévia um estado próprio "ainda não publicado".
- **P15:** categoria pausada não aparece como pausada na lista de categorias nem no formulário de produto; criar produto nela diz "já está à venda no balcão, no WhatsApp e no cardápio web" e ele não aparece em lugar nenhum. Selo "pausada" e mensagem coerente.

## B. Link do cardápio antes de operar (P16)

Em Implantação o link público responde "Cardapio indisponivel no momento." (`PublicCardapioSnapshotController.cs:33-35`, sem acento, texto quase invisível) enquanto o painel diz "Publicado, clientes já podem pedir". No painel: dizer que o link abre ao começar a operar. No público: acentuar e dar contraste; se o código de erro permitir, dizer "Esta loja ainda não começou a receber pedidos".

## C. Endereço e horário (P17, P22)

- **P17:** no Novo pedido, o CEP 38400-128 escreve a faixa de numeração ("até 568/569") no Complemento. Não usar o campo de faixa do CEP como complemento; conferir as outras telas que usam CEP (checkout do cardápio, cadastro da loja, clientes).
- **P22:** depois de "Fechar agora" às 14:28, o aviso do topo diz "Loja fechada · abre às 14:28" e o cardápio web diz "Abrimos amanhã às 18:00". `StoreOperationProvider.tsx:227` usa `control.abreAs`; descubra por que ele vem com a hora do fechamento e use a próxima abertura real (a mesma do cardápio). Inclua o C4 do relatório: o status do painel só atualizou depois de recarregar ao criar exceção de horário.

## D. Cardápio público: acabamento (P31) e taxa antes do WhatsApp (P32)

- **P31:** "Observacao" sem acento; aviso de loja fechada com contraste muito baixo.
- **P32 — DECIDIDO:** no checkout, a taxa de entrega só aparece depois de informar o WhatsApp e ter mandado mensagem para a loja. **É de propósito** (a taxa depende do endereço, que vem com a identificação). Então:
  - **Taxa fixa** (a loja cobra o mesmo valor em todo o raio): mostrar o valor desde o começo — no cardápio ("Entrega R$ 6,00") e no resumo da sacola — sem esperar o WhatsApp. O endereço continua sendo conferido depois (fora do raio ainda bloqueia).
  - **Taxa por distância/zona:** avisar antes de pedir o WhatsApp: "A taxa de entrega é calculada pelo seu endereço; confirme seu WhatsApp para ver." Trocar o "Entrega calculada no endereço" por um texto que não prometa o valor antes da hora.
  - Atenção ao P36: não afrouxe a verificação de identidade, só a exibição da taxa fixa.

## Ao terminar

Escreva `motoboyBackEnd/docs/teste-e2e/entregas/prompt-8.md` com cada arquivo mudado, **o que o prompt 10 precisa testar** em casos concretos (ex.: produto salvo com cardápio não publicado não diz "à venda no cardápio web"; CEP com faixa não preenche complemento; fechar agora mostra a próxima abertura real) e as decisões. Depois me resuma em poucas linhas.
