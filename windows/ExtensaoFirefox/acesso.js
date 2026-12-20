const lista = document.getElementById('lista');
const fixos = new Set(chrome.runtime.getManifest().host_permissions);
const canal = chrome.runtime.connect();
let anterior;
canal.onMessage.addListener(({dominios, fim}) => {
  const ativos = fim > performance.timeOrigin + performance.now() ? dominios : [];
  const chave = JSON.stringify(ativos);
  if (anterior === chave) return;
  anterior = chave;
  lista.textContent = '';
  for (const d of ativos) {
    if (!/^[a-z0-9-]+(?:\.[a-z0-9-]+)+$/.test(d)) continue;
    const origem = '*://*.' + d + '/*';
    if (fixos.has(origem)) continue;
    const pedido = {origins:[origem]};
    const botao = document.createElement('button');
    lista.append(botao);
    let permitido = false;
    async function mostrar() {
      botao.disabled = true;
      permitido = await chrome.permissions.contains(pedido);
      botao.textContent = (permitido ? 'Retirar acesso a ' : 'Permitir acesso a ') + d;
      botao.disabled = false;
    }
    botao.onclick = async () => {
      try {
        if (permitido) await chrome.permissions.remove(pedido);
        else await chrome.permissions.request(pedido);
        await mostrar();
      } catch { botao.textContent = 'Acesso não confirmado. Confira as permissões.'; }
    };
    mostrar();
  }
  if (!lista.childElementCount) lista.textContent = 'Nenhum site personalizado ativo.';
});
