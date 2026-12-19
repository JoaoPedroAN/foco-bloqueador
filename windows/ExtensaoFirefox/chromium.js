// Regras de sessão: o navegador as descarta ao fechar. Nenhum URL de navegação é consultado.
const permitidos = new Set(chrome.runtime.getManifest().host_permissions.map(p => p.slice(6, -2)));
function regrasAtivas(lista) {
  const requestDomains = lista.filter(d => permitidos.has(d));
  return requestDomains.length ? [{
    id: 1, action: { type: 'block' },
    condition: { requestDomains, resourceTypes: ['main_frame', 'sub_frame', 'media', 'xmlhttprequest'] }
  }] : [];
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
  chrome.declarativeNetRequest.updateSessionRules({ removeRuleIds: [1], addRules: regras })
    .catch(() => { ultimaLista = undefined; setTimeout(aplicarChromium, 1000); });
}

importScripts('regras.js', 'rede.js');
