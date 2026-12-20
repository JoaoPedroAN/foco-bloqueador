const restauracoes = new Map();
function verificar(midia) {
  const restaurar = pausar(midia, location.href);
  if (restaurar) restauracoes.set(midia, restaurar);
}
function aoTocar(evento) {
  if (evento.target instanceof HTMLMediaElement) verificar(evento.target);
}
document.addEventListener('play', aoTocar, true);
// A retomada após buffering pode emitir playing sem um novo play.
document.addEventListener('playing', aoTocar, true);
let temporizador;
// Uma janela instalada pode servir o documento localmente, sem passar pela rede.
// showModal torna o restante do documento inerte e conserva o estado da página.
let aviso, corpoPausado, reserva;
function soltarCorpo() {
  // Não retirar inert se já pertencia ao site ou se o site o substituiu.
  if (corpoPausado?.getAttribute('inert') === 'foco-pausa') corpoPausado.removeAttribute('inert');
  corpoPausado = undefined;
}
function fecharAviso() {
  aviso?.remove();
  aviso = reserva = undefined;
  soltarCorpo();
}
function protegerJanela(retomando = false) {
  if (self !== top || (globalThis.browser ?? chrome).runtime.getManifest().manifest_version !== 3) return;
  if (!bloqueia(location.href)) return fecharAviso();
  if (!document.documentElement) return;
  // A janela coberta pode ainda não aceitar showModal. Suspender os controles
  // independentemente do foco, sem navegar, recarregar ou fechar o Edge.
  if (corpoPausado !== document.body) soltarCorpo();
  if (document.body && !document.body.inert) {
    corpoPausado = document.body;
    corpoPausado.setAttribute('inert', 'foco-pausa');
  }
  if (aviso?.isConnected && aviso.open && (aviso.matches(':modal') || (reserva === aviso && !retomando))) return;
  if (aviso?.isConnected && !aviso.open) return abrirModal();
  aviso?.remove();
  reserva = undefined;
  aviso = document.createElement('dialog');
  aviso.setAttribute('data-foco', 'pausa');
  aviso.setAttribute('closedby', 'none');
  aviso.setAttribute('aria-modal', 'true');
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
  abrirModal();
}
function abrirModal() {
  try { aviso.showModal(); }
  catch (erro) {
    if (erro.name !== 'InvalidStateError') throw erro;
    // Um diálogo fechado não entra na árvore de acessibilidade. Exibir uma
    // alternativa enquanto o corpo está inerte, sem alegar modalidade nativa.
    reserva = aviso;
    aviso.setAttribute('role', 'alertdialog');
    aviso.setAttribute('aria-modal', 'false');
    aviso.setAttribute('aria-label', 'Foco — controles suspensos. Aguardando retomada da janela.');
    aviso.textContent = 'Foco — controles suspensos. Aguardando retomada da janela.';
    aviso.style.setProperty('z-index', '2147483647', 'important');
    aviso.open = true;
  }
}
// Uma navegação interna pode substituir a raiz ou remover o diálogo
// sem gerar foco na janela que ficou atrás de outro aplicativo.
if (typeof MutationObserver !== "undefined" && self === top) {
  const observar = new MutationObserver(() => {
    if (ativa() && (!aviso?.isConnected || !aviso.open || !aviso.matches(':modal') ||
        (document.body && !document.body.inert))) protegerJanela();
  });
  observar.observe(document, { childList: true, subtree: true, attributes: true, attributeFilter: ["open", "inert"] });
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
  protegerJanela();
  document.querySelectorAll('video,audio').forEach(verificar);
}

// Um documento já aberto pode perder a conexão ao suspender a janela.
// A mensagem do worker só contém prazo e lista. A aba nunca envia sua URL.
(globalThis.browser ?? chrome).runtime.onMessage?.addListener((mensagem, remetente, responder) => {
  if (remetente.id !== (globalThis.browser ?? chrome).runtime.id || !mensagem?.foco) return;
  sincronizar(mensagem.foco);
  responder(true);
});
let canal;
function aoRetomar() {
  if (ativa()) protegerJanela(true);
  else liberar();
  // Solicita o estado atual sem enviar endereços nem dados do documento.
  try { canal?.postMessage("estado"); } catch { /* reconexão em onDisconnect */ }
}
if (self === top) {
  addEventListener("focus", aoRetomar);
  addEventListener("pageshow", aoRetomar);
  document.addEventListener("visibilitychange", () => { if (!document.hidden) aoRetomar(); });
}

function acompanhar() {
  const porta = (globalThis.browser ?? chrome).runtime.connect();
  canal = porta;
  porta.onMessage.addListener(sincronizar);
  porta.onDisconnect.addListener(() => setTimeout(acompanhar, 1000));
}
acompanhar();
