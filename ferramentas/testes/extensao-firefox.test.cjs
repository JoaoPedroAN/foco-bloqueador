const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

test('Chromium: regras temporárias só para domínios permitidos e ativos', () => {
  const { manifesto } = require('../extensao.cjs');
  const m = manifesto('chromium');
  assert.equal(m.manifest_version, 3);
  assert.deepEqual(m.host_permissions, manifesto('firefox').content_scripts[0].matches);
  assert.ok(!m.permissions.includes('webRequestBlocking'));
  const origem = path.join(__dirname, '../../windows/ExtensaoFirefox/');
  const contexto = { chrome: { runtime: { getManifest: () => m } }, importScripts() {} };
  vm.runInNewContext(fs.readFileSync(origem + 'chromium.js','utf8'), contexto);
  const regras = contexto.regrasAtivas(['youtube.com', 'drive.google.com', 'example.org']);
  assert.deepEqual([...regras[0].condition.requestDomains], ['youtube.com','example.org']);
  assert.equal(regras[0].action.type, 'block');
  assert.equal(contexto.regrasAtivas([]).length, 0);
  assert.equal(contexto.regrasAtivas(['novo.example.org']).length, 0);
  contexto.definirExtras(['*://*.novo.example.org/*', '*://*/*']);
  const extras = contexto.regrasAtivas(['novo.example.org', 'outro.example.org']);
  assert.deepEqual([...extras[0].condition.requestDomains], ['novo.example.org']);
  contexto.definirExtras([]);
  assert.equal(contexto.regrasAtivas(['novo.example.org']).length, 0);
});

test('permissões de mídia e navegação limitadas à lista padrão e aos dois controles', () => {
  const lista = require('../../listas/padrao.json');
  const hosts = lista.grupos.flatMap(g => g.dominios);
  const esperados = [...hosts, 'example.org', 'mdn.github.io'].map(h => `*://*.${h}/*`);
  const manifesto = require('../extensao.cjs').manifesto('firefox');
  assert.deepEqual(manifesto.permissions.filter(p => p.includes('://')), esperados);
  assert.deepEqual(manifesto.content_scripts[0].matches, esperados);
  const c = iniciar();
  c.atualizar({fim: 5000, dominios: hosts});
  for (const h of hosts) assert.ok(c.bloqueia(`https://www.${h}/`));
  for (const h of ['drive.google.com','docs.google.com','pubmed.ncbi.nlm.nih.gov','example.org'])
    assert.equal(c.bloqueia(`https://${h}/`), false);
});

function iniciar(ms = 5000) {
  const contexto = {
    URL, agora: 0, performance: {timeOrigin: 0, now: () => contexto.agora}
  };
  vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../windows/ExtensaoFirefox/regras.js'), 'utf8'), contexto);
  contexto.atualizar({fim: ms, dominios: ['example.org', 'mdn.github.io']});
  return contexto;
}

test('início, inclusão durante a sessão e fim no mesmo contexto', () => {
  const c = iniciar(0);
  const alvo = 'https://example.org';
  assert.equal(c.bloqueia(alvo), false);
  c.atualizar({fim: 30000, dominios: ['mdn.github.io']});
  assert.ok(c.bloqueia('https://mdn.github.io'));
  assert.equal(c.bloqueia(alvo), false);
  c.atualizar({fim: 30000, dominios: ['mdn.github.io', 'example.org']});
  assert.ok(c.bloqueia(alvo));
  c.atualizar({fim: 0, dominios: []});
  assert.equal(c.bloqueia(alvo), false);
});

test('perda de comunicação e entrega atrasada não prolongam o prazo', () => {
  const c = iniciar();
  c.agora = 4000;
  assert.ok(c.bloqueia('https://example.org/'));
  c.agora = 5100;
  assert.equal(c.bloqueia('https://example.org/'), false);
  c.atualizar({fim: 5000, dominios: ['example.org']});
  assert.equal(c.bloqueia('https://example.org/'), false);
});

test('domínio e subdomínio, sem atingir sufixos semelhantes ou o Drive', () => {
  const { bloqueia } = iniciar();
  assert.ok(bloqueia('https://example.org:8443/'));
  assert.ok(bloqueia('https://a.EXAMPLE.org./'));
  for (const url of ['https://drive.google.com/?url=example.org', 'https://outroexample.org',
    'https://example.org.test', 'about:blank', 'blob:https://drive.google.com/id', ''])
    assert.equal(bloqueia(url), false);
});

