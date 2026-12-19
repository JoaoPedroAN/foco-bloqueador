const origens = browser.runtime.getManifest().permissions.filter(p => p.startsWith('https:'));
browser.webRequest.onBeforeRequest.addListener(pedido => {
  if (!bloqueia(pedido.url)) return {};
  return pedido.type === 'main_frame'
    ? { redirectUrl: browser.runtime.getURL('bloqueado.html') }
    : { cancel: true };
}, { urls: origens }, ['blocking']);

const abas = new Set();
let estado = { fim: 0, dominios: [] };
browser.runtime.onConnect.addListener(aba => {
  abas.add(aba);
  aba.onDisconnect.addListener(() => abas.delete(aba));
  aba.postMessage(estado);
});

function conectar() {
  const canal = browser.runtime.connectNative('foco.piloto');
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
    for (const aba of abas) aba.postMessage(estado);
    espera = setTimeout(consultar, 1000);
  });
  consultar();
}
conectar();
