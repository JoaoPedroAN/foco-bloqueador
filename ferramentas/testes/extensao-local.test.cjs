const test = require('node:test');
const assert = require('node:assert/strict');
const {execFileSync} = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const vm = require('node:vm');
const {createHash} = require('node:crypto');

// Só arquivos temporários e APIs do navegador em memória. Não executa a ponte.
const pasta = fs.mkdtempSync(path.join(os.tmpdir(), 'foco-extensao-'));
test.after(() => fs.rmSync(pasta, {recursive:true, force:true}));
execFileSync(process.execPath, [path.join(__dirname, '../local/gerar.cjs'), pasta]);
const ler = nome => fs.readFileSync(path.join(pasta, 'extensao', nome), 'utf8');
const m = JSON.parse(ler('manifest.json'));
const id = 'akdooheklcliioabjgaccpmgnifhmigk';
const origem = `chrome-extension://${id}/`;
const novo = '*://*.novo.example.org/*';
const resposta = (restanteMs, dominios = ['youtube.com']) => ({restanteMs, dominios});

test('duplo clique: cada comando usa só a ponte vizinha e argumentos fixos', () => {
  for (const navegador of ['chrome','edge']) for (const acao of ['registrar','retirar','conferir']) {
    const arquivo = path.join(pasta, `${acao}-${navegador}.cmd`);
    assert.ok(fs.existsSync(arquivo), `${acao}-${navegador}`);
    assert.deepEqual(fs.readFileSync(arquivo, 'ascii').trim().split('\r\n'), [
      '@echo off','setlocal DisableDelayedExpansion',`"%~dp0Foco.PonteLocal.exe" --${acao} ${navegador} --silencioso`,
      'set "codigo=%errorlevel%"','pause','exit /b %codigo%'
    ]);
  }
});

test('pacote pessoal: identidade fixa, autorização por navegador e nenhum host de ensaio', () => {
  const calculado = createHash('sha256').update(Buffer.from(m.key, 'base64')).digest('hex')
    .slice(0, 32).replace(/./g, h => String.fromCharCode(97 + parseInt(h, 16)));
  assert.equal(calculado, id);
  for (const navegador of ['chrome','edge']) {
    const name = 'foco.local.' + navegador;
    const host = JSON.parse(fs.readFileSync(path.join(pasta, name + '.json')));
    assert.equal(host.name, name);
    assert.equal(host.path, 'Foco.PonteLocal.exe');
    assert.equal(host.type, 'stdio');
    assert.deepEqual(host.allowed_origins, [origem]);
  }
  assert.deepEqual(m.host_permissions, require('../../listas/padrao.json').grupos
    .flatMap(g => g.dominios.map(d => `*://*.${d}/*`)));
  assert.deepEqual(m.content_scripts[0].matches, m.host_permissions);
  assert.equal(m.content_scripts[0].all_frames, true);
  assert.deepEqual(m.optional_host_permissions, ['*://*/*']);
  assert.equal(m.permissions.includes('tabs'), true);
  assert.equal(m.permissions.some(p => ['history','webRequest','declarativeNetRequest'].includes(p)), false);
});

