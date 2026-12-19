const restauracoes = new Map();
function verificar(midia) {
  const restaurar = pausar(midia, location.href);
  if (restaurar) restauracoes.set(midia, restaurar);
}
function aoTocar(evento) {
  if (evento.target instanceof HTMLMediaElement) verificar(evento.target);
}
document.addEventListener('play', aoTocar, true);
let temporizador;
// Uma janela instalada pode servir o documento localmente, sem passar pela rede.
// showModal torna o restante do documento inerte e conserva o estado da página.
let aviso;
function fecharAviso() {
  aviso?.remove();
  aviso = undefined;
}
function protegerJanela() {
  if (self !== top || (globalThis.browser ?? chrome).runtime.getManifest().manifest_version !== 3) return;
  if (!bloqueia(location.href)) return fecharAviso();
  if (aviso?.isConnected && aviso.open) return;
  if (!document.documentElement) return;
  fecharAviso();
  aviso = document.createElement('dialog');
  aviso.setAttribute('data-foco', 'pausa');
  aviso.setAttribute('closedby', 'none');
  aviso.setAttribute('aria-label', 'Foco — acesso pausado até o fim da sessão.');
  aviso.addEventListener('keydown', evento => {
    if (evento.key === 'Escape') evento.preventDefault();
  });
  aviso.textContent = 'Foco — acesso pausado até o fim da sessão.';
  aviso.addEventListener('cancel', evento => evento.preventDefault());
  for (const [nome, valor] of Object.entries({
    position:'fixed', inset:'0', margin:'0', width:'100vw', height:'100vh',
    'max-width':'none', 'max-height':'none', 'box-sizing':'border-box',
    display:'grid', 'place-items':'center', background:'#142338', color:'white',
    font:'20px system-ui', opacity:'1', visibility:'visible', 'pointer-events':'auto'
  })) aviso.style.setProperty(nome, valor, 'important');
  document.documentElement.append(aviso);
  aviso.showModal();
}
function liberar() {
  fecharAviso();
  for (const [midia, restaurar] of restauracoes) {
    if (midia.isConnected) restaurar();
  }
  restauracoes.clear();
}

function sincronizar(estado) {
  clearTimeout(temporizador);
  atualizar(estado);
  if (!ativa()) return liberar();

  // Mesmo sem a ponte, a aba nunca precisa esperar outra mensagem para liberar.
  temporizador = setTimeout(liberar, Math.ceil(limite - agora()));
  document.querySelectorAll('video,audio').forEach(verificar);
  protegerJanela();
}

function acompanhar() {
  const porta = (globalThis.browser ?? chrome).runtime.connect();
  porta.onMessage.addListener(sincronizar);
  porta.onDisconnect.addListener(() => setTimeout(acompanhar, 1000));
}
acompanhar();
