importScripts('regras.js');

const api = chrome.runtime;
const navegador = /\bEdg\//.test(navigator.userAgent) ? 'edge' : 'chrome';
const fixos = new Set(api.getManifest().host_permissions);
const portas = new Set();
const origem = d => '*://*.' + d + '/*';
let estado = {fim:0, dominios:[], respostaEm:0};
let liberados = [], regrasConfirmadas = false, ultimaLista, vencimento;
let fila = Promise.resolve();

function enviar(porta) {
  // Só o painel da própria extensão precisa saber quais permissões faltam.
  const painel = porta.name === 'acesso' && porta.sender.url === api.getURL('acesso.html');
  const msg = painel ? {...estado, regrasConfirmadas, faltam:estado.dominios.length - liberados.length}
    : {fim:liberados.length ? estado.fim : 0, dominios:liberados};
  try { porta.postMessage(msg); } catch { portas.delete(porta); }
}
function avisar() {
  const text = !estado.respostaEm || agora() - estado.respostaEm >= 10000 ? '?' :
    !regrasConfirmadas || liberados.length !== estado.dominios.length ? '!' : estado.fim > agora() ? 'ON' : 'OK';
  chrome.action?.setBadgeText({text}).catch(() => {});
  for (const porta of portas) enviar(porta);
}
api.onConnect.addListener(porta => {
  if (porta.sender?.id !== api.id) return porta.disconnect();
  portas.add(porta);
  porta.onDisconnect.addListener(() => portas.delete(porta));
  porta.onMessage.addListener(p => { if (p === 'estado' && portas.has(porta)) enviar(porta); });
  enviar(porta);
});

function ehPaginaExtensoes(url) {
  if (typeof url !== 'string') return false;
  const u = url.toLowerCase();
  return u.startsWith('chrome://extensions') || u.startsWith('edge://extensions');
}
function protegerExtensoes(tabId, url) {
  if (tabId == null || estado.fim <= agora() || !ehPaginaExtensoes(url)) return;
  chrome.tabs.update(tabId, {url: api.getURL('protegido.html')}).catch(() => {});
}
async function protegerAbasExtensoes() {
  if (estado.fim <= agora()) return;
  try {
    const abas = await chrome.tabs.query({});
    for (const aba of abas) protegerExtensoes(aba.id, aba.url || aba.pendingUrl);
  } catch { /* sem acesso às abas */ }
}

async function avisarAbertas() {
  if (!liberados.length || estado.fim <= agora()) return;
  const abas = await chrome.tabs.query({url:liberados.map(origem)});
  await Promise.all(abas.map(async ({id:tabId}) => {
    if (tabId == null || estado.fim <= agora()) return;
    try {
      await chrome.scripting.executeScript({target:{tabId, allFrames:true}, injectImmediately:true, files:['aba.js']});
    } catch { /* aba fechada, tela de erro ou acesso revogado */ }
  }));
}

async function scriptsExtras(origens) {
  const id = 'foco-opcionais';
  const matches = origens.filter(p => !fixos.has(p));
  const [anterior] = await chrome.scripting.getRegisteredContentScripts({ids:[id]});
  if (!matches.length) {
    if (anterior) await chrome.scripting.unregisterContentScripts({ids:[id]});
    return;
  }
  const script = {id, matches, js:['aba.js'], allFrames:true, runAt:'document_start', persistAcrossSessions:false};
  if (anterior) await chrome.scripting.updateContentScripts([script]);
  else await chrome.scripting.registerContentScripts([script]);
}

let acessos = [];
function aplicar(permissoesMudaram = false) {
  fila = fila.then(async () => {
    if (permissoesMudaram) {
      const {origins = []} = await chrome.permissions.getAll();
      acessos = origins.filter(p => p === origem(p.slice(6, -2)) && dominioPermitido(p.slice(6, -2)));
    }
    const autorizados = acessos.map(p => p.slice(6, -2));
    liberados = estado.fim > agora() ? estado.dominios.filter(d =>
      autorizados.some(h => d === h || d.endsWith('.' + h))) : [];
    const chave = JSON.stringify(liberados);
    if (chave !== ultimaLista) {
      regrasConfirmadas = false;
      const regra = (id, resourceTypes, excecoes = {}) => ({
        id, action:{type:'block'}, condition:{requestDomains:liberados, resourceTypes, ...excecoes}
      });
      const addRules = liberados.length ? [
        regra(1, ['main_frame','sub_frame']),
        regra(2, ['media','xmlhttprequest'], {excludedInitiatorDomains:estudo})
      ] : [];
      await chrome.declarativeNetRequest.updateSessionRules({removeRuleIds:[1,2], addRules});
      ultimaLista = chave;
      avisarAbertas().catch(() => {});
    }
    if (permissoesMudaram) await scriptsExtras(acessos);
    if (estado.fim > agora()) protegerAbasExtensoes().catch(() => {});
    regrasConfirmadas = true;
    avisar();
  }).catch(() => {
    regrasConfirmadas = false;
    avisar();
    setTimeout(() => aplicar(true), 1500);
  });
}

