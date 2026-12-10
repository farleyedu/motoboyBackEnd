// Gera a matriz caminho de teste -> loja (docs/teste-e2e/massa/matriz.md e matriz.json)
// a partir de zippy-admin/testes/*/plano.json. Rode: node gerar-matriz.mjs
// Regras: cada caminho cai numa loja (pelo módulo e, por cima, por palavras do caminho),
// ou em "não depende de massa"; e recebe "precisa de você: X" quando tem passo do dono.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const aqui = path.dirname(fileURLToPath(import.meta.url));
const testes = path.resolve(aqui, '../../../../zippy-admin/testes');

// Lojas do catálogo (Grupo Triângulo) — códigos curtos usados nos scripts
export const LOJAS = {
  pizzaria:    'Forno da Serra Pizzaria (Santa Mônica)',
  burger:      'Brasa Burger Artesanal (Saraiva) — sucessora da Lanchonete QA',
  marmitaria:  'Panela Mineira Marmitaria (Centro)',
  acai:        'Açaí do Parque (Tibery)',
  bistro:      'Casa Umuarama Bistrô & Bar (Umuarama)',
  japones:     'Kaigan Sushi (Morada da Colina)',
  padaria:     'Pão da Praça Padaria e Café (Martins)',
  adega:       'Adega Esquina 24 (Lagoinha)',
  cantina1:    'Cantina Nonna Lúcia — Centro',
  cantina2:    'Cantina Nonna Lúcia — Santa Mônica',
  emporio:     'Empório Vila Nova (recém-criada, implantação)',
  pastelaria:  'Pastel da Feira (em teste, vencendo)',
  espetinho:   'Espetinho do Gaúcho (cobrança atrasada)',
  tapiocaria:  'Tapiocaria Mandacaru (suspensa/bloqueada)',
  nenhuma:     'não depende de massa',
};

const PADRAO = {
  'modo-comando': 'pizzaria', pedidos: 'pizzaria', caixa: 'pizzaria', chats: 'burger', mesas: 'bistro',
  cardapio: 'pizzaria', clientes: 'pizzaria', equipe: 'bistro', 'compras-estoque': 'adega',
  financeiro: 'cantina1', configuracoes: 'burger', 'cliente-final': 'burger', simulador: 'marmitaria',
  social: 'pizzaria', acesso: 'pizzaria', gestao: 'pizzaria', 'ponta-a-ponta': 'burger',
};

// Regras por palavra, na ordem (a primeira que bate vence). [regex, loja, nota]
const REGRAS = [
  [/(rota|p[aá]gina) (de )?(login|entrar)|esqueci a senha|privacidade|termos de uso|\/termos|\/privacidade/, null, null],
  [/rec[eé]m[- ]criad|implanta[cç][aã]o|prontid[aã]o|sem pino|sem hor[aá]rio cadastrad|card[aá]pio vazio|tela vazia|sem nenhum produto/, 'emporio'],
  [/per[ií]odo de teste|teste (termina|vence|vencid|acaba)|dias de teste|fim do teste|come[cç]ar a operar/, 'pastelaria'],
  [/suspens|loja bloquead|bloquear a loja|desbloque/, 'tapiocaria'],
  [/devend|atrasad[ao] .{0,20}(cobran|fatura|mensalidade|pagamento da zippy)|inadimpl|cobran[cç]a (atrasad|vencid|em aberto)|fatura vencid/, 'espetinho'],
  [/outra loja|segunda loja|duas lojas|2 lojas|isolamento|trocar de loja|escolher a loja/, 'cantina1', 'com a Cantina — Santa Mônica como a segunda loja'],
  [/meia[- ]noite|madrugada|vira o dia|atravessa/, 'adega'],
  [/estoque m[ií]nimo|contagem de estoque|ficha t[eé]cnica|insumo/, 'adega'],
  [/\bgar[cç]o(m|ns)\b|\bplanta\b|\bandar(es)?\b|\bmesas?\b|\breservas?\b|\bsal[aã]o\b|cozinha e bar/, 'bistro', '', 'titulo'],
  [/reembolso|estorno|disputa|chargeback/, 'japones'],
  [/meio a meio|borda|tamanho/, 'pizzaria'],
  [/a[cç]a[ií]|monte o seu|complemento/, 'acai'],
  [/marmita|card[aá]pio do dia|guarni[cç]/, 'marmitaria'],
  [/padaria|por peso|balan[cç]a|venda de balc[aã]o/, 'padaria'],
  [/ponto da carne|combo/, 'burger'],
  [/sem (o )?m[oó]dulo (de )?social|0 cr[eé]dito|sem cr[eé]dito/, 'japones', 'Japonês tem Social com 0 crédito; Açaí não tem Social'],
];

// "sem o módulo X" -> loja sem esse módulo
const SEM_MODULO = [
  [/sem (o )?m[oó]dulo (de )?card[aá]pio web|sem cardapioweb/, 'padaria'],
  [/sem (o )?m[oó]dulo (de )?card[aá]pio|sem cardapio\b/, 'emporio'],
  [/sem (o )?m[oó]dulo (de )?financeiro|sem financeiro/, 'acai'],
  [/sem (o )?m[oó]dulo (de )?delivery|sem delivery/, 'padaria'],
  [/sem (o )?m[oó]dulo (de )?mapa/, 'marmitaria'],
  [/sem (o )?m[oó]dulo (de )?mesas/, 'pizzaria'],
  [/sem (o )?m[oó]dulo (de )?(whatsapp|chat)|loja sem whatsapp|loja sem n[uú]mero|sem n[uú]mero conectado/, 'adega'],
  [/sem (o )?m[oó]dulo (de )?social/, 'acai'],
];

