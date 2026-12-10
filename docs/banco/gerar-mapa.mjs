// Gera docs/banco/MAPA-GERADO.md a partir de docs/banco/mapa-banco.json (saída de extrair-mapa.sql).
// Uso:  node docs/banco/gerar-mapa.mjs
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const aqui = dirname(fileURLToPath(import.meta.url));
let bruto = readFileSync(join(aqui, 'mapa-banco.json'), 'utf8').replace(/^﻿/, '').trim();
if (bruto.startsWith('"')) bruto = JSON.parse(bruto);           // célula salva como string JSON
const m = typeof bruto === 'string' ? JSON.parse(bruto) : bruto;

// ---------- domínios (pelo prefixo do nome) ----------
const DOMINIOS = [
  ['Núcleo: empresa, loja, usuário', /^(empresas?|estabelecimento|usuario|loja|perfil|permiss|convite|sessao|refresh|zippy_)/],
  ['Pedidos e cardápio', /^(pedido|itens_pedido|timeline_pedido|cardapio|produto|categoria|adicional|complemento|tipo_|checkout|carrinho|cupom)/],
  ['Clientes e endereços', /^(cliente|endereco)/],
  ['Atendimento e WhatsApp', /^(conversa|mensage|canal_|whatsapp|wa_|atendimento|chamado|filamorta|assistente)/],
  ['Entrega e motoboys', /^(delivery_|motoboy|entrega|rota|garagem|frota|turno_motoboy|zippyboy)/],
  ['Acompanhamento (presença, incidentes)', /^acompanhamento/],
  ['iFood', /^ifood/],
  ['Pagamentos (Mercado Pago, InfinitePay, cobrança)', /^(pagamento|mp_|infinitepay|cobranca|nf_|nota)/],
  ['Comercial e assinatura da plataforma', /^(comercial|assinatura|plano|crm|compra_extra|solicitacao_compra|servico)/],
  ['Gestão (financeiro, caixa, estoque, equipe)', /^(gestao|financeiro|insumo|ficha|estoque|caixa|compras?)/],
  ['Mesas e salão', /^mesas?_/],
  ['Social e marketing', /^social/],
  ['Impressão', /^impressao/],
  ['Simulador e testes', /^(simulador|teste)/],
];
const dominioDe = (t) => (DOMINIOS.find(([, re]) => re.test(t)) || ['Outros'])[0];

const COL_LOJA = /^(id_estabelecimento|estabelecimento_id|id_loja|loja_id|recipient_estabelecimento_id)$/;
const tabelas = (m.tabelas || []).map(([nome, linhas, kb, coment, cols, pk]) => ({
  nome, linhas, kb, coment, pk: pk || [],
  cols: (cols || []).map((c) => { const [n, tipo, nn, d] = c.split('|'); return { n, tipo, nn: nn === 'N', d: d === 'd' }; }),
}));
const porNome = Object.fromEntries(tabelas.map((t) => [t.nome, t]));
const fks = (m.fks || []).map(([t, cols, pai, colsPai, del, nome]) => ({ t, cols, pai, colsPai, del, nome }));
const gat = (m.gatilhos || []).map(([t, nome, quando, ev, fn, ligado, recusa]) => ({ t, nome, quando, ev, fn, ligado, recusa }));
const unicos = m.unicos || [];

// ---------- ciclos de chave (Tarjan) ----------
const viz = {};
for (const f of fks) if (f.t !== f.pai) (viz[f.pai] ||= new Set()).add(f.t);
let idx = 0; const ind = {}, low = {}, pilha = [], naPilha = new Set(), ciclos = [];
function sc(v) {
  ind[v] = low[v] = idx++; pilha.push(v); naPilha.add(v);
  for (const w of viz[v] || []) {
    if (ind[w] === undefined) { sc(w); low[v] = Math.min(low[v], low[w]); }
    else if (naPilha.has(w)) low[v] = Math.min(low[v], ind[w]);
  }
  if (low[v] === ind[v]) {
    const comp = []; let w;
    do { w = pilha.pop(); naPilha.delete(w); comp.push(w); } while (w !== v);
    if (comp.length > 1) ciclos.push(comp.sort());
  }
}
for (const t of Object.keys(viz)) if (ind[t] === undefined) sc(t);
const autoref = fks.filter((f) => f.t === f.pai);

// ---------- colunas de loja/empresa sem chave ----------
const temFk = new Set(fks.flatMap((f) => f.cols.map((c) => `${f.t}.${c}`)));
const semFk = [];
for (const t of tabelas) for (const c of t.cols)
  if (/(estabelecimento|empresa|loja|usuario|motoboy|pedido|cliente)(_id)?$|^id_(estabelecimento|empresa|loja|usuario|motoboy|pedido|cliente)$/.test(c.n)
      && !temFk.has(`${t.nome}.${c.n}`) && !(t.pk.length === 1 && t.pk[0] === c.n))
    semFk.push(`${t.nome}.${c.n}`);