function evento() {
  const ouvintes = [];
  return {
    addListener(f) { ouvintes.push(f); },
    emitir(...args) { for (const f of ouvintes) f(...args); }
  };
}
function porta(sender, name) {
  return {
    sender, name, onMessage:evento(), onDisconnect:evento(), mensagens:[],
    postMessage(msg) { this.mensagens.push(structuredClone(msg)); },
    disconnect() { this.fechada = true; }
  };
}
const assentar = () => new Promise(resolve => setImmediate(resolve));
async function ambiente(navegador = 'chrome', memoria = {}, identidade = id) {
  let agora = 100000;
  const prazos = new Map();
  const a = {
    memoria, canais:[], injecoes:[], regras:[], scripts:[], atualizacoes:[], abasAbertas:[],
    origens:[...m.host_permissions],
    async avancar(ms) {
      agora += ms;
      for (const [f, t] of [...prazos]) if (t <= agora && prazos.delete(f)) f();
      await assentar();
    },
    async receber(msg) {
      this.canais.at(-1).onMessage.emitir(msg);
      await assentar();
    },
    abrir(sender = {id, url:origem + 'acesso.html'}, nome = 'acesso') {
      const p = porta(sender, nome);
      chrome.runtime.onConnect.emitir(p);
      return p;
    },
    bloqueados() { return [...(this.regras[0]?.condition.requestDomains ?? [])]; }
  };
  const chrome = a.chrome = {
    runtime: {
      id:identidade, getManifest:() => m, getURL:n => origem + n,
      onStartup:evento(), onInstalled:evento(), onConnect:evento(),
      connectNative(nome) {
        const p = porta(null, nome);
        a.canais.push(p);
        return p;
      }
    },
    alarms:{onAlarm:evento(), async create(){}, async clear(){}},
    windows:{onFocusChanged:evento()},
    permissions:{onAdded:evento(),onRemoved:evento(),getAll:async () => ({origins:a.origens})},
    storage:{session:{
      async get() { return structuredClone(memoria); },
      async set(dados) { Object.assign(memoria, structuredClone(dados)); },
      async remove(nome) { delete memoria[nome]; }
    }},
    declarativeNetRequest:{async updateSessionRules({addRules}) { a.regras = structuredClone(addRules); }},
    scripting:{
      async getRegisteredContentScripts() { return a.scripts; },
      async registerContentScripts(s) { a.scripts = structuredClone(s); },
      async updateContentScripts(s) { a.scripts = structuredClone(s); },
      async unregisterContentScripts() { a.scripts = []; },
      async executeScript(s) { a.injecoes.push(s); return []; }
    },
    tabs:{
      onUpdated:evento(),
      onCreated:evento(),
      async update(tabId, info) { a.atualizacoes.push({tabId, ...info}); },
      async query(filtro = {}) {
        if (filtro.url) {
          assert.ok(filtro.url.length > 0 && !filtro.url.includes('*://*/*'));
          return [{id:23, url:'https://novo.example.org/nao-enviar', title:'privado'}];
        }
        return a.abasAbertas;
      }
    }
  };
  const contexto = vm.createContext({
    chrome, URL, Date:{now:() => agora}, performance:{timeOrigin:0, now:() => agora},
    navigator:{userAgent:'Mozilla/5.0 Chrome/140.0 Safari/537.36' + (navegador === 'edge' ? ' Edg/140.0' : '')},
    setTimeout(f, ms) { prazos.set(f, agora + ms); return f; },
    clearTimeout(f) { prazos.delete(f); },
    importScripts(...nomes) { for (const n of nomes) vm.runInContext(ler(n), contexto); }
  });
  vm.runInContext(ler(m.background.service_worker), contexto);
  await assentar();
  return a;
}

test('Chrome e Edge: o canal nativo só recebe o pedido fixo do próprio navegador', async () => {
  for (const navegador of ['edge','chrome']) {
    const a = await ambiente(navegador);
    const canal = a.canais[0];
    assert.equal(canal.name, 'foco.local.' + navegador);
    const indevida = a.abrir({id:'outra', url:origem + 'acesso.html'});
    const aba = a.abrir({id, tab:{id:23}, url:'https://novo.example.org/nao-enviar'}, '');
    aba.onMessage.emitir({cmd:'editar', pagina:'privado'});
    await a.receber(resposta(5000, ['youtube.com','novo.example.org']));
    await a.avancar(1000);
    assert.deepEqual(canal.mensagens, Array(2).fill('estado:' + navegador));
    assert.equal(indevida.mensagens.length, 0);
    assert.deepEqual(aba.mensagens.at(-1).dominios, ['youtube.com']);
    assert.doesNotMatch(JSON.stringify(a.memoria), /privado|nao-enviar/);
  }
  assert.equal((await ambiente('chrome', {}, 'outra')).canais.length, 0);
});

