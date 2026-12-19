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
  if (midia.srcObject || fonte === '') return;
  const alternativas = midia.querySelector?.('source');
  if (fonte === null && !alternativas) return;
  if (fonte !== null && !/^https?:\/\//i.test(midia.src)) return;
  const posicao = midia.currentTime;
  // Sem src o navegador tenta a próxima <source>. Um src vazio interrompe a seleção.
  if (alternativas) midia.setAttribute('src', '');
  else midia.removeAttribute('src');
  midia.load();
  return () => {
    if (midia.getAttribute('src') !== (alternativas ? '' : null) || midia.srcObject) return;
    if (fonte === null) {
      midia.removeAttribute('src');
      midia.load();
    } else if (alternativas || !midia.querySelector('source')) midia.setAttribute('src', fonte);
    else return;
    if (Number.isFinite(posicao)) midia.currentTime = posicao;
  };
}
