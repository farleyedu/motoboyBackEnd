# P1 · Contatos e mensagens da ficha (registro para o P5)

## Arquivos alterados
Nenhum. A conferência linha a linha mostrou tudo implementado em `GestaoMensagens/`, `Controllers/GestaoMensagensController.cs` e `Payments/Assinaturas/EnviosService.cs`.

## Já estava pronto
- POST/DELETE `/api/gestao/estabelecimentos/{id}/contatos`: nome 2–60, papéis dono/gerente/caixa/financeiro/outro, `TelefoneValido`, 409 `CONTATO_EXISTE` com `{contatoId, nome}` (conferência prévia e corrida no INSERT, índice único `ux_gestao_contatos_loja_telefone`), id `g:<uuid>`, origem `gestao`, exclusão lógica, 400 `CONTATO_DA_LOJA` para usuário da loja.
- `ContatosAsync` une usuários e contatos ativos, sem repetir telefone, com papel e origem.
- Envio para contato `g:` (resolvido por `EscolherContato`).
- Jornada com autor: "Contato novo: nome (papel)" e "Contato tirado: nome" (`JornadaDaLoja.RegistrarAsync`).
- Avulso: `opcoes?telefone=` e `telefoneAvulso` no POST; os dois juntos com `contatoId` dão 400; janela de 24h por número e canal; sem entrada anterior = janela fechada e `exigeModelo = true`; número não vira contato; `telefoneE164` e `avulso: true` voltam no `MensagemDto`.
- Conversa financeira: todo envio de `EnviosService` passa por `IGestaoMensagensService.EnviarAsync` (painel, número da Zippy ou pessoal) e já grava a linha em `gestao_mensagem`. O `GET /api/gestao/mensagens` já o devolve, com canal, destinatário e ordem. Não há consulta extra a `comercial_envio`, então não duplica.

## Itens completados
Nenhum.

## Alterações externas ou de schema
Nenhuma nova. Depende da migração já existente `20261223_01_ficha_da_loja` (ainda não aplicada em produção). Sem ela a lista segue só com usuários (a tabela ausente é tratada), mas salvar contato falha.

## Divergências do contrato
- Validação de nome, papel e telefone responde 422 (o contrato não fixa o código).
- `MensagemDto` não traz o tipo do envio (cobrança/cartão) nem o `cobrancaId`; se o balão precisar distinguir, é campo novo (decisão do P5).
- Nada foi compilado nem testado, conforme o pedido.