test('libera no limite e ignora duração ausente ou negativa', () => {
  const c = iniciar();
  c.agora = 4999;
  assert.ok(c.bloqueia('https://example.org/'));
  c.agora = 5000;
  assert.equal(c.bloqueia('https://example.org/'), false);
  for (const ms of [null, -1, Infinity, NaN])
    assert.equal(iniciar(ms).bloqueia('https://example.org/'), false);
});

test('pausa mídia do domínio ou da página bloqueada e preserva outros vídeos', () => {
  const c = iniciar();
  const video = { currentSrc: 'https://mdn.github.io/flower.webm', getAttribute() { return null; }, pause() { this.pausas++; }, pausas: 0 };
  c.pausar(video, 'https://example.net');
  assert.equal(video.pausas, 1);
  video.currentSrc = 'blob:https://example.org/id';
  c.pausar(video, 'https://example.org');
  assert.equal(video.pausas, 2);
  c.pausar(video, 'https://drive.google.com/');
  c.agora = 5000;
  c.pausar(video, 'https://example.org');
  assert.equal(video.pausas, 2);
});

test('fontes alternativas ficam intactas; só reativa se a página não trocou a origem', () => {
  for (const troca of [false, true]) {
    const c = iniciar();
    const video = {
      src: null, currentSrc: 'https://mdn.github.io/video.webm', currentTime: 11,
      pause() {}, querySelector() { return true; }, load() { this.currentTime = 0; },
      getAttribute() { return this.src; }, setAttribute(_, src) { this.src = src; },
      removeAttribute() { this.src = null; }
    };
    const restaurar = c.pausar(video, 'https://example.org/');
    assert.equal(video.src, '');
    assert.equal(c.pausar(video, 'https://example.org/'), undefined);
    if (troca) video.src = 'https://example.org/outro.mp4';
    restaurar();
    assert.equal(video.src, troca ? 'https://example.org/outro.mp4' : null);
    assert.equal(video.currentTime, troca ? 0 : 11);
  }
});

test('retira a fonte direta até o fim e não sobrescreve troca feita pela página', () => {
  for (const trocou of [false, true]) {
    const c = iniciar();
    const src = 'https://mdn.github.io/flower.webm';
    const video = {
      src, currentTime: 7, pause() {}, load() { this.currentTime = 0; },
      getAttribute() { return this.src; }, removeAttribute() { this.src = null; },
      setAttribute(_, v) { this.src = v; }, querySelector() { return null; }
    };
    const restaurar = c.pausar(video, 'https://example.org');
    assert.equal(video.src, null);
    if (trocou) video.src = 'outro';
    c.agora = 5000;
    restaurar();
    assert.equal(video.src, trocou ? 'outro' : src);
    assert.equal(video.currentTime, trocou ? 0 : 7);
  }
});

test('Chromium: aplicativo aberto fica inacessível até o prazo mesmo sem nova mensagem', () => {
  let observar;
  let receber, prazo, aberto = false, removido = false;
  const eventos = {};
  const tela = { style: { setProperty() {} }, addEventListener() {},
    showModal() { aberto = true; }, remove() { removido = true; }, setAttribute(k,v) { this[k]=v; } };
  const c = { URL, addEventListener(nome,f) { eventos[nome] = f; }, performance: {timeOrigin: 0, now: () => 10},
    location: {href: 'https://mdn.github.io/app'}, matchMedia: () => ({matches:false}), navigator: {},
    document: { addEventListener() {}, querySelectorAll: () => [], createElement: () => tela,
      documentElement: { append() {} } },
    chrome: {runtime: {getManifest: () => ({manifest_version:3}), connect: () => ({
      onMessage:{addListener(f){receber=f;}}, onDisconnect:{addListener(){}}
    })}}, clearTimeout() {}, setTimeout(f, ms) { prazo = [f, ms]; } };
  c.MutationObserver = class { constructor(f) { observar = f; } observe() {} };
  c.top = c.self = c;
  for (const nome of ['regras','midia'])
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../windows/ExtensaoFirefox/', nome+'.js'),'utf8'), c);
  receber({fim:100, dominios:['example.org']});
  assert.equal(aberto, false);
  receber({fim:100, dominios:['mdn.github.io']});
  assert.equal(aberto, true);
  assert.equal(tela.closedby,'none');
  aberto = false;
  observar();
  assert.equal(aberto, true);
  aberto = false;
  eventos.focus();
  assert.equal(aberto, true);
  assert.equal(prazo[1],90);
  prazo[0]();
  assert.equal(removido,true);
});