test('acesso opcional entra e sai sem alterar as regras fixas nem abranger serviços de estudo', async () => {
  const a = await ambiente();
  const alvos = ['youtube.com','novo.example.org','outro.example.org','drive.google.com','nih.gov','*','bad.site/'];
  await a.receber(resposta(30000, alvos));
  assert.deepEqual(a.bloqueados(), ['youtube.com']);
  a.origens.push(novo, '*://*/*', '*://*.google.com/*', '*://*.nih.gov/*');
  a.chrome.permissions.onAdded.emitir();
  await assentar();
  assert.deepEqual(a.bloqueados(), ['youtube.com','novo.example.org']);
  assert.deepEqual(a.scripts[0].matches, [novo]);
  assert.equal(a.scripts[0].allFrames, true);
  assert.ok(a.injecoes.some(i => i.target.tabId === 23 && i.target.allFrames));
  a.origens = m.host_permissions.filter(p => !p.includes('youtube.com'));
  a.chrome.permissions.onRemoved.emitir();
  await assentar();
  assert.deepEqual(a.bloqueados(), []);
  assert.equal(a.scripts.length, 0);
});

test('conexão perdida, resposta antiga, renovação, nova instância e expiração sem ponte', async () => {
  const a = await ambiente();
  const popup = a.abrir();
  await a.avancar(200);
  await a.receber(resposta(3500));
  assert.equal(popup.mensagens.at(-1).fim, 103500);
  assert.ok(popup.mensagens.at(-1).respostaEm);
  const antigo = a.canais[0];
  antigo.onDisconnect.emitir();
  await assentar();
  assert.equal(popup.mensagens.at(-1).respostaEm, 0);
  assert.deepEqual(a.bloqueados(), ['youtube.com']);
  await a.avancar(1600);
  assert.equal(a.canais.length, 2);
  await a.receber(resposta(8000));
  antigo.onMessage.emitir(resposta(0, []));
  await a.avancar(2000);
  assert.deepEqual(a.bloqueados(), ['youtube.com']);
  const b = await ambiente('chrome', a.memoria);
  assert.deepEqual(b.bloqueados(), ['youtube.com']);
  assert.equal(b.abrir().mensagens.at(-1).respostaEm, 0);
  await b.avancar(9800);
  assert.deepEqual(b.bloqueados(), []);
  assert.deepEqual(b.abrir().mensagens.at(-1).dominios, []);
});

test('uma resposta inválida ou travada não renova o prazo nem multiplica reconexões', async () => {
  const a = await ambiente();
  await a.receber(resposta(13000));
  await a.avancar(1000);
  await a.receber(resposta(Infinity));
  assert.deepEqual(a.bloqueados(), ['youtube.com']);
  await a.avancar(1600);
  const travado = a.canais.at(-1);
  await a.avancar(9100);
  travado.onDisconnect.emitir();
  travado.onMessage.emitir(resposta(60000));
  await a.avancar(1600);
  assert.deepEqual(a.bloqueados(), []);
  assert.equal(a.canais.length, 3);
});
test('painel pessoal mede resposta recente, cobertura parcial e retirada individual', async () => {
  const a = await ambiente();
  let tick;
  const botoes = [], pedidos = [];
  const elementos = {conexao:{}, cobertura:{}, lista:{append:b => botoes.push(b), get childElementCount(){return botoes.length;}}};
  const canal = porta();
  const contexto = vm.createContext({
    document:{getElementById:n => elementos[n], createElement:() => ({})},
    performance:{timeOrigin:0, now:() => 100000}, setInterval:f => {tick = f;},
    chrome:{runtime:{getManifest:() => m, connect(o) {canal.name = o?.name; return canal;}},
      permissions:{contains:async () => pedidos.length === 1,
        request:async p => pedidos.push(structuredClone(p)), remove:async p => pedidos.push(structuredClone(p))}}
  });
  for (const [,nome] of ler('acesso.html').matchAll(/<script src="([^"]+)"/g)) vm.runInContext(ler(nome), contexto);
  assert.equal(canal.name, 'acesso');
  const p = a.abrir();
  await a.receber(resposta(20000,['youtube.com','novo.example.org','drive.google.com']));
  canal.onMessage.emitir(p.mensagens.at(-1));
  await assentar();
  assert.match(elementos.conexao.textContent,/conectada/);
  assert.match(elementos.cobertura.textContent,/1/);
  assert.equal(botoes.length, 1);
  await botoes[0].onclick(); await botoes[0].onclick();
  assert.deepEqual(pedidos, [{origins:[novo]}, {origins:[novo]}]);
  contexto.performance.now = () => 110001;
  tick();
  assert.match(elementos.conexao.textContent,/Sem resposta/);
  canal.onDisconnect.emitir();
  assert.match(elementos.conexao.textContent,/Sem resposta/);
});
test('uma janela congelada não impede cobertura das demais e o ícone sinaliza perda da ponte', async () => {
  const a = await ambiente();
  const textos = [];
  a.chrome.action = {async setBadgeText({text}) { textos.push(text); }};
  a.chrome.tabs.query = async (filtro = {}) => filtro.url ? [{id:1}, {id:2}] : [];
  a.chrome.scripting.executeScript = s => { a.injecoes.push(s.target.tabId); return new Promise(() => {}); };
  await a.receber(resposta(30000, ['instagram.com','tiktok.com']));
  assert.deepEqual(a.injecoes, [1,2]);
  assert.equal(textos.at(-1), 'ON');
  a.canais.at(-1).onDisconnect.emitir();
  assert.equal(textos.at(-1), '?');
});

