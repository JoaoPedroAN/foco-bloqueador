const api = globalThis.browser ?? chrome;
const chromium = api.runtime.getManifest().manifest_version === 3;
const abas = new Set();
let estado = { fim: 0, dominios: [] };
if (chromium) {
  chrome.alarms.onAlarm.addListener(aplicarChromium);
  chrome.runtime.onStartup.addListener(() => {});
  chrome.windows.onFocusChanged.addListener(() => avisarAbertas().catch(() => {}));
  aplicarChromium();
} else {
  const origens = api.runtime.getManifest().content_scripts[0].matches;
  api.webRequest.onBeforeRequest.addListener(pedido => {
    if (!bloqueia(pedido.url)) return {};
    return pedido.type === 'main_frame'
      ? { redirectUrl: api.runtime.getURL('bloqueado.html') }
      : { cancel: true };
  }, { urls: origens }, ['blocking']);
}
api.runtime.onConnect.addListener(aba => {
  abas.add(aba);
  aba.onMessage.addListener(pedido => {
    if (pedido === "estado" && abas.has(aba)) aba.postMessage(estado);
  });
  aba.onDisconnect.addListener(() => abas.delete(aba));
  aba.postMessage(estado);
});

function conectar() {
  const canal = api.runtime.connectNative('foco.piloto');
  let espera;
  function consultar() {
    espera = setTimeout(() => {
      canal.disconnect();
      conectar();
    }, 9000);
    canal.postMessage('estado');
  }
  canal.onDisconnect.addListener(() => {
    clearTimeout(espera);
    setTimeout(conectar, 1500);
  });
  canal.onMessage.addListener(({ restanteMs, dominios }) => {
    clearTimeout(espera);
    estado = { fim: restanteMs > 0 ? agora() + restanteMs : 0, dominios };
    atualizar(estado);
    if (chromium) aplicarChromium();
    espera = setTimeout(consultar, 1000);
    for (const aba of abas) {
      try { aba.postMessage(estado); } catch { abas.delete(aba); }
    }
  });
  consultar();
}
conectar();
