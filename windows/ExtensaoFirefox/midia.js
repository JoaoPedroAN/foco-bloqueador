const restauracoes = new Map();
function verificar(midia) {
  const restaurar = pausar(midia, location.href);
  if (restaurar) restauracoes.set(midia, restaurar);
}
function aoTocar(evento) {
  if (evento.target instanceof HTMLMediaElement) verificar(evento.target);
}
document.addEventListener('play', aoTocar, true);
document.querySelectorAll('video,audio').forEach(verificar);
setTimeout(() => {
  document.removeEventListener('play', aoTocar, true);
  for (const [midia, restaurar] of restauracoes) {
    if (midia.isConnected) restaurar();
  }
  restauracoes.clear();
}, Math.max(0, sessao.fimUtc - Date.now()));
