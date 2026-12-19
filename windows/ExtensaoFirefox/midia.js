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
function liberar() {
  for (const [midia, restaurar] of restauracoes) {
    if (midia.isConnected) restaurar();
  }
  restauracoes.clear();
}

function sincronizar(estado) {
  clearTimeout(temporizador);
  atualizar(estado);
  if (!ativa()) return liberar();
  document.querySelectorAll('video,audio').forEach(verificar);
  // Mesmo sem a ponte, a aba nunca precisa esperar outra mensagem para liberar.
  temporizador = setTimeout(liberar, Math.ceil(limite - agora()));
}

function acompanhar() {
  const porta = (globalThis.browser ?? chrome).runtime.connect();
  porta.onMessage.addListener(sincronizar);
  porta.onDisconnect.addListener(() => setTimeout(acompanhar, 1000));
}
acompanhar();
