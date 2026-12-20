// Mesmo referencial monotônico entre a página de fundo e as abas.
const agora = () => performance.timeOrigin + performance.now();
let limite = 0;
let dominios = new Set();

// Mesmas exceções de DominiosEssenciais.Conflita, inclusive para listas antigas
// e para autorizações extras mantidas pelo navegador.
const estudo = ['drive.google.com','docs.google.com','googleusercontent.com','gmail.com',
  'drive.usercontent.google.com','drive.googleapis.com','docs.googleapis.com',
  'accounts.google.com','mail.google.com','whatsapp.com','pubmed.ncbi.nlm.nih.gov'];
const protegidos = [...estudo, 'google.com','www.google.com','workspace.google.com',
  'www.googleapis.com','forcesafesearch.google.com','strict.bing.com'];
function dominioPermitido(d) {
  return typeof d === 'string' && d.length <= 253 &&
    /^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+(?:[a-z]{2,63}|xn--[a-z0-9-]{1,59})$/.test(d) &&
    !protegidos.some(h => h === d || h.endsWith('.' + d)) &&
    !estudo.some(h => d.endsWith('.' + h));
}

function atualizar(estado) {
  limite = Number.isFinite(estado?.fim) && Array.isArray(estado.dominios) ? estado.fim : 0;
  dominios = new Set(ativa() ? estado.dominios.filter(dominioPermitido) : []);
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
  // MediaSource não pode ser desconectada e recolocada como um arquivo.
  // play é assíncrono: até o evento chegar, o decodificador pode avançar.
  if (fonte && /^blob:/i.test(midia.src)) {
    const velocidade = midia.playbackRate;
    if (!Number.isFinite(velocidade) || velocidade === 0) return;
    try { midia.playbackRate = 0; }
    catch { return; } // Sem suporte: manter a pausa, nunca descartar o fluxo.
    return () => {
      if (midia.playbackRate === 0 && !midia.srcObject && midia.getAttribute('src') === fonte)
        midia.playbackRate = velocidade;
    };
  }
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