function expirar() {
  if (estado.fim > agora()) return agendar();
  estado = {fim:0, dominios:[], respostaEm:estado.respostaEm};
  liberados = [];
  avisar();
  aplicar();
  chrome.storage.session.remove('sessao').catch(() => {});
  chrome.alarms.clear('liberar').catch(() => {});
}
function agendar() {
  clearTimeout(vencimento);
  const atraso = Math.max(1, Math.ceil(estado.fim - agora()));
  vencimento = setTimeout(expirar, atraso);
  chrome.alarms.create('liberar', {when:Date.now() + atraso}).catch(() => {});
}
function publicar(fim, lista, respostaEm, bloqueioAtivo = fim > agora()) {
  const anterior = estado.fim;
  const ativo = Boolean(bloqueioAtivo) && fim > agora();
  const dominios = ativo ? [...new Set(lista.filter(dominioPermitido))] : [];
  estado = {fim:ativo ? fim : 0, dominios, respostaEm};
  if (estado.fim) {
    agendar();
    // Apenas RAM da sessão deste navegador. Uma reinicialização do worker
    // não elimina o último prazo nem inventa um contato com o serviço.
    chrome.storage.session.set({sessao:{fim:estado.fim, dominios}}).catch(() => {});
  } else if (anterior) {
    clearTimeout(vencimento);
    return expirar();
  }
  aplicar();
}

let canal, espera, reconexao;
function conectar() {
  if (canal || api.id !== 'akdooheklcliioabjgaccpmgnifhmigk') return;
  clearTimeout(reconexao);
  let atual, inicio;
  function perder() {
    if (canal !== atual) return;
    canal = undefined;
    clearTimeout(espera);
    atual?.disconnect();
    estado.respostaEm = 0;
    avisar();
    reconexao = setTimeout(conectar, 1500);
  }
  function consultar() {
    inicio = agora();
    espera = setTimeout(perder, 9000);
    try { atual.postMessage('estado:' + navegador); } catch { perder(); }
  }
  try { canal = atual = api.connectNative('foco.local.' + navegador); }
  catch { return perder(); }
  atual.onDisconnect.addListener(() => { void api.lastError; perder(); });
  atual.onMessage.addListener(msg => {
    if (canal !== atual || inicio == null) return;
    clearTimeout(espera);
    const ms = msg?.restanteMs;
    const ativo = msg?.bloqueioAtivo === undefined ? ms > 0 : Boolean(msg.bloqueioAtivo) && ms > 0;
    // A união com uma agenda pode durar mais de doze horas.
    if (!Number.isSafeInteger(ms) || ms < 0 || ms > 10 * 86400000 ||
        !Array.isArray(msg.dominios) || agora() - inicio >= 9000) return perder();
    publicar(ativo ? inicio + ms : 0, msg.dominios, agora(), ativo);
    inicio = null;
    espera = setTimeout(consultar, 1000);
  });
  consultar();
}

chrome.permissions.onAdded.addListener(() => aplicar(true));
chrome.permissions.onRemoved.addListener(() => aplicar(true));
chrome.windows.onFocusChanged.addListener(() => avisarAbertas().catch(() => {}));
chrome.tabs.onUpdated.addListener(async (tabId, changeInfo, tab) => {
  await pronto;
  protegerExtensoes(tabId, changeInfo.url || tab?.pendingUrl || tab?.url);
});
chrome.tabs.onCreated.addListener(async tab => {
  await pronto;
  protegerExtensoes(tab.id, tab.pendingUrl || tab.url);
});
api.onStartup.addListener(() => {});
chrome.alarms.onAlarm.addListener(async ({name}) => {
  await pronto;
  if (name === 'liberar') expirar();
  if (name === 'reconectar') conectar();
});
const pronto = chrome.storage.session.get('sessao').catch(() => ({})).then(({sessao}) => {
  if (sessao?.fim > agora() && sessao.fim <= agora() + 10 * 86400000 && Array.isArray(sessao.dominios)) {
    estado = {fim:sessao.fim, dominios:sessao.dominios.filter(dominioPermitido), respostaEm:0};
    agendar();
  } else if (sessao) expirar();
  aplicar(true);
  chrome.alarms.create('reconectar', {periodInMinutes:0.5}).catch(() => {});
  conectar();
});