// O que o dono precisa fazer (passos "voce")
const PRECISA = [
  [/impressora|agente de impress|comanda impressa|t[eé]rmica/, 'impressora com o agente'],
  [/maquininha|pos f[ií]sic|cart[aã]o na m[aá]quina/, 'maquininha'],
  [/zippyboy|app do motoboy|celular do motoboy/, 'celular com o app ZippyBoy'],
  [/sandbox do ifood|portal do ifood|pedido no ifood|merchant/, 'merchant iFood de teste'],
  [/whatsapp|celular|mensagem chega|no telefone/, 'celular de teste no WhatsApp'],
  [/meta|facebook|business manager/, 'conta Meta'],
  [/mercado pago|pix pago|pagar o pix|infinitepay|checkout/, 'conta de pagamento de teste (MP/InfinitePay)'],
  [/duas pessoas|dois usu[aá]rios|segundo computador|segunda janela|outro aparelho/, 'segunda pessoa/aparelho'],
  [/c[aâ]mera|qr/, 'celular para ler QR'],
  [/nota fiscal|nf-?e|sefaz/, 'provedor fiscal de homologação'],
];

const textoDo = (c) => [c.nome, c.regra, ...(c.passos || []).map((s) => `${s.faz} ${s.espera}`)].join(' ').toLowerCase();

const linhas = [];
for (const mod of fs.readdirSync(testes).sort()) {
  const arq = path.join(testes, mod, 'plano.json');
  if (!fs.existsSync(arq)) continue;
  const plano = JSON.parse(fs.readFileSync(arq, 'utf8'));
  for (const c of plano.caminhos) {
    const t = textoDo(c);
    let loja = PADRAO[mod] ?? 'pizzaria';
    let nota = '';
    let achou = false;
    for (const [re, l] of SEM_MODULO) if (!achou && re.test(t)) { loja = l; achou = true; nota = 'loja sem o módulo'; }
    const titulo = `${c.nome} ${c.regra || ''}`.toLowerCase();
    for (const [re, l, n, onde] of REGRAS) {
      if (achou) break;
      if (re.test(onde === 'titulo' ? titulo : t)) { achou = true; if (l === null) { loja = c.cria_dados ? loja : 'nenhuma'; } else { loja = l; nota = n || ''; } }
    }
    // módulos que dão o tom vencem palavras genéricas
    if (mod === 'mesas' && !['cantina1', 'tapiocaria', 'espetinho', 'pastelaria', 'emporio'].includes(loja)) loja = 'bistro';
    if (/ifood/.test(t) && !['mesas'].includes(mod)) nota = [nota, 'precisa do merchant iFood na loja (ver revezamento)'].filter(Boolean).join('; ');
    const voce = (c.passos || []).filter((s) => s.quem === 'voce').map((s) => `${s.faz} ${s.espera}`.toLowerCase()).join(' ');
    const precisa = voce ? [...new Set(PRECISA.filter(([re]) => re.test(voce)).map(([, o]) => o))] : [];
    if (voce && !precisa.length) precisa.push('passo do dono (ver o caminho)');
    linhas.push({ modulo: mod, id: c.id, nome: c.nome, tipo: c.tipo, prioridade: c.prioridade, loja, loja_nome: LOJAS[loja], precisa, nota });
  }
}

fs.writeFileSync(path.join(aqui, 'matriz.json'), JSON.stringify(linhas, null, 1));

const porLoja = {};
for (const l of linhas) porLoja[l.loja] = (porLoja[l.loja] || 0) + 1;
const comVoce = linhas.filter((l) => l.precisa.length).length;
let md = `# Matriz caminho de teste → loja\n\nGerada por \`gerar-matriz.mjs\` a partir dos \`plano.json\` (${linhas.length} caminhos). `
  + `Não edite à mão: ajuste as regras no gerador e rode de novo.\n\n`
  + `- **loja**: onde testar. "não depende de massa" = tela que não precisa de dado (login, termos...).\n`
  + `- **precisa de você**: o caminho tem passo do dono; diz o quê (${comVoce} caminhos).\n\n## Resumo por loja\n\n| Loja | Caminhos |\n|---|---|\n`;
for (const [k, n] of Object.entries(porLoja).sort((a, b) => b[1] - a[1])) md += `| ${LOJAS[k]} | ${n} |\n`;
for (const mod of [...new Set(linhas.map((l) => l.modulo))]) {
  md += `\n## ${mod}\n\n| Caminho | Loja | Precisa de você | Nota |\n|---|---|---|---|\n`;
  for (const l of linhas.filter((x) => x.modulo === mod)) {
    md += `| \`${l.id}\` ${l.nome.replace(/\|/g, '/')} | ${LOJAS[l.loja]} | ${l.precisa.join(', ')} | ${l.nota} |\n`;
  }
}
fs.writeFileSync(path.join(aqui, 'matriz.md'), md);
console.log(linhas.length, 'caminhos;', comVoce, 'com passo do dono');
console.table(Object.fromEntries(Object.entries(porLoja).sort((a, b) => b[1] - a[1])));
