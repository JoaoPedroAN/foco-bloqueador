const origens = browser.runtime.getManifest().permissions.filter(p => p.startsWith('https:'));
browser.webRequest.onBeforeRequest.addListener(pedido => {
  if (!bloqueia(pedido.url)) return {};
  return pedido.type === 'main_frame'
    ? { redirectUrl: browser.runtime.getURL('bloqueado.html') }
    : { cancel: true };
}, { urls: origens }, ['blocking']);

// A página e o vídeo já existiam antes de iniciar o ensaio.
browser.tabs.query({ url: origens }).then(abas => Promise.all(abas.map(async aba => {
  for (const file of ['sessao.js', 'regras.js', 'midia.js'])
    await browser.tabs.executeScript(aba.id, { file });
})));
