-- Só leitura: compara o que os scripts 2 a 6 gravam com a estrutura real do banco.
-- Resultado vazio = nenhuma coluna faltando. Pode rodar em "Somente leitura".
WITH usa(script, tabela, colunas) AS (VALUES
('2','empresas','{nome_fantasia,razao_social,cnpj,telefone,email,site,timezone_iana}'),
('2','estabelecimentos','{id,id_empresa,tipo_unidade,nome_fantasia,slug,logradouro,numero,bairro,cidade,uf,cep,latitude,longitude,ativo,aceita_pedidos,timezone_iana,raio_entrega_km,pedido_minimo,taxa_entrega_fixa,taxa_entrega_por_km,tempo_preparo_min,modulos_ativos,plano_comercial,motoboys_base,id_tipo_estabelecimento,status,situacao_comercial,operacao_iniciada_em,teste_termina_em,bloqueado_em,bloqueado_motivo,data_criacao}'),
('2','usuario','{nome,email,senha,senha_pendente,is_super_admin,ultimo_estabelecimento_acessado,provider,created_at,updated_at}'),
('2','usuario_empresas','{id,id_usuario,id_empresa,tipo_acesso,status,data_convite,data_aprovacao,ativo,created_at,updated_at}'),
('2','usuario_estabelecimentos','{id,id_usuario,id_estabelecimento,tipo_acesso,status,data_convite,data_aprovacao,ativo,created_at,updated_at}'),
('2','assinatura','{id,id_estabelecimento,plano_chave,periodicidade,preco,status,financeiro,inadimplente_desde,ancora,periodo_inicio,periodo_fim,metodo,ativada_em,encerrada_em,encerramento_motivo,cancelamento_solicitado_em,cancelamento_motivo,created_at,updated_at}'),
('2','assinatura_ciclo','{id,id_assinatura,id_estabelecimento,numero,plano_chave,periodicidade,preco,inicio,fim,status,aplicado_em,created_at}'),
('2','comercial_cobranca','{id,id_estabelecimento,tipo,id_assinatura,id_ciclo,descricao,valor,vencimento,status,meio,pago_em,pago_via,valor_pago,idempotency_key,created_at,updated_at}'),
('2','estabelecimento_servico','{id_estabelecimento,servico_codigo}'),
('2','usuario_estabelecimentos','{id,id_usuario,id_estabelecimento,tipo_acesso,status,data_convite,data_aprovacao,permissoes_customizadas,ativo,created_at,updated_at}'),
('2','estabelecimento_horario','{estabelecimento_id,dia_semana,fechado,abre_as,fecha_as}'),
('2','delivery_settings','{estabelecimento_id}'),
('2','delivery_zona','{id,estabelecimento_id,nome,raio_ate_km,taxa,cor,ordem,ativo,criado_em,atualizado_em}'),
('2','cardapio_web_config','{id_estabelecimento,nome_publico,publicado,aceita_entrega,aceita_retirada,delivery_time_label,created_at,updated_at}'),
('3','cardapio_categoria','{id,id_estabelecimento,nome,slug,emoji,descricao,ordem,ativo,created_at,updated_at}'),
('3','cardapio_produto','{id,id_estabelecimento,categoria_id,nome,slug,emoji,descricao,descricao_curta,preco_base,is_club,eco_friendly,ordem,ativo,destaque,disponivel,publico_web,created_at,updated_at}'),
('3','cardapio_grupo_adicional','{id,id_estabelecimento,nome,tipo,descricao,min_selecionados,max_selecionados,ordem,ativo,created_at,updated_at}'),
('3','cardapio_grupo_adicional_item','{id,id_grupo,nome,descricao,preco,ordem,ativo,created_at,updated_at}'),
('3','cardapio_produto_grupo','{id_produto,id_grupo,ordem,created_at}'),
('3','clientes','{id,id_estabelecimento,telefone_e164,nome,data_criacao,data_atualizacao}'),
('4','motoboy','{nome,telefone,placa_moto,status,is_simulated,id_estabelecimento}'),
('4','motoboy_estabelecimento','{motoboy_id,estabelecimento_id,ativo}'),
('4','pedido','{id_estabelecimento,status_pedido,motoboy_responsavel,nome_cliente,telefone_cliente,endereco_entrega,entrega_rua,entrega_numero,entrega_bairro,region,entrega_cidade,entrega_estado,entrega_cep,latitude,longitude,value,subtotal,taxa_entrega,desconto,tipo_pagamento,status_pagamento,observacoes,codigo_entrega,data_pedido,horario_pedido,previsao_entrega,horario_saida,horario_entrega,origem,origem_ref,cliente_id,modalidade,dia_operacional,created_at,updated_at}'),
('4','pedido_item','{pedido_id,produto_id,nome,quantidade,preco_unitario,adicionais,ordem}'),
('4','delivery_route_stops','{estabelecimento_id,motoboy_id,pedido_id,position,stop_status,assigned_at_utc,started_at_utc,picked_up_at_utc,arrived_at_utc,completed_at_utc,completed_by,updated_at_utc}'),
('5','gestao_contas','{id,estabelecimento_id,tipo,subtipo,nome,chave_idempotencia,criado_por}'),
('5','gestao_caixas','{estabelecimento_id,conta_gaveta_id,conta_cofre_id}'),
('5','gestao_acontecimentos','{id,estabelecimento_id,tipo,modulo,data_fato,registrado_em,mes_referencia,responsavel_id,origem_tipo,origem_id,descricao,dados,chave_idempotencia,hash_conteudo}'),
('5','gestao_lancamentos','{id,estabelecimento_id,acontecimento_id,linha,conta_id,natureza,sentido,valor,status,mes_referencia,data_vencimento,data_pagamento,categoria,descricao}'),
('5','gestao_contas_fixas','{id,estabelecimento_id,nome,finalidade,valor_previsto,dia_vencimento,valor_varia,criado_por,atualizado_por,ativa_desde}'),
('5','gestao_caixa_dias','{estabelecimento_id,dia,fundo,aberto_por,aberto_em,abertura_id,fechado_por,fechado_em,fechamento_id,esperado,contado,justificativa,fica,cofre,aprovado_por,aprovado_em}'),
('5','gestao_meses_fechados','{estabelecimento_id,mes,acontecimento_id,fechado_por}'),
('5','insumo','{id,estabelecimento_id,nome,unidade,categoria,criado_por}'),
('5','insumo_custo','{id,estabelecimento_id,insumo_id,quantidade_compra,unidade_compra,valor_compra,custo_base,origem,vigencia_inicio,criado_por,chave_idempotencia}'),
('5','gestao_acontecimentos','{id,estabelecimento_id,tipo,modulo,data_fato,mes_referencia,responsavel_id,descricao,dados,chave_idempotencia,hash_conteudo}'),
('5','gestao_movimentos_estoque','{id,estabelecimento_id,acontecimento_id,linha,item_id,item_nome,quantidade,unidade,tipo,mes_referencia,confirmado_por,confirmado_em}'),
('5','gestao_estoque_minimos','{estabelecimento_id,item_id,minimo,atualizado_por}'),
('5','gestao_pessoas','{id,estabelecimento_id,nome,funcao,funcao_codigo,vinculo,regra,paga_com,usuario_id,desde,criado_por,atualizado_por}'),
('5','mesas_config','{estabelecimento_id,ativo,dados,versao,atualizado_por}'),
('5','mesa_planta','{id,estabelecimento_id,versao,revisao,estado,documento,salvo_por,publicado_em,publicado_por}'),
('5','mesa_andar','{id,estabelecimento_id,chave_planta,nome,nivel,ativa,planta_versao}'),
('5','mesa_area','{id,estabelecimento_id,chave_planta,piso_id,nome,cor,ativa,planta_versao}'),
('5','mesa','{id,estabelecimento_id,numero,piso_id,setor_id,capacidade,forma,reservavel,ativa,planta_versao,chave_planta}'),
('5','mesa_estado','{mesa_id,estabelecimento_id,status,versao,motivo_bloqueio}'),
('6','conversas','{id,id_conversa_grupo,id_estabelecimento,id_cliente,canal,estado,status_atendimento,id_agente_atribuido,qtd_nao_lidas,data_primeira_mensagem,data_ultima_mensagem,data_ultima_entrada,data_ultima_saida,janela_24h_inicio,janela_24h_fim,data_fechamento,data_criacao,data_atualizacao}'),
('6','mensagens','{id,id_conversa,direcao,tipo,status,conteudo,autor_tipo,criada_por,data_envio,data_criacao}'),
('6','gestao_documentos','{id,estabelecimento_id,origem,impressao,fornecedor_cnpj,fornecedor_nome,data_emissao,numero,total,leitura,criado_por,criado_em}'),
('6','gestao_acontecimentos','{id,estabelecimento_id,tipo,modulo,data_fato,mes_referencia,responsavel_id,origem_tipo,origem_id,descricao,dados,chave_idempotencia,hash_conteudo}'),
('6','gestao_lancamentos','{id,estabelecimento_id,acontecimento_id,linha,conta_id,natureza,sentido,valor,status,mes_referencia,data_vencimento,data_pagamento,categoria,descricao}'),
('6','gestao_vinculos','{id,estabelecimento_id,fornecedor_cnpj,nome_chave,descricao,unidade_cupom,insumo_id,unidade_base,fator,estado,documento_id,confirmado_por,confirmado_em}'),
('6','gestao_movimentos_estoque','{id,estabelecimento_id,acontecimento_id,linha,item_id,item_nome,quantidade,unidade,tipo,mes_referencia,confirmado_por,confirmado_em}'),
('6','gestao_ficha_componente','{id,estabelecimento_id,produto_id,insumo_id,quantidade,unidade,ordem,atualizado_por}'),
('6','gestao_pessoas','{id,estabelecimento_id,nome,funcao,vinculo,regra,paga_com,desde,criado_por,atualizado_por}'),
('6','gestao_lancamentos','{id,estabelecimento_id,acontecimento_id,linha,natureza,sentido,valor,status,mes_referencia,categoria,finalidade,descricao}'),
('6','gestao_turnos','{id,estabelecimento_id,pessoa_id,data,entrada,saida,status,avulso,justificada,entregas,adicionais,base_comissao,valor,previsto,itens,revisao,acontecimento_id,lancamento_id,criado_em,atualizado_em}'),
('6','delivery_rider_pay_plans','{id,estabelecimento_id,motoboy_id,mode,rate,created_by}')
)
SELECT u.script, u.tabela, c AS coluna, 'o script grava, mas não existe no banco' AS problema
  FROM usa u CROSS JOIN LATERAL unnest(u.colunas::text[]) c
 WHERE NOT EXISTS (SELECT 1 FROM information_schema.columns i
                    WHERE i.table_schema = 'public' AND i.table_name = u.tabela AND i.column_name = c)
UNION
SELECT u.script, u.tabela, i.column_name::text, 'obrigatória no banco, e o script não preenche'
  FROM usa u JOIN information_schema.columns i ON i.table_schema = 'public' AND i.table_name = u.tabela
 WHERE i.is_nullable = 'NO' AND i.column_default IS NULL AND i.is_identity = 'NO' AND i.is_generated = 'NEVER'
   AND NOT i.column_name = ANY (u.colunas::text[])
   AND (u.tabela, i.column_name::text) <> ('motoboy', 'canonical_motoboy_id')   -- preenchida por gatilho
 ORDER BY 1, 2, 3;