// ---------- escrita ----------
const L = [];
const fmt = (n) => Number(n || 0).toLocaleString('pt-BR');
L.push('# Mapa gerado do banco', '');
L.push(`> Gerado por \`gerar-mapa.mjs\` a partir de \`mapa-banco.json\` (extraído em ${m.extraido_em}, PostgreSQL ${m.versao_postgres}, banco \`${m.banco}\`). **Não edite à mão**: rode de novo \`extrair-mapa.sql\` e o gerador. O guia escrito à mão é o \`BANCO.md\`.`, '');
L.push(`${tabelas.length} tabelas · ${fks.length} chaves estrangeiras · ${gat.length} gatilhos · ${(m.funcoes || []).length} funções · ${(m.views || []).length} views · ${m.migrations_aplicadas} migrations no ledger`, '');

L.push('## Tabelas que recusam UPDATE/DELETE (gatilho com erro)', '');
L.push('| Tabela | Gatilho | Quando | Eventos | Função |', '|---|---|---|---|---|');
for (const g of gat.filter((g) => g.recusa && g.ligado)) L.push(`| ${g.t} | ${g.nome} | ${g.quando} | ${g.ev} | ${g.fn} |`);
L.push('');

L.push('## Ciclos de chave estrangeira', '', 'Apagar em cascata "de baixo para cima" entra em laço nestes grupos: anule uma coluna do ciclo antes.', '');
for (const c of ciclos) {
  L.push(`- **${c.join(' ↔ ')}**`);
  for (const f of fks.filter((f) => c.includes(f.t) && c.includes(f.pai))) L.push(`  - ${f.t}(${f.cols.join(',')}) → ${f.pai}(${f.colsPai.join(',')}) [${f.del}]`);
}
L.push('', '**Autorreferências:** ' + (autoref.map((f) => `${f.t}.${f.cols.join(',')}`).join(', ') || 'nenhuma'), '');

L.push('## Colunas de vínculo SEM chave estrangeira', '', 'O banco não protege estas: ao apagar o pai, elas viram órfãs se ninguém limpar.', '');
L.push(semFk.map((s) => `\`${s}\``).join(' · ') || 'nenhuma', '');

L.push('## Quem aponta para as tabelas centrais', '');
for (const central of ['empresas', 'estabelecimentos', 'usuario', 'motoboy', 'clientes', 'pedido', 'conversas']) {
  const fs = fks.filter((f) => f.pai === central);
  if (!fs.length) continue;
  L.push(`### ${central} (${fs.length})`, '');
  const grupos = {};
  for (const f of fs) (grupos[f.del] ||= []).push(`${f.t}.${f.cols.join(',')}`);
  for (const [del, lista] of Object.entries(grupos)) L.push(`- **${del}**: ${lista.join(', ')}`);
  L.push('');
}

L.push('## Tabelas por domínio', '');
const porDom = {};
for (const t of tabelas) (porDom[dominioDe(t.nome)] ||= []).push(t);
for (const [dom] of [...DOMINIOS, ['Outros']]) {
  const ts = porDom[dom]; if (!ts) continue;
  L.push(`### ${dom} (${ts.length})`, '');
  for (const t of ts) {
    const loja = t.cols.find((c) => COL_LOJA.test(c.n));
    L.push(`#### \`${t.nome}\``);
    L.push(`~${fmt(t.linhas)} linhas · ${fmt(t.kb)} KB · PK (${t.pk.join(', ') || '—'})${loja ? ` · loja: \`${loja.n}\`` : ''}${t.coment ? ` · ${t.coment}` : ''}`, '');
    L.push(t.cols.map((c) => `\`${c.n}\` ${c.tipo}${c.nn ? '' : '?'}`).join(' · '), '');
    const saem = fks.filter((f) => f.t === t.nome);
    if (saem.length) L.push('Aponta para: ' + saem.map((f) => `${f.cols.join(',')} → ${f.pai} [${f.del}]`).join('; '), '');
    const chegam = fks.filter((f) => f.pai === t.nome);
    if (chegam.length) L.push('Apontada por: ' + chegam.map((f) => `${f.t}.${f.cols.join(',')} [${f.del}]`).join('; '), '');
    const g = gat.filter((x) => x.t === t.nome);
    if (g.length) L.push('Gatilhos: ' + g.map((x) => `${x.nome} (${x.quando} ${x.ev} → ${x.fn}${x.recusa ? ', recusa' : ''}${x.ligado ? '' : ', DESLIGADO'})`).join('; '), '');
    const u = unicos.filter((x) => x[0] === t.nome);
    if (u.length) L.push('Únicos: ' + u.map((x) => '`' + x[2].replace(/^CREATE UNIQUE INDEX \S+ ON \S+ USING btree /, '') + '`').join('; '), '');
  }
}

L.push('## Views', '', (m.views || []).map((v) => `\`${v}\``).join(' · ') || 'nenhuma', '');
L.push('## Extensões', '', (m.extensoes || []).join(' · '), '');
L.push('## Funções', '', (m.funcoes || []).map(([n, a]) => `\`${n}(${a})\``).join(' · '), '');

writeFileSync(join(aqui, 'MAPA-GERADO.md'), L.join('\n'));
console.log(`MAPA-GERADO.md: ${tabelas.length} tabelas, ${fks.length} fks, ${ciclos.length} ciclos, ${semFk.length} colunas sem fk`);