test('uma lista antiga não intercepta Drive, APIs de estudo ou autenticação', async () => {
  const a = await ambiente();
  const essenciais = ['drive.usercontent.google.com','usercontent.google.com','drive.googleapis.com',
    'docs.googleapis.com','googleapis.com','workspace.google.com','www.googleapis.com',
    'sub.mail.google.com','sub.accounts.google.com','whatsapp.com','ncbi.nlm.nih.gov'];
  a.origens.push(...essenciais.map(h => `*://*.${h}/*`));
  a.chrome.permissions.onAdded.emitir();
  await a.receber(resposta(20000,[...essenciais,'youtube.com']));
  assert.deepEqual(a.bloqueados(), ['youtube.com']);
  assert.equal(a.scripts.length, 0);
});

test('cota ativa liberando todos os domínios mantém proteção de chrome://extensions e edge://extensions', async () => {
  const a = await ambiente();
  const textos = [];
  a.chrome.action = {async setBadgeText({text}) { textos.push(text); }};
  a.abasAbertas = [{id:9, url:'chrome://extensions/'}, {id:10, url:'edge://extensions/'}];
  await a.receber({bloqueioAtivo:true, restanteMs:60000, dominios:[]});
  assert.deepEqual(a.bloqueados(), []);
  assert.equal(textos.at(-1), 'ON');
  assert.equal(a.atualizacoes.length, 2);
  assert.deepEqual(a.atualizacoes.map(x => x.tabId), [9, 10]);
  assert.ok(a.atualizacoes.every(x => x.url === origem + 'protegido.html'));

  a.atualizacoes.length = 0;
  a.chrome.tabs.onUpdated.emitir(11, {url:'chrome://extensions/?id=' + id}, {id:11});
  await assentar();
  assert.deepEqual(a.atualizacoes, [{tabId:11, url:origem + 'protegido.html'}]);

  await a.avancar(1000);
  await a.receber({bloqueioAtivo:false, restanteMs:0, dominios:[]});
  assert.equal(textos.at(-1), 'OK');
  a.atualizacoes.length = 0;
  a.chrome.tabs.onUpdated.emitir(12, {url:'chrome://extensions/'}, {id:12});
  await assentar();
  assert.equal(a.atualizacoes.length, 0);
});

test('cota ativa libera domínio específico dinamicamente e rebloqueia ao expirar', async () => {
  const a = await ambiente();
  const aba = a.abrir({id, tab:{id:23}, url:'https://instagram.com/'}, '');
  await a.receber({bloqueioAtivo:true, restanteMs:60000, dominios:['instagram.com', 'youtube.com']});
  assert.deepEqual(a.bloqueados(), ['instagram.com', 'youtube.com']);
  assert.deepEqual(aba.mensagens.at(-1).dominios, ['instagram.com', 'youtube.com']);

  await a.avancar(1000);
  await a.receber({bloqueioAtivo:true, restanteMs:59000, dominios:['youtube.com']});
  assert.deepEqual(a.bloqueados(), ['youtube.com']);
  assert.deepEqual(aba.mensagens.at(-1).dominios, ['youtube.com']);

  await a.avancar(1000);
  await a.receber({bloqueioAtivo:true, restanteMs:58000, dominios:['instagram.com', 'youtube.com']});
  assert.deepEqual(a.bloqueados(), ['instagram.com', 'youtube.com']);
  assert.deepEqual(aba.mensagens.at(-1).dominios, ['instagram.com', 'youtube.com']);
});