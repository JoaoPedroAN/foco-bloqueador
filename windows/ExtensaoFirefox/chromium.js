// Regras de sessão: o navegador as descarta ao fechar. Nenhum URL de navegação é consultado.
const permitidos = new Set(chrome.runtime.getManifest().host_permissions.map(p => p.slice(6, -2)));
let extras = new Set();
function definirExtras(origens) {
  extras = new Set(origens.filter(p => /^\*:\/\/\*\.[a-z0-9-]+(?:\.[a-z0-9-]+)+\/\*$/.test(p))
    .map(p => p.slice(6, -2)).filter(d => !permitidos.has(d)));
}
function regrasAtivas(lista) {
  const requestDomains = lista.filter(d => permitidos.has(d) || extras.has(d));
  return requestDomains.length ? [{
    id: 1, action: { type: 'block' },
    condition: { requestDomains, resourceTypes: ['main_frame', 'sub_frame', 'media', 'xmlhttprequest'] }
  }] : [];
}

// Entregar também às janelas pré-existentes, inclusive aplicativos Edge.
// Consultar só origens permitidas e ativas. Não registrar URLs ou títulos.
async function avisarAbertas() {
  const regras = regrasAtivas(ativa() ? estado.dominios : []);
  if (!regras.length) return;
  const url = regras[0].condition.requestDomains.map(d => '*://*.' + d + '/*');
  // Uma janela suspensa pode deixar sendMessage pendente até ser restaurada.
  const janelas = await chrome.tabs.query({url});
  await Promise.all(janelas.map(async ({id}) => {
    if (id == null || !ativa()) return;
    try {
      await chrome.tabs.sendMessage(id, {foco:estado}, {frameId:0});
    } catch {
      // Documento anterior à concessão. O navegador confere a permissão
      // novamente. Não reinjetar se já há um receptor no mundo isolado.
      try {
        const target = {tabId:id};
        const [presente] = await chrome.scripting.executeScript({
          target, injectImmediately:true, func: () => typeof sincronizar === 'function'
        });
        if (!presente?.result && ativa())
          await chrome.scripting.executeScript({target, injectImmediately:true, files:['regras.js','midia.js']});
      } catch { /* página de erro, aba fechada ou permissão revogada */ }
    }
  }));
}

let ultimaLista;
let expiracao;
function aplicarChromium() {
  clearTimeout(expiracao);
  const regras = regrasAtivas(ativa() ? estado.dominios : []);
  if (regras.length) {
    const atraso = Math.max(1, Math.ceil(limite - agora()));
    expiracao = setTimeout(aplicarChromium, atraso);
    chrome.alarms.create('liberar', { when: Date.now() + atraso });
  } else chrome.alarms.clear('liberar');
  const chave = JSON.stringify(regras);
  if (chave === ultimaLista) return;
  ultimaLista = chave;
  if (regras.length) avisarAbertas().catch(() => {});
  chrome.declarativeNetRequest.updateSessionRules({ removeRuleIds: [1], addRules: regras })
    .catch(() => { ultimaLista = undefined; setTimeout(aplicarChromium, 1000); });
}

importScripts('regras.js', 'rede.js');

let fila = Promise.resolve();
function sincronizarPermissoes() {
  fila = fila.then(async () => {
    definirExtras((await chrome.permissions.getAll()).origins ?? []);
    aplicarChromium();
    const id = 'foco-opcionais';
    const matches = [...extras].map(d => '*://*.' + d + '/*');
    const [anterior] = await chrome.scripting.getRegisteredContentScripts({ids:[id]});
    if (!matches.length) {
      if (anterior) await chrome.scripting.unregisterContentScripts({ids:[id]});
      return;
    }
    const script = {id, matches, js:['regras.js','midia.js'], allFrames:true, runAt:'document_start'};
    if (anterior) await chrome.scripting.updateContentScripts([script]);
    else await chrome.scripting.registerContentScripts([script]);
  }).catch(() => console.warn('Foco: acesso opcional incompleto.'));
}
if (chrome.permissions) {
  chrome.permissions.onAdded.addListener(sincronizarPermissoes);
  chrome.permissions.onRemoved.addListener(sincronizarPermissoes);
  sincronizarPermissoes();
}
