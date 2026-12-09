# Prompt 6 — Gestão: criar empresa e loja (P1–P9, P11)

Copie tudo abaixo da linha em uma sessão nova. Roda **em paralelo com o prompt 9**, depois que o prompt 5 terminou.

---

Corrija os problemas de cadastro de empresa e loja pela Gestão da Zippy, achados num teste de ponta a ponta. O detalhe de cada um está em `motoboyBackEnd/docs/teste-e2e/relatorio.md` (números P__ abaixo); leia antes.

**Repositórios** (raiz = a pasta que tem os três: `C:\Users\farley.silva\MotoboyApp` ou `C:\Users\farle\TI\Zippy`, conforme a máquina): API `motoboyBackEnd` (ASP.NET + PostgreSQL) · painel `zippy-admin` (Next.js).

## Regras

- Responda em português.
- **Não escreva testes e não rode a suíte de testes**: isso é do prompt 10. Não rode `dotnet build` (outra sessão trabalha na mesma pasta da API ao mesmo tempo). No painel pode rodar `npx tsc --noEmit`; não rode `next build`.
- Outra sessão (prompt 9: pedidos, atendimento e clientes) está editando ao mesmo tempo. **Não edite**: `zippy-admin/src/features/pedidos/**`, `zippy-admin/src/features/delivery/**`, `zippy-admin/src/features/chat/**`, `zippy-admin/src/app/(DashboardLayout)/apps/clientes/**`, `Service/AtendimentoRules.cs`, `Repository/AtendimentoRepository.cs`. Se precisar mudar algo ali, anote na entrega.
- **Suas áreas:** `Repository/GestaoRepository.cs`, `Service/GestaoService.cs`, `Controllers/GestaoEmpresasController.cs`, `Controllers/GestaoEstabelecimentosController.cs` (ou o controller da rota `POST /api/gestao/estabelecimentos`), `Repository/CrmRepository.cs`, `Service/CrmAssociacaoRegras.cs`, `zippy-admin/src/features/gestao/carteira/**`, `zippy-admin/src/features/gestao/cadastro/**`, `zippy-admin/src/app/components/apps/gestao/shared/organizationUtils.ts`, e o formulário do lead/ficha do Acompanhamento só no que for do P7.
- As linhas citadas são de 09/12/2026; confira antes de editar.
- Não faça commit nem publique. Banco e log da Render: só leitura, e só se tiver acesso; senão deixe a consulta escrita na entrega.

## A. "Nova loja" dá 500 (P1) — BLOQUEADOR, INVESTIGAR

As duas rotas (`POST /api/gestao/empresas` e `POST /api/gestao/estabelecimentos`) devolvem 500 até com o cadastro mínimo, e nada é gravado. O caminho do Acompanhamento (`CrmRepository`, "Teste sem compromisso") funciona e chama o mesmo `PlanoDeTeste.AplicarNaCriacaoAsync`.
- Suspeitos (o caminho que funciona não os executa): `LigarServicosPadraoAsync` (`GestaoRepository.cs` ~404 e ~1318), `GarantirGerenteAsync` na mesma transação (~104, ~378, ~405), e o que o INSERT da Gestão tem a mais (`motoboys_base`, `plano_comercial`, slug por `GarantirSlugDisponivelAsync`).
- **Primeiro prove a causa**: log da Render ("Erro ao criar empresa de gestao" / "Erro ao criar estabelecimento") ou reproduza com o PostgreSQL portátil (`obj/delivery-validation/postgres/bin`) chamando o repositório com o cadastro mínimo. Não corrija no escuro.
- Corrija e faça o 500 dizer o que falhou (código de erro, não só "Erro ao criar empresa.").

## B. Opção padrão de WhatsApp recusada (P2) — CONFIRMADO

O painel envia `whatsapp.modo = "proprio"` (`features/gestao/cadastro/cadastroRules.ts:107`, `whatsappDaLojaNova` em `organizationUtils.ts`); a API só aceita `proprio_depois`, `zippy` ou `central` (`GestaoService.cs` ~1437-1445). Alinhe (prefira a API aceitar `proprio` como sinônimo e o painel passar a mandar o valor certo). Na rota de **empresa nova** a API ignora o bloco `whatsapp`: faça valer também lá.

## C. Formulário da Nova loja (P3, P4, P5, P9)

- **P3:** a lista de empresas existentes (`NovaLojaModal.tsx:143`, `maxHeight: 132`) encolhe para altura 0 em telas baixas (588 px). Impedir o encolhimento (`flex-shrink: 0` / `min-height`) e conferir em 1280×800 e 1366×600.
- **P4:** "O tipo sugere os módulos" não sugere: o formulário nasce com `modulosAtivos: ['Usuarios']` (`organizationUtils.ts:177`) e `applySuggestedModulesForEstablishmentType` (~219) só aplica se a lista estiver vazia ou igual à sugestão anterior. Nascer com a sugestão do tipo padrão.
- **P5:** erro do servidor no topo e validação no meio ficam fora da vista quando a tela está rolada até o botão. Mostrar o erro junto do botão ou rolar até ele.
- **P9:** "Criar o usuário do dono" desativa o botão sem WhatsApp e não diz que ele é obrigatório. Marcar o campo e dizer o que falta.

## D. Erros e duplicados (P6, P8)

- **P6:** `GestaoEmpresasController.Criar` não trata registro duplicado (a rota de loja devolve `ESTABELECIMENTO_DUPLICADO`). Devolver código próprio.
- **P8:** "Ja existe a empresa X com este CNPJ. Confirme que e ela para ligar o contrato." (`CrmAssociacaoRegras.cs:63`) não tem botão nem campo para confirmar. Oferecer a confirmação (ligar à empresa existente) e corrigir os acentos.

## E. Dados do lead que se perdem (P7, P11) — INVESTIGAR

- **P7:** lead criado com contato e WhatsApp; a ficha da loja mostra "Sem contato · Responsável" e o dono precisa ser digitado de novo. Levar contato e WhatsApp do lead para a loja e pré-preencher o usuário do dono.
- **P11:** loja criada pelo Acompanhamento com CNPJ mostra "CNPJ da loja ainda não foi cadastrado" em "Para operar". `CrmRepository` lê o CNPJ do lead (~32, ~99, ~155); descubra onde ele deixa de chegar à loja (ou se a prontidão lê de outro lugar) e corrija.

## Ao terminar

Escreva `motoboyBackEnd/docs/teste-e2e/entregas/prompt-6.md` com:
- Cada arquivo mudado e o que mudou; a causa provada do P1 (com a evidência).
- **O que o prompt 10 precisa testar**, em casos concretos (ex.: criar empresa nova com cadastro mínimo → 201 e loja gravada; `modo = "proprio"` aceito nas duas rotas; CNPJ repetido → código próprio; loja do Acompanhamento com CNPJ não pede CNPJ na prontidão).
- Pendências e decisões.
Depois me resuma em poucas linhas.
