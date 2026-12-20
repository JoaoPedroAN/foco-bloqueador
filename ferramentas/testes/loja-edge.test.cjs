const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

function carregar(contexto, ...nomes) {
  for (const nome of nomes) {
    const arquivo = path.join(__dirname, '../../windows/ExtensaoFirefox', nome + '.js');
    vm.runInNewContext(fs.readFileSync(arquivo, 'utf8'), contexto, {filename: arquivo});
  }
}

const ativo = {fim: 5000, dominios: ['instagram.com', 'tiktok.com']};
function corpo() {
  const atributos = new Map();
  return {
    get inert() { return atributos.has('inert'); },
    setAttribute(k, v) { atributos.set(k, v); },
    getAttribute(k) { return atributos.get(k) ?? null; },
    removeAttribute(k) { atributos.delete(k); }
  };
}

test('Shorts, vídeo incorporado e áudio em cache: pausa, retomada e liberação sem ponte', () => {
  for (const caminho of ['/shorts/id','/embed/id','/watch']) {
    const a = janela('youtube.com', false, caminho);
    const midia = new a.c.HTMLMediaElement();
    Object.assign(midia, {isConnected:true, src:'blob:https://www.youtube.com/cache',
      getAttribute:() => midia.src, pausas:0, pause(){this.pausas++;}});
    a.document.querySelectorAll = () => [midia];
    a.receber({fim:5000, dominios:['youtube.com']});
    assert.equal(midia.pausas, 1);
    a.c.location.href = 'https://www.youtube.com/watch?v=outro';
    a.eventos.play({target:midia});
    assert.equal(midia.pausas, 2);
    a.eventos.playing({target:midia});
    assert.equal(midia.pausas, 3);
    a.agora = 5000;
    a.expirar();
    a.eventos.play({target:midia});
    assert.equal(midia.pausas, 3);
    assert.equal(a.document.body.inert, false);
  }
});

function janela(host, suspensa = false, caminho = '/') {
  const eventos = {}, aba = {agora: 0, suspensa};
  const document = {
    hidden: true, body: corpo(), querySelectorAll: () => [], addEventListener(nome,f) { eventos[nome] = f; },
    documentElement: { append(d) { aba.aviso = d; d.isConnected = true; } },
    createElement: () => ({
      ...corpo(), style: {setProperty() {}}, addEventListener() {},
      remove() { this.isConnected = false; },
      matches(s) { return s === ':modal' && !!this.modal; },
      showModal() {
        if (aba.suspensa) throw new DOMException('Documento inativo', 'InvalidStateError');
        this.open = this.modal = true;
      }
    })
  };
  const c = {
    URL, DOMException, document, HTMLMediaElement:class {}, location: {href:`https://www.${host}${caminho}`},
    performance: {timeOrigin: 0, now: () => aba.agora},
    addEventListener(nome, f) { eventos[nome] = f; },
    MutationObserver: class { constructor(f) { aba.observar = f; } observe() {} },
    chrome: {runtime: {getManifest: () => ({manifest_version:3}), connect: () => ({
      onMessage: {addListener(f) { aba.receber = f; }},
      onDisconnect: {addListener() {}}, postMessage() {}
    })}},
    clearTimeout() {}, setTimeout(f) { aba.expirar = f; }
  };
  c.top = c.self = c;
  if (caminho.startsWith('/embed')) c.top = {};
  carregar(c, 'regras', 'midia');
  return Object.assign(aba, {document, eventos, c});
}

test('janela coberta protege o corpo antes do foco mesmo se o diálogo falhar; libera sem ponte', () => {
  const a = janela('instagram.com', true);
  a.receber(ativo);
  assert.ok(a.document.body.inert);
  assert.equal(a.aviso.open, true, 'a proteção também precisa ser visível antes do foco');
  assert.equal(a.aviso.getAttribute('role'), 'alertdialog');
  assert.equal(a.aviso.getAttribute('aria-modal'), 'false');
  a.observar();
  assert.equal(a.aviso.open, true);
  a.suspensa = false;
  a.eventos.focus();
  assert.ok(a.aviso.modal);
  a.agora = ativo.fim;
  a.expirar();
  assert.equal(a.document.body.inert, false);
  assert.equal(a.aviso.isConnected, false);
});

test('troca do corpo e diálogo reaberto como não modal são reparados ainda sem foco', () => {
  const a = janela('tiktok.com');
  a.receber(ativo);
  const anterior = a.document.body;
  a.document.body = corpo();
  a.aviso.modal = false;
  a.observar();
  assert.equal(anterior.inert, false);
  assert.ok(a.document.body.inert);
  assert.ok(a.aviso.modal);
  a.receber({fim: 0, dominios: []});
  assert.equal(a.document.body.inert, false);
});

test('preserva a página de estudo e o inert aplicado pelo próprio aplicativo', () => {
  const estudo = janela('drive.google.com');
  estudo.receber(ativo);
  assert.equal(estudo.document.body.inert, false);
  assert.equal(estudo.aviso, undefined);
  for (const antes of [true, false]) {
    const a = janela('instagram.com');
    if (antes) a.document.body.setAttribute('inert', '');
    a.receber(ativo);
    if (!antes) a.document.body.setAttribute('inert', '');
    a.receber({fim:0, dominios:[]});
    assert.equal(a.document.body.getAttribute('inert'), '');
  }
});

test('um envio pendente no Instagram não impede a entrega ao TikTok', async () => {
  const enviados = [];
  const chrome = {
    runtime: { getManifest: () => require('../extensao.cjs').manifesto('chromium') },
    tabs: {
      query({url}) {
        assert.deepEqual([...url], ['*://*.instagram.com/*','*://*.tiktok.com/*']);
        return [{id:1}, {id:2}];
      },
      sendMessage(id) {
        enviados.push(id);
        if (id === 1) return new Promise(() => {});
      }
    }
  };
  const c = {chrome, importScripts() {}, estado: ativo, ativa: () => true};
  carregar(c, 'chromium');
  c.avisarAbertas();
  await new Promise(resolve => setImmediate(resolve));
  assert.deepEqual(enviados, [1, 2]);
});

test('fluxo segmentado: imobiliza o relógio antes de play e só devolve a velocidade própria', () => {
  for (const mudou of [false, true]) {
    const a = janela('instagram.com');
    const video = new a.c.HTMLMediaElement();
    Object.assign(video, {isConnected:true, src:'blob:https://www.instagram.com/segmentos',
      getAttribute:() => video.src, playbackRate:1.5, pause(){}});
    a.document.querySelectorAll = () => [video];
    a.receber(ativo);
    assert.equal(video.playbackRate, 0);
    a.receber(ativo);
    a.eventos.play({target:video});
    assert.equal(video.playbackRate, 0);
    if (mudou) video.playbackRate = 0.75;
    a.agora = 5000;
    a.expirar();
    assert.equal(video.playbackRate, mudou ? 0.75 : 1.5);
  }
});
