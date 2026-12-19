function aoTocar(evento) {
  if (evento.target instanceof HTMLMediaElement) pausar(evento.target, location.href);
}
document.addEventListener('play', aoTocar, true);
document.querySelectorAll('video,audio').forEach(midia => pausar(midia, location.href));
setTimeout(() => document.removeEventListener('play', aoTocar, true),
  Math.max(0, sessao.fimUtc - Date.now()));
