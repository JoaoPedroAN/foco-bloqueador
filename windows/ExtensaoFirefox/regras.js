// Mesmo referencial monotônico entre a página de fundo e as abas.
const agora = () => performance.timeOrigin + performance.now();
let limite = 0;
let dominios = new Set();

function atualizar(estado) {
  limite = Number.isFinite(estado.fim) ? estado.fim : 0;
  dominios = new Set(ativa() ? estado.dominios : []);
}

function ativa() {
  return agora() < limite;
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
  if (!bloqueia(pagina) && !bloqueia(midia.currentSrc || midia.src)) return;
  midia.pause();
  const fonte = midia.getAttribute('src');
  if (!fonte || !/^https?:\/\//i.test(midia.src) || midia.srcObject || midia.querySelector('source')) return;
  const posicao = midia.currentTime;
  midia.removeAttribute('src');
  midia.load();
  return () => {
    if (midia.getAttribute('src') !== null || midia.srcObject || midia.querySelector('source')) return;
    midia.setAttribute('src', fonte);
    if (Number.isFinite(posicao)) midia.currentTime = posicao;
  };
}
