// A cópia da sessão só existe no perfil temporário do ensaio.
const limite = performance.now() + (Number.isFinite(sessao.restanteMs) ? sessao.restanteMs : 0);
const dominios = new Set(sessao.dominios);

function ativa() {
  return performance.now() < limite && (sessao.fimUtc == null || Date.now() < sessao.fimUtc);
}

function bloqueia(endereco) {
  if (!ativa() || !/^https?:\/\//i.test(endereco)) return false;
  let host;
  try { host = new URL(endereco).hostname.replace(/\.$/, ''); }
  catch { return false; }
  while (host) {
    if (dominios.has(host)) return true;
    const ponto = host.indexOf('.');
    if (ponto < 0) break;
    host = host.slice(ponto + 1);
  }
  return false;
}

function pausar(midia, pagina) {
  if (bloqueia(pagina) || bloqueia(midia.currentSrc || midia.src)) midia.pause();
}
