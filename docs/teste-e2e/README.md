# Teste de ponta a ponta — Zippy (QA)

Da criação de uma loja até ela operando, com **cobertura total** (todas as variações, não só o caminho
feliz), nos 8 módulos pedidos: **Pedidos, Mapa de pedidos, Motoboys, iFood, Atendimento, Clientes,
Cardápio e Cardápio web**. Os demais módulos ficam de fora.

- **O plano (fluxos detalhados):** [`fluxos.md`](fluxos.md)
- **O registro (resultado de cada fluxo):** [`relatorio.md`](relatorio.md)

---

## Papel e prioridade

Eu atuo como **QA**: opero pela **loja** (gerente/atendente) e **confirmo pela gestão** se cada ação
aparece lá. A **prioridade nº 1** é essa: o que o funcionário da loja faz reflete, correto, na visão da
gestão (acompanhamento, hoje, números). Todo fluxo que muda estado tem a pergunta **"reflete no gestão?"**.

Dois olhares em todo o plano:
- **Visão loja (lojista):** é fácil, claro, sem travar?
- **Visão gestão:** a gestão enxerga a verdade da loja em tempo real?

---

## Pergunta de negócio a responder

**Uma loja pequena já pode começar a operar?** Perfil: ~5 pedidos/dia, 1 a 2 motoboys/dia. Ao longo dos
fluxos eu anoto qualquer impedimento que atrapalharia esse perfil (passo obrigatório difícil, exigência
que ela não tem como cumprir, risco no dia a dia).

---

## Entregável (relatório final)

Depois de rodar tudo, entrego, separado por **visão loja** e **visão gestão**:
1. **O que funciona.**
2. **O que falhou** (com evidência e código do erro).
3. **Dicas de melhoria.**
4. **O que senti falta.**
5. **Veredito:** a loja pequena pode operar? com quais ressalvas?

---

## Ambiente

- **API:** só a da Render (`zippy-api.onrender.com`). Uma API só, para o tempo real do mapa/acompanhamento
  ficar correto. Ainda não há produção: dados de teste neste banco são aceitáveis.
- **Dois navegadores, duas contas juntas:** gestor no painel embutido; gerente/atendente no Chrome
  (extensão). Cofres de cookie separados, as sessões não se derrubam.
- **Senha:** você digita em cada navegador; eu não tecleio senha na Render. Depois é comigo.

---

## Decisões (Farley, 07/12/2026)

- **iFood:** transferir o merchant de TESTE (hoje na "ZippyGo Restaurante") para a loja nova.
- **WhatsApp/Atendimento:** usar o canal de TESTE, apontado para a loja nova pela Gestão; precisa de um
  celular de teste como cliente.
- **Motoboy:** ligar o Simulador para a loja (sem app no celular).

---

## Fases

1. **Fase 1 (agora):** cobertura total dos fluxos de [`fluxos.md`](fluxos.md) + relatório com o veredito.
2. **Fase 2:** script de banco para gerar histórico fake e coerente (imagens, pedidos, clientes,
   entregas), deixando a loja indistinguível de uma real.
3. **Fase 3:** nova bateria, outros fluxos.
4. **Meta:** com segurança, colocar a loja de um amigo para operar de verdade.

---

## Regra de erro

Pré-requisitos (grupos A, B e o início de G/H) — se quebram, paro e te chamo. Nos demais, erro num fluxo
não impede o próximo: registro e sigo, salvo quando o erro derruba o passo seguinte.

## O que pode impedir (resumo)

- **"Começar a operar":** só o gerente; super admin leva 403.
- **iFood:** você cria o pedido no sandbox; depende do merchant transferido.
- **WhatsApp:** precisa de canal "recebendo" (webhook da Meta) e celular real de teste.
- **Cardápio web:** loja sem número de WhatsApp recusa pedido (`CARDAPIO_SEM_WHATSAPP`).
- **Variáveis de servidor:** lojas com WhatsApp/cardápio web podem ficar em "Aguardando a Zippy".
- **Dados compartilhados:** a loja de teste aparece no acompanhamento e nos números da Gestão.
